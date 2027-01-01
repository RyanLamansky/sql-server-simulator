using System.Runtime.ExceptionServices;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses and executes a <c>MERGE</c> statement. Supports the full
    /// branch family — <c>WHEN MATCHED</c> with <c>UPDATE</c> /
    /// <c>DELETE</c>, <c>WHEN NOT MATCHED [BY TARGET]</c> with
    /// <c>INSERT</c>, and <c>WHEN NOT MATCHED BY SOURCE</c> with
    /// <c>UPDATE</c> / <c>DELETE</c>. The source may be a <c>VALUES</c>
    /// list or any SELECT-expression (CTE / set-op chain / derived
    /// table). Each branch family allows multiple <c>AND
    /// search_condition</c>-gated clauses with an unconditional fallback
    /// last; <c>WHEN NOT MATCHED [BY TARGET]</c> is the exception — it
    /// admits at most one clause total (Msg 10714). <c>$action</c> is
    /// recognized in OUTPUT and projects the uppercase action verb per
    /// row.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Execution is single-pass over the target heap × materialized
    /// source. For each target row, all matching source rows are
    /// gathered; the first applicable <c>WHEN MATCHED</c> clause wins. A
    /// target row matched by multiple source rows raises <strong>Msg
    /// 8672</strong> only when the chosen action is <c>UPDATE</c> —
    /// <c>DELETE</c> is forgiving (multiple matches collapse to one
    /// delete, probe-confirmed). Source rows that didn't match any
    /// target are candidates for <c>WHEN NOT MATCHED [BY TARGET]</c>;
    /// target rows that didn't match any source are candidates for
    /// <c>WHEN NOT MATCHED BY SOURCE</c>. Triggers fire in
    /// <c>INSERT → UPDATE → DELETE</c> order (probe-confirmed), each
    /// kind once with its combined affected rows.
    /// </para>
    /// </remarks>
    private static SimulatedStatementOutcome ParseMerge(ParserContext context)
    {
        using var inMerge = ParserScope.Enter(ref context.InUpdateOrMerge, true);
        var start = context.SaveCheckpoint();
        if (ParseMerge(context, readsViewRows: null) is { } outcome)
            return outcome;
        // A view whose INSTEAD OF triggers cover none of the actions this
        // MERGE takes is written through after all.
        context.RestoreCheckpoint(start);
        return ParseMerge(context, readsViewRows: false)!;
    }

    /// <summary>
    /// <see cref="ParseMerge(ParserContext)"/>'s body. A view target is read
    /// one of two ways: through its base table, or — when its <c>INSTEAD OF</c>
    /// triggers take every action the statement performs, or when it has no
    /// base table to write — as the rows it yields, matched and acted on under
    /// its own column names (<paramref name="readsViewRows"/>; null guesses
    /// from whether the view has any <c>INSTEAD OF</c> trigger). Returns null
    /// when the guess proves wrong once the <c>WHEN</c> clauses have named the
    /// actions, and the caller parses again the other way.
    /// </summary>
    private static SimulatedStatementOutcome? ParseMerge(ParserContext context, bool? readsViewRows)
    {
        // Real binds the source, then ON, stopping there when ON fails; then
        // the insert column list, every WHEN condition, and every action
        // (probed 2026-09-27: an ON miss reports alone, and `… UPDATE SET x1 =
        // x2 … INSERT (a, x4) VALUES (x5, 1)` reports x4, x1, x2, x5); then
        // OUTPUT, only when nothing failed (probed 2026-10-19).
        var bindErrors = context.Batch.BindErrors;
        bindErrors?.OpenScope(context.Token);
        bindErrors?.SetBarriers(BindClause.MergeInsertColumns, BindClause.Output);

        // MERGE [TOP (n) [PERCENT]] [INTO] target [AS] alias
        context.MoveNextRequired();
        var top = Selection.ParseDmlTopClause(context);
        if (context.Token is ReservedKeyword { Keyword: Keyword.Into })
            context.MoveNextRequired();

        var target = ParseDmlTarget(context, remoteKind: null);
        var (destinationName, resolvedView) = (target.Name, target.View);

        // View target (CTE bindings are already shadowed at the source level,
        // not the target). An updatable single-base view routes through its
        // base table for the actual mutation; a non-updatable view raises
        // Msg 4403 / Msg 4405 the same way INSERT / UPDATE / DELETE through
        // view do.
        View? sourceView = null;
        View? viewRowsTarget = null;
        HeapTable destinationTable;
        // A partitioned view is no MERGE target, whatever its members (probed
        // 2026-10-01 against SQL Server 2025).
        if (resolvedView is { PartitionedBase: not null } && !HasAnyInsteadOfTrigger(context.Batch, resolvedView))
            throw SimulatedSqlException.MergeTargetIsPartitionedView();
        if (resolvedView is not null)
        {
            // A view with no single base table is always matched as its own
            // rows: its INSTEAD OF triggers take them, or for a join view the
            // actions are carried to the one base table they name.
            if (resolvedView.BaseTable is not { } baseTable || (readsViewRows ?? HasAnyInsteadOfTrigger(context.Batch, resolvedView)))
            {
                // The view's own rows, under its own column names, stand in
                // for the target; nothing is written to them.
                viewRowsTarget = resolvedView;
                destinationTable = ViewShapedTable(context.Batch, resolvedView, ViewColumnsFor(context.Batch, resolvedView, destinationName));
            }
            else
            {
                sourceView = resolvedView;
                destinationTable = baseTable;
            }
        }
        else if (target.Table is { } table)
        {
            destinationTable = table;
        }
        else
        {
            ParseMissingMergeTail(context, destinationName);
            throw MissingDmlTargetError(context.Batch, destinationName);
        }
        NoteWriteTable(context.Batch, destinationName, destinationTable, "MERGE", persistent: viewRowsTarget is not null);

        // MERGE target hints: hint-then-alias placement
        // (probe-confirmed: `MERGE INTO t WITH (TABLOCK) AS x USING …` works,
        // `MERGE INTO t AS x WITH (TABLOCK) USING …` raises Msg 156). The
        // hint slot sits between the target name and the optional
        // <c>[AS] alias</c>, opposite of FROM / UPDATE / DELETE which use
        // alias-then-hint. Legacy bare-paren form is rejected. Table-
        // variable targets reject hints — skip the parser for `@t`.
        context.MoveNextRequired();
        bool? serializableHint = null;
        var targetHints = default(Selection.TableHintInfo);
        if (!BatchContext.IsTableVariableName(destinationName))
        {
            targetHints = Selection.ParseOptionalTableHints(context, allowLegacyParenForm: false);
            Selection.ValidateDmlTargetHints(targetHints, destinationName.ToString(), "MERGE");
            Selection.ValidateIndexHintArguments(context.Batch.CurrentDatabase.Collation, targetHints, destinationTable, Selection.IndexHintTableName(destinationName, destinationTable));
            serializableHint = SerializesWrite(targetHints, sourceView);
        }
        // Acquire table-IX on the MERGE target; row-X on each
        // affected row at mutation time.
        LockWriteTable(context.Batch, destinationTable, "MERGE", checkFilegroup: true, hints: targetHints, through: sourceView);

        // Optional target alias: AS <alias> or bare <alias>.
        if (context.Token is ReservedKeyword { Keyword: Keyword.As })
            context.MoveNextRequired();
        // Default alias: the surface name the user typed, a view's or a
        // synonym's too. An alias hides that name, which is then unbound
        // (`MERGE t AS x … ON t.id = …` is Msg 4104, probed 2026-10-01 against
        // SQL Server 2025) or the source's alias.
        var defaultTargetName = destinationName.Leaf;
        var triggerTarget = (SchemaObject?)viewRowsTarget ?? (SchemaObject?)sourceView ?? destinationTable;
        var targetAlias = context.Token switch
        {
            UnquotedString { ContextualKeyword: ContextualKeyword.Using } => defaultTargetName,
            Name n => n.Value,
            _ => throw SimulatedSqlException.SyntaxErrorNear(context),
        };
        // An alias spelled like the target's own name is an alias still
        // (probed 2026-10-11 against SQL Server 2025: `MERGE K k USING …`).
        if (context.Token is Name and not UnquotedString { ContextualKeyword: ContextualKeyword.Using })
            context.MoveNextRequired();
        if ((sourceView ?? viewRowsTarget) is { } checkedView && !HasInsteadOfTrigger(context.Batch, checkedView, TriggerActions.Insert | TriggerActions.Update | TriggerActions.Delete))
        {
            RejectCheckOptionOverRowLimit(
                checkedView,
                context.Batch.CurrentDatabase.Collation.Equals(targetAlias, defaultTargetName) ? destinationName.ToString() : targetAlias);
        }

        // Target-side parse-time column shape: the view's projection when
        // present (so user-typed names like `vbase.pk` resolve against the
        // view's renamed columns), otherwise the base table's columns. All
        // parse-time / runtime column lookups against the target go through
        // this array; writes translate back to the base via
        // <see cref="View.BaseColumnOrdinals"/> at action-resolve time.
        var targetColumns = sourceView?.OutputColumns ?? destinationTable.Columns;

        // USING (<source>) [AS] alias [(col, ...)]
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Using })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        bindErrors?.EnterClause(context.Token, BindClause.MergeSource);

        var (materializeSource, sourceAlias, sourceColumnNames, sourceSchema, sourceMasks, replayableSource, sourceNullability, matchSources, matchJoins, sourceDemand, sourceKeys) = ParseMergeSource(context, out var sourceReads, out var sourceReadColumns);
        if (context.Batch.CurrentDatabase.Collation.Equals(sourceAlias, targetAlias))
            throw SimulatedSqlException.MergeSourceAndTargetShareAName();
        var names = new MergeNames(context.CurrentDatabase.Collation, sourceView?.Names ?? destinationTable.Names, MergeSourceNaming(context, matchSources));

        // ON predicate — resolves target via targetAlias/destinationName, source via sourceAlias.
        if (context.Token is not ReservedKeyword { Keyword: Keyword.On })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        bindErrors?.EnterClause(context.Token, BindClause.MergeOn);
        context.MoveNextRequired();

        var columnScope = new MergeColumnScope(names, targetAlias, targetColumns, sourceAlias, sourceColumnNames, sourceSchema, matchSources);
        var resolveTypeBoth = columnScope.Both;

        // Walk the ON's expression tree with the two-sided resolver so any
        // column reference type-checks correctly at parse time.
        var onAggregates = new List<AggregateExpression>();
        BooleanExpression onPredicate;
        using (ParserScope.Enter(ref context.OuterTypeResolver, resolveTypeBoth))
        // ON is one of the eight clauses Msg 11720 names, and a MERGE's ON
        // takes it like a join's (probe-confirmed).
        using (context.EnterNextValueForScope(NextValueForScope.Clause))
        using (ParserScope.Enter(ref context.AggregateCollector, onAggregates))
        // A MATCH binds the target and the USING side's sources, a joined
        // one's included (probed 2026-10-11 against SQL Server 2025).
        using (ParserScope.Enter(ref context.MatchScope, new MatchScope
        {
            Sources = [MergeMatchSource(targetAlias, [.. targetColumns.Select(static column => column.Name)], [.. targetColumns.Select(static column => column.Type)], table: sourceView is null && viewRowsTarget is null ? destinationTable : null), .. matchSources],
            Joins = [new JoinSpec(JoinKind.Cross, onPredicate: null) { IsComma = true }, .. matchJoins],
            InMergeOn = true,
        }))
        {
            onPredicate = BooleanExpression.Parse(context);
        }
        Selection.RefuseClauseAggregates(context.Batch, onAggregates, static () => SimulatedSqlException.AggregateInOnClause());

        // Compile-time bind of the ON predicate against the same two-sided
        // resolver, so a cross-collation comparison, a legacy-LOB string-scalar
        // argument or an unknown column reports while compiling the way real
        // does rather than once a candidate row pairs up.
        columnScope.BindKeyColumns(onPredicate);
        columnScope.NoteNullReads(onPredicate);
        onPredicate.Bind(context.Batch, resolveTypeBoth);
        onPredicate = BooleanExpression.OrderedForFilter(onPredicate, context.Batch, resolveTypeBoth);

        // WHEN clauses.
        var whenClauses = ParseMergeWhenClauses(context, destinationTable, sourceView, destinationName.ToString(), targetAlias, columnScope);

        RejectMergeUnderOptions(context, destinationTable, whenClauses);

        // Which actions INSTEAD OF triggers take is settled while compiling:
        // some but not all of the statement's is Msg 5316.
        var insteadOfTarget = MergeInsteadOfTarget(context.Batch, triggerTarget, whenClauses, destinationName);
        if (!context.Batch.IsSkipping && insteadOfTarget is View taking && !ReferenceEquals(taking, triggerTarget))
            throw MergeOverTriggeredViewNotModeled(destinationName.ToString(), taking);
        JoinViewMergePlan? joinWrite = null;
        if (viewRowsTarget is not null && insteadOfTarget is not View)
        {
            if (viewRowsTarget.BaseTable is not null)
                return null;
            if (!viewRowsTarget.IsJoinUpdatable)
                throw RefuseMergeIntoNonUpdatableView(viewRowsTarget, destinationTable, whenClauses, destinationName);
            // The refusals name the target's alias when it has one (probed
            // 2026-10-04 against SQL Server 2025).
            joinWrite = PlanJoinViewMerge(
                context.Batch, viewRowsTarget, destinationTable, whenClauses,
                context.Batch.CurrentDatabase.Collation.Equals(targetAlias, defaultTargetName) ? destinationName : new MultiPartName(targetAlias));
            if (joinWrite is not null)
                RejectHistoryWrite(joinWrite.Table, context.Batch, "MERGE");
        }

        // OUTPUT. Through a join view INSERTED may name only the columns that
        // read the written table alone (Msg 404 otherwise); under INSTEAD OF
        // triggers it names none.
        var output = TryParseMergeOutputClause(
            context, names, destinationTable, sourceAlias, sourceColumnNames, sourceSchema, sourceMasks, MergeOutputNullability(whenClauses, sourceNullability),
            joinWrite is not null && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output }
                ? new ViewOutputShape(destinationTable.Columns, read: null, insertedRefused: joinWrite.Path.Length == 1 || (joinWrite.Path.Length == 2 && joinWrite.Chain.Nested[joinWrite.Path[0]] is { Sources.Length: 1 })
                    ? ordinal => JoinViewColumnReadsOtherSource(context.Batch, joinWrite.Chain, joinWrite.Chain.Views.Length - 1, ordinal, joinWrite.Path[0])
                    : throw JoinOverJoinViewOutputNotModeled(viewRowsTarget!))
                : viewRowsTarget is not null
                ? new ViewOutputShape(destinationTable.Columns, read: null, insertedRefused: static _ => true)
                : sourceView is not null && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output }
                ? SingleBaseViewOutputShape(context.Batch, sourceView, destinationName, destinationTable)
                : null);

        var writeMasks = context.Batch.Connection.Simulation.DeclaresDataMasks && !context.Batch.IsSkipping
            ? MergeWriteMasks(names, destinationTable, sourceView, targetAlias, targetColumns, sourceAlias, sourceColumnNames, sourceMasks, whenClauses)
            : null;

        // Msg 334 applies per action the MERGE actually performs, and the
        // message echoes the target as written — its alias when one was given
        // (probe-confirmed: `MERGE dbo.m AS t …` reports 't'), otherwise the
        // name from the statement.
        if (output is { HasTarget: false })
        {
            // Written through a view, the base table's triggers refuse it and
            // the message names that table, as for the other statements.
            var mergeTarget = sourceView is not null ? destinationTable.Name
                : joinWrite is not null ? joinWrite.Table.Name
                : context.Batch.CurrentDatabase.Collation.Equals(targetAlias, defaultTargetName)
                ? destinationName.ToString()
                : targetAlias;
            foreach (var clause in whenClauses)
            {
                RejectClientOutputOnTriggeredTarget(
                    context.Batch,
                    (SchemaObject?)joinWrite?.Table ?? (SchemaObject?)viewRowsTarget ?? destinationTable,
                    clause.Action switch
                    {
                        MergeActionKind.Insert => TriggerActions.Insert,
                        MergeActionKind.Delete => TriggerActions.Delete,
                        _ => TriggerActions.Update,
                    },
                    mergeTarget,
                    outputReturnsToClient: true);
            }
        }

        // Required trailing ; — end-of-batch included, which real refuses as
        // it compiles, so a MERGE without one never runs (probed 2026-09-26).
        // A stray word where the ; belongs is a syntax error at the word
        // (probed 2026-09-30). One nested as an INSERT's source ends at its
        // parenthesis (probed 2026-10-26).
        Selection.ParseOptionalDmlOptionClause(context);
        if (context.Token is not Operator { Character: ';' } && !(context.NestedWrite is not null && context.Token is Operator { Character: ')' }))
            throw EndsStatement(context.Token) ? SimulatedSqlException.MergeMustBeTerminated() : SimulatedSqlException.SyntaxErrorNear(context);

        // A source's columns no clause reads go uncomputed, and one only a
        // WHEN clause reads is evaluated as that clause reads it (probed
        // 2026-10-17 against SQL Server 2025: a source column dividing by zero
        // that no action reads, or that an action reads under a guard the
        // failing row never passes, leaves the MERGE running).
        // So do the target's, through a join view whose rows the statement
        // builds itself, unless an OUTPUT or a WITH CHECK OPTION reads them whole.
        if (joinWrite is { ChecksOption: false } && output is null)
            joinWrite.TargetReads = MergeSourceReads(names.OfTarget, targetAlias, [.. destinationTable.Columns.Select(static column => column.Name)], onPredicate, whenClauses, output: null);
        var sourceDeferred = sourceDemand?.Invoke(
            MergeSourceReads(names, sourceAlias, sourceColumnNames, onPredicate, whenClauses, output),
            MergeSourceReads(names, sourceAlias, sourceColumnNames, onPredicate, [], output));
        if (sourceReads.Count != 0)
        {
            NoteMergeSourceColumnReads(
                context.CurrentDatabase.Collation, sourceReadColumns, matchSources, matchJoins,
                MergeSourceReads(names, sourceAlias, sourceColumnNames, onPredicate, whenClauses, output, MergeNameScope.Source));
        }

        var plan = new MergePlan(
            destinationName, triggerTarget, destinationTable, sourceView, targetAlias, materializeSource, sourceAlias, sourceColumnNames, sourceSchema, sourceDeferred,
            names, onPredicate, whenClauses, writeMasks, output, serializableHint, viewRowsTarget, joinWrite, top,
            sourceReads.Count == 0 ? null : sourceReads, sourceReadColumns.Count == 0 ? null : sourceReadColumns,
            Selection.FindsByOwnKeyEnd(destinationTable, targetAlias, onPredicate, matchSources is [var single] ? single : null),
            sourceKeys);
        // Which INSTEAD OF triggers take the actions is settled above from
        // their enabled state, which no schema change records, so a target
        // carrying any keeps its statements parsing.
        return NoteDmlPlan(
            context,
            plan,
            admitted: replayableSource
                && viewRowsTarget is null
                && !Array.Exists(TriggersAttachedTo(context.Batch, destinationTable), trigger => trigger.Timing == TriggerTiming.InsteadOf)
                && !whenClauses.Exists(clause => clause.Assignments?.Exists(assignment => assignment.Expr is JsonModify) == true)
                && AdmitsDmlPlan(context.Batch, destinationTable, sourceView, output))
            ? RunMerge(context, plan)
            : UnranNestedWrite;
    }

    /// <summary>
    /// A <c>MERGE</c>'s parse, which <see cref="RunMerge"/> executes — once as
    /// the statement parses, and again for each replay of a cached plan.
    /// </summary>
    private sealed class MergePlan(
        MultiPartName destinationName,
        SchemaObject triggerTarget,
        HeapTable destinationTable,
        View? sourceView,
        string targetAlias,
        Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> materializeSource,
        string sourceAlias,
        string[] sourceColumnNames,
        SqlType[] sourceSchema,
        DeferredColumn?[]? sourceDeferred,
        MergeNames names,
        BooleanExpression onPredicate,
        List<WhenClause> whenClauses,
        DataMask?[]? writeMasks,
        OutputProjection? output,
        bool? serializableHint,
        View? viewRowsTarget,
        JoinViewMergePlan? joinWrite,
        Selection.DmlTopLimit? top,
        List<ReferencedSecurable>? sourceReads,
        Dictionary<Schemas.SchemaObject, ColumnReadTarget>? sourceReadColumns,
        bool readsKeyEnd,
        int[][]? sourceKeys) : DmlStatementPlan
    {
        /// <summary>Column sets no two of a query's or <c>VALUES</c> list's source rows agree on (<see cref="Selection.OutputKeys"/>); null where none is known.</summary>
        public readonly int[][]? SourceKeys = sourceKeys;

        /// <summary>Whether the source is the least or greatest value of the target column the ON equates it with (<see cref="Selection.FindsByOwnKeyEnd"/>).</summary>
        public readonly bool ReadsKeyEnd = readsKeyEnd;

        public readonly MultiPartName DestinationName = destinationName;
        public readonly SchemaObject TriggerTarget = triggerTarget;
        public readonly HeapTable DestinationTable = destinationTable;
        public readonly View? SourceView = sourceView;
        public readonly string TargetAlias = targetAlias;
        public readonly Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> MaterializeSource = materializeSource;
        public readonly string SourceAlias = sourceAlias;
        public readonly string[] SourceColumnNames = sourceColumnNames;
        public readonly SqlType[] SourceSchema = sourceSchema;

        /// <summary>
        /// Per source column, the expression a <c>WHEN</c> clause evaluates
        /// the column with where it reads it, the source leaving it
        /// uncomputed; null when the source computes every column it reads.
        /// </summary>
        public readonly DeferredColumn?[]? SourceDeferred = sourceDeferred;
        public readonly MergeNames Names = names;
        public readonly BooleanExpression OnPredicate = onPredicate;
        public readonly List<WhenClause> WhenClauses = whenClauses;

        /// <summary>See <see cref="MergeWriteMasks"/>.</summary>
        public readonly DataMask?[]? WriteMasks = writeMasks;
        public readonly OutputProjection? Output = output;
        public readonly bool? SerializableHint = serializableHint;
        public readonly View? ViewRowsTarget = viewRowsTarget;
        public readonly JoinViewMergePlan? JoinWrite = joinWrite;
        public readonly Selection.DmlTopLimit? Top = top;

        /// <summary>The objects the <c>USING</c> source reads, checked once the target's permissions pass.</summary>
        public readonly List<ReferencedSecurable>? SourceReads = sourceReads;

        /// <summary>The columns of <see cref="SourceReads"/> the statement reads (<see cref="NoteMergeSourceColumnReads"/>).</summary>
        public readonly Dictionary<Schemas.SchemaObject, ColumnReadTarget>? SourceReadColumns = sourceReadColumns;

        /// <summary>
        /// The target's columns the statement reads and sets, which the
        /// permission check of each execution asks about — collected once,
        /// since which columns a statement names doesn't depend on who runs it
        /// (<see cref="MergeTargetColumns"/>).
        /// </summary>
        public (ColumnReadTarget Read, ColumnReadTarget Assigned)? TargetColumns;

        public override SimulatedStatementOutcome Run(ParserContext context) => RunMerge(context, this);
    }
    /// <summary>Whether the view carries an INSTEAD OF trigger for any action.</summary>
    private static bool HasAnyInsteadOfTrigger(BatchContext batch, View view) =>
        HasInsteadOfTrigger(batch, view, TriggerActions.Insert)
        || HasInsteadOfTrigger(batch, view, TriggerActions.Update)
        || HasInsteadOfTrigger(batch, view, TriggerActions.Delete);

    private static bool HasMergeAction(List<WhenClause> whenClauses, MergeActionKind action) =>
        whenClauses.Exists(clause => clause.Action == action);

    /// <summary>
    /// The table or view whose <c>INSTEAD OF</c> triggers take the actions the
    /// statement's <c>WHEN</c> clauses perform, null when none's do: for each
    /// action the outermost that has one, <paramref name="target"/>, a view it
    /// reads, or its base table. The actions must all fall to one, or all to
    /// none: anything else is <strong>Msg 5316</strong>, raised while
    /// compiling — an un-taken branch's MERGE ends its batch, and a
    /// <c>DISABLE TRIGGER</c> earlier in the same batch hasn't run yet
    /// (probed 2026-09-27 against SQL Server 2025, for a table and a view, and
    /// 2026-12-26 for every mix of a view's triggers and its table's).
    /// </summary>
    private static SchemaObject? MergeInsteadOfTarget(BatchContext batch, SchemaObject target, List<WhenClause> whenClauses, MultiPartName writtenName)
    {
        SchemaObject? takes = null;
        var first = true;
        foreach (var (kind, action) in (ReadOnlySpan<(MergeActionKind, TriggerActions)>)[(MergeActionKind.Insert, TriggerActions.Insert), (MergeActionKind.Update, TriggerActions.Update), (MergeActionKind.Delete, TriggerActions.Delete)])
        {
            if (!HasMergeAction(whenClauses, kind))
                continue;
            var one = HasInsteadOfTrigger(batch, target, action) ? target
                : target is not View view ? null
                : InsteadOfTriggerViewUnder(batch, view, action) ?? (view.BaseTable is { } table && HasInsteadOfTrigger(batch, table, action) ? table : (SchemaObject?)null);
            if (!first && !ReferenceEquals(one, takes))
                throw SimulatedSqlException.MergeInsteadOfTriggerOnSomeActions(writtenName.ToString());
            (takes, first) = (one, false);
        }
        return takes;
    }

    /// <summary>What a MERGE through <paramref name="written"/> meets when the trigger of a view under it, <paramref name="taking"/>, takes its rows.</summary>
    private static NotSupportedException MergeOverTriggeredViewNotModeled(string written, View taking) =>
        new($"A MERGE into '{written}', whose rows the INSTEAD OF trigger of '{taking.Name}', a view it reads, takes, isn't modeled; name '{taking.Name}' as the target.");

    /// <summary>
    /// A MERGE into a view real can't write through, with no INSTEAD OF
    /// trigger to take it: once its <c>WHEN</c> clauses have bound against the
    /// view's columns, one naming a derived column — an <c>UPDATE SET</c>
    /// target, or an <c>INSERT</c> column, listed or implied — is
    /// <strong>Msg 4406</strong>, and otherwise the view's own refusal stands
    /// (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    private static SimulatedSqlException RefuseMergeIntoNonUpdatableView(View view, HeapTable viewRows, List<WhenClause> whenClauses, MultiPartName writtenName)
    {
        if (view.DerivedOutputColumns is { } derived)
        {
            foreach (var clause in whenClauses)
            {
                var derivedTarget = clause.Action switch
                {
                    MergeActionKind.Update => clause.Assignments!.Exists(assignment => assignment.Ordinal >= 0 && derived[assignment.Ordinal]),
                    MergeActionKind.Insert => Array.Exists(clause.InsertColumns!, column => derived[Array.IndexOf(viewRows.Columns, column)]),
                    _ => false,
                };
                if (derivedTarget)
                    return SimulatedSqlException.ViewDmlTouchesDerivedField(view.UnionOwnerName ?? writtenName.ToString());
            }
        }
        return NonUpdatableViewError(view, writtenName.ToString());
    }

    /// <summary>
    /// Per target column (base-table ordinal), the mask a principal without
    /// <c>UNMASK</c> writes it through, or null when nothing masks; which
    /// principal that is, the execution half settles. Every action's value for
    /// the column — each
    /// <c>UPDATE SET</c> and the <c>INSERT</c>'s — meets in one column as a
    /// <c>CASE</c>'s arms do, so a bare masked source column stores its own
    /// function, any other expression over one <c>default()</c>, and an
    /// unmasked value written beside a masked one takes the mask too (probed
    /// 2026-09-27 against SQL Server 2025: <c>UPDATE SET s = s + src.x</c>
    /// with <c>INSERT VALUES (src.id, src.x)</c> stores <c>xxxx</c> both ways).
    /// </summary>
    private static DataMask?[]? MergeWriteMasks(
        MergeNames names,
        HeapTable destinationTable,
        View? sourceView,
        string targetAlias,
        HeapColumn[] targetColumns,
        string sourceAlias,
        string[] sourceColumnNames,
        DataMask?[]? sourceMasks,
        List<WhenClause> whenClauses)
    {
        DataMask? TargetMask(string leaf)
        {
            var index = Array.FindIndex(targetColumns, column => names.Target.Equals(column.Name, leaf));
            if (index < 0)
                return null;
            var ordinal = sourceView is null ? index : sourceView.BaseColumnOrdinals[index];
            return ordinal < 0 ? null : DataMask.ForTableColumn(destinationTable, ordinal);
        }
        DataMask? SourceMask(MultiPartName name)
        {
            var index = MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames, unqualified: true);
            return index < 0 ? null : sourceMasks?[index];
        }
        DataMask? ColumnMask(MultiPartName name) =>
            NamesMergeSource(names, name, sourceAlias, sourceColumnNames) ? SourceMask(name)
            : names.Written.Equals(name.ImmediateQualifier, targetAlias) ? TargetMask(name.Leaf)
            : name.Count == 1 ? (Array.Exists(targetColumns, column => names.Target.Equals(column.Name, name.Leaf)) ? TargetMask(name.Leaf) : SourceMask(name))
            : null;

        var columns = new DataMask?[destinationTable.Columns.Length];
        var written = new bool[columns.Length];
        void Write(int ordinal, Expression value)
        {
            if (ordinal < 0)
                return;
            columns[ordinal] = DataMask.Merge(columns[ordinal], DataMask.Of(value, ColumnMask, typeOf: null));
            written[ordinal] = true;
        }
        foreach (var clause in whenClauses)
        {
            if (clause.Assignments is { } assignments)
            {
                foreach (var (ordinal, expression) in assignments)
                    Write(ordinal, expression);
            }
            if (clause is { InsertColumns: { } insertColumns, InsertValues: { } insertValues })
            {
                for (var i = 0; i < insertColumns.Length && i < insertValues.Length; i++)
                    Write(Array.IndexOf(destinationTable.Columns, insertColumns[i]), insertValues[i]);
            }
        }
        return Array.Exists(columns, mask => mask is not null) ? columns : null;
    }

    /// <summary>
    /// What a <c>MERGE</c> source computes once the statement has bound: the
    /// columns its clauses read (<paramref name="read"/>) and of those the
    /// ones its <c>ON</c> or <c>OUTPUT</c> reads (<paramref name="fixedRead"/>),
    /// each null when the clauses read what no walk sees. Answers, per column,
    /// the expression a <c>WHEN</c> clause evaluates the column with where it
    /// reads it, the source leaving it uncomputed.
    /// </summary>
    private delegate DeferredColumn?[]? MergeSourceDemand(bool[]? read, bool[]? fixedRead);

    /// <summary>
    /// Hands a <c>MERGE</c>'s <c>USING</c> body (a query, a view, a CTE) the
    /// columns the statement reads (see <see cref="MergeSourceDemand"/>): the
    /// ones only a <c>WHEN</c> clause reads that the body offers to its reader
    /// (<see cref="Selection.DeferrableColumns"/>) are evaluated there, the
    /// body computing what they read in their place.
    /// </summary>
    private static DeferredColumn?[]? HandMergeBody(Selection body, bool[]? read, bool[]? fixedRead)
    {
        if (read is null)
            return null;
        var mask = (bool[])read.Clone();
        DeferredColumn?[]? deferred = null;
        if (fixedRead is not null && body.DeferrableColumns() is { } offered)
        {
            for (var c = 0; c < mask.Length && c < offered.Length; c++)
            {
                if (read[c] && !fixedRead[c] && offered[c] is { ReadsOnlyItsRow: true } column)
                    (deferred ??= new DeferredColumn?[mask.Length])[c] = column;
            }
            DeferredColumn.ComputeDependenciesInstead(mask, deferred);
        }
        _ = body.AcceptDemand(mask);
        return deferred;
    }

    /// <summary>
    /// Parses the <c>USING (...)</c> source — either a <c>VALUES</c>
    /// tuple list or a parenthesized SELECT / set-op chain — followed
    /// by the required <c>[AS] alias</c> and the optional
    /// <c>(col1, col2, ...)</c> rename list. Also accepts a bare-table /
    /// view / temp-table / table-variable reference (<c>USING tbl [AS]
    /// alias</c>), probe-confirmed 2026-05-14 to match real SQL Server:
    /// alias is optional (defaults to the table's leaf name), optional
    /// <c>WITH (hint [, …])</c> sits between alias and ON (alias-then-hint
    /// placement, same as FROM source). Column-rename list is not
    /// supported in the bare-table form — real SQL Server parses the
    /// trailing <c>(...)</c> as a hint clause (probed Msg 321 with the
    /// first column name as the would-be hint name) and the simulator
    /// matches by routing through <see cref="Selection.ParseOptionalTableHints"/>.
    /// What the source reads collects on <paramref name="reads"/> and
    /// <paramref name="readColumns"/> rather than on any statement's lists,
    /// since real checks it once the target's permissions pass (see
    /// <see cref="RunMerge"/>).
    /// </summary>
    private static (Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> Materialize, string Alias, string[] ColumnNames, SqlType[] Schema, DataMask?[]? Masks, bool Replayable, bool[]? Nullability, FromSource[] MatchSources, JoinSpec[] MatchJoins, MergeSourceDemand? Demand, int[][]? Keys) ParseMergeSource(
        ParserContext context, out List<ReferencedSecurable> reads, out Dictionary<Schemas.SchemaObject, ColumnReadTarget> readColumns)
    {
        using var securableSink = ParserScope.Enter(ref context.SecurableSink, reads = []);
        using var readColumnSink = ParserScope.Enter(ref context.ReadColumnSink, readColumns = []);
        if (IsJoinedMergeSourceAhead(context))
            return ParseJoinedMergeSource(context);
        context.MoveNextRequired();
        return context.Token is Operator { Character: '(' }
            ? ParseParenthesizedMergeSource(context)
            : ParseBareTableMergeSource(context);
    }

    /// <summary>
    /// A <c>MERGE</c> whose <c>USING</c> names a table: its rows read through
    /// the scan's per-row locks, whole (<see cref="Materialize"/>) or as the
    /// statement's actions go (<see cref="Rows"/>).
    /// </summary>
    private sealed class BareTableMergeSource(HeapTable table, PerExecutionRows scan)
    {
        public readonly HeapTable Table = table;

        /// <summary>
        /// The non-persisted computed columns each row computes, once the
        /// statement has said which its clauses read; null computes every one,
        /// a failing unread one reading NULL.
        /// </summary>
        private bool[]? computed;

        /// <summary>The source's rows as the scan reads them, in the table's key order.</summary>
        public IEnumerable<SqlValue[]> Rows(BatchContext batch)
        {
            foreach (var rowBytes in scan.For(batch))
            {
                batch.PollCancellation();
                var fullValues = DecodeFullRow(this.Table, rowBytes);
                if (this.computed is not { } computed)
                {
                    EvaluateComputedColumns(this.Table, fullValues, batch);
                }
                else
                {
                    for (var c = 0; c < computed.Length; c++)
                    {
                        if (computed[c])
                            fullValues[c] = EvaluateComputedColumn(this.Table, fullValues, c, batch);
                    }
                }
                yield return fullValues;
            }
        }

        /// <summary>
        /// Settles which computed columns each row computes: none the clauses
        /// don't read, and of the ones only a <c>WHEN</c> clause reads, none
        /// it can evaluate over the row where it reads them, which it answers.
        /// </summary>
        public DeferredColumn?[]? TakeDemand(bool[]? read, bool[]? fixedRead)
        {
            if (read is null)
                return null;
            var columns = this.Table.Columns;
            var computed = new bool[columns.Length];
            DeferredColumn?[]? deferred = null;
            for (var c = 0; c < columns.Length; c++)
            {
                if (columns[c] is not { Computed: { } expression, IsPersisted: false } || !read[c])
                    continue;
                if (fixedRead?[c] == false && DeferredColumn.Of(expression, columns[c].Type, this.BindStored) is { ReadsOnlyItsRow: true } column)
                    (deferred ??= new DeferredColumn?[columns.Length])[c] = column;
                else
                    computed[c] = true;
            }
            this.computed = computed;
            return deferred;
        }

        /// <summary>The stored column a computed column's expression names.</summary>
        private DeferredBinding? BindStored(MultiPartName name)
        {
            var columns = this.Table.Columns;
            for (var c = 0; c < columns.Length; c++)
            {
                if (this.Table.Names.Equals(columns[c].Name, name.Leaf))
                    return columns[c].Computed is null || columns[c].IsPersisted ? DeferredBinding.OutputColumn(c) : null;
            }
            return null;
        }

        /// <summary>Reads every row into <paramref name="rows"/>, which holds those read if the scan fails partway.</summary>
        public List<SqlValue[]> Materialize(BatchContext batch, List<SqlValue[]> rows)
        {
            foreach (var row in this.Rows(batch))
                rows.Add(row);
            return rows;
        }

        /// <summary>
        /// Whether the source's rows arrive in the order of
        /// <paramref name="target"/>'s clustered key: the <c>ON</c> equates
        /// the leading column of each table's clustered key.
        /// </summary>
        public bool ArrivesInKeyOrderOf(HeapTable target, BooleanExpression on, MergeSides sides)
        {
            var sourceLead = ClusteredLeadOrdinal(this.Table);
            var targetLead = ClusteredLeadOrdinal(target);
            if (sourceLead < 0 || targetLead < 0 || TryPlanMergeMatch(on, sides) is not { } match)
                return false;
            foreach (var key in match.Keys)
            {
                if (key.TargetOrdinal == targetLead && key.SourceOrdinal == sourceLead)
                    return true;
            }
            return false;
        }

        /// <summary>Whether no two of the source's rows agree on the columns at <paramref name="ordinals"/>.</summary>
        public bool IsUniqueOn(int[] ordinals) => UniqueKeyAmong(this.Table, ordinals) is not null;

        private static int ClusteredLeadOrdinal(HeapTable table)
        {
            foreach (var key in table.KeyConstraints)
            {
                if (key.IsClustered)
                    return key.FullOrdinals[0];
            }
            foreach (var index in table.Indexes)
            {
                if (index is { IsClustered: true, IsDisabled: false })
                    return index.KeyFullOrdinals[0];
            }
            return -1;
        }
    }

    /// <summary>
    /// Whether the name at the cursor, which doesn't move, is a function's
    /// call or a catalog view, which read as a <c>FROM</c>'s source does: any
    /// name but a CTE's, a table's or a view's, whose parenthesis holds hints.
    /// </summary>
    private static bool NamesRowsetSource(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        try
        {
            var name = context.Batch.WithoutLocalServer(BatchContext.ParseObjectName(context));
            if (name.Count == 4 || (name.Count == 1 && context.CteBindings?.ContainsKey(name.Leaf) == true))
                return false;
            var called = context.MoveNext() && context.Token is Operator { Character: '(' };
            return (called || context.Batch.TryResolveCatalogView(name, out _, out _))
                && !context.Batch.TryResolveView(name, out _) && !context.Batch.TryResolveTable(name, out _);
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Whether the <c>USING</c> under the cursor opens a table source with
    /// joins — <c>USING a JOIN b ON …</c>, <c>USING (a CROSS JOIN b)</c> —
    /// rather than one table, view or parenthesized query.
    /// </summary>
    private static bool IsJoinedMergeSourceAhead(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        try
        {
            if (context.GetNextOptional() is Operator { Character: '(' })
            {
                switch (context.GetNextOptional())
                {
                    case Name:
                        return true;
                    case Operator { Character: '(' }:
                        // A derived table leading a parenthesized join takes
                        // an alias after its body; a query's own parentheses
                        // don't.
                        SkipParenthesized();
                        return context.GetNextOptional() is Name or ReservedKeyword { Keyword: Keyword.As };
                    default:
                        // A derived table, which a join may follow.
                        SkipParenthesized();
                        _ = context.MoveNext();
                        break;
                }
            }
            else if (context.Token is AtPrefixedString)
            {
                // A table variable, which a join may follow too (probed
                // 2026-10-25 against SQL Server 2025).
                _ = context.MoveNext();
            }
            else
            {
                if (context.Token is Name && NamesRowsetSource(context))
                    return true;
                while (context.Token is Name && context.GetNextOptional() is Operator { Character: '.' })
                    _ = context.MoveNext();
            }
            if (context.Token is ReservedKeyword { Keyword: Keyword.As })
                _ = context.MoveNext();
            if (context.Token is Name)
                _ = context.MoveNext();
            // A derived table's column list, or a table's hints.
            if (context.Token is Operator { Character: '(' } || (context.Token is ReservedKeyword { Keyword: Keyword.With } && context.GetNextOptional() is Operator { Character: '(' }))
            {
                SkipParenthesized();
                _ = context.MoveNext();
            }
            return context.Token is ReservedKeyword { Keyword: Keyword.Join or Keyword.Inner or Keyword.Left or Keyword.Right or Keyword.Full or Keyword.Cross or Keyword.Outer or Keyword.Pivot or Keyword.Unpivot };
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }

        // From an opening parenthesis to its closing one.
        void SkipParenthesized()
        {
            for (var depth = 1; depth > 0 && context.MoveNext();)
                depth += context.Token is Operator { Character: '(' } ? 1 : context.Token is Operator { Character: ')' } ? -1 : 0;
        }
    }

    /// <summary>
    /// <c>USING</c> a table source with joins: its rows are the join's, and
    /// each of its sources' columns reads under that source's own qualifier
    /// (see <see cref="MergeSourceOrdinal"/>). A <c>MATCH</c> in the
    /// <c>ON</c> binds against them (probed 2026-10-11 against SQL Server
    /// 2025). Cursor on entry: <c>USING</c>; on exit, the token past the
    /// source.
    /// </summary>
    private static (Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> Materialize, string Alias, string[] ColumnNames, SqlType[] Schema, DataMask?[]? Masks, bool Replayable, bool[]? Nullability, FromSource[] MatchSources, JoinSpec[] MatchJoins, MergeSourceDemand? Demand, int[][]? Keys) ParseJoinedMergeSource(ParserContext context)
    {
        var sourceList = new List<FromSource>();
        var joinList = new List<JoinSpec>();
        using (ParserScope.Enter(ref context.OnEndsTableSource, true))
            _ = Selection.ParseSourcesAndJoins(context, QueryScope.Statement, sourceList, joinList);
        var sources = sourceList.ToArray();
        var joins = joinList.ToArray();
        BindJoinPredicates(context.Batch, sources, joins);
        var columnNames = new List<string>();
        var schema = new List<SqlType>();
        foreach (var source in sources)
        {
            // A pseudo-column reads through a table, not a derived table,
            // view or CTE (probed 2026-10-11 against SQL Server 2025: Msg 207).
            var mark = source is { BackingTable: not null, LateralPlan: null } ? JoinedSourceMark : JoinedDerivedSourceMark;
            for (var c = 0; c < source.ColumnNames.Length; c++)
            {
                columnNames.Add($"{source.Qualifier}{mark}{source.ColumnNames[c]}");
                schema.Add(source.Columns[c].Type);
            }
        }
        var types = schema.ToArray();
        // The columns some clause reads, once the statement has said; null
        // reads every one.
        bool[]? read = null;
        List<SqlValue[]> Materialize(BatchContext batch, List<SqlValue[]> rows)
        {
            foreach (var tuple in Selection.EnumerateJoinedRows((FromSource[])sources.Clone(), joins, batch, outerResolver: null))
            {
                batch.PollCancellation();
                var values = new SqlValue[types.Length];
                var k = 0;
                for (var s = 0; s < sources.Length; s++)
                {
                    for (var c = 0; c < sources[s].ColumnNames.Length; c++, k++)
                        values[k] = tuple[s] is not null && read?[k] != false ? Selection.ReadSourceColumn(sources, tuple, s, c, batch, outerResolver: null, memo: null) : SqlValue.Null(types[k]);
                }
                rows.Add(values);
            }
            return rows;
        }
        var alias = JoinedSourceMark + string.Join(JoinedSourceMark, sources.Select(static source => source.Qualifier));
        // A column only a WHEN clause reads that a source leaves to its reader
        // is evaluated over the joined row, whose columns are every source's
        // in turn, where the clause reads it.
        var offsets = new int[sources.Length];
        for (var s = 1; s < sources.Length; s++)
            offsets[s] = offsets[s - 1] + sources[s - 1].ColumnNames.Length;
        DeferredColumn?[]? TakeDemand(bool[]? clausesRead, bool[]? fixedRead)
        {
            Selection.NoteMergeSourceDemand(sources, joins, clausesRead);
            if (clausesRead is null || fixedRead is null)
            {
                read = clausesRead;
                return null;
            }
            var computes = (bool[])clausesRead.Clone();
            DeferredColumn?[]? deferred = null;
            for (var s = 0; s < sources.Length; s++)
            {
                for (var c = 0; c < (sources[s].DeferredColumns?.Length ?? 0); c++)
                {
                    var k = offsets[s] + c;
                    if (clausesRead[k] && !fixedRead[k] && sources[s].DeferredColumns![c]?.Rebind((binding, _) => binding.Kind switch
                    {
                        DeferredBindingKind.Output => DeferredBinding.OutputColumn(offsets[s] + binding.Column),
                        DeferredBindingKind.Sibling => DeferredBinding.OutputColumn(offsets[binding.Source] + binding.Column),
                        _ => null,
                    }) is { } flattened)
                    {
                        (deferred ??= new DeferredColumn?[computes.Length])[k] = flattened;
                    }
                }
            }
            DeferredColumn.ComputeDependenciesInstead(computes, deferred);
            read = computes;
            return deferred;
        }
        return (Materialize, alias, [.. columnNames], types, Selection.SourceMasks(context, sources), Replayable: false, Nullability: null, sources, joins, TakeDemand, Keys: null);
    }

    /// <summary>
    /// What a <c>MERGE</c>'s names compare under: its aliases as the database
    /// it is written in compares them, and each side's columns as their own
    /// (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    private sealed class MergeNames(Collation written, Collation target, Collation source)
    {
        public readonly Collation Written = written, Target = target, Source = source;

        /// <summary>For a walk that takes the target for the source side (<see cref="MergeSourceReads"/>).</summary>
        public MergeNames OfTarget => new(this.Written, this.Target, this.Target);
    }

    /// <summary>What the columns of a <c>USING</c> side compare under; a joined one's all as its first case-sensitive source's do, where it has one.</summary>
    private static Collation MergeSourceNaming(ParserContext context, FromSource[] sources)
    {
        foreach (var source in sources)
        {
            if (source.ColumnNaming is { } naming)
                return naming;
        }
        return sources is [var first, ..] && (first.BackingTable?.Names ?? first.BackingView?.Names) is { } own ? own : context.CurrentDatabase.Collation;
    }

    /// <summary>
    /// The source a <c>MATCH</c> in a <c>MERGE</c>'s <c>ON</c> binds a
    /// one-source <c>USING</c> as: its table, or the query, view or CTE whose
    /// columns it reads.
    /// </summary>
    private static FromSource MergeMatchSource(string alias, string[] columnNames, SqlType[] schema, Selection? body = null, HeapTable? table = null, View? view = null, bool[]? untypedNulls = null)
    {
        var columns = table?.Columns ?? [.. columnNames.Select((name, i) => new HeapColumn(name, schema[i], maxLength: null, nullable: true)
        {
            IsUntypedNull = untypedNulls?[i] == true,
            IdentitySource = view?.OutputColumns[i].IdentitySource ?? body?.ColumnIdentitySources?[i],
            PassesRowGuid = view?.OutputColumns[i].PassesRowGuid ?? body?.ColumnsPassingRowGuid?[i] ?? false,
        })];
        return new FromSource(alias, columnNames, columns, table?.StoredColumns ?? columns, table?.StorageOrdinals, table?.Heap, [], lateralPlan: body, backingTable: table, backingView: view);
    }

    /// <summary>
    /// <c>USING (VALUES …) AS alias [(cols)]</c> or <c>USING (SELECT …) AS
    /// alias [(cols)]</c>. The alias is required here (matches real SQL
    /// Server). Cursor on entry: the opening <c>(</c>. Cursor on exit: the
    /// next un-consumed token (typically <c>ON</c>).
    /// </summary>
    /// <remarks>
    /// A CTE prefix inside the parens is real's <strong>Msg 156</strong>: the
    /// source is a table source, and no parenthesized query position accepts a
    /// WITH. The prefix belongs ahead of the MERGE itself
    /// (<c>WITH c AS (…) MERGE … USING c</c>), which ships.
    /// </remarks>
    private static (Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> Materialize, string Alias, string[] ColumnNames, SqlType[] Schema, DataMask?[]? Masks, bool Replayable, bool[]? Nullability, FromSource[] MatchSources, JoinSpec[] MatchJoins, MergeSourceDemand? Demand, int[][]? Keys) ParseParenthesizedMergeSource(ParserContext context)
    {
        context.MoveNextRequired();

        Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> materialize;
        SqlType[] sourceSchema;
        string[] selectionColumnNames;
        DataMask?[]? masks = null;
        bool[]? nullability;
        Selection? body = null;
        // The VALUES columns some clause reads, once the statement has said;
        // null reads every one.
        bool[]? valuesRead = null;
        bool[]? untypedNulls = null;
        List<Expression[]>? listedRows = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Values })
        {
            var tuples = ParseValuesTuples(context);
            listedRows = tuples;
            foreach (var tuple in tuples)
            {
                if (tuple.Length != tuples[0].Length)
                    throw SimulatedSqlException.TableValueConstructorRowArityMismatch();
            }
            sourceSchema = Selection.UnifyValuesColumns(tuples, tuples[0].Length, context.Batch, name => throw SimulatedSqlException.UnboundColumnReference(name), out untypedNulls);
            nullability = new bool[sourceSchema.Length];
            var valuesNullability = new NullabilityContext(context.Batch, static _ => true, name => throw SimulatedSqlException.UnboundColumnReference(name));
            foreach (var tuple in tuples)
            {
                for (var i = 0; i < tuple.Length && i < nullability.Length; i++)
                    nullability[i] |= tuple[i].ResultIsNullable(valuesNullability);
            }
            masks = new DataMask?[sourceSchema.Length];
            for (var i = 0; i < masks.Length; i++)
                masks[i] = Selection.ValuesColumnMask(context, tuples, i, name => throw SimulatedSqlException.UnboundColumnReference(name));
            selectionColumnNames = new string[tuples[0].Length];
            materialize = (batch, rows) =>
            {
                var runtime = new RuntimeContext(name => throw SimulatedSqlException.UnboundColumnReference(name), batch);
                foreach (var tuple in tuples)
                {
                    batch.BumpRowStamp();
                    var values = new SqlValue[tuple.Length];
                    for (var i = 0; i < tuple.Length; i++)
                    {
                        var value = valuesRead?[i] == false ? default : tuple[i].Run(runtime);
                        values[i] = valuesRead?[i] == false || value.IsNull ? SqlValue.Null(sourceSchema[i])
                            : value.Type == sourceSchema[i] ? value
                            : Parser.Expressions.Cast.CoerceArm(value, sourceSchema[i], batch);
                    }
                    rows.Add(values);
                }
                return rows;
            };
        }
        else
        {
            if (context.Token is ReservedKeyword { Keyword: Keyword.With } withKeyword)
                throw SimulatedSqlException.SyntaxErrorNearKeyword(withKeyword);
            // A MERGE's USING source is one of the derived-table shapes real
            // refuses NEXT VALUE FOR in (Msg 11719, probe-confirmed).
            Selection selection;
            using (context.EnterNextValueForScope(NextValueForScope.Nested))
            {
                selection = Selection.Parse(context, QueryScope.Nested(QueryPosition.Derived, null));
            }
            body = selection;
            untypedNulls = selection.ColumnIsUntypedNull;

            sourceSchema = selection.Schema;
            selectionColumnNames = selection.ColumnNames;
            masks = selection.ColumnMasks;
            nullability = selection.ColumnNullability;
            materialize = (batch, rows) =>
            {
                var rs = selection.Execute(batch);
                foreach (var rowBytes in rs.RowBytes)
                    rows.Add(RowDecoder.DecodeRow(sourceSchema, rowBytes));
                return rows;
            };
        }

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var afterUsingClose = context.GetNextRequired();
        if (afterUsingClose is ReservedKeyword { Keyword: Keyword.As })
            afterUsingClose = context.GetNextRequired();

        var alias = (afterUsingClose as Name)?.Value
            ?? throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
        string[] columnNames;
        if (context.Token is Operator { Character: '(' })
        {
            var names = new List<string>();
            while (true)
            {
                if (context.GetNextRequired() is not Name colName)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                names.Add(colName.Value);
                var sep = context.GetNextRequired();
                if (sep is Operator { Character: ')' })
                    break;
                if (sep is not Operator { Character: ',' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            if (names.Count != sourceSchema.Length)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            columnNames = [.. names];
            context.MoveNextRequired();
        }
        else
        {
            columnNames = new string[selectionColumnNames.Length];
            for (var i = 0; i < selectionColumnNames.Length; i++)
            {
                if (string.IsNullOrEmpty(selectionColumnNames[i]))
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                columnNames[i] = selectionColumnNames[i];
            }
        }

        if (listedRows is not null)
            EncryptionDeduction.NoteDerivedSource(context.Batch, alias, columnNames, listedRows);
        else if (body is not null)
            EncryptionDeduction.NoteDerivedSource(context.Batch, alias, columnNames, body);

        // A query source is a nested query, which no cached plan holds (see
        // NoteDmlPlan); a VALUES list is replayable.
        DeferredColumn?[]? TakeValuesDemand(bool[]? read, bool[]? _)
        {
            valuesRead = read;
            return null;
        }
        MergeSourceDemand demand = body is null ? TakeValuesDemand : (read, fixedRead) => HandMergeBody(body, read, fixedRead);
        return (materialize, alias, columnNames, sourceSchema, masks, Replayable: true, nullability, [MergeMatchSource(alias, columnNames, sourceSchema, body, untypedNulls: untypedNulls)], [], demand,
            Keys: listedRows is null ? body!.OutputKeys : Selection.ConstantRowKeys(listedRows, sourceSchema.Length, context.Batch));
    }

    /// <summary>
    /// <c>USING tbl [AS] alias [WITH (hints)]</c> — the bare-table /
    /// view / temp-table / table-variable form. Alias is optional (per
    /// probe; defaults to the leaf name). Hints sit between alias and ON
    /// (alias-then-hint placement, same as FROM-source). Column-rename
    /// list is not a valid grammar here — real SQL Server parses a
    /// trailing <c>(c1, c2)</c> as a hint clause and rejects with
    /// Msg 321; the simulator matches by routing through the hint parser
    /// (which surfaces the same code when the first inner token isn't a
    /// known hint name). Cursor on entry: the first name segment of the
    /// table / view object. Cursor on exit: the next un-consumed token
    /// (typically <c>ON</c>).
    /// </summary>
    private static (Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> Materialize, string Alias, string[] ColumnNames, SqlType[] Schema, DataMask?[]? Masks, bool Replayable, bool[]? Nullability, FromSource[] MatchSources, JoinSpec[] MatchJoins, MergeSourceDemand? Demand, int[][]? Keys) ParseBareTableMergeSource(ParserContext context)
    {
        var objectName = context.Batch.WithoutLocalServer(BatchContext.ParseObjectName(context, acceptTableVariable: true));

        Func<BatchContext, List<SqlValue[]>, List<SqlValue[]>> materialize;
        SqlType[] sourceSchema;
        string[] columnNames;
        DataMask?[]? masks = null;
        bool[]? nullability = null;
        Selection? matchBody = null;
        View? matchView = null;
        Func<Selection.TableHintInfo, Selection>? withHints = null;
        MergeSourceDemand? demand = null;

        // CTE binding shadows table / view resolution: `WITH c AS (…) MERGE …
        // USING c ON …` references the CTE, not any same-named base object.
        // Only 1-part names route here; CTEs aren't schema-qualifiable.
        if (objectName.Count == 1
            && context.CteBindings is { } cteBindings
            && cteBindings.TryGetValue(objectName.Leaf, out var cteBinding))
        {
            if (cteBinding.Plan is null)
                throw SimulatedSqlException.RecursiveCteMissingUnionAll(cteBinding.Name);
            var cteAlias = Selection.ConsumeOptionalAlias(context) ?? cteBinding.Name;
            cteBinding = CteUnderLockHints(context, cteBinding, Selection.ParseOptionalTableHints(context, allowLegacyParenForm: true, commitOnLegacyParen: true));
            var ctePlan = cteBinding.Plan!;
            Selection.FoldSecurables(context, ctePlan);
            sourceSchema = ctePlan.Schema;
            columnNames = cteBinding.ColumnNames;
            materialize = (batch, rows) =>
            {
                var rs = ctePlan.Execute(batch);
                foreach (var rowBytes in rs.RowBytes)
                    rows.Add(RowDecoder.DecodeRow(sourceSchema, rowBytes));
                return rows;
            };
            // A recursive binding marks the statement session-scoped, so a
            // plan holds only a CTE whose plan is read-only after its parse.
            // Its body narrows to the MERGE's reads only when nothing else reads
            // it: no FROM reference, nor the statement's target.
            return (materialize, cteAlias, columnNames, sourceSchema, ctePlan.ColumnMasks, Replayable: true, ctePlan.ColumnNullability, [MergeMatchSource(cteAlias, columnNames, sourceSchema, ctePlan, untypedNulls: ctePlan.ColumnIsUntypedNull)], [],
                (read, fixedRead) => cteBinding.Readers.Count == 0 && cteBinding.DmlTarget is null ? HandMergeBody(ctePlan, read, fixedRead) : null,
                Keys: ctePlan.OutputKeys);
        }

        // A linked server's table reads through the same remote query a FROM
        // source's four-part name does.
        if (objectName.Count == 4)
        {
            if (!context.Batch.TryResolveLinkedServerTable(objectName, out var linkedServer, out var remoteName, out var remoteColumns, out var remoteDbName, out var remoteSchemaName))
                throw SimulatedSqlException.RemoteTableNotFound(RemoteWrite.ResolveServer(context.Batch, objectName[0]), RemoteWrite.QuotedName(objectName));
            _ = RemoteWrite.ResolveServer(context.Batch, objectName[0]);
            if (!context.Batch.IsSkipping && context.Connection.CurrentTransaction is { IsDistributed: true })
                RemoteWrite.RequireNoTransaction(context.Batch, linkedServer);
            context.Batch.HasSessionScopedReference = true;
            sourceSchema = new SqlType[remoteColumns.Length];
            columnNames = new string[remoteColumns.Length];
            for (var i = 0; i < remoteColumns.Length; i++)
            {
                sourceSchema[i] = remoteColumns[i].Type;
                columnNames[i] = remoteColumns[i].Name;
            }
            var remoteSelection = Selection.ForLinkedServer(linkedServer, remoteDbName, remoteSchemaName, remoteName, remoteColumns);
            materialize = (batch, rows) =>
            {
                var rs = remoteSelection.Execute(batch);
                foreach (var rowBytes in rs.RowBytes)
                    rows.Add(RowDecoder.DecodeRow(sourceSchema, rowBytes));
                return rows;
            };
        }
        else if (context.Batch.TryResolveView(objectName, out var resolvedView))
        {
            var viewColumns = context.Batch.Connection.Simulation.BindViewColumns(context.Batch, resolvedView, objectName, out var viewBody);
            _ = Selection.RecordSecurableRead(context, resolvedView, objectName, viewBody);
            sourceSchema = new SqlType[viewColumns.Length];
            columnNames = new string[viewColumns.Length];
            for (var i = 0; i < viewColumns.Length; i++)
            {
                sourceSchema[i] = viewColumns[i].Type;
                columnNames[i] = viewColumns[i].Name;
                if (viewColumns[i].DerivedMask is { } viewMask)
                    (masks ??= new DataMask?[viewColumns.Length])[i] = viewMask;
            }
            nullability = Array.ConvertAll(viewColumns, static column => column.Nullable);
            // Once its hints are read, below.
            Selection viewSelection = null!;
            var recursion = context.RecursionOfStatement();
            withHints = hints => viewSelection = Selection.ForView(resolvedView, viewColumns, lockHints: hints, recursion: recursion).DeferringAs(viewBody);
            demand = (read, fixedRead) => HandMergeBody(viewSelection, read, fixedRead);
            matchView = resolvedView;
            materialize = (batch, rows) =>
            {
                var rs = viewSelection.Execute(batch);
                foreach (var rowBytes in rs.RowBytes)
                    rows.Add(RowDecoder.DecodeRow(sourceSchema, rowBytes));
                return rows;
            };
        }
        else if (context.Batch.TryResolveTable(objectName, out var heapTable))
        {
            sourceSchema = new SqlType[heapTable.Columns.Length];
            columnNames = new string[heapTable.Columns.Length];
            for (var i = 0; i < heapTable.Columns.Length; i++)
            {
                sourceSchema[i] = heapTable.Columns[i].Type;
                columnNames[i] = heapTable.Columns[i].Name;
                if (context.Batch.Connection.Simulation.TracksColumnReads && DataMask.ForTableColumn(heapTable, i) is { } columnMask)
                    (masks ??= new DataMask?[heapTable.Columns.Length])[i] = columnMask;
            }
            var sourceTable = heapTable;
            if (!sourceTable.IsTableVariable)
                _ = Selection.RecordSecurableRead(context, sourceTable, objectName);
            var alias = Selection.ConsumeOptionalAlias(context) ?? objectName.Leaf;
            var sourceHints = Selection.ParseOptionalTableHints(context, allowLegacyParenForm: true, commitOnLegacyParen: true);
            // A MERGE's bare-table source is a READ — table-IS plus
            // per-row probe (or hint-driven row-S / row-U / row-X), so a row
            // another session is writing is waited on as a SELECT's scan waits
            // (probed 2026-10-17 against SQL Server 2025: LCK_M_S on it).
            var sourcePlan = context.Batch.AcquireDataLockIfApplicable(sourceTable, sourceHints, isWrite: false);
            var tableSource = new BareTableMergeSource(sourceTable, sourcePlan.NoLockReader ? new UnlockedScanRows(sourceTable) : new LockCheckedScanRows(sourceTable, sourcePlan));
            materialize = tableSource.Materialize;
            // Another database's table answers permission checks the session's
            // standing here says nothing about.
            return (materialize, alias, columnNames, sourceSchema, masks, Replayable: ReferenceEquals(context.Batch.DatabaseFor(sourceTable), context.Batch.CurrentDatabase), Array.ConvertAll(heapTable.Columns, static column => column.Nullable), [MergeMatchSource(alias, columnNames, sourceSchema, table: sourceTable)], [], tableSource.TakeDemand, Keys: null);
        }
        else
        {
            throw BatchContext.IsTableVariableName(objectName)
                ? SimulatedSqlException.MustDeclareTableVariable(objectName.Leaf)
                : SimulatedSqlException.InvalidObjectName(objectName);
        }

        var defaultAlias = Selection.ConsumeOptionalAlias(context) ?? objectName.Leaf;
        var bodyHints = Selection.ParseOptionalTableHints(context, allowLegacyParenForm: true, commitOnLegacyParen: true);
        if (matchView is not null)
        {
            if (bodyHints.HasLockHints && context.Batch.IsSkipping)
                context.Batch.Connection.Simulation.CheckViewLockHints(context.Batch, matchView, bodyHints.LockHints);
            matchBody = withHints!(bodyHints.LockHints.Beneath(context.Batch.InheritedLockHints));
        }
        return (materialize, defaultAlias, columnNames, sourceSchema, masks, Replayable: false, nullability, [MergeMatchSource(defaultAlias, columnNames, sourceSchema, matchBody, view: matchView)], [], demand, Keys: matchBody?.OutputKeys);
    }

    /// <summary>Which sides of a <c>MERGE</c> a clause's column names bind against.</summary>
    private enum MergeNameScope
    {
        Both,
        Target,
        Source,
    }

    /// <summary>
    /// The mark a joined <c>USING</c> table source's side is named by — no
    /// identifier can spell it — and that splits each of its columns' names
    /// into the joined source's qualifier and the column's own name.
    /// </summary>
    private const char JoinedSourceMark = '\u001D';

    /// <summary>
    /// <see cref="JoinedSourceMark"/> for a column of a derived table, view or
    /// CTE the join reads, which no pseudo-column reaches.
    /// </summary>
    private const char JoinedDerivedSourceMark = '\u001E';

    /// <summary>
    /// Per USING column, whether the MERGE's ON, a WHEN clause or the OUTPUT
    /// reads it — a bare name answering to it counting as a read; null when a
    /// clause reads what no walk sees (a <c>MATCH</c>, or a subquery whose
    /// reach is unknown). With a <paramref name="side"/>, the columns are that
    /// side's, and a bare name counts only in a clause whose names bind it —
    /// not a <c>NOT MATCHED BY SOURCE</c> clause's for the source, nor a
    /// <c>NOT MATCHED</c> clause's for the target.
    /// </summary>
    private static bool[]? MergeSourceReads(
        MergeNames names, string sourceAlias, string[] sourceColumnNames, BooleanExpression onPredicate, List<WhenClause> whenClauses, OutputProjection? output, MergeNameScope? side = null)
    {
        var read = new bool[sourceColumnNames.Length];
        var known = true;
        var bareNamesBind = true;
        void Name(MultiPartName name)
        {
            if (name.Count == 1 && !bareNamesBind)
                return;
            try
            {
                if (MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames, unqualified: true) is >= 0 and var ordinal)
                    read[ordinal] = true;
            }
            catch (SimulatedSqlException)
            {
                known = false;
            }
        }
        bool Visit(ExpressionNode node, NodeShape shape)
        {
            known &= node is not MatchPredicate;
            if (shape.Column is { } name)
                Name(name);
            foreach (var local in shape.Locals)
            {
                if (local is not Selection subquery)
                    continue;
                if (Selection.ReachOf(subquery) is { } reach)
                {
                    foreach (var reached in reach)
                        Name(reached);
                }
                else
                {
                    known = false;
                }
            }
            return known;
        }
        onPredicate.Walk(Visit);
        foreach (var clause in whenClauses)
        {
            bareNamesBind = side switch
            {
                MergeNameScope.Source => clause.Kind != WhenClauseKind.NotMatchedBySource,
                MergeNameScope.Target => clause.Kind != WhenClauseKind.NotMatchedByTarget,
                _ => true,
            };
            clause.SearchCondition?.Walk(Visit);
            foreach (var (_, expression) in clause.Assignments ?? [])
                expression.Walk(Visit);
            foreach (var value in clause.InsertValues ?? [])
                value.Walk(Visit);
        }
        bareNamesBind = true;
        output?.VisitExpressions(expression => expression.Walk(Visit));
        return known ? read : null;
    }

    /// <summary>
    /// Notes on <paramref name="readColumns"/> the columns of each table or
    /// view a <c>USING</c> side names that the statement reads — through
    /// <paramref name="reads"/>, its <c>ON</c>, <c>WHEN</c> clauses and
    /// <c>OUTPUT</c>, and a joined side's own join conditions — so its SELECT
    /// check is column-grain; a table it reads no column of answers for
    /// every column, as a query's <c>COUNT(*)</c> does (probed 2026-10-25
    /// against SQL Server 2025). An <c>APPLY</c> reads its left sides in
    /// arguments no walk here sees, so a joined side holding one answers for
    /// every column of each.
    /// </summary>
    private static void NoteMergeSourceColumnReads(Collation collation, Dictionary<Schemas.SchemaObject, ColumnReadTarget> readColumns, FromSource[] sources, JoinSpec[] joins, bool[]? reads)
    {
        var applies = Array.Exists(joins, static join => join.Kind is JoinKind.CrossApply or JoinKind.OuterApply);
        var targets = new ColumnReadTarget?[sources.Length];
        var offset = 0;
        for (var s = 0; s < sources.Length; s++)
        {
            var source = sources[s];
            var width = source.ColumnNames.Length;
            var read = (SchemaObject?)source.BackingView ?? (source.LateralPlan is null ? source.BackingTable : null);
            // A column set some other read of the object left empty stands
            // for every column already.
            var filed = (SchemaObject?)source.ViaSynonym ?? read;
            if (read is not null && !(readColumns.TryGetValue(filed!, out var existing) && existing.Ordinals.Count == 0))
            {
                var target = existing ?? (source.BackingView is { } view ? new ColumnReadTarget(view) : new ColumnReadTarget(source.BackingTable!));
                readColumns[filed!] = targets[s] = target;
                for (var c = 0; c < width; c++)
                {
                    if (applies || reads?[offset + c] != false)
                        target.Add(source.ColumnNames[c]);
                }
            }
            offset += width;
        }
        foreach (var join in joins)
        {
            join.OnPredicate?.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
            {
                for (var s = 0; s < sources.Length; s++)
                {
                    if (targets[s] is { } target
                        && (name.ImmediateQualifier is { } qualifier
                            ? sources[s].Qualifier is { } named && collation.Equals(named, qualifier)
                            : Enumerable.Range(0, sources[s].ColumnNames.Length).Any(column => sources[s].IsColumn(column, name.Leaf))))
                    {
                        target.Add(name.Leaf);
                    }
                }
            }));
        }
    }

    /// <summary>
    /// The column of a <c>MERGE</c>'s source side <paramref name="name"/>
    /// reads, or -1: a name qualified by the source's alias — or, for a joined
    /// table source, by one of its sources' qualifiers — and, when
    /// <paramref name="unqualified"/>, a bare one. A graph pseudo-column
    /// reads the column whose name it prefixes.
    /// </summary>
    private static int MergeSourceOrdinal(MergeNames names, MultiPartName name, string sourceAlias, string[] sourceColumnNames, bool unqualified = false)
    {
        var joined = sourceAlias is [JoinedSourceMark, ..];
        if (name.ImmediateQualifier is { } qualifier ? !joined && !names.Written.Equals(qualifier, sourceAlias) : !unqualified)
            return -1;
        var found = -1;
        for (var i = 0; i < sourceColumnNames.Length; i++)
        {
            var column = sourceColumnNames[i];
            var pseudo = !name.LeafDelimited;
            if (joined)
            {
                var mark = column.AsSpan().IndexOfAny(JoinedSourceMark, JoinedDerivedSourceMark);
                if (name.ImmediateQualifier is { } joinedQualifier && !names.Written.Equals(column[..mark], joinedQualifier))
                    continue;
                pseudo &= column[mark] == JoinedSourceMark;
                column = column[(mark + 1)..];
            }
            if (!name.LeafNames(column, names.Source) && !(pseudo && GraphColumns.IsPseudoColumnFor(column, name.Leaf)))
                continue;
            // A bare name two of a joined side's sources answer to is Msg 209.
            if (!joined || name.ImmediateQualifier is not null)
                return i;
            if (found >= 0)
                throw SimulatedSqlException.AmbiguousColumnName(name.Leaf);
            found = i;
        }
        return found;
    }

    /// <summary>Whether <paramref name="name"/>'s qualifier names the <c>MERGE</c>'s source side, or one source of a joined one.</summary>
    private static bool NamesMergeSource(MergeNames names, MultiPartName name, string sourceAlias, string[] sourceColumnNames) =>
        name.ImmediateQualifier is { } qualifier
        && (names.Written.Equals(qualifier, sourceAlias) || JoinedSourceColumns(names.Written, qualifier, sourceAlias, sourceColumnNames).Length > 0);

    /// <summary>The own names of the columns a joined <c>USING</c> source's <paramref name="qualifier"/> holds; empty for any other.</summary>
    private static string[] JoinedSourceColumns(Collation collation, string qualifier, string sourceAlias, string[] sourceColumnNames)
    {
        if (sourceAlias is not [JoinedSourceMark, ..])
            return [];
        var columns = new List<string>();
        foreach (var column in sourceColumnNames)
        {
            var mark = column.AsSpan().IndexOfAny(JoinedSourceMark, JoinedDerivedSourceMark);
            if (collation.Equals(column[..mark], qualifier))
                columns.Add(column[(mark + 1)..]);
        }
        return [.. columns];
    }

    /// <summary>
    /// Types a column reference against the MERGE's own two sides: the target
    /// (by alias — its own name, without one — or unqualified) and then the
    /// source. Installed as <see cref="ParserContext.OuterTypeResolver"/> while
    /// the ON predicate and the WHEN clauses parse, so a correlated subquery
    /// inside either binds to a MERGE column rather than failing to resolve.
    /// </summary>
    private static SqlType ResolveMergeColumnType(
        MergeNames names,
        MultiPartName name,
        string targetAlias,
        HeapColumn[] targetColumns,
        string sourceAlias,
        string[] sourceColumnNames,
        SqlType[] sourceSchema,
        MergeNameScope scope = MergeNameScope.Both)
    {
        // A clause reading one side sees nothing of the other: the other side's
        // qualifier is as unbound as any unknown one (Msg 4104).
        var namesTarget = scope != MergeNameScope.Source && names.Written.Equals(name.ImmediateQualifier, targetAlias);
        var namesSource = scope != MergeNameScope.Target && NamesMergeSource(names, name, sourceAlias, sourceColumnNames);
        var unqualified = name.Count == 1;
        if (scope != MergeNameScope.Source && (namesTarget || unqualified))
        {
            foreach (var column in targetColumns)
            {
                if (names.Target.Equals(column.Name, name.Leaf))
                {
                    // An unqualified name both sides carry is Msg 209.
                    if (unqualified && scope == MergeNameScope.Both && MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames, unqualified: true) >= 0)
                        throw SimulatedSqlException.AmbiguousColumnName(name.Leaf);
                    return column.Type;
                }
            }
        }
        if (scope != MergeNameScope.Target && (namesSource || unqualified)
            && MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames, unqualified: true) is var sourceOrdinal and >= 0)
        {
            return sourceSchema[sourceOrdinal];
        }

        // Which side failed decides the message, matching real: a name whose
        // qualifier names one of the two sides (or carries no qualifier at all)
        // is a bad *column* — Msg 207 — while a qualifier neither side answers
        // to is an unbindable identifier — Msg 4104. Both probe-confirmed at
        // compile time, on an empty rowset and at CREATE of a module.
        // A side's name followed by an empty part reads as that side's column
        // named by the empty part (probed 2026-10-21 against SQL Server 2025).
        if (name.Count >= 3 && name[1].Length == 0
            && ((scope != MergeNameScope.Source && names.Written.Equals(name[0], targetAlias))
                || (scope != MergeNameScope.Target && names.Written.Equals(name[0], sourceAlias))))
        {
            throw SimulatedSqlException.InvalidColumnName("");
        }
        return unqualified || namesTarget || namesSource
            ? throw SimulatedSqlException.InvalidColumnName(name)
            : throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString());
    }

    /// <summary>
    /// A <c>MERGE</c>'s two sides as the scopes its clauses' names bind in
    /// (<see cref="ResolveMergeColumnType"/>), held apart from the parse: a
    /// correlated subquery in a clause keeps the scope it parsed under, and a
    /// cached plan must reach no parse.
    /// </summary>
    private sealed class MergeColumnScope(
        MergeNames names, string targetAlias, HeapColumn[] targetColumns, string sourceAlias, string[] sourceColumnNames, SqlType[] sourceSchema, FromSource[] sources)
    {
        /// <summary>The source's columns of nothing but the <c>NULL</c> keyword, or null without one.</summary>
        private readonly bool[]? untypedNulls = sources is [var only] && Array.Exists(only.Columns, static column => column.IsUntypedNull)
            ? Array.ConvertAll(only.Columns, static column => column.IsUntypedNull)
            : null;
        private readonly MergeNames names = names;
        private readonly string targetAlias = targetAlias, sourceAlias = sourceAlias;
        private readonly HeapColumn[] targetColumns = targetColumns;
        private readonly string[] sourceColumnNames = sourceColumnNames;
        private readonly SqlType[] sourceSchema = sourceSchema;
        private readonly FromSource[] sources = sources;

        /// <summary>
        /// Rewrites each bare <c>$identity</c> or <c>$rowguid</c> in
        /// <paramref name="root"/>, by either of its spellings, to the column of
        /// the side it reads (probed 2026-12-31 against SQL Server 2025).
        /// </summary>
        public void BindKeyColumns(ExpressionNode root) =>
            root.Walk((node, _) =>
            {
                if (node is not Reference { ReferencedName: var name } reference || !HeapColumn.IsKeyPseudoName(name))
                    return true;
                MultiPartName? read = null;
                if (name.Count == 1 || this.names.Written.Equals(name.ImmediateQualifier, this.targetAlias))
                    Note(this.targetAlias, HeapColumn.FindKeyPseudoColumn(this.targetColumns, name, passedThrough: true) is var own and >= 0 ? this.targetColumns[own].Name : null);
                foreach (var source in this.sources)
                {
                    if (name.Count == 1 || source.IsNamedBy(name))
                        Note(source.Qualifier, source.KeyPseudoColumn(name) is var key and >= 0 ? source.ColumnNames[key] : null);
                }
                if (read is { } bound)
                    reference.ReferencedName = bound;
                return true;

                void Note(string? qualifier, string? column)
                {
                    if (column is null)
                        return;
                    if (read is not null)
                        throw SimulatedSqlException.AmbiguousColumnName(name.Leaf);
                    read = qualifier is null ? new MultiPartName(column) : new MultiPartName(qualifier).WithAddedPart(column);
                }
            });

        /// <summary>
        /// Marks each reference in <paramref name="root"/> that reads a source
        /// column of nothing but <c>NULL</c>, which takes any type as the
        /// keyword does (probed 2026-12-30 against SQL Server 2025).
        /// </summary>
        public void NoteNullReads(ExpressionNode root)
        {
            if (this.untypedNulls is not { } nulls)
                return;
            root.Walk((node, _) =>
            {
                if (node is Parser.Expressions.Reference { ReferencedName: var name } reference
                    && (NamesMergeSource(this.names, name, this.sourceAlias, this.sourceColumnNames)
                        || (name.Count == 1 && !Array.Exists(this.targetColumns, column => this.names.Written.Equals(column.Name, name.Leaf)))))
                {
                    var ordinal = Array.FindIndex(this.sourceColumnNames, column => this.names.Written.Equals(column, name.Leaf));
                    reference.ReadsUntypedNull = ordinal >= 0 && ordinal < nulls.Length && nulls[ordinal];
                }
                return true;
            });
        }

        public SqlType Both(MultiPartName name) => this.Resolve(name, MergeNameScope.Both);

        public SqlType TargetOnly(MultiPartName name) => this.Resolve(name, MergeNameScope.Target);

        public SqlType SourceOnly(MultiPartName name) => this.Resolve(name, MergeNameScope.Source);

        /// <summary>
        /// A NOT MATCHED BY SOURCE condition reads only the target: any other
        /// name is Msg 5333, but for a miss qualified by the target, which
        /// stays the ordinary Msg 207.
        /// </summary>
        public SqlType BySourceCondition(MultiPartName name)
        {
            try
            {
                return this.TargetOnly(name);
            }
            catch (SimulatedSqlException miss) when (miss.Number is 207 or 4104 && !this.names.Written.Equals(name.ImmediateQualifier, this.targetAlias))
            {
                throw SimulatedSqlException.MergeBySourceConditionOutOfScope(name);
            }
        }

        /// <summary>A NOT MATCHED condition reads only the source, as <see cref="BySourceCondition"/> the target (Msg 5334).</summary>
        public SqlType NotMatchedCondition(MultiPartName name)
        {
            try
            {
                return this.SourceOnly(name);
            }
            catch (SimulatedSqlException miss) when (miss.Number is 207 or 4104 && !NamesMergeSource(this.names, name, this.sourceAlias, this.sourceColumnNames))
            {
                throw SimulatedSqlException.MergeNotMatchedConditionOutOfScope(name);
            }
        }

        private SqlType Resolve(MultiPartName name, MergeNameScope scope) => ResolveMergeColumnType(
            this.names, name, this.targetAlias, this.targetColumns, this.sourceAlias, this.sourceColumnNames, this.sourceSchema, scope);
    }

    /// <summary>
    /// Parses the 1+ WHEN clauses following MERGE's ON predicate.
    /// Enforces the grammar rules SQL Server probes confirmed:
    /// <list type="bullet">
    /// <item>WHEN MATCHED admits UPDATE or DELETE (Msg 10711 rejects INSERT).</item>
    /// <item>WHEN NOT MATCHED [BY TARGET] admits INSERT only (Msg 10710 rejects UPDATE/DELETE), and may appear at most once (Msg 10714).</item>
    /// <item>WHEN NOT MATCHED BY SOURCE admits UPDATE or DELETE (Msg 10711 rejects INSERT).</item>
    /// <item>Within MATCHED and NOT MATCHED BY SOURCE families, an unconditional clause cannot be followed by a conditional one (Msg 5324).</item>
    /// </list>
    /// </summary>
    private static List<WhenClause> ParseMergeWhenClauses(
        ParserContext context,
        HeapTable destinationTable,
        View? sourceView,
        string writtenName,
        string targetAlias,
        MergeColumnScope scope)
    {
        var clauses = new List<WhenClause>();
        var matchedUnconditionalSeen = false;
        var nmbsUnconditionalSeen = false;
        var nmbtSeen = false;
        // A family's clause-order refusal (Msg 5324) waits for the statement's
        // names, which real binds first, and reports at the family's first
        // clause; a repeated action (Msg 10714) anywhere preempts it. A family
        // holds two clauses at most before an action repeats.
        Token? firstMatched = null;
        Token? firstBySource = null;
        List<(string Family, Token FirstClause)>? outOfOrder = null;
        SimulatedSqlException? arityRefusal = null;

        while (context.Token is ReservedKeyword { Keyword: Keyword.When } whenToken)
        {
            context.MoveNextRequired();
            bool isNotMatched;
            if (context.Token is ReservedKeyword { Keyword: Keyword.Not })
            {
                isNotMatched = true;
                context.MoveNextRequired();
            }
            else
            {
                isNotMatched = false;
            }

            if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Matched })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextRequired();

            // Optional BY {TARGET | SOURCE}. Default is BY TARGET for NOT
            // MATCHED; MATCHED never carries BY.
            WhenClauseKind kind;
            if (context.Token is ReservedKeyword { Keyword: Keyword.By })
            {
                if (!isNotMatched)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.MoveNextRequired();
                kind = context.Token switch
                {
                    UnquotedString { ContextualKeyword: ContextualKeyword.Source } => WhenClauseKind.NotMatchedBySource,
                    UnquotedString { ContextualKeyword: ContextualKeyword.Target } => WhenClauseKind.NotMatchedByTarget,
                    _ => throw SimulatedSqlException.SyntaxErrorNear(context),
                };
                context.MoveNextRequired();
            }
            else
            {
                kind = isNotMatched ? WhenClauseKind.NotMatchedByTarget : WhenClauseKind.Matched;
            }

            // Real binds every MATCHED condition, then the NOT MATCHED ones,
            // then the NOT MATCHED BY SOURCE ones, whatever order they are
            // written in (probed 2026-09-28 against SQL Server 2025).
            context.Batch.BindErrors?.EnterClause(whenToken, kind switch
            {
                WhenClauseKind.Matched => BindClause.MergeCondition,
                WhenClauseKind.NotMatchedByTarget => BindClause.MergeNotMatchedCondition,
                _ => BindClause.MergeBySourceCondition,
            });
            Func<MultiPartName, SqlType> conditionResolver = kind switch
            {
                WhenClauseKind.Matched => scope.Both,
                WhenClauseKind.NotMatchedByTarget => scope.NotMatchedCondition,
                _ => scope.BySourceCondition,
            };

            // A clause after its family's unconditional one binds no condition
            // (probed 2026-10-19 against SQL Server 2025: a miss there goes
            // unreported beside the Msg 5324).
            var outOfFamilyOrder = kind switch
            {
                WhenClauseKind.Matched => matchedUnconditionalSeen,
                WhenClauseKind.NotMatchedBySource => nmbsUnconditionalSeen,
                _ => false,
            };
            var recordedBefore = context.Batch.BindErrors?.Count ?? 0;

            // Optional AND search_condition.
            BooleanExpression? searchCondition = null;
            if (context.Token is ReservedKeyword { Keyword: Keyword.And })
            {
                context.MoveNextRequired();
                var conditionAggregates = new List<AggregateExpression>();
                using (ParserScope.Enter(ref context.OuterTypeResolver, conditionResolver))
                using (ParserScope.Enter(ref context.AggregateCollector, conditionAggregates))
                {
                    searchCondition = BooleanExpression.Parse(context);
                }
                Selection.RefuseClauseAggregates(context.Batch, conditionAggregates, static () => SimulatedSqlException.AggregateInMergeWhenClause());
                scope.BindKeyColumns(searchCondition);
                scope.NoteNullReads(searchCondition);
                searchCondition.BindCarryingTypeChecks(context.Batch, conditionResolver);
            }
            if (outOfFamilyOrder)
                context.Batch.BindErrors?.DropRecordedSince(recordedBefore);

            // Family-level ordering checks.
            if (kind == WhenClauseKind.Matched)
            {
                firstMatched ??= whenToken;
                if (outOfFamilyOrder)
                    (outOfOrder ??= []).Add(("WHEN MATCHED", firstMatched));
                if (searchCondition is null)
                    matchedUnconditionalSeen = true;
            }
            else if (kind == WhenClauseKind.NotMatchedBySource)
            {
                firstBySource ??= whenToken;
                if (outOfFamilyOrder)
                    (outOfOrder ??= []).Add(("WHEN NOT MATCHED BY SOURCE", firstBySource));
                if (searchCondition is null)
                    nmbsUnconditionalSeen = true;
            }
            else // NotMatchedByTarget
            {
                if (nmbtSeen)
                    throw SimulatedSqlException.MergeMultipleNotMatchedClauses();
                nmbtSeen = true;
            }

            if (context.Token is not ReservedKeyword { Keyword: Keyword.Then })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.Batch.BindErrors?.EnterClause(context.Token, BindClause.MergeAction);
            context.MoveNextRequired();

            // An action reads its clause's side too, and misses there with the
            // ordinary binder errors (probed 2026-09-28).
            WhenClause clause;
            try
            {
                clause = ParseMergeAction(context, kind, searchCondition, destinationTable, sourceView, writtenName, targetAlias, scope, kind switch
                {
                    WhenClauseKind.Matched => scope.Both,
                    WhenClauseKind.NotMatchedByTarget => scope.SourceOnly,
                    _ => scope.TargetOnly,
                });
            }
            catch (SimulatedSqlException refused) when (refused.Number is 109 or 110 or 213 && arityRefusal is null)
            {
                // An insert action's arity refusal reports with the clause-order
                // refusals after it and nothing else, so the clauses read on
                // past it (probed 2026-10-19 against SQL Server 2025).
                arityRefusal = refused;
                continue;
            }
            // A family takes each action at most once.
            if (clauses.Exists(earlier => earlier.Kind == kind && earlier.Action == clause.Action))
                throw SimulatedSqlException.MergeActionRepeated(kind == WhenClauseKind.Matched ? "WHEN MATCHED" : "WHEN NOT MATCHED BY SOURCE", clause.Action == MergeActionKind.Update ? "UPDATE" : "DELETE");
            clauses.Add(clause);
        }

        if (arityRefusal is not null)
        {
            if (outOfOrder is null)
                ExceptionDispatchInfo.Throw(arityRefusal);
            List<SimulatedSqlException> report = [arityRefusal];
            for (var i = outOfOrder.Count - 1; i >= 0; i--)
                report.Add(SimulatedSqlException.MergeUnconditionalMustBeLast(outOfOrder[i].Family).PinLine(outOfOrder[i].FirstClause.LineNumber + context.Batch.LineOffset));
            var whole = SimulatedSqlException.Aggregate(report);
            whole.PreemptsBindReport = true;
            throw whole;
        }
        if (outOfOrder is not null)
        {
            // Real reports the families last written first (probed 2026-10-19
            // against SQL Server 2025).
            if (context.Batch.BindErrors is not { } report || !report.Covers(outOfOrder[0].FirstClause))
                throw SimulatedSqlException.MergeUnconditionalMustBeLast(outOfOrder[^1].Family);
            for (var i = outOfOrder.Count - 1; i >= 0; i--)
                _ = report.RecordInStatementClause(SimulatedSqlException.MergeUnconditionalMustBeLast(outOfOrder[i].Family), BindClause.MergeClauseOrder, outOfOrder[i].FirstClause.StartIndex);
        }

        return clauses.Count == 0 ? throw SimulatedSqlException.SyntaxErrorNear(context) : clauses;
    }

    private static WhenClause ParseMergeAction(
        ParserContext context,
        WhenClauseKind kind,
        BooleanExpression? searchCondition,
        HeapTable destinationTable,
        View? sourceView,
        string writtenName,
        string targetAlias,
        MergeColumnScope scope,
        Func<MultiPartName, SqlType> resolveType)
    {
        // A MERGE action's own expressions get real's dedicated refusal
        // (Msg 11742) rather than any of the query-shaped ones: the only
        // sequence a MERGE may draw from is one a default constraint on the
        // target names, which the insert path reaches without writing
        // NEXT VALUE FOR at all. Probe-confirmed for both the UPDATE SET list
        // and the INSERT VALUES tuple — and a CASE around the reference still
        // reports Msg 11741, which is why this is a floor rather than a set.
        // An action owns no aggregate: its SET list is Msg 157 as an UPDATE's
        // is, its VALUES list Msg 5310 as an INSERT's is.
        var actionAggregates = new List<AggregateExpression>();
        var isInsert = context.Token is ReservedKeyword { Keyword: Keyword.Insert };
        WhenClause clause;
        using (context.EnterNextValueForScope(NextValueForScope.MergeAction))
        using (ParserScope.Enter(ref context.AggregateCollector, actionAggregates))
        {
            clause = context.Token switch
            {
                ReservedKeyword { Keyword: Keyword.Insert } => ParseMergeInsertAction(context, kind, searchCondition, destinationTable, sourceView, writtenName, scope, resolveType),
                ReservedKeyword { Keyword: Keyword.Update } => ParseMergeUpdateAction(context, kind, searchCondition, destinationTable, sourceView, writtenName, targetAlias, scope, resolveType),
                ReservedKeyword { Keyword: Keyword.Delete } => ParseMergeDeleteAction(context, kind, searchCondition),
                _ => throw SimulatedSqlException.SyntaxErrorNear(context),
            };
        }
        Selection.RefuseClauseAggregates(
            context.Batch,
            actionAggregates,
            isInsert ? static () => SimulatedSqlException.AggregateInValuesList() : static () => SimulatedSqlException.AggregateInSetList());
        return clause;
    }

    private static WhenClause ParseMergeInsertAction(
        ParserContext context,
        WhenClauseKind kind,
        BooleanExpression? searchCondition,
        HeapTable destinationTable,
        View? sourceView,
        string writtenName,
        MergeColumnScope scope,
        Func<MultiPartName, SqlType> resolveType)
    {
        if (kind == WhenClauseKind.Matched)
            throw SimulatedSqlException.MergeInsertNotAllowedInClause("WHEN MATCHED");
        if (kind == WhenClauseKind.NotMatchedBySource)
            throw SimulatedSqlException.MergeInsertNotAllowedInClause("WHEN NOT MATCHED BY SOURCE");

        var insertColumns = new List<HeapColumn>();
        var afterInsert = context.GetNextRequired();
        // INSERT DEFAULT VALUES: every column takes its default.
        if (afterInsert is ReservedKeyword { Keyword: Keyword.Default })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Values })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            return new WhenClause(kind, MergeActionKind.Insert, searchCondition, assignments: null, insertColumns: [], insertValues: [], insertColumnsImplied: true);
        }
        if (afterInsert is Operator { Character: '(' })
        {
            while (true)
            {
                if (context.GetNextRequired() is not StringToken colTok)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                // Same helper INSERT … through view uses: looks up the
                // name against view.OutputColumns when applicable and
                // translates to the base table column, rejecting writes
                // to a derived projection (Msg 4406).
                HeapColumn col;
                try
                {
                    col = ResolveInsertTargetColumn(colTok.Value, destinationTable, sourceView, writtenName);
                }
                catch (SimulatedSqlException missing) when (missing.Number == 207 && context.Batch.BindErrors is { } report && report.Covers(colTok))
                {
                    // A stand-in keeps the list's length for the VALUES arity check.
                    report.Record(missing, colTok.StartIndex, BindClause.MergeInsertColumns);
                    col = new HeapColumn(colTok.Value, SqlType.Int32, null, nullable: true);
                }
                if (col.Computed is not null && col.GraphKind == GraphColumnKind.None && !col.IsColumnSet)
                    throw SimulatedSqlException.ColumnCannotBeModified(col.Name);
                if (GraphColumns.IsInternal(col.GraphKind))
                    throw SimulatedSqlException.InternalGraphColumnAccess(col.Name, state: 1);
                // A period column takes no value from an insert action (probed
                // 2026-10-04 against SQL Server 2025).
                if (col.GeneratedAs != GeneratedAlwaysAsRow.None)
                    throw SimulatedSqlException.CannotInsertExplicitGeneratedAlways(QualifyTableName(destinationTable, context.Batch.DatabaseFor(destinationTable)));
                if (insertColumns.Contains(col))
                {
                    // Reported once the statement's names have bound, its
                    // values included (probed 2026-10-19 against SQL Server
                    // 2025).
                    var duplicate = SimulatedSqlException.ColumnAssignedMoreThanOnce(col.Name);
                    if (!RecordMergeDuplicate(context, duplicate, colTok))
                        throw duplicate;
                }
                insertColumns.Add(col);
                var sep = context.GetNextRequired();
                if (sep is Operator { Character: ')' })
                    break;
                if (sep is not Operator { Character: ',' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            context.MoveNextRequired();
        }

        if (context.Token is not ReservedKeyword { Keyword: Keyword.Values })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var insertValues = new List<Expression>();
        using (ParserScope.Enter(ref context.OuterTypeResolver, resolveType))
        {
            while (true)
            {
                // A value may be DEFAULT, standing alone (probed 2026-10-19
                // against SQL Server 2025: `DEFAULT + 1` is Msg 102).
                if (context.GetNextRequired() is ReservedKeyword { Keyword: Keyword.Default })
                {
                    insertValues.Add(Parser.Expressions.DefaultValueExpression.Instance);
                    context.MoveNextRequired();
                }
                else
                {
                    insertValues.Add(Expression.Parse(context));
                }
                if (context.Token is Operator { Character: ')' })
                    break;
                if (context.Token is not Operator { Character: ',' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
        }
        context.MoveNextOptional();

        HeapColumn[] columns;
        var touchesDerived = false;
        if (insertColumns.Count == 0)
        {
            // Implicit column list: the view's columns when targeting a view,
            // otherwise the base table's writable ones.
            // IDENTITY_INSERT-on doesn't apply to MERGE — its source-list
            // structure precludes the same opt-in shape INSERT supports —
            // so implicit-list IDENTITY columns drop the same way real
            // SQL Server's MERGE INTO does.
            if (sourceView is not null)
            {
                columns = BuildMergeInsertColumnsForView(sourceView, destinationTable, out touchesDerived);
            }
            else
            {
                var defaultCols = new List<HeapColumn>();
                foreach (var c in destinationTable.Columns)
                {
                    // A rowversion column counts, taking only DEFAULT (probed
                    // 2026-10-19 against SQL Server 2025).
                    if (IsImplicitInsertColumn(c))
                        defaultCols.Add(c);
                }
                columns = [.. defaultCols];
            }
        }
        else
        {
            columns = [.. insertColumns];
        }

        // The width mismatch reports what the ordinary INSERT forms report:
        // a written column list is measured against itself (Msg 109 / 110),
        // while the column-list-less form is measured against the target's
        // definition (Msg 213) — a view target included, whose definition is
        // its own projection rather than the base table's. Probe-confirmed
        // against SQL Server 2025.
        if (columns.Length != insertValues.Count)
        {
            throw insertColumns.Count != 0
                ? columns.Length < insertValues.Count
                    ? SimulatedSqlException.FewerInsertColumnsThanValues()
                    : SimulatedSqlException.MoreInsertColumnsThanValues()
                : columns.Length < insertValues.Count && destinationTable.IdentityOrdinal >= 0
                    ? SimulatedSqlException.ExplicitIdentityNeedsColumnList(destinationTable.Name)
                    : SimulatedSqlException.ColumnCountDoesNotMatchTableDefinition();
        }
        if (touchesDerived)
            throw SimulatedSqlException.ViewDmlTouchesDerivedField(writtenName);
        RefuseImpliedComputedColumn(columns, hasExplicitColumnList: insertColumns.Count != 0);

        // Each value meets its column's one-way assignment rule while
        // compiling (probe-confirmed against SQL Server 2025); a rowversion
        // column takes only DEFAULT or a constant NULL, and an identity column
        // refuses both ahead of Msg 544 (probed 2026-10-19).
        for (var i = 0; i < columns.Length; i++)
        {
            var defaultOrNull = insertValues[i] is Parser.Expressions.DefaultValueExpression || IsConstantNull(insertValues[i], context.Batch);
            if (columns[i].Identity is not null && defaultOrNull)
                throw SimulatedSqlException.DefaultOrNullNotAllowedForIdentity();
            if (columns[i].Type == SqlType.RowVersion)
            {
                if (!defaultOrNull)
                    throw SimulatedSqlException.CannotInsertExplicitTimestamp();
                continue;
            }
            scope.BindKeyColumns(insertValues[i]);
            scope.NoteNullReads(insertValues[i]);
            if (insertValues[i] is not Parser.Expressions.DefaultValueExpression)
                AssignmentRules.RequireAssignable(insertValues[i], insertValues[i].GetSqlType(context.Batch, resolveType), columns[i].Type);
        }

        return new WhenClause(kind, MergeActionKind.Insert, searchCondition, assignments: null, insertColumns: columns, insertValues: [.. insertValues], insertColumnsImplied: insertColumns.Count == 0);
    }

    private static WhenClause ParseMergeUpdateAction(
        ParserContext context,
        WhenClauseKind kind,
        BooleanExpression? searchCondition,
        HeapTable destinationTable,
        View? sourceView,
        string writtenName,
        string targetAlias,
        MergeColumnScope scope,
        Func<MultiPartName, SqlType> resolveType)
    {
        if (kind == WhenClauseKind.NotMatchedByTarget)
            throw SimulatedSqlException.MergeUpdateNotAllowedInNotMatched();

        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Set })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var assignments = new List<(int Ordinal, Expression Expr)>();
        List<AssignmentExpression>? variableAssignments = null;
        // An action assigning a column twice binds none of its values (probed
        // 2026-10-19 against SQL Server 2025: `SET v = x1, v = 3` is the Msg
        // 264 alone).
        List<(int Start, int End)>? valueSpans = null;
        var assignedTwice = false;
        using (ParserScope.Enter(ref context.OuterTypeResolver, resolveType))
        {
            while (true)
            {
                // `@v = expression` assigns the variable as each row updates
                // (probed 2026-10-20 against SQL Server 2025); the UPDATE
                // statement's `@v = column = expression` is Msg 10723 here.
                if (context.GetNextRequired() is AtPrefixedString variable)
                {
                    var slot = context.Batch.GetVariableSlot(variable.Value);
                    context.MoveNextRequired();
                    if (TryConsumeAssignmentOperator(context) is not char variableOp)
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    context.MoveNextRequired();
                    var value = Expression.Parse(context);
                    if (context.Token is Operator { Character: '=' })
                        throw SimulatedSqlException.MergeVariableColumnAssignment();
                    if (variableAssignments?.Exists(assignment => BatchContext.VariableNameComparer.Equals(assignment.VariableName, variable.Value)) == true)
                        throw SimulatedSqlException.ColumnAssignedMoreThanOnce($"@{variable.Value}");
                    if (variableOp != '=')
                        value = TwoSidedExpression.FromCompoundOp(variableOp, new VariableReference(variable, context), value, context);
                    _ = value.GetSqlType(context.Batch, resolveType);
                    (variableAssignments ??= []).Add(new AssignmentExpression(variable.Value, slot, value));
                    if (context.Token is not Operator { Character: ',' })
                        break;
                    continue;
                }
                if (context.Token is not StringToken first)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                var setTarget = new MultiPartName(first.Value);
                context.MoveNextRequired();
                while (context.Token is Operator { Character: '.' })
                {
                    if (context.GetNextRequired() is not StringToken part)
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    setTarget = setTarget.WithAddedPart(part.Value);
                    context.MoveNextRequired();
                }

                var columnName = setTarget.Leaf;
                Expression rhs;
                var setsDefault = false;
                var unboundTarget = false;
                if (setTarget.Count == 2 && sourceView is null && context.Token is Operator { Character: '(' }
                    && Collation.Baseline.Equals(columnName, "modify")
                    && Array.Find(destinationTable.Columns, c => destinationTable.Names.Equals(c.Name, setTarget[0])) is { Type: JsonSqlType })
                {
                    // The json type's `col.modify(path, value)` mutator, the
                    // whole clause (probed 2026-09-27 against SQL Server 2025).
                    columnName = setTarget[0];
                    rhs = JsonModify.ParseMethod(context, new Reference(new MultiPartName(targetAlias).WithAddedPart(columnName)), columnName);
                }
                else if (setTarget.Count == 2 && context.Token is Operator { Character: '(' }
                    && Collation.Baseline.Equals(columnName, "write") && ClrTypeColumn(context, destinationTable, setTarget[0]) is null)
                {
                    // A MAX column's `col.WRITE(expression, offset, length)`,
                    // as in an UPDATE (probed 2026-12-26 against SQL Server 2025).
                    columnName = setTarget[0];
                    rhs = WriteMutator.ParseMethod(context, new Reference(new MultiPartName(targetAlias).WithAddedPart(columnName)), columnName);
                }
                else if (setTarget.Count == 2 && sourceView is null
                    && !context.Batch.CurrentDatabase.Collation.Equals(setTarget[0], targetAlias)
                    && Array.Find(destinationTable.Columns, c => destinationTable.Names.Equals(c.Name, setTarget[0])) is { Type: SpatialSqlType spatialType })
                {
                    // A spatial column's `col.STSrid = …`, as in an UPDATE.
                    columnName = setTarget[0];
                    rhs = ParseSpatialMutation(context, new Reference(new MultiPartName(targetAlias).WithAddedPart(columnName)), columnName, spatialType, setTarget.Leaf);
                }
                else
                {
                    if (TryConsumeAssignmentOperator(context) is not char columnOp)
                        throw SimulatedSqlException.SyntaxErrorNear(context);

                    // The assignment target admits only the merge target as
                    // written — its alias when one was given, so
                    // `MERGE t AS a … UPDATE SET t.v = 1` is Msg 4104 even though
                    // `t` is the base table (probed 2026-08-05).
                    if (setTarget.ImmediateQualifier is { } setQualifier
                        && !context.Batch.CurrentDatabase.Collation.Equals(setQualifier, targetAlias))
                    {
                        if (context.Batch.BindErrors?.Covers(first) != true)
                            throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(setTarget.ToString());
                        context.Batch.BindErrors.Record(SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(setTarget.ToString()), first.StartIndex);
                        unboundTarget = true;
                    }

                    var valueStart = context.GetNextRequired().StartIndex;
                    setsDefault = context.Token is ReservedKeyword { Keyword: Keyword.Default };
                    if (setsDefault && columnOp != '=')
                        throw SimulatedSqlException.DefaultOnCompoundAssignment(columnOp);
                    rhs = setsDefault ? ColumnDefaultValue.Unbound : Expression.Parse(context);
                    if (columnOp != '=')
                        rhs = TwoSidedExpression.FromCompoundOp(columnOp, new Reference(new MultiPartName(targetAlias).WithAddedPart(columnName)), rhs, context);
                    if (setsDefault)
                        context.MoveNextOptional();
                    (valueSpans ??= []).Add((valueStart, context.Token?.StartIndex ?? int.MaxValue));
                }

                // A target already reported binds no further; its value still
                // does.
                if (unboundTarget || ResolveMergeSetOrdinal(context, first, columnName, destinationTable, sourceView, writtenName) is not { } ordinal)
                {
                    if (!setsDefault)
                        _ = rhs.GetSqlType(context.Batch, resolveType);
                }
                else
                {
                    var targetColumn = destinationTable.Columns[ordinal];
                    if (targetColumn.Identity is not null)
                        throw SimulatedSqlException.CannotUpdateIdentityColumn(targetColumn.Name);
                    if (targetColumn.Computed is not null && !targetColumn.IsColumnSet)
                        throw SimulatedSqlException.ColumnCannotBeModified(targetColumn.Name);
                    if (targetColumn.Type == SqlType.RowVersion)
                        throw SimulatedSqlException.CannotUpdateTimestampColumn();
                    if (targetColumn.GeneratedAs != GeneratedAlwaysAsRow.None)
                        throw SimulatedSqlException.CannotUpdateGeneratedAlways(QualifyTableName(destinationTable, context.Batch.DatabaseFor(destinationTable)));
                    if (setsDefault)
                        rhs = ColumnDefaultValue.Bind(targetColumn);
                    if (assignments.Exists(assignment => assignment.Ordinal == ordinal))
                    {
                        var duplicate = SimulatedSqlException.ColumnAssignedMoreThanOnce(sourceView is null ? targetColumn.Name : columnName);
                        if (!RecordMergeDuplicate(context, duplicate, first))
                            throw duplicate;
                        assignedTwice = true;
                    }
                    else
                    {
                        scope.BindKeyColumns(rhs);
                        scope.NoteNullReads(rhs);
                        AssignmentRules.RequireAssignable(rhs, rhs.GetSqlType(context.Batch, resolveType), targetColumn.Type);
                        assignments.Add((ordinal, rhs));
                    }
                }

                if (context.Token is not Operator { Character: ',' })
                    break;
            }
        }
        if (assignedTwice && valueSpans is not null)
        {
            foreach (var (start, end) in valueSpans)
                context.Batch.BindErrors!.DropRecordedWithin(start, end);
        }

        RejectColumnSetBesideSparse(destinationTable, assignments);
        return new WhenClause(kind, MergeActionKind.Update, searchCondition, assignments: assignments, insertColumns: null, insertValues: null)
        {
            VariableAssignments = variableAssignments,
        };
    }

    /// <summary>
    /// Resolves a MERGE <c>UPDATE SET</c> target's user-facing column name to
    /// the base-table ordinal the WHEN executor mutates. A view translates
    /// through its OutputColumns and BaseColumnOrdinals (a derived projection
    /// refuses with Msg 4406); a table looks the name up directly. A name
    /// nothing answers is Msg 207 — recorded, with null returned, while the
    /// statement is read for its whole bind error report.
    /// </summary>
    private static int? ResolveMergeSetOrdinal(ParserContext context, Token target, string columnName, HeapTable destinationTable, View? sourceView, string writtenName)
    {
        if (sourceView is not null)
        {
            for (var i = 0; i < sourceView.OutputColumns.Length; i++)
            {
                if (sourceView.Names.Equals(sourceView.OutputColumns[i].Name, columnName))
                {
                    return sourceView.BaseColumnOrdinals[i] is var baseOrdinal and >= 0
                        ? baseOrdinal
                        : throw SimulatedSqlException.ViewDmlTouchesDerivedField(writtenName);
                }
            }
        }
        else
        {
            for (var i = 0; i < destinationTable.Columns.Length; i++)
            {
                if (destinationTable.Names.Equals(destinationTable.Columns[i].Name, columnName))
                    return i;
            }
        }

        if (context.Batch.BindErrors is not { } report || !report.Covers(target))
            throw SimulatedSqlException.InvalidColumnName(columnName);
        report.Record(SimulatedSqlException.InvalidColumnName(columnName), target.StartIndex);
        return null;
    }

    /// <summary>
    /// Records a column a MERGE assigns twice (Msg 264) in the statement's
    /// report, answering whether it could; one written after a <c>SET</c>
    /// target whose qualifier failed (Msg 4104) goes unreported, real comparing
    /// no assignment past it (probed 2026-10-19 against SQL Server 2025:
    /// <c>SET v = 1, v = 2, x.s = 3</c> reports the Msg 4104 then the Msg 264,
    /// <c>SET x.s = 1, v = 2, v = 3</c> the Msg 4104 alone).
    /// </summary>
    private static bool RecordMergeDuplicate(ParserContext context, SimulatedSqlException duplicate, Token at) =>
        context.Batch.BindErrors is { } report
        && (report.RecordedBefore(4104, at.StartIndex) || report.RecordInStatementClause(duplicate, BindClause.MergeDuplicateAssignment));

    private static WhenClause ParseMergeDeleteAction(ParserContext context, WhenClauseKind kind, BooleanExpression? searchCondition)
    {
        if (kind == WhenClauseKind.NotMatchedByTarget)
            throw SimulatedSqlException.MergeUpdateNotAllowedInNotMatched();
        context.MoveNextOptional();
        return new WhenClause(kind, MergeActionKind.Delete, searchCondition, assignments: null, insertColumns: null, insertValues: null);
    }

    /// <summary>
    /// OUTPUT clause parser specialized for MERGE — supports INSERTED.col
    /// (NULL for DELETE rows), DELETED.col (NULL for INSERT rows),
    /// source-alias.col (NULL for WHEN NOT MATCHED BY SOURCE rows),
    /// and the <c>$action</c> pseudo-column (uppercase 'INSERT' /
    /// 'UPDATE' / 'DELETE' string).
    /// </summary>
    private static OutputProjection? TryParseMergeOutputClause(
        ParserContext context,
        MergeNames names,
        HeapTable destinationTable,
        string sourceAlias,
        string[] sourceColumnNames,
        SqlType[] sourceSchema,
        DataMask?[]? sourceMasks,
        MergeOutputSides sides,
        ViewOutputShape? view,
        OutputProjection? logged = null)
    {
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Output })
            return null;
        context.Batch.BindErrors?.EnterClause(context.Token, BindClause.Output);

        var targetColumns = view?.Columns ?? destinationTable.Columns;
        var pseudoTables = PseudoTableNames(context.Batch, destinationTable);
        var expressions = new List<Expression>();
        var columnNames = new List<string>();

        SqlType ResolveOutputType(MultiPartName name)
        {
            if (BuiltInToken.EqualsAny(name.ImmediateQualifier, "INSERTED", "DELETED"))
            {
                for (var i = 0; i < targetColumns.Length; i++)
                {
                    if (name.LeafNames(targetColumns[i].Name, pseudoTables))
                        return view?.Admit(i, BuiltInToken.Equals(name.ImmediateQualifier, "INSERTED")) ?? targetColumns[i].Type;
                }
            }
            else if (MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames) is var sourceOrdinal and >= 0)
            {
                return sourceSchema[sourceOrdinal];
            }
            // No name binds unqualified here, and a side's missing column is
            // that column's Msg 207 (probed 2026-10-26 against SQL Server 2025).
            throw name.Count == 1 || (name.Count == 2 && (BuiltInToken.EqualsAny(name.ImmediateQualifier, "INSERTED", "DELETED")
                    || NamesMergeSource(names, name, sourceAlias, sourceColumnNames)))
                ? SimulatedSqlException.InvalidColumnName(name.Leaf)
                : SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString());
        }

        using var readsAction = ParserScope.Enter(ref context.ReadsMergeAction, true);
        // A spatial column's property (`inserted.loc.STSrid`, `s.loc.Lat`)
        // tells itself apart from a three-part column name by the pseudo-tables'
        // and the source's types.
        using var pseudoColumns = ParserScope.Enter(ref context.OuterTypeResolver, name =>
            name.Count != 2 ? throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString())
            : BuiltInToken.EqualsAny(name.ImmediateQualifier, "INSERTED", "DELETED")
                ? Array.Find(targetColumns, column => name.LeafNames(column.Name, pseudoTables))?.Type ?? throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString())
            : MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames) is var ordinal and >= 0 ? sourceSchema[ordinal]
            : throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString()));

        do
        {
            context.MoveNextRequired();
            if (TryDetectStarReference(context, out var starQualifier))
            {
                string[]? cols = null;
                if (BuiltInToken.EqualsAny(starQualifier, "INSERTED", "DELETED"))
                {
                    cols = new string[targetColumns.Length];
                    for (var i = 0; i < targetColumns.Length; i++)
                        cols[i] = targetColumns[i].Name;
                }
                else if (context.Batch.CurrentDatabase.Collation.Equals(starQualifier, sourceAlias))
                {
                    cols = sourceColumnNames;
                }
                else if (JoinedSourceColumns(context.Batch.CurrentDatabase.Collation, starQualifier, sourceAlias, sourceColumnNames) is { Length: > 0 } joinedColumns)
                {
                    cols = joinedColumns;
                }
                if (cols is null)
                    throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound($"{starQualifier}.*");
                AppendStarExpansion(starQualifier, cols, expressions, columnNames);
                context.MoveNextOptional();
                continue;
            }
            var expr = ParseOutputItem(context);
            GraphColumns.BindPseudoReferences(expr, targetColumns);
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.As }:
                    expr = Expression.AssignName(expr, context.GetNextRequired<Name>());
                    context.MoveNextOptional();
                    break;
                case Name aliasName:
                    expr = Expression.AssignName(expr, aliasName);
                    context.MoveNextOptional();
                    break;
            }
            expressions.Add(expr);
            columnNames.Add(expr.Name);
        }
        while (context.Token is Operator { Character: ',' });

        var schema = new SqlType[expressions.Count];
        try
        {
            for (var i = 0; i < expressions.Count; i++)
            {
                schema[i] = expressions[i].GetSqlType(context.Batch, ResolveOutputType);
                RefuseDataAccessInOutput(expressions[i]);
            }
        }
        catch (SimulatedSqlException error) when (view?.Refusals is { Count: > 0 } refusals)
        {
            refusals.Add(error);
        }

        // MERGE reaches the same INTO parser the other three statements use;
        // its own projection type predated that and never grew the branch.
        // Its errors follow the clause's Msg 404s (probed 2026-09-27).
        OutputTarget? outputTarget;
        try
        {
            outputTarget = TryParseOutputIntoTarget(context, expressions.Count, destinationTable.Name, logged);
        }
        catch (SimulatedSqlException error) when (view?.Refusals is { Count: > 0 } refusals)
        {
            refusals.Add(error);
            outputTarget = null;
        }
        view?.ThrowRefusals();
        outputTarget?.RequireAssignable(expressions, schema, context.Batch);

        bool ColumnIsNullable(MultiPartName name)
        {
            if (BuiltInToken.Equals(name.ImmediateQualifier, "INSERTED"))
                return sides.InsertedMayBeAbsent || PseudoColumnIsNullable(pseudoTables, targetColumns, name);
            if (BuiltInToken.Equals(name.ImmediateQualifier, "DELETED"))
                return sides.DeletedMayBeAbsent || PseudoColumnIsNullable(pseudoTables, targetColumns, name);
            if (sides.SourceMayBeAbsent || sides.SourceNullability is not { } sourceNullability)
                return true;
            var ordinal = MergeSourceOrdinal(names, name, sourceAlias, sourceColumnNames);
            return ordinal < 0 || ordinal >= sourceNullability.Length || sourceNullability[ordinal];
        }

        var projection = NoteClientOutput(context.Batch, new OutputProjection(
            [.. expressions], [.. columnNames], schema, destinationTable,
            (names, sourceAlias, sourceColumnNames, sourceSchema), context.Batch, outputTarget, sourceMasks, view, logged)
        {
            Nullability = outputTarget is null ? InferOutputNullability(context.Batch, expressions, ColumnIsNullable, ResolveOutputType) : null,
            WireFlags = outputTarget is null ? OutputCharacters(expressions, pseudoTables, targetColumns, isView: view is not null) : null,
        });
        return IsClientOutputAfterInto(context, projection)
            ? TryParseMergeOutputClause(context, names, destinationTable, sourceAlias, sourceColumnNames, sourceSchema, sourceMasks, sides, view, logged: projection)
            : projection;
    }

    /// <summary>
    /// Maps a user-typed target column name to its base-table ordinal and
    /// type. For a view target, looks up the name in
    /// <see cref="View.OutputColumns"/> and translates via
    /// <see cref="View.BaseColumnOrdinals"/>; derived view projections
    /// (ordinal <c>-1</c>) are reported as not-found so the caller raises
    /// the appropriate column-reference error. For a table target, looks up
    /// directly in <see cref="HeapTable.Columns"/>.
    /// </summary>
    private static bool TryLookupTargetColumn(string columnName, HeapTable destinationTable, View? sourceView, out int baseOrdinal, out SqlType type)
    {
        if (sourceView is not null)
        {
            for (var i = 0; i < sourceView.OutputColumns.Length; i++)
            {
                if (sourceView.Names.Equals(sourceView.OutputColumns[i].Name, columnName))
                {
                    var baseOrd = sourceView.BaseColumnOrdinals[i];
                    if (baseOrd < 0)
                        break; // Derived projection — unreadable in MERGE context.
                    baseOrdinal = baseOrd;
                    type = sourceView.OutputColumns[i].Type;
                    return true;
                }
            }
        }
        else
        {
            for (var i = 0; i < destinationTable.Columns.Length; i++)
            {
                if (destinationTable.Names.Equals(destinationTable.Columns[i].Name, columnName))
                {
                    baseOrdinal = i;
                    type = destinationTable.Columns[i].Type;
                    return true;
                }
            }
        }
        baseOrdinal = 0;
        type = SqlType.Int32;
        return false;
    }

    /// <summary>
    /// Parses one or more comma-separated <c>(...)</c> tuples following a
    /// <c>VALUES</c> keyword. Enters with <see cref="ParserContext.Token"/>
    /// on <c>VALUES</c>; on return the cursor sits on the first token
    /// after the last tuple's closing paren. Shared with INSERT and with
    /// the table-value-constructor derived table (<c>(VALUES …) alias(cols)</c>)
    /// parsed in <see cref="Selection"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="allowDefault"/> is set only by the INSERT VALUES path:
    /// when true, a bare <c>DEFAULT</c> keyword in a tuple position yields the
    /// <see cref="Parser.Expressions.DefaultValueExpression"/> sentinel (the
    /// INSERT encoder resolves it per target column). The FROM-clause
    /// table-value constructor leaves it false, so <c>DEFAULT</c> there falls
    /// through to <see cref="Expression.Parse"/> and raises Msg 156 — matching
    /// SQL Server, which permits <c>DEFAULT</c> only inside <c>INSERT … VALUES</c>.
    /// </remarks>
    internal static List<Expression[]> ParseValuesTuples(ParserContext context, bool allowDefault = false)
    {
        // A table value constructor owns no aggregate (Msg 5310), but one
        // reading only an enclosing query's columns is that query's.
        var enclosingCollector = context.AggregateCollector;
        var valuesAggregates = new List<AggregateExpression>();
        List<Expression[]> tuples;
        // Nor a windowed function (Msg 4108), outside a subquery in a cell.
        using (ParserScope.Enter(ref context.AggregateCollector, valuesAggregates))
        using (ParserScope.Enter(ref context.AllowsWindowExpressions, false))
        {
            tuples = ParseValuesTupleList(context, allowDefault);
        }
        foreach (var aggregate in valuesAggregates)
        {
            var readsColumn = false;
            aggregate.Operand?.VisitColumnReferences(_ => readsColumn = true);
            if (!readsColumn || !Selection.MoveToEnclosingQuery(context.Batch, aggregate, enclosingCollector))
            {
                Selection.RefuseAggregatePlacement(context.Batch, aggregate, SimulatedSqlException.AggregateInValuesList());
                break;
            }
        }
        return tuples;
    }

    private static List<Expression[]> ParseValuesTupleList(ParserContext context, bool allowDefault)
    {
        var tuples = new List<Expression[]>();
        do
        {
            if (context.GetNextRequired() is not Operator { Character: '(' })
                throw SimulatedSqlException.SyntaxErrorNear(context);

            var values = new List<Expression>();
            while (true)
            {
                context.MoveNextRequired();
                if (context.Token is Operator { Character: ',' or ')' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                if (allowDefault && context.Token is ReservedKeyword { Keyword: Keyword.Default })
                {
                    values.Add(Parser.Expressions.DefaultValueExpression.Instance);
                    context.MoveNextRequired();
                }
                else
                {
                    values.Add(Expression.Parse(context));
                }
                if (context.Token is Operator { Character: ')' })
                    break;
                if (context.Token is not Operator { Character: ',' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }

            tuples.Add([.. values]);
        }
        while (context.GetNextOptional() is Operator { Character: ',' });

        return tuples;
    }

    private enum WhenClauseKind
    {
        Matched,
        NotMatchedByTarget,
        NotMatchedBySource,
    }

    private enum MergeActionKind
    {
        Insert,
        Update,
        Delete,
    }

    /// <summary>
    /// Which of a MERGE's row images an <c>OUTPUT</c> row can lack, settled by
    /// its clauses: <c>INSERTED</c> when a clause deletes, <c>DELETED</c> when
    /// one inserts, the source when one acts <c>BY SOURCE</c> — each such
    /// image reads nullable on the wire (probed 2026-10-01 against SQL Server
    /// 2025) — plus the source's own column nullability.
    /// </summary>
    private readonly struct MergeOutputSides(bool insertedMayBeAbsent, bool deletedMayBeAbsent, bool sourceMayBeAbsent, bool[]? sourceNullability)
    {
        public readonly bool InsertedMayBeAbsent = insertedMayBeAbsent;
        public readonly bool DeletedMayBeAbsent = deletedMayBeAbsent;
        public readonly bool SourceMayBeAbsent = sourceMayBeAbsent;
        public readonly bool[]? SourceNullability = sourceNullability;
    }

    /// <summary>The <see cref="MergeOutputSides"/> of a MERGE with <paramref name="whenClauses"/>.</summary>
    private static MergeOutputSides MergeOutputNullability(List<WhenClause> whenClauses, bool[]? sourceNullability)
    {
        bool deletes = false, inserts = false, bySource = false;
        foreach (var clause in whenClauses)
        {
            deletes |= clause.Action == MergeActionKind.Delete;
            inserts |= clause.Action == MergeActionKind.Insert;
            bySource |= clause.Kind == WhenClauseKind.NotMatchedBySource;
        }
        return new(deletes, inserts, bySource, sourceNullability);
    }

    private sealed class WhenClause(
        WhenClauseKind kind,
        MergeActionKind action,
        BooleanExpression? searchCondition,
        List<(int Ordinal, Expression Expr)>? assignments,
        HeapColumn[]? insertColumns,
        Expression[]? insertValues,
        bool insertColumnsImplied = false)
    {
        public readonly WhenClauseKind Kind = kind;
        public readonly MergeActionKind Action = action;
        public readonly BooleanExpression? SearchCondition = searchCondition;
        public readonly List<(int Ordinal, Expression Expr)>? Assignments = assignments;

        /// <summary>An <c>UPDATE</c> action's <c>SET @v = expression</c> assignments, run against each updated row's values before the update.</summary>
        public List<AssignmentExpression>? VariableAssignments;

        /// <summary>Whether the clause may read the target beyond its matched row, once a run has asked (<see cref="Simulation.MayReadTarget"/>).</summary>
        public bool? MayReadTarget;

        public readonly HeapColumn[]? InsertColumns = insertColumns;
        public readonly Expression[]? InsertValues = insertValues;

        /// <summary>
        /// True for an <c>INSERT</c> that wrote no column list — the
        /// <c>VALUES</c> form taking the target's shape, or <c>DEFAULT
        /// VALUES</c> — which names no base table to route a join view's
        /// write to.
        /// </summary>
        public readonly bool InsertColumnsImplied = insertColumnsImplied;

        /// <summary>The clause's condition and the values it sets or inserts, a column's default among them where it inserts none.</summary>
        public IEnumerable<ExpressionNode?> Expressions(HeapTable target)
        {
            yield return this.SearchCondition;
            foreach (var (_, value) in this.Assignments ?? [])
                yield return value;
            foreach (var variable in this.VariableAssignments ?? [])
                yield return variable;
            foreach (var value in this.InsertValues ?? [])
                yield return value;
            if (this.Action != MergeActionKind.Insert)
                yield break;
            foreach (var column in target.Columns)
                yield return column.Default;
        }
    }
}
