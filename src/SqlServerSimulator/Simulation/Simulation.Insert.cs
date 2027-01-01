using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses the INSERT preamble (<c>INTO</c> keyword, table name, optional
    /// column list, and VALUES tuples) and writes the resulting rows to the
    /// destination table's heap.
    /// </summary>
    private static SimulatedStatementOutcome ParseInsert(ParserContext context)
    {
        context.MoveNextRequired();
        var top = Selection.ParseDmlTopClause(context, flaggedByFips: true);
        if (context.Token is ReservedKeyword { Keyword: Keyword.Into })
            context.MoveNextRequired();

        MultiPartName destinationName;
        RemoteWrite? remoteWrite;
        using (ParserScope.Enter(ref context.Batch.LeavesNameWait, true))
            destinationName = ParseDmlTargetName(context, RemoteWriteKind.Insert, out remoteWrite);
        if (remoteWrite is not null)
            return ProcessRemoteInsert(context, remoteWrite, top, destinationName);
        // A function body may write a table variable but nothing persistent
        // (Msg 443). An INSERT / MERGE target is always a written name, never a
        // FROM-clause alias, so the name alone settles it.
        var writesTableVariable = BatchContext.IsTableVariableName(destinationName);
        // A temporary target is the binder's Msg 2772 alone (probed
        // 2026-10-04 against SQL Server 2025).
        if (!BatchContext.IsLocalTempName(destinationName.Leaf) && !BatchContext.IsGlobalTempName(destinationName.Leaf))
            FunctionBodyShape.NoteWrite(context.Batch, "INSERT", persistent: !writesTableVariable);
        if (writesTableVariable)
            context.Batch.CurrentStatement.TransactedWrite = false;

        // Advance past the target name so the optional WITH (hint …) clause
        // has a token to peek at. INSERT accepts the WITH form only — the
        // legacy bare-paren form is unambiguously a column list here
        // (probe-confirmed: `INSERT t (TABLOCK) VALUES …` raises Msg 207
        // "Invalid column name 'TABLOCK'"). Table-variable targets reject
        // hints entirely: real SQL Server raises Msg 156 near 'with'; the
        // simulator falls through to Msg 102 at the column-list / VALUES
        // dispatch since we don't call the hint parser for `@t`.
        // An inline function call writes through its body, read before the
        // column list (the call's arguments sit where a table's list would).
        if (FunctionWriteTarget(context, destinationName) is { } functionView)
        {
            context.MoveNextRequired();
            return ProcessViewInsert(functionView, context, top, destinationName, hints: default);
        }
        context.MoveNextRequired();
        Selection.TableHintInfo targetHints = default;
        if (!BatchContext.IsTableVariableName(destinationName))
        {
            targetHints = Selection.ParseOptionalTableHints(context, allowLegacyParenForm: false);
            Selection.ValidateDmlTargetHints(targetHints, destinationName.ToString(), "INSERT");
        }

        var target = ResolveDmlTarget(context, destinationName, RemoteWriteKind.Insert);
        if (target.View is { } destinationView)
            return ProcessViewInsert(destinationView, context, top, destinationName, targetHints);
        if (target.Table is not { } destinationTable)
        {
            // The lookup that found nothing has waited, or leaves that to the run.
            using var leavesWait = ParserScope.Enter(ref context.Batch.LeavesNameWait, true);
            ParseMissingInsertTail(context);
            throw MissingDmlTargetError(context.Batch, destinationName.WithoutOmittedLeading());
        }
        if (destinationTable.IsTableValuedParameter)
            throw SimulatedSqlException.TableValuedParameterIsReadOnly(destinationName.Leaf);
        PermissionEnforcement.CheckWhileParsing(context.Batch, "INSERT", destinationName, destinationTable);
        // Acquire table-IX on the INSERT target (escalates to
        // table-X via TABLOCK*); row-X is taken per inserted row in
        // ProcessHeapInsert.
        _ = context.Batch.AcquireDataLockIfApplicable(destinationTable, targetHints, isWrite: true, readsRows: false);
        return ProcessHeapInsert(destinationTable, context, top, destinationName);
    }

    /// <summary>The inline function an <c>INSERT</c> writes through, null for any other target, which its own lookup waits to find.</summary>
    private static View? FunctionWriteTarget(ParserContext context, MultiPartName name)
    {
        using var leavesWait = ParserScope.Enter(ref context.Batch.LeavesNameWait, true);
        return TryResolveFunctionWriteTarget(context, name, out var view) ? view : null;
    }

    /// <summary>
    /// INSERT into a linked server's table, named four-part or through
    /// <c>OPENQUERY</c>: the statement fills <paramref name="remoteWrite"/>'s
    /// stand-in through the ordinary heap path and the server gets its rows
    /// once it succeeds. The column list is read ahead for what the replay
    /// sends, and an <c>OUTPUT</c> clause is Msg 405. Enters on the target
    /// name's last token, or <c>OPENQUERY</c>'s closing parenthesis.
    /// </summary>
    private static SimulatedStatementOutcome ProcessRemoteInsert(ParserContext context, RemoteWrite remoteWrite, Selection.DmlTopLimit? top, MultiPartName destinationName)
    {
        context.MoveNextRequired();
        Selection.ValidateDmlTargetHints(Selection.ParseOptionalTableHints(context, allowLegacyParenForm: false), destinationName.ToString(), "INSERT");
        var checkpoint = context.SaveCheckpoint();
        if (context.Token is Operator { Character: '(' })
        {
            var names = new List<string>();
            while (context.GetNextRequired() is StringToken column)
            {
                names.Add(column.Value);
                if (context.GetNextRequired() is not Operator { Character: ',' })
                    break;
            }
            if (context.Token is Operator { Character: ')' })
            {
                context.MoveNextOptional();
                if (remoteWrite.CheckInsertColumns(context.Batch, names))
                {
                    context.RestoreCheckpoint(checkpoint);
                    ParseMissingInsertTail(context);
                    return new SimulatedNonQuery(0);
                }
            }
        }
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output })
            throw SimulatedSqlException.RemoteDmlTargetWithOutput();
        remoteWrite.InsertsDefaultValues = context.Token is ReservedKeyword { Keyword: Keyword.Default };
        if (context.Token is ReservedKeyword { Keyword: Keyword.Exec or Keyword.Execute } && !context.Batch.IsSkipping)
            RemoteWrite.RefuseEnlistment(context.Batch, remoteWrite.Server);
        context.RestoreCheckpoint(checkpoint);
        return ProcessHeapInsert(remoteWrite.Proxy, context, top, destinationName);
    }

    /// <summary>
    /// INSERT through a view. An attached INSTEAD OF INSERT trigger
    /// pre-empts the heap-write path entirely — the trigger body becomes
    /// responsible for any side effects and INSERTED is populated with
    /// source-provided values shaped to <see cref="View.OutputColumns"/>.
    /// Otherwise the view's updatability shape gates routing
    /// (<see cref="RouteViewWrite"/>): an updatable view delegates to
    /// <see cref="ProcessHeapInsert"/> against the view's
    /// <see cref="View.BaseTable"/> with column-name lookups translated
    /// through <see cref="View.BaseColumnOrdinals"/>; one whose chain bottoms
    /// out in a multi-source body goes to <see cref="ProcessJoinViewInsert"/>,
    /// which reads the column list to decide which base table the write lands
    /// in; anything else raises <strong>Msg 4403</strong> /
    /// <strong>Msg 4405</strong> from <see cref="View.RejectionReason"/>.
    /// </summary>
    private static SimulatedStatementOutcome ProcessViewInsert(View destinationView, ParserContext context, Selection.DmlTopLimit? top, MultiPartName destinationName, Selection.TableHintInfo hints)
    {
        var route = RouteViewWrite(context.Batch, destinationView, TriggerActions.Insert);
        if (route is DmlViewRoute.BaseTable or DmlViewRoute.JoinView)
            RejectCheckOptionOverRowLimit(destinationView, destinationName.ToString());
        if (destinationView.UnstoredBody is not null)
            PermissionEnforcement.CheckWhileParsing(context.Batch, CompiledPermissionCheck.UnstoredViewWrite("INSERT", destinationView));
        else
            PermissionEnforcement.CheckWhileParsing(context.Batch, "INSERT", destinationName, destinationView);
        // An INSTEAD OF INSERT trigger writes nothing through the view, so
        // the base table goes unchecked (probed 2026-09-27 against SQL
        // Server 2025).
        if (destinationView is { BaseTable: { } baseTable, UnstoredBody: null } && route != DmlViewRoute.InsteadOf)
            PermissionEnforcement.CheckWhileParsing(context.Batch, CompiledPermissionCheck.BrokenChainWrite("INSERT", destinationView, baseTable));
        // As an INSERT naming the table does: without it another session drops,
        // empties or redefines the table under the uncommitted rows.
        if (route == DmlViewRoute.BaseTable)
            _ = context.Batch.AcquireDataLockIfApplicable(destinationView.BaseTable!, hints, isWrite: true, readsRows: false);
        return route switch
        {
            DmlViewRoute.InsteadOf => ProcessInsteadOfInsertOnView(destinationView, context, top, destinationName),
            DmlViewRoute.BaseTable => ProcessHeapInsert(destinationView.BaseTable!, context, top, destinationName, destinationView),
            DmlViewRoute.JoinView => ProcessJoinViewInsert(destinationView, context, top, destinationName),
            DmlViewRoute.Partitioned => ProcessPartitionedViewInsert(destinationView, context, destinationName),
            _ => ReadPastRefusedViewInsert(context, destinationView, destinationName) ?? throw RefuseNonUpdatableViewWrite(context, destinationView, destinationName, isUpdate: false),
        };
    }

    /// <summary>
    /// INSERT into a view whose INSTEAD OF INSERT trigger replaces the
    /// underlying DML. INSERTED is shaped to <see cref="View.OutputColumns"/>;
    /// unspecified columns get the column type's typed default (per the
    /// probe — INSTEAD OF triggers see source-provided values verbatim,
    /// not values computed via DEFAULT / IDENTITY because the view itself
    /// has no such metadata to run). The trigger body is responsible for
    /// any actual heap writes; this path simply fires the trigger and
    /// returns the would-be affected row count.
    /// </summary>
    private static SimulatedNonQuery ProcessInsteadOfInsertOnView(View destinationView, ParserContext context, Selection.DmlTopLimit? top, MultiPartName destinationName, (View View, int[] Ordinals)? joined = null)
    {
        // Through a view or CTE over the triggered view the statement names
        // the level's columns, each landing on the triggered view's own, as
        // those of a join view reading it do.
        var statementColumns = destinationView.OutputColumns;
        var statementName = destinationView.Name;
        var level = joined is null ? InsteadOfLevel(context.Batch, ref destinationView, ref destinationName, TriggerActions.Insert) : null;
        if (joined is var (triggerView, _))
        {
            destinationView = triggerView;
            destinationName = new MultiPartName(triggerView.Schema.Name).WithAddedPart(triggerView.Name);
        }
        var viewColumns = destinationView.OutputColumns;

        // A bare list fills every column of the triggered view — a rowversion
        // one by DEFAULT alone (Msg 273) — but, through a view, CTE or join
        // over it, all but an identity column, which a value too many is taken
        // to be for; an EXEC's rows then fit no such view itself (probed
        // 2026-12-28 and 2027-01-01 against SQL Server 2025).
        int TriggerOrdinalOf(int i) =>
            joined?.Ordinals[i] ?? level?.ViewOrdinalOf(context.Batch.CurrentDatabase.Collation, statementColumns[i].Name) ?? i;
        string? identityOwner = null;

        HeapColumn[] destinationColumns;
        int[] triggerOrdinals;
        var hasExplicitColumnList = context.Token is Operator { Character: '(' };
        if (hasExplicitColumnList)
        {
            var usedColumns = new List<HeapColumn>();
            while (true)
            {
                var column = ReadListedColumn(context, out var separator);

                var columnName = column.Value;
                var resolved = ResolveViewColumnForInsteadOf(context.Batch.CurrentDatabase.Collation, columnName, statementColumns);
                if (usedColumns.Contains(resolved))
                    throw SimulatedSqlException.ColumnAssignedMoreThanOnce(resolved.Name);
                usedColumns.Add(resolved);

                if (separator is Operator { Character: ')' })
                    break;
                if (separator is not Operator { Character: ',' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            destinationColumns = [.. usedColumns];
            // A join view's were found in the order the statement lists them.
            triggerOrdinals = joined?.Ordinals ?? Array.ConvertAll(destinationColumns, column => TriggerOrdinalOf(Array.IndexOf(statementColumns, column)));
            context.MoveNextRequired();
        }
        else
        {
            var direct = joined is null && level is null;
            if (direct && context.Token is ReservedKeyword { Keyword: Keyword.Exec or Keyword.Execute } && Enumerable.Range(0, statementColumns.Length).Any(i => IsIdentityOf(destinationView, i)))
                throw SimulatedSqlException.ColumnCountDoesNotMatchTableDefinition();
            var filled = Enumerable.Range(0, statementColumns.Length).Where(i => direct || !IsIdentityOf(destinationView, TriggerOrdinalOf(i))).ToArray();
            destinationColumns = Array.ConvertAll(filled, i => statementColumns[i]);
            triggerOrdinals = Array.ConvertAll(filled, TriggerOrdinalOf);
            if (filled.Length != statementColumns.Length)
                identityOwner = statementName;
        }

        // OUTPUT reads the rows the trigger is handed, and its INTO rows land
        // before the body runs (probed 2026-09-27 against SQL Server 2025);
        // to the client it is Msg 334, as for any triggered target.
        OutputProjection? output = null;
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output })
        {
            var shapeColumns = ViewColumnsFor(context.Batch, destinationView, destinationName);
            output = TryParseOutputClause(
                context, destinationView.BaseTable ?? ViewShapedTable(context.Batch, destinationView, shapeColumns), sourceColumnNames: null,
                new ViewOutputShape(shapeColumns, read: null, insertedRefused: null));
            RejectClientOutputOnTriggeredTarget(context.Batch, destinationView, TriggerActions.Insert, destinationName.ToString(), output is { HasTarget: false });
        }

        // The clause's reads take SELECT on the view, as a WHERE's do on
        // the INSTEAD OF DELETE path, and its INTO target INSERT.
        if (output is not null && !context.Batch.IsSkipping)
        {
            if (output.ReadsTargetColumn()
                && PermissionEnforcement.SecurableFor(context.Batch, destinationName, destinationView) is { } securable
                && PermissionEnforcement.MayRefuse(context.Batch, securable))
            {
                PermissionEnforcement.CheckSchemaObject(context.Batch, "SELECT", securable);
            }
            output.CheckIntoTarget(context.Batch);
        }

        // DEFAULT VALUES hands the trigger one row of NULLs, a derived column
        // included (probed 2026-10-04 against SQL Server 2025).
        if (!hasExplicitColumnList && context.Token is ReservedKeyword { Keyword: Keyword.Default })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Values })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            Selection.ParseOptionalDmlOptionClause(context);
            destinationColumns = [];
        }
        SimulatedSqlException? endedBody = null;
        var holdsSession = false;
        var sourceRows = context.Token switch
        {
            _ when destinationColumns.Length == 0 && !hasExplicitColumnList => [[]],
            // The trigger sees whatever the statement supplied, but the value
            // count still has to match the view's shape first — the arity
            // diagnostics are the view's own, measured against its projection.
            ReservedKeyword { Keyword: Keyword.Values } => EvaluateArityCheckedTuples(context, destinationColumns, hasExplicitColumnList, identityOwner),
            ReservedKeyword { Keyword: Keyword.Select } => ReadSelectSource(context, ParseSelectSource(context, destinationColumns, hasExplicitColumnList, identityOwner: identityOwner), destinationColumns),
            Operator { Character: '(' } => ReadSelectSource(context, ParseParenthesizedSelectSource(context, destinationColumns, hasExplicitColumnList), destinationColumns),
            ReservedKeyword { Keyword: Keyword.Exec or Keyword.Execute } => ExecuteExecSource(context, destinationColumns, out endedBody, out holdsSession),
            _ => throw SimulatedSqlException.SyntaxErrorNear(context),
        };

        ApplyDmlTopCap(top, sourceRows, context.Batch);

        if (context.Batch.IsSkipping)
            return new SimulatedNonQuery(sourceRows.Count);

        var insertedRows = new List<SqlValue[]>(sourceRows.Count);
        foreach (var sourceRow in sourceRows)
        {
            context.Batch.BumpRowStamp();
            var rowValues = UnsuppliedViewRow(destinationView);
            for (var i = 0; i < destinationColumns.Length; i++)
            {
                var column = viewColumns[triggerOrdinals[i]];
                rowValues[triggerOrdinals[i]] = CoerceForInsert(EnforceMaxLength(sourceRow[i], column, ViewColumnWidth(column), destinationView, context.Batch, reportsValue: true), column);
            }
            insertedRows.Add(rowValues);
            _ = output?.ProjectRow(context.Batch, insertedValues: rowValues, deletedValues: null);
        }

        context.Connection.SettleInsertIdentity(draws: false, last: null);
        _ = context.Batch.Connection.Simulation.TryFireInsteadOfTrigger(
            context.Batch, destinationView, TriggerActions.Insert,
            viewColumns, insertedRows, deletedRows: null,
            affectedRowCount: sourceRows.Count);

        // The error that ended an executed body is the statement's.
        if (endedBody is not null)
        {
            context.Batch.CurrentStatement.SuppressErrorReset = true;
            context.Connection.LastErrorNumber = endedBody.Number;
        }
        return new SimulatedNonQuery(sourceRows.Count) { ClosesSessionHold = holdsSession };
    }

    /// <summary>
    /// The next column of an <c>INSERT</c>'s, an <c>OUTPUT … INTO</c>'s or a
    /// <c>MERGE</c>'s column list, leaving the cursor on the
    /// <paramref name="separator"/> after it. What qualifies the name is read
    /// past unasked, be it another table's, left empty or of any number of
    /// parts, as Prisma's <c>INSERT INTO [dbo].[Post] ([dbo].[Post].[id])</c>
    /// needs, and refused in a <c>MERGE</c>, Msg 10739 (probed 2027-01-01
    /// against SQL Server 2025).
    /// </summary>
    private static StringToken ReadListedColumn(ParserContext context, out Token separator, bool ofMerge = false)
    {
        StringToken? column = null;
        var qualified = false;
        while (true)
        {
            separator = context.GetNextRequired();
            switch (separator)
            {
                case StringToken name and not AtPrefixedString and not DoubleAtPrefixedString when column is null && !(qualified && name.Value.StartsWith('$')):
                    column = name;
                    break;
                case Operator { Character: '.' }:
                    qualified = true;
                    column = null;
                    break;
                default:
                    if (column is null)
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    return qualified && ofMerge ? throw SimulatedSqlException.MergeInsertColumnsQualified() : column;
            }
        }
    }

    /// <summary>Whether column <paramref name="ordinal"/> of <paramref name="view"/> is its one base table's identity column.</summary>
    private static bool IsIdentityOf(View view, int ordinal) =>
        view.BaseTable is { IdentityOrdinal: >= 0 and var identity } && ordinal < view.BaseColumnOrdinals.Length && view.BaseColumnOrdinals[ordinal] == identity;

    /// <summary>
    /// A row for a view's <c>INSTEAD OF INSERT</c> trigger before the
    /// statement's values go in: NULL throughout, though the base column takes
    /// none, but 0 for an identity column (probed 2026-12-28 against SQL Server
    /// 2025).
    /// </summary>
    private static SqlValue[] UnsuppliedViewRow(View view)
    {
        var row = new SqlValue[view.OutputColumns.Length];
        for (var i = 0; i < row.Length; i++)
        {
            var type = view.OutputColumns[i].Type;
            row[i] = IsIdentityOf(view, i) ? SqlValue.FromInt32(0).CoerceTo(type) : SqlValue.Null(type);
        }
        return row;
    }

    /// <summary>
    /// Resolves an INSERT column reference against a view's OutputColumns
    /// for the INSTEAD OF INSERT path. Unlike <see cref="ResolveInsertTargetColumn"/>,
    /// derived columns (BaseColumnOrdinals[i] = -1) are still writable
    /// here — the trigger body, not the simulator's heap writer, decides
    /// what to do with them.
    /// </summary>
    private static HeapColumn ResolveViewColumnForInsteadOf(Collation collation, string columnName, HeapColumn[] viewColumns)
    {
        for (var i = 0; i < viewColumns.Length; i++)
        {
            if (collation.Equals(viewColumns[i].Name, columnName))
                return viewColumns[i];
        }
        throw SimulatedSqlException.InvalidColumnName(columnName);
    }

    /// <summary>
    /// INSERT processor. Parses the column subset, optional <c>OUTPUT</c>
    /// clause, and VALUES tuples; converts each value token to a
    /// <see cref="SqlValue"/> typed to its target column; encodes each row
    /// via <see cref="RowEncoder"/> and appends the bytes to
    /// <paramref name="destinationTable"/>'s heap. When <c>OUTPUT</c> is
    /// present, the projected per-row results stream out as a
    /// <see cref="SimulatedSqlResultSet"/> (consumed by
    /// <c>ExecuteReader</c>); otherwise a plain <see cref="SimulatedNonQuery"/>
    /// is returned.
    /// </summary>
    private static SimulatedStatementOutcome ProcessHeapInsert(HeapTable destinationTable, ParserContext context, Selection.DmlTopLimit? top, MultiPartName destinationName, View? destinationView = null, JoinViewInsertPlan? joinViewPlan = null)
    {
        RejectDisabledClusteredIndex(context.Batch, destinationTable);
        RejectIncorrectSetOptionsForWrite(destinationTable, context.Batch, "INSERT");
        RejectWriteToUnwritableFilegroup(destinationTable, context.Batch, "INSERT");
        // Direct INSERT into a history sibling is rejected — history rows
        // are populated only by the engine via UPDATE / DELETE on the parent.
        if (destinationTable.IsHistoryTable)
            throw SimulatedSqlException.CannotInsertIntoTemporalHistoryTable(QualifyTableName(destinationTable, context));

        var identityOrdinal = destinationTable.IdentityOrdinal;
        var identityColumn = identityOrdinal >= 0 ? destinationTable.Columns[identityOrdinal] : null;

        // Which arity diagnostic a mismatch reports turns on this: an explicit
        // list is measured against itself (Msg 109 / 110, or Msg 120 / 121 for
        // a SELECT source), an implicit one against the table definition
        // (Msg 213, or Msg 8101 when the surplus would reach an identity).
        HeapColumn[] destinationColumns;
        var hasExplicitColumnList = context.Token is Operator { Character: '(' };
        // Real binds the source ahead of the column list and OUTPUT after both
        // (probed 2026-09-27: `INSERT t (a, x1) SELECT x2, x3 FROM u` reports
        // x2, x3, x1).
        var bindErrors = context.Batch.BindErrors;
        bindErrors?.OpenScope(context.Token);
        if (hasExplicitColumnList)
        {
            var usedColumns = new List<HeapColumn>();
            while (true)
            {
                var column = ReadListedColumn(context, out var separator);

                var columnName = column.Value;
                // A join-view target resolved the whole list against its chain
                // before this parse ran — the target table it picked is what
                // this call is writing — so it replays that answer here.
                HeapColumn tableColumn;
                try
                {
                    tableColumn = joinViewPlan is null
                        ? ResolveInsertTargetColumn(columnName, destinationTable, destinationView, destinationName.ToString())
                        : joinViewPlan.Columns[columnName];
                }
                catch (SimulatedSqlException missing) when (bindErrors is not null && missing.Number == 207 && bindErrors.Covers(column))
                {
                    // A stand-in keeps the list's length for the arity check.
                    bindErrors.Record(missing, column.StartIndex, BindClause.InsertColumns);
                    tableColumn = new HeapColumn(columnName, SqlType.Int32, null, nullable: true);
                }
                catch (SimulatedSqlException derived) when (bindErrors is not null && derived.Number == 4406 && bindErrors.Covers(column) && bindErrors.RecordViewRefusal(derived))
                {
                    // A view's derived column is refused once the source's
                    // names have reported (probed 2026-10-19 against SQL
                    // Server 2025: `INSERT vw (c) VALUES (x1)` is Msg 207 then
                    // Msg 4406).
                    tableColumn = new HeapColumn(columnName, SqlType.Int32, null, nullable: true);
                }
                // A computed column is refused for merely being named, whatever
                // value the tuple pairs with it (Msg 271 even for DEFAULT).
                // A rowversion / GENERATED ALWAYS column is not: naming it is
                // legal as long as its cell is the DEFAULT keyword, which is
                // the escape hatch Msg 273 / 13536 themselves advertise. That
                // check is per cell, so it waits for the tuples —
                // RejectExplicitAutoGeneratedValues below.
                if (tableColumn.Computed is not null && tableColumn.GraphKind == GraphColumnKind.None && !tableColumn.IsColumnSet)
                    throw SimulatedSqlException.ColumnCannotBeModified(tableColumn.Name);
                if (GraphColumns.IsInternal(tableColumn.GraphKind))
                    throw SimulatedSqlException.InternalGraphColumnAccess(tableColumn.Name, state: 1);
                if (usedColumns.Contains(tableColumn))
                {
                    // Reported only when the source bound (probed 2026-10-19
                    // against SQL Server 2025: `INSERT t (v, v) VALUES (x1, 1)`
                    // is the Msg 207 alone).
                    if (bindErrors is null || !bindErrors.Covers(column))
                        throw SimulatedSqlException.ColumnAssignedMoreThanOnce(tableColumn.Name);
                    bindErrors.RecordUnlessPreceded(SimulatedSqlException.ColumnAssignedMoreThanOnce(tableColumn.Name), column.StartIndex, BindClause.InsertColumns);
                }
                usedColumns.Add(tableColumn);

                if (separator is Operator { Character: ')' })
                    break;
                if (separator is not Operator { Character: ',' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }

            destinationColumns = [.. usedColumns];
            if (usedColumns.Exists(static column => column.IsColumnSet) && usedColumns.Exists(static column => column.IsSparse))
                throw SimulatedSqlException.ColumnSetAndSparseColumnWritten();

            context.MoveNextRequired();
        }
        else
        {
            // No column list: the positional list is every column but the
            // identity and the computed ones. Identity drops out whatever
            // IDENTITY_INSERT says — probe-confirmed, which is why the ON
            // case can only ever end in Msg 8101 (a value too many) or
            // Msg 545 (the identity left unsupplied) and never succeeds
            // without a column list. Rowversion and GENERATED ALWAYS columns
            // stay *in*: they occupy a position that has to be filled with
            // the DEFAULT keyword, so `INSERT INTO t VALUES (1, 2)` against
            // `t(a, ts rowversion, b)` is Msg 213, not a two-column insert.
            // When the target is a view, the implicit list is the view's
            // projected columns mapped to their base ordinals; base columns
            // the view doesn't project pick up their defaults or
            // implicit-NULL via the standard insert path.
            destinationColumns = joinViewPlan is not null ? joinViewPlan.ImplicitColumns
                : destinationView is not null ? BuildImplicitInsertColumnsForView(destinationView, destinationTable, destinationName.ToString())
                : ImplicitInsertColumns(destinationTable);
        }

        // Through a view, INSERTED takes the view's columns, read off the row
        // written — through a join view only those reading the written table.
        var viewShape = destinationView is not null && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output }
            ? joinViewPlan?.OutputShape() ?? SingleBaseViewOutputShape(context.Batch, destinationView, destinationName, destinationTable)
            : null;
        var output = TryParseOutputClause(context, destinationTable, sourceColumnNames: null, viewShape);
        // Through a view it is the base table's triggers that refuse OUTPUT
        // to the client, and the message names that table (probed 2026-09-27
        // against SQL Server 2025).
        RejectClientOutputOnTriggeredTarget(
            context.Batch, destinationTable, TriggerActions.Insert, TriggeredOutputTargetName(destinationName, destinationTable, destinationView), output is { HasTarget: false });

        // OUTPUT combined with an INSERT … EXEC source is rejected outright
        // (Msg 483) — probe-confirmed. The check runs regardless of skip
        // state since it's a structural incompatibility.
        if (output is not null && context.Token is ReservedKeyword { Keyword: Keyword.Exec or Keyword.Execute })
            throw SimulatedSqlException.OutputClauseNotAllowedInInsertExec();

        // A VALUES source is parsed up front (before evaluation and before the
        // identity diagnostics) so per-cell DEFAULT keywords — legal only
        // inside INSERT … VALUES — are visible: an identity column receiving
        // DEFAULT raises Msg 339, and non-identity DEFAULT cells resolve to the
        // column default in the row-encode loop. SELECT / EXEC / DEFAULT VALUES
        // sources carry no DEFAULT keyword, so this stays null for them.
        List<Expression[]>? valueTuples = null;
        bindErrors?.EnterClause(context.Token, BindClause.InsertSource);
        var sourceStart = context.Token;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Values })
        {
            // Collect the sequences the tuples reference so the Msg 11731 gate
            // below can compare them against the target's DEFAULT clauses.
            var tupleSequences = new List<Schemas.Sequence>();
            using (ParserScope.Enter(ref context.SequenceCollector, tupleSequences))
            {
                valueTuples = ParseValuesTuples(context, allowDefault: true);
            }

            NoteViewInsertSource(context, bindErrors, sourceStart, destinationView, destinationName);
            RejectTooManyValueRows(valueTuples);
            RejectConflictingExplicitCollations(valueTuples);
            RejectSequenceDefaultOutsideColumnList(valueTuples, tupleSequences, destinationTable, destinationColumns);
            RejectSequenceDefaultUnderRowCount(context, destinationTable, destinationColumns, valueTuples);
            if (valueTuples.Count > 1)
                RefuseImpliedComputedColumn(destinationColumns, hasExplicitColumnList, severalRowsInto: destinationName.ToString());
            ReportingArity(context, () => RejectValuesArityMismatch(valueTuples, destinationColumns, hasExplicitColumnList, identityColumn is null ? null : destinationTable.Name));
            RefuseImpliedComputedColumn(destinationColumns, hasExplicitColumnList);
        }
        Selection.ParseOptionalDmlOptionClause(context);

        if (valueTuples is not null)
        {
            var plan = new InsertPlan(destinationTable, destinationView, joinViewPlan, destinationColumns, output, top, valueTuples, targetName: destinationName);
            return NoteDmlPlan(
                context,
                plan,
                admitted: AdmitsDmlPlan(context.Batch, destinationTable, destinationView, output))
                ? RunInsertValues(context, plan)
                : UnranNestedWrite;
        }

        RejectSequenceDefaultUnderRowCount(context, destinationTable, context.Token is ReservedKeyword { Keyword: Keyword.Default } ? [] : destinationColumns, valueTuples: null);
        if (context.Token is ReservedKeyword { Keyword: Keyword.Default })
        {
            // `INSERT INTO t DEFAULT VALUES` — one row with every column
            // defaulted. Clearing the destination list routes every column
            // through the default / identity-allocation / implicit-NULL path
            // below, so a NOT NULL column with no default hits the same
            // constraint error an explicit all-defaults insert would.
            context.MoveNextRequired();
            if (context.Token is not ReservedKeyword { Keyword: Keyword.Values })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            Selection.ParseOptionalDmlOptionClause(context);
            var defaultsPlan = new InsertSourcePlan(new InsertPlan(destinationTable, destinationView, joinViewPlan, [], output, top, valueTuples: null, targetName: destinationName), source: null);
            return NoteDmlPlan(context, defaultsPlan, admitted: AdmitsDmlPlan(context.Batch, destinationTable, destinationView, output))
                ? InsertSourceRows(context, defaultsPlan, sourceStamps: null)
                : UnranNestedWrite;
        }

        // A row's default drawing from a sequence its select list drew from
        // takes the value the select list drew (probed 2026-10-06 against SQL
        // Server 2025), so a SELECT source's draws are retained by row, as a
        // VALUES list's are.
        var batch = context.Batch;
        var sourceStamps = context.Token is ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' } && batch.SequenceValuesByRow is null
            ? new List<long>()
            : null;
        if (sourceStamps is not null)
            batch.SequenceValuesByRow = [];
        try
        {
            RowSecurity.NoteWriteWhileParsing(context.Batch, destinationTable);
            if (context.Token is ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' })
            {
                var selection = context.Token is Operator
                    ? ParseParenthesizedSelectSource(context, destinationColumns, hasExplicitColumnList, identityColumn, destinationTable)
                    : ParseSelectSource(context, destinationColumns, hasExplicitColumnList, identityColumn, destinationTable);
                if (top is not null && context.Batch.CurrentStatement.ReadsNestedWrite)
                    throw SimulatedSqlException.NestedDmlClauseNotAllowed("TOP or OFFSET");
                NoteViewInsertSource(context, bindErrors, sourceStart, destinationView, destinationName);
                var selectPlan = new InsertSourcePlan(new InsertPlan(destinationTable, destinationView, joinViewPlan, destinationColumns, output, top, valueTuples: null, targetName: destinationName), selection);
                return NoteDmlPlan(context, selectPlan, admitted: AdmitsDmlPlan(context.Batch, destinationTable, destinationView, output))
                    ? InsertSourceRows(context, selectPlan, sourceStamps)
                    : UnranNestedWrite;
            }

            if (context.Token is not ReservedKeyword { Keyword: Keyword.Exec or Keyword.Execute } execute)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            // FIPS_FLAGGER flags the source as the EXECUTE statement it is
            // (probed 2026-10-17 against SQL Server 2025).
            if (context.FlagsNonAnsi)
                context.Batch.FlagNonAnsi(execute.StartIndex * 2L, SimulatedSqlException.FipsNonAnsiWarning(context.Batch, 1021, 1, "statement", "EXECUTE", execute.LineNumber, execute.LineNumber));
            // An identity value the target can't take is refused before the
            // call, and as the batch compiles where the identity column is all
            // the rows could fill (probed 2026-12-27 against SQL Server 2025).
            if (identityColumn is not null && destinationColumns.Length == 0)
                throw SimulatedSqlException.ExplicitIdentityNeedsColumnList(destinationTable.Name);
            if (!batch.IsSkipping && identityColumn is not null)
                RejectIdentityInsertState(batch, destinationTable, listed: Array.IndexOf(destinationColumns, identityColumn) >= 0);
            RefuseImpliedComputedColumn(destinationColumns, hasExplicitColumnList);
            var sourceRows = ExecuteExecSource(context, destinationColumns, out var endedBody, out var holdsSession);
            var written = InsertRows(
                context,
                new InsertPlan(destinationTable, destinationView, joinViewPlan, destinationColumns, output, top, valueTuples: null),
                sourceRows,
                valueTupleStamps: null);
            written.ClosesSessionHold = holdsSession;
            // The error that ended an executed body is the statement's, though it
            // wrote the rows the body returned before it.
            if (endedBody is not null)
            {
                context.Batch.CurrentStatement.SuppressErrorReset = true;
                context.Connection.LastErrorNumber = endedBody.Number;
            }
            return written;
        }
        finally
        {
            if (sourceStamps is not null)
                batch.SequenceValuesByRow = null;
        }
    }

    /// <summary>
    /// An <c>INSERT … SELECT</c>'s or <c>INSERT … DEFAULT VALUES</c>' parse:
    /// the insert's own, and the source query, or none for one row of
    /// defaults. <see cref="InsertSourceRows"/> executes it — once as the
    /// statement parses, and again for each replay of a cached plan.
    /// </summary>
    private sealed class InsertSourcePlan(InsertPlan insert, Selection? source) : DmlStatementPlan
    {
        public readonly InsertPlan Insert = insert;
        public readonly Selection? Source = source;

        public override SimulatedStatementOutcome Run(ParserContext context)
        {
            var batch = context.Batch;
            var sourceStamps = this.Source is not null && batch.SequenceValuesByRow is null ? new List<long>() : null;
            if (sourceStamps is not null)
                batch.SequenceValuesByRow = [];
            try
            {
                return InsertSourceRows(context, this, sourceStamps);
            }
            finally
            {
                if (sourceStamps is not null)
                    batch.SequenceValuesByRow = null;
            }
        }
    }

    /// <summary>
    /// The execution half of an <see cref="InsertSourcePlan"/>: reads the
    /// source query's rows, retaining their stamps in
    /// <paramref name="sourceStamps"/> when the statement draws them, then
    /// writes them. Reads no tokens.
    /// </summary>
    private static SimulatedStatementOutcome InsertSourceRows(ParserContext context, InsertSourcePlan plan, List<long>? sourceStamps)
    {
        var insert = plan.Insert;
        CheckInsertOutputPermissions(context.Batch, insert);
        if (plan.Source is not { } selection)
            return InsertRows(context, insert, [[]], valueTupleStamps: null);
        var batch = context.Batch;
        // A PERCENT cap is the source plan's to apply, beneath its select
        // list, as real counts the source's rows before it computes any (probed
        // 2026-10-11 against SQL Server 2025); a source with a row limit of its
        // own, or no plan to hand it to, leaves the cap to the rows it returns.
        using var sourcePercent = ParserScope.Enter(ref batch.SourceTopPercent, insert.Top is { Percent: true } percent ? (selection, percent) : null);
        // A source that can't meet the rows the statement writes is read as
        // the rows are written, as real's plan pipelines it; one reading the
        // target is read whole first, real's spool.
        if (StreamsInsertSource(batch, selection, insert))
        {
            ConvertSelectSourceStartupValues(context, selection, insert.DestinationColumns, insert.DestinationTable);
            return InsertRows(
                context,
                insert,
                [],
                valueTupleStamps: null,
                streamedSource: SelectSourceRows(context, selection, insert.DestinationColumns, SourceRowLimit(insert.Top, batch)).GetEnumerator());
        }
        var sourceRows = ReadSelectSource(context, selection, insert.DestinationColumns, insert.DestinationTable, SourceRowLimit(insert.Top, batch), sourceStamps);
        var percentTaken = insert.Top is { Percent: true } && batch.SourceTopPercent is null;
        return InsertRows(context, insert, sourceRows, valueTupleStamps: StampsByRow(sourceStamps), topTaken: percentTaken);
    }

    /// <summary>
    /// Whether an <c>INSERT</c> reads its <c>SELECT</c> source as it writes,
    /// as real's plan pipelines a source that can't meet the rows written
    /// (probed 2026-10-17 against SQL Server 2025: with another session
    /// holding the 1,500th of 2,000 source rows, a <c>NOLOCK</c> reader
    /// counted 1,499 written, a heap target's held in RID X, and an
    /// <c>OUTPUT</c> reader read 1,499 rows before a 1,500th row's error; a
    /// source reading the target counted none). Only a source this can
    /// prove reads other tables alone streams: plain base tables, no view,
    /// function, derived table, set operation or subquery, no
    /// <c>PERCENT</c> cap needing every row counted, and no <c>OUTPUT
    /// INTO</c> a source might be.
    /// </summary>
    private static bool StreamsInsertSource(BatchContext batch, Selection selection, InsertPlan insert)
    {
        if (batch.IsSkipping
            || insert.Top is { Percent: true }
            || insert.DestinationView is not null
            || insert.JoinViewPlan is not null
            || insert.Output is { HasTarget: true }
            || selection.IsSetOperationResult
            || batch.CurrentStatement.CallsUserFunction
            || ExplicitIdentityOrdinal(batch, insert.DestinationTable, insert.DestinationColumns) >= 0
            || selection.BranchFromSources is not { Length: > 0 } sources
            || selection.ProjectionExpressions is not { } projections
            || selection.ClauseExpressions is not { } clauses)
        {
            return false;
        }
        foreach (var source in sources)
        {
            if (source is not { BackingTable: { } table, LateralPlan: null, BackingView: null, BackingCatalogView: null }
                || ReferenceEquals(table, insert.DestinationTable))
            {
                return false;
            }
        }
        return !ReadsSubquery(projections) && !ReadsSubquery(clauses);
    }

    /// <summary>
    /// The stamps a SELECT source's rows were projected under, for their
    /// defaults to re-enter, or null when the rows weren't streamed one stamp
    /// apart — a buffered source projected every row before the first was
    /// read, so the stamps read alongside them aren't theirs.
    /// </summary>
    private static long[]? StampsByRow(List<long>? stamps)
    {
        if (stamps is null || stamps.Count == 0)
            return null;
        for (var i = 1; i < stamps.Count; i++)
        {
            if (stamps[i] <= stamps[i - 1])
                return null;
        }
        return [.. stamps];
    }

    /// <summary>
    /// An <c>INSERT</c>'s parse, which <see cref="InsertRows"/> executes. The
    /// <c>VALUES</c> form carries its tuples, and is the one whose plan the
    /// plan cache replays (<see cref="RunInsertValues"/>); a <c>SELECT</c>,
    /// <c>EXEC</c> or <c>DEFAULT VALUES</c> source is read as it parses.
    /// </summary>
    private sealed class InsertPlan(
        HeapTable destinationTable,
        View? destinationView,
        JoinViewInsertPlan? joinViewPlan,
        HeapColumn[] destinationColumns,
        OutputProjection? output,
        Selection.DmlTopLimit? top,
        List<Expression[]>? valueTuples,
        string verb = "INSERT",
        MultiPartName? targetName = null) : DmlStatementPlan
    {
        public readonly HeapTable DestinationTable = destinationTable;

        /// <summary>The target as the statement names it, which an <c>OUTPUT</c> clause's permissions are checked through (<see cref="CheckInsertOutputPermissions"/>).</summary>
        public readonly MultiPartName? TargetName = targetName;

        /// <summary>
        /// The statement a constraint's refusal names: <c>INSERT</c>, or the
        /// <c>UPDATE</c> that moved a row into another member of a partitioned
        /// view (probed 2026-10-01 against SQL Server 2025).
        /// </summary>
        public readonly string Verb = verb;
        public readonly View? DestinationView = destinationView;
        public readonly JoinViewInsertPlan? JoinViewPlan = joinViewPlan;
        public readonly HeapColumn[] DestinationColumns = destinationColumns;
        public readonly OutputProjection? Output = output;
        public readonly Selection.DmlTopLimit? Top = top;
        public readonly List<Expression[]>? ValueTuples = valueTuples;

        public override SimulatedStatementOutcome Run(ParserContext context) => RunInsertValues(context, this);
    }

    /// <summary>
    /// The execution half of <c>INSERT … VALUES</c>: evaluates the parsed
    /// tuples, then writes them. Reads no tokens.
    /// </summary>
    private static SimulatedStatementOutcome RunInsertValues(ParserContext context, InsertPlan plan)
    {
        CheckInsertOutputPermissions(context.Batch, plan);
        // Parsing the tuples is the binding; evaluating them is execution,
        // and in skip mode it is pure side effect — a `NEXT VALUE FOR`
        // cell would burn a sequence value for a row that never lands.
        long[]? valueTupleStamps = null;
        List<SqlValue[]> sourceRows;
        // Every tuple computes ahead of the first row's write, so a row's
        // defaults find the values its own tuple drew by its stamp: a DEFAULT
        // cell and a NEXT VALUE FOR of the same sequence share one value, row
        // by row (probed 2026-10-04 against SQL Server 2025).
        var batch = context.Batch;
        RowSecurity.NoteWrite(batch, plan.DestinationTable);
        batch.CurrentStatement.InsertsTuples = true;
        var retainsDraws = plan.ValueTuples!.Count > 1 && batch.SequenceValuesByRow is null;
        if (retainsDraws)
            batch.SequenceValuesByRow = [];
        try
        {
            var evaluated = new List<SqlValue[]>(plan.ValueTuples!.Count);
            try
            {
                sourceRows = batch.IsSkipping
                    ? []
                    : EvaluateParsedTuples(plan.ValueTuples!, batch, out valueTupleStamps, evaluated,
                        ComputesInTurn(plan.ValueTuples!, context.Simulation, plan.DestinationTable, GivesIdentity(batch, plan)), GivesIdentity(batch, plan));
            }
            catch (SimulatedSqlException) when (ExplicitIdentityOrdinal(batch, plan.DestinationTable, plan.DestinationColumns) is var explicitIdentity and >= 0)
            {
                // Each row's explicit identity moves the table's as the row
                // reaches the insert, the failing one's included whichever of
                // its cells failed (probed 2026-10-17 against SQL Server 2025:
                // `VALUES (115, 1), (116, 1/0), (117, 1)` leaves it at 116).
                var failingRow = new FailingRowIdentity(null);
                failingRow.Read(plan.ValueTuples![evaluated.Count][explicitIdentity], new RuntimeContext(static name => throw SimulatedSqlException.UnboundColumnReference(name), batch));
                ObserveExplicitIdentities(batch, plan.DestinationTable, explicitIdentity, evaluated, failingRow.Value);
                throw;
            }
            catch (SimulatedSqlException) when (plan.ValueTuples!.Count == 1)
            {
                // One row of values is computed past the row's identity draw, where
                // a longer list is a constant scan computed ahead of every draw
                // (probed 2026-10-04 against SQL Server 2025).
                UseUpIdentityValues(batch, plan.DestinationTable, plan.DestinationColumns, 1);
                throw;
            }
            return InsertRows(context, plan, sourceRows, valueTupleStamps);
        }
        finally
        {
            if (retainsDraws)
                batch.SequenceValuesByRow = null;
        }
    }

    /// <summary>
    /// The permissions an <c>OUTPUT</c> clause adds to an <c>INSERT</c>'s,
    /// checked as the statement starts: SELECT on the target's columns it
    /// reads through <c>INSERTED</c> — through a synonym on the synonym, and
    /// through a view whose owner differs from its base table's on the base
    /// columns too — then <c>INSERT</c> on an <c>INTO</c> target (probed
    /// 2026-10-25 against SQL Server 2025).
    /// </summary>
    private static void CheckInsertOutputPermissions(BatchContext batch, InsertPlan plan)
    {
        if (plan.Output is not { } output || plan.TargetName is not { } targetName || batch.IsSkipping)
            return;
        var view = plan.DestinationView;
        var target = (SchemaObject?)view ?? plan.DestinationTable;
        // What a CTE or derived table reads was asked for with the write.
        var applies = view?.UnstoredBody is null && PermissionEnforcement.MayRefuse(batch, batch.DatabaseFor(target));
        var chainedView = view is { BaseTable: not null } && plan.JoinViewPlan is null ? view : null;
        if (applies || chainedView is not null)
        {
            var read = view is not null ? new ColumnReadTarget(view) : new ColumnReadTarget(plan.DestinationTable);
            output.NoteTargetReads(read);
            if (applies && PermissionEnforcement.SecurableFor(batch, targetName, target) is Synonym synonym)
            {
                if (read.Ordinals.Count > 0)
                    PermissionEnforcement.CheckSchemaObject(batch, "SELECT", synonym);
            }
            else if (applies)
            {
                PermissionEnforcement.CheckColumns(batch, Permission.Select, read);
            }
            if (chainedView is not null)
                PermissionEnforcement.CheckBrokenChainColumns(batch, Permission.Select, chainedView, read);
        }
        output.CheckIntoTarget(batch);
    }

    /// <summary>
    /// Draws <paramref name="count"/> identity values for an <c>INSERT</c>
    /// whose source failed: real draws each row's value as the row reaches it,
    /// before the row's own values are computed, and a drawn value is never
    /// given back — so the rows the source produced before the failure use one
    /// each, and so does the failing row when its error came from that
    /// computation (see <see cref="SimulatedSqlException.RaisedInRowProjection"/>).
    /// Nothing is drawn for a table without an identity, an identity the
    /// statement supplies, or one an <c>INSTEAD OF</c> trigger stands in for.
    /// </summary>
    private static void UseUpIdentityValues(BatchContext batch, HeapTable table, HeapColumn[] destinationColumns, int count)
    {
        if (count <= 0 || batch.IsSkipping || table.IdentityOrdinal < 0)
            return;
        var identityColumn = table.Columns[table.IdentityOrdinal];
        if (Array.IndexOf(destinationColumns, identityColumn) >= 0 || HasInsteadOfTrigger(batch, table, TriggerActions.Insert))
            return;
        for (var i = 0; i < count; i++)
        {
            try
            {
                _ = GenerateIdentity(identityColumn);
            }
            catch (SimulatedSqlException)
            {
                // An exhausted identity draws nothing more; the source's error stands.
                return;
            }
        }
    }

    /// <summary>
    /// Writes an <c>INSERT</c>'s source rows: the checks real makes once the
    /// source is read, then per row the defaults, identity, computed columns,
    /// constraints and the heap write, then the triggers and <c>OUTPUT</c>.
    /// A source read as the rows are written (<see cref="StreamsInsertSource"/>)
    /// comes as <paramref name="streamedSource"/>, its rows joining
    /// <paramref name="sourceRows"/> one at a time.
    /// </summary>
    private static SimulatedStatementOutcome InsertRows(ParserContext context, InsertPlan plan, List<SqlValue[]> sourceRows, long[]? valueTupleStamps, bool topTaken = false, IEnumerator<SqlValue[]>? streamedSource = null)
    {
        var (destinationTable, destinationView, joinViewPlan, destinationColumns) = (plan.DestinationTable, plan.DestinationView, plan.JoinViewPlan, plan.DestinationColumns);
        var (output, top, valueTuples) = (plan.Output, plan.Top, plan.ValueTuples);
        var identityOrdinal = destinationTable.IdentityOrdinal;
        var identityColumn = identityOrdinal >= 0 ? destinationTable.Columns[identityOrdinal] : null;

        // INSTEAD OF INSERT on the table target replaces the heap-write
        // path entirely: identity allocation is skipped (the column shows
        // the type's typed default in INSERTED — probe-confirmed), CHECK /
        // NOT NULL / key constraints aren't enforced, and AFTER triggers
        // don't run. The trigger body is responsible for any side effects.
        // A view target with an INSTEAD OF trigger of its own is routed through
        // ProcessInsteadOfInsertOnView before ever reaching this method, and
        // one without leaves its base table's to fire.
        // Whether the trigger is enabled, like IDENTITY_INSERT, is read as the
        // statement runs.
        var insteadOfActive = HasInsteadOfTrigger(context.Batch, destinationTable, TriggerActions.Insert);

        // A rowversion / GENERATED ALWAYS column holds a position in the list
        // but accepts only the DEFAULT keyword there. The scan runs after the
        // source is settled so the arity diagnostics — including the SELECT
        // source's own, raised inside ExecuteSelectSource — report first, and
        // ahead of the identity gates below, which is the order real reports a
        // statement offending both (probe-confirmed: naming an identity and a
        // rowversion column together reports Msg 273, not Msg 544).
        ReportingArity(context, () => RejectExplicitAutoGeneratedValues(destinationTable, destinationColumns, valueTuples, context));
        // Ragged tuples defeat the positional arity check above, so Msg 10709
        // is what such a statement finally reports.
        if (valueTuples is not null)
        {
            ReportingArity(context, () => RejectRaggedValueTuples(context, valueTuples));
            RejectUnassignableValues(valueTuples, destinationColumns, context.Batch);
        }

        if (identityColumn is not null)
        {
            var identityListed = destinationColumns.Any(c => ReferenceEquals(c, identityColumn));
            // DEFAULT (per Msg 339's wording, also NULL) as an explicit identity
            // value is rejected before the IDENTITY_INSERT gate — probe-confirmed
            // to fire with IDENTITY_INSERT both ON and OFF.
            if (identityListed && valueTuples is not null && TupleColumnIsDefault(valueTuples, destinationColumns, identityColumn, context.Batch))
                throw SimulatedSqlException.DefaultOrNullNotAllowedForIdentity();
            // IDENTITY_INSERT is session state the statement reads when it
            // runs, so a statement compiled without running checks neither.
            if (!context.Batch.IsSkipping)
                RejectIdentityInsertState(context.Batch, destinationTable, identityListed);
        }

        var givesIdentity = valueTuples is not null && GivesIdentity(context.Batch, plan);
        var computesInTurn = valueTuples is not null && ComputesInTurn(plan.ValueTuples!, context.Simulation, destinationTable, givesIdentity);
        var unifiedTypes = valueTuples is null ? null : UnifyValueRows(valueTuples, sourceRows, context.Batch, computesInTurn, givesIdentity);

        ApplyDmlTopCap(top, sourceRows, context.Batch, capApplied: topTaken);
        // Keep the parsed tuples aligned 1:1 with sourceRows so per-cell DEFAULT
        // lookup by row index stays valid — TOP trims from the tail, matching
        // ApplyDmlTopCap's tail removal on sourceRows. A copy, since the plan
        // owns the parsed list.
        if (valueTuples is not null && valueTuples.Count > sourceRows.Count)
            valueTuples = valueTuples.GetRange(0, sourceRows.Count);

        // Skip mode never writes a row, so none of the per-row work below is
        // reachable behavior either: DEFAULT evaluation, identity / rowversion
        // allocation, computed columns and the NOT NULL / CHECK / key
        // enforcement are all execution. Dropping the rows here is what lets a
        // module body bind at CREATE time — its parameters stand in as typed
        // NULLs, and real resolves a body's names without ever evaluating a
        // row, so `INSERT INTO t (notnull_col) VALUES (@p)` must not report
        // Msg 515 from the bind. The view-insert path returns early on the same
        // gate a few frames up.
        if (context.Batch.IsSkipping)
            sourceRows.Clear();

        Int128? lastIdentityValue = null;
        var outputRows = output is null ? null : new List<byte[]>(sourceRows.Count);
        var hasInsertTriggers = !insteadOfActive && HasAfterTrigger(context.Batch, destinationTable, TriggerActions.Insert);
        var triggerRows = (hasInsertTriggers || insteadOfActive) ? new List<SqlValue[]>(sourceRows.Count) : null;
        // Rows actually written. Equals sourceRows.Count unless an
        // IGNORE_DUP_KEY key dropped a duplicate, which real excludes from
        // rows-affected and @@ROWCOUNT alike (probe-confirmed).
        var insertedCount = 0;
        // An insert is a data access as a read is, which fixes a SNAPSHOT
        // transaction's snapshot (probed 2026-12-26 against SQL Server 2025),
        // but not as the batch compiles, nor in a branch not taken: an upsert's
        // EXISTS under a range lock, ahead of it, may yet wait for the row it
        // finds.
        if (!context.Batch.IsSkipping)
            _ = context.Batch.TakesWriteSnapshot(destinationTable);
        var keyGuard = insteadOfActive || (sourceRows.Count == 0 && streamedSource is null) ? null : BeginUniqueKeyGuard(context.Batch, destinationTable);
        // A streamed row projected under a stamp of its own, as a buffered
        // source's rows streamed one stamp apart are, has its defaults
        // re-enter it (see StampsByRow).
        var streamedStamps = streamedSource is null ? null : new List<long>();
        var stampBeforeSource = context.Batch.CurrentRowStamp;
        // An unlisted column's default that calls a function is worked out
        // once, reading the table as the statement found it, where a DEFAULT
        // written for a listed column reads the rows ahead of its own: a "next
        // number" default gives every row of an INSERT … SELECT the same
        // (probed 2026-12-30 against SQL Server 2025).
        var callsAsDefault = Array.ConvertAll(destinationTable.Columns, static column => column.Default is { } expression && CallsAnyFunction(expression));
        var calledDefaults = Array.IndexOf(callsAsDefault, true) < 0 ? null : new SqlValue?[destinationTable.Columns.Length];
        if (!insteadOfActive)
            IndexUsageAccounting.NoteWrite(context.Batch, destinationTable, WriteKind.Insert, 0);
        // A key referencing the table itself is checked once the rows are in.
        var selfReferencingRows = !insteadOfActive && ReferencesItself(destinationTable) ? new List<SqlValue[]>() : null;
        var drawsIdentity = identityColumn is not null && !insteadOfActive && Array.IndexOf(destinationColumns, identityColumn) < 0;
        // Real's pipeline writes each row as it sends its OUTPUT row, so a
        // statement whose client reads them as they come writes each one as
        // it is read (see SendAsWritten); one a trigger, a view, a key
        // referencing the table itself or an indexed view settles once every
        // row is in writes them all first.
        if (output is not null && triggerRows is null && destinationView is null && joinViewPlan is null && selfReferencingRows is null
            && destinationTable.DependentIndexedViews.IsEmpty && !context.Batch.IsSkipping && WritesAsItSends(context.Batch, output, destinationTable))
        {
            // The rows go out one at a time, each taken as it is written.
            outputRows = [];
            return new SimulatedSqlResultSet(output.Schema, output.ColumnNames, WriteAsSent(context.Batch.SequenceValuesByRow), recordsAffected: 0)
            {
                ColumnNullability = output.Nullability,
                ColumnWireFlags = output.WireFlags,
                ColumnMasks = output.Masks,
                WritesAsItSends = true,
            };
        }
        try
        {
            for (var rowIndex = 0; HaveRow(rowIndex); rowIndex++)
                _ = WriteRow(rowIndex);
        }
        finally
        {
            streamedSource?.Dispose();
        }

        // Whether source row rowIndex is at hand: a streamed source reads its
        // next row here, the row before it written and let go.
        bool HaveRow(int rowIndex)
        {
            if (rowIndex < sourceRows.Count)
                return true;
            if (streamedSource is null)
                return false;
            bool more;
            try
            {
                more = streamedSource.MoveNext();
            }
            catch (SimulatedSqlException failure) when (failure.RaisedInRowProjection)
            {
                // A row failing its projection drew its identity value first,
                // as real's does (see UseUpIdentityValues).
                UseUpIdentityValues(context.Batch, destinationTable, destinationColumns, 1 + (failure.HeldRowsDrawn ?? 0));
                throw;
            }
            if (!more)
            {
                streamedSource.Dispose();
                streamedSource = null;
                return false;
            }
            if (rowIndex > 0)
                sourceRows[rowIndex - 1] = null!;
            sourceRows.Add(streamedSource.Current);
            streamedStamps!.Add(context.Batch.CurrentRowStamp);
            return true;
        }

        // Writes one source row, its OUTPUT row added to outputRows; false
        // when it wrote nothing.
        bool WriteRow(int rowIndex)
        {
            var sourceRow = sourceRows[rowIndex];
            // Per-row evaluation context for the DEFAULT-clause expressions
            // below, so NEXT VALUE FOR in a DEFAULT advances once per row
            // inserted (probe-confirmed against SQL Server 2025).
            // For a VALUES source the row's stamp is *restored* rather than
            // bumped: all references to one sequence within a single row —
            // including a DEFAULT-clause one — must return the same value, so
            // the DEFAULT has to re-enter the stamp its tuple was evaluated
            // under and hit the per-row cache. Bumping here drew a second
            // value instead. SELECT / EXEC sources carry no per-tuple stamp
            // and keep the fresh bump.
            if (valueTupleStamps is not null && rowIndex < valueTupleStamps.Length)
                context.Batch.CurrentRowStamp = valueTupleStamps[rowIndex];
            else if (streamedStamps is not null && streamedStamps[rowIndex] > (rowIndex > 0 ? streamedStamps[rowIndex - 1] : stampBeforeSource))
                context.Batch.CurrentRowStamp = streamedStamps[rowIndex];
            else
                context.Batch.BumpRowStamp();
            var rowValues = new SqlValue[destinationTable.Columns.Length];
            for (var i = 0; i < rowValues.Length; i++)
                rowValues[i] = SqlValue.Null(destinationTable.Columns[i].Type);
            var columnSetOrdinal = Array.FindIndex(destinationColumns, static column => column.IsColumnSet) < 0
                ? -1
                : Array.FindIndex(destinationTable.Columns, static column => column.IsColumnSet);

            // The row draws its identity value ahead of computing its defaults
            // and converting its values, so one that fails either leaves a gap
            // the next row skips (probed 2026-10-01 and 2026-10-04 against SQL
            // Server 2025).
            Int128? drawnIdentity = drawsIdentity ? GenerateIdentity(identityColumn!) : null;

            // Defaults run only for columns not in the destination column list:
            // when an INSERT supplies an explicit value (including explicit
            // NULL), the column's DEFAULT must not fire. This also keeps
            // sequence-advancing defaults (NEWSEQUENTIALID) from being burned
            // on rows that already provide the value.
            for (var i = 0; i < destinationTable.Columns.Length; i++)
            {
                var column = destinationTable.Columns[i];
                if (column.Default is null) continue;
                var drawnBefore = context.Connection.VolatileEvaluations;
                var listed = false;
                for (var j = 0; j < destinationColumns.Length; j++)
                {
                    if (ReferenceEquals(destinationColumns[j], column))
                    {
                        listed = true;
                        break;
                    }
                }
                if (listed) continue;
                var defaultValue = calledDefaults?[i] ?? column.Default.Run(new RuntimeContext(name => throw SimulatedSqlException.InvalidColumnName(name), context.Batch));
                // One given a NEWID() draws again.
                if (calledDefaults is not null && callsAsDefault[i] && context.Connection.VolatileEvaluations == drawnBefore)
                    calledDefaults[i] = defaultValue;
                rowValues[i] = CoerceForInsert(EnforceMaxLength(defaultValue, column, destinationTable, context.Batch), column);
            }

            // A row's cells are taken as the list names their columns, and an
            // IDENT_CURRENT after the identity reads the one it gives; only a
            // lone row's identity comes first wherever it stands (probed
            // 2027-01-01 against SQL Server 2025).
            var identityFirst = givesIdentity && valueTuples!.Count == 1 ? Array.IndexOf(destinationColumns, identityColumn) : 0;
            for (var turn = 0; turn < destinationColumns.Length; turn++)
            {
                var i = turn > identityFirst ? turn : turn == 0 ? identityFirst : turn - 1;
                var targetColumn = destinationColumns[i];
                var ordinal = -1;
                for (var j = 0; j < destinationTable.Columns.Length; j++)
                {
                    if (ReferenceEquals(destinationTable.Columns[j], targetColumn))
                    {
                        ordinal = j;
                        break;
                    }
                }

                // A DEFAULT keyword in this VALUES cell resolves exactly like an
                // omitted column: the column's DEFAULT constraint value, or NULL
                // when it has none (a NOT NULL no-default column then trips the
                // NULL check below with Msg 515). Identity + DEFAULT was already
                // rejected upstream with Msg 339, so it never reaches here.
                if (valueTuples is not null && i < valueTuples[rowIndex].Length && valueTuples[rowIndex][i] is Parser.Expressions.DefaultValueExpression)
                {
                    rowValues[ordinal] = targetColumn.Default is { } columnDefault
                        ? CoerceForInsert(EnforceMaxLength(columnDefault.Run(new RuntimeContext(name => throw SimulatedSqlException.InvalidColumnName(name), context.Batch)), targetColumn, destinationTable, context.Batch), targetColumn)
                        : SqlValue.Null(targetColumn.Type);
                    RefuseListedNull(rowValues[ordinal], targetColumn, destinationTable, plan.Verb, insteadOfActive);
                    continue;
                }

                var source = sourceRow[i];
                if (computesInTurn && ReadsInTurn(valueTuples![rowIndex][i], first: rowIndex == 0, givesIdentity))
                {
                    source = valueTuples[rowIndex][i].Run(new RuntimeContext(name => throw SimulatedSqlException.UnboundColumnReference(name), context.Batch));
                    if (unifiedTypes?[i] is { } unified && !source.Type.Equals(unified))
                        source = source.CoerceTo(unified);
                }
                source = EnforceMaxLength(source, targetColumn, destinationTable, context.Batch);
                SqlValue coerced;
                try
                {
                    coerced = CoerceForWrite(source, targetColumn, context.Batch);
                }
                catch (SimulatedSqlException failure) when (valueTuples is not null && i < valueTuples[rowIndex].Length
                    && ConstantFolding.FoldsClrParseFailure(failure, valueTuples[rowIndex][i], context.Batch))
                {
                    throw SimulatedSqlException.ClrTypeParseFoldedAtCompile(failure);
                }
                if (valueTuples is not null && targetColumn.Type is SqlVariantSqlType && source.Type is DecimalSqlType)
                    coerced = SqlValue.NameVariantBase(source, coerced, ValuesColumnReportsNumeric(valueTuples, i, context.Batch));
                rowValues[ordinal] = coerced;
                RefuseListedNull(coerced, targetColumn, destinationTable, plan.Verb, insteadOfActive);

                if (ReferenceEquals(targetColumn, identityColumn))
                {
                    if (coerced.IsNull)
                        throw SimulatedSqlException.CannotInsertNull(targetColumn.Name, QualifyForNullMessage(destinationTable), "INSERT");
                    var explicitValue = IdentityState.FromSqlValue(coerced);
                    identityColumn.Identity!.ObserveExplicit(explicitValue);
                    lastIdentityValue = explicitValue;
                }
            }

            // A value written to the sparse column set lands in its sparse columns.
            if (columnSetOrdinal >= 0)
                Parser.Expressions.ColumnSetValue.Write(destinationTable, destinationTable.Columns[columnSetOrdinal], rowValues, rowValues[columnSetOrdinal]);

            if (identityColumn is not null && !destinationColumns.Any(c => ReferenceEquals(c, identityColumn)))
            {
                if (insteadOfActive)
                {
                    // Probe-confirmed: INSTEAD OF INSERT doesn't allocate
                    // identity values — INSERTED's identity column shows
                    // the type's typed default (0 for int family) rather
                    // than the next sequential value. Identity columns
                    // are restricted to the integer family + decimal/numeric
                    // (Msg 11702 enforces this at CREATE TABLE).
                    rowValues[identityOrdinal] = CoerceForIdentity(0L, identityColumn);
                }
                else
                {
                    var generated = drawnIdentity!.Value;
                    rowValues[identityOrdinal] = CoerceForIdentity(generated, identityColumn);
                    lastIdentityValue = generated;
                }
            }

            if (destinationTable.GraphKind != GraphTableKind.None)
                SettleGraphColumns(destinationTable, rowValues, destinationColumns, context.Batch);

            // Auto-generate rowversion for every row in a table that has one.
            for (var i = 0; i < destinationTable.Columns.Length; i++)
            {
                if (destinationTable.Columns[i].Type == SqlType.RowVersion)
                    rowValues[i] = SqlValue.FromRowVersion(context.Batch.DatabaseFor(destinationTable).AllocateRowVersion());
            }

            StampInsertedPeriod(destinationTable, rowValues, context.Batch);

            // Evaluate computed columns now — both persisted (whose result
            // gets stored) and non-persisted (whose result OUTPUT may reference
            // and which the row's full SqlValue array needs filled). Refs in
            // the expression bind only to stored columns thanks to Msg 1759
            // at CREATE TABLE. INSTEAD OF mode still evaluates computed
            // columns so INSERTED carries the would-be values (probe-
            // confirmed: c AS v * 2 appears in INSERTED with the computed
            // result, not NULL).
            EvaluateComputedColumns(destinationTable, rowValues, context.Batch);
            SqlValue[]? storedValues = null;
            if (!insteadOfActive)
            {
                try
                {
                    EnforceNotNull(destinationTable, rowValues, plan.Verb);
                }
                catch (SimulatedSqlException)
                {
                    // A nonclustered IGNORE_DUP_KEY key drops a duplicate
                    // before anything of the row is judged, a NULL in a NOT
                    // NULL column included, where a clustered one comes after
                    // it (probed 2026-12-30 against SQL Server 2025).
                    if (!context.Batch.IsSkipping && IsDroppedAsDuplicate(destinationTable, rowValues, context.Batch))
                        return false;
                    throw;
                }
                // Real meets a row's duplicate key as the row reaches the
                // index, ahead of its CHECKs, so a row breaking both reports
                // the key, and an IGNORE_DUP_KEY key drops it unjudged (probed
                // 2026-10-07 and 2026-10-25 against SQL Server 2025).
                if (!context.Batch.IsSkipping)
                {
                    storedValues = ProjectStoredValues(destinationTable, rowValues);
                    if (keyGuard?.Restart() == true)
                        ForgetComputedKeySets(context.Batch, destinationTable);
                    // A duplicate against an IGNORE_DUP_KEY key drops this row and
                    // the statement carries on: no heap write, no OUTPUT row, no
                    // trigger row, and it doesn't count toward rows-affected.
                    // Real does emit the identity value it burned on the way (the
                    // sequence is consumed whether or not the row lands), which is
                    // why lastIdentityValue is already assigned above.
                    if (EnforceRowKeys(destinationTable, rowValues, storedValues, context.Batch) == RowKeyVerdict.SkipDuplicate)
                        return false;
                }
                EnforceCheckConstraints(destinationTable, rowValues, context.Batch, plan.Verb, deferFunctionChecks: true);
                if (!context.Batch.IsSkipping)
                    RowSecurity.EnforceBlock(context.Batch, destinationTable, BlockOperation.AfterInsert, rowValues);
            }

            // WITH CHECK OPTION: the post-row-construction row must satisfy
            // every CHECK OPTION-bearing WHERE up the view chain. Fires
            // before the heap write so a violating INSERT leaves the heap
            // unchanged (matches SQL Server's "the statement has been
            // terminated" semantic on Msg 550).
            if (!insteadOfActive && (joinViewPlan?.CheckOption ?? destinationView?.CheckOptionCheck) is { } checkOption && !checkOption(rowValues, context.Batch))
                throw SimulatedSqlException.ViewCheckOptionViolation();

            if (!context.Batch.IsSkipping)
            {
                if (storedValues is not null)
                {
                    destinationTable.OwningDatabase?.RejectWriteWhenReadOnly();
                    var image = RowEncoder.EncodeRow(destinationTable.StoredColumns, storedValues, destinationTable.Heap);
                    // The key-range probe runs before the heap write, not after:
                    // a wait on a SERIALIZABLE reader's range can last until
                    // that reader commits, and a row already in the heap with
                    // no row-X on it yet would be visible to a READ COMMITTED
                    // reader for the whole wait.
                    if (!InsertCheckedRow(context.Batch, destinationTable, rowValues, storedValues, image, destinationTable.IsTableVariable ? context.Batch.CurrentTableVarUndoLog : context.Batch.CurrentUndoLog, keyGuard))
                        return false;
                    EnforceOutgoingForeignKeys(destinationTable, [rowValues], context, plan.Verb, selfReferencing: selfReferencingRows is null ? null : false);
                    EnforceEdgeConstraints(destinationTable, rowValues, context, plan.Verb);
                    EnforceLandedRowChecks(destinationTable, rowValues, context.Batch, plan.Verb);
                    context.Connection.StatementIo?.CountWrite(destinationTable);
                    destinationTable.ChangeTracking?.RecordRow(context.Batch, destinationTable, rowValues, Storage.ChangeTrackingOperation.Insert);
                    ChangeDataCapture.Insert(context.Batch, destinationTable, rowValues);
                    selfReferencingRows?.Add(rowValues);
                }

                if (output is { } o)
                {
                    var projectedBytes = o.ProjectRow(context.Batch, insertedValues: rowValues, deletedValues: null);
                    if (projectedBytes is not null)
                        outputRows!.Add(projectedBytes);
                }

                triggerRows?.Add((SqlValue[])rowValues.Clone());
                insertedCount++;
                return true;
            }
            return false;
        }

        // The OUTPUT rows as the client reads them, each row written as it is
        // read, under the sequence values its tuple drew.
        IEnumerable<byte[]> WriteAsSent(Dictionary<(Sequence Sequence, long Stamp), SqlValue>? sequenceValues)
        {
            using var reading = streamedSource;
            for (var rowIndex = 0; HaveRow(rowIndex); rowIndex++)
            {
                var savedSequenceValues = context.Batch.SequenceValuesByRow;
                context.Batch.SequenceValuesByRow = sequenceValues;
                try
                {
                    _ = WriteRow(rowIndex);
                }
                finally
                {
                    context.Batch.SequenceValuesByRow = savedSequenceValues;
                }
                if (outputRows!.Count == 0)
                    continue;
                var row = outputRows[0];
                outputRows.Clear();
                yield return row;
            }
            context.Connection.SettleInsertIdentity(identityColumn is not null, insertedCount > 0 ? lastIdentityValue : null);
        }

        if (selfReferencingRows is { Count: > 0 })
            EnforceOutgoingForeignKeys(destinationTable, selfReferencingRows, context, plan.Verb, selfReferencing: true);

        // Not in skip mode, so an un-taken IF branch's INSERT doesn't perturb
        // the session's identity history.
        if (!context.Batch.IsSkipping)
            context.Connection.SettleInsertIdentity(identityColumn is not null && !insteadOfActive, insertedCount > 0 ? lastIdentityValue : null);

        // Trigger fire: INSTEAD OF replaces the would-be DML; AFTER fires
        // post-heap-write. Bodies throwing propagate up; the parent
        // statement's undo log unwinds the heap inserts. An INSERT … SELECT
        // producing no rows still fires, with an empty INSERTED.
        if (triggerRows is not null && !context.Batch.IsSkipping)
        {
            context.Connection.LastStatementRowCount = triggerRows.Count;
            if (insteadOfActive)
            {
                _ = context.Batch.Connection.Simulation.TryFireInsteadOfTrigger(
                    context.Batch, destinationTable, TriggerActions.Insert,
                    destinationTable.Columns, insertedRows: triggerRows, deletedRows: null,
                    affectedRowCount: triggerRows.Count);
            }
            else
            {
                context.Batch.Connection.Simulation.FireTriggers(
                    context.Batch, destinationTable, TriggerActions.Insert,
                    insertedRows: triggerRows, deletedRows: null,
                    affectedRowCount: triggerRows.Count);
            }
        }

        SettleNestedWrite(context.Batch, insertedCount, draws: identityColumn is not null);

        // OUTPUT INTO @t directs rows to the target only — no result set
        // surfaces to the client (probe-confirmed). When the OUTPUT clause
        // has no target, the projected rows flow back as a result set.
        return output is { HasTarget: false } o2
            ? new SimulatedSqlResultSet(o2.Schema, o2.ColumnNames, outputRows!, insertedCount) { ColumnNullability = o2.Nullability, ColumnMasks = o2.Masks, ColumnWireFlags = o2.WireFlags }
            : new SimulatedNonQuery(insertedCount);
    }

    /// <summary>
    /// Fills the period columns of a row an INSERT or a MERGE's insert lands:
    /// ROW START the write's system time (<see cref="BatchContext.SystemTimeUtc"/>),
    /// ROW END max <c>datetime2</c>.
    /// Gated on the columns' GENERATED ALWAYS markers rather than the
    /// SYSTEM_VERSIONING link, because those markers outlive
    /// <c>SET (SYSTEM_VERSIONING = OFF)</c> and real keeps populating through
    /// them (probed 2026-05-13 against SQL Server 2025); a former history
    /// sibling has its markers stripped and so is skipped.
    /// </summary>
    private static void StampInsertedPeriod(HeapTable table, SqlValue[] rowValues, BatchContext batch)
    {
        if (table.HasLedgerColumns())
            StampLedgerStart(table, rowValues, batch, reserveEnd: false);
        if (table.PeriodColumns is { } pc && table.Columns[pc.StartOrdinal].GeneratedAs != GeneratedAlwaysAsRow.None)
        {
            rowValues[pc.StartOrdinal] = SqlValue.FromDateTime2(table.Columns[pc.StartOrdinal].Type, batch.SystemTimeUtc);
            rowValues[pc.EndOrdinal] = SqlValue.FromDateTime2(table.Columns[pc.EndOrdinal].Type, DateTime.MaxValue);
        }
    }

    /// <summary>
    /// Fills the columns a rewritten row takes from the write rather than from
    /// its SET list, once the set columns hold their new values: each
    /// rowversion column's next value, the ROW START, then the computed
    /// columns, which may read either. Shared by every write that rewrites a
    /// row — an UPDATE, a MERGE's update through a table or a join view, a
    /// foreign key's cascade — so none of them misses one.
    /// </summary>
    /// <remarks>
    /// ROW START advances to the write's system time while ROW END stays at
    /// max, the row being still current. It is gated like
    /// <see cref="StampInsertedPeriod"/> on the GENERATED ALWAYS markers, so a
    /// table with versioning switched OFF still advances (probed 2026-10-02
    /// against SQL Server 2025, UPDATE and MERGE alike; 2026-10-04 for a
    /// cascade, which bumps the child's rowversion too).
    /// </remarks>
    private static void StampUpdatedRow(HeapTable table, SqlValue[] newValues, BatchContext batch)
    {
        for (var i = 0; i < table.Columns.Length; i++)
        {
            if (table.Columns[i].Type == SqlType.RowVersion)
                newValues[i] = SqlValue.FromRowVersion(batch.DatabaseFor(table).AllocateRowVersion());
        }
        if (table.PeriodColumns is { } pc && table.Columns[pc.StartOrdinal].GeneratedAs != GeneratedAlwaysAsRow.None)
            newValues[pc.StartOrdinal] = SqlValue.FromDateTime2(table.Columns[pc.StartOrdinal].Type, batch.SystemTimeUtc);
        if (table.HasLedgerColumns())
            StampLedgerStart(table, newValues, batch, reserveEnd: table.SystemVersioning is not null);
        EvaluateComputedColumns(table, newValues, batch);
    }

    /// <summary>
    /// Fills a written row's <c>TRANSACTION_ID START</c> and
    /// <c>SEQUENCE_NUMBER START</c> columns with the operation's stamp. A
    /// rewritten row of a system-versioned table takes the next number and
    /// leaves the one after it to the version it replaces, whose <c>END</c>
    /// columns <see cref="StampLedgerEnd"/> fills — so an UPDATE of two rows
    /// numbers them new, old, new, old — where a table keeping no history
    /// numbers only the new version, and none of its deletes (probed
    /// 2026-10-06 against SQL Server 2025).
    /// </summary>
    private static void StampLedgerStart(HeapTable table, SqlValue[] values, BatchContext batch, bool reserveEnd)
    {
        var (transactionId, sequence) = batch.NextLedgerStamp();
        if (reserveEnd)
            _ = batch.NextLedgerStamp();
        for (var i = 0; i < table.Columns.Length; i++)
        {
            switch (table.Columns[i].GeneratedAs)
            {
                case GeneratedAlwaysAsRow.TransactionIdStart:
                    values[i] = SqlValue.FromInt64(transactionId);
                    break;
                case GeneratedAlwaysAsRow.SequenceNumberStart:
                    values[i] = SqlValue.FromInt64(sequence);
                    break;
            }
        }
    }

    /// <summary>
    /// Fills the <c>TRANSACTION_ID END</c> and <c>SEQUENCE_NUMBER END</c>
    /// columns of <paramref name="historyRow"/>, a version of
    /// <paramref name="parent"/> leaving it: the number its replacement
    /// reserved when <paramref name="replacement"/> holds one, else the next.
    /// </summary>
    private static void StampLedgerEnd(HeapTable parent, SqlValue[] historyRow, SqlValue[]? replacement, BatchContext batch)
    {
        var startOrdinal = Array.FindIndex(parent.Columns, static column => column.GeneratedAs == GeneratedAlwaysAsRow.SequenceNumberStart);
        var sequence = replacement is not null && startOrdinal >= 0 && replacement[startOrdinal] is { IsNull: false } replacementStart
            ? replacementStart.AsInt64 + 1
            : batch.NextLedgerStamp().Sequence;
        var transactionId = batch.CurrentTransactionId();
        for (var i = 0; i < parent.Columns.Length; i++)
        {
            switch (parent.Columns[i].GeneratedAs)
            {
                case GeneratedAlwaysAsRow.TransactionIdEnd:
                    historyRow[i] = SqlValue.FromInt64(transactionId);
                    break;
                case GeneratedAlwaysAsRow.SequenceNumberEnd:
                    historyRow[i] = SqlValue.FromInt64(sequence);
                    break;
            }
        }
    }

    /// <summary>
    /// The columns an INSERT without a column list fills, in order: every
    /// <see cref="IsImplicitInsertColumn"/> one, a sparse column set taking its
    /// sparse columns' place (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    private static HeapColumn[] ImplicitInsertColumns(HeapTable table)
    {
        var hasColumnSet = table.ColumnSet is not null;
        return Array.FindAll(table.Columns, column => column.IsColumnSet || (IsImplicitInsertColumn(column) && !(hasColumnSet && column.IsSparse)));
    }

    /// <summary>
    /// Msg 515 for a listed column's NULL, raised as its value is written: real
    /// checks each listed column's length and nullability in the column list's
    /// order, then the unlisted ones, so <c>INSERT t (v, s) VALUES (NULL,
    /// 'toolong')</c> is Msg 515 where <c>(s, v)</c> is Msg 2628 (probed
    /// 2026-10-19 against SQL Server 2025). An identity column refuses its own,
    /// and a graph, column-set, rowversion or period column is settled after
    /// the list, as every column is where a key may drop the row first
    /// (<see cref="IsDroppedAsDuplicate"/>).
    /// </summary>
    private static void RefuseListedNull(SqlValue value, HeapColumn column, HeapTable table, string verb, bool insteadOf)
    {
        if (value.IsNull && !column.Nullable && !insteadOf && column.Identity is null && column.GraphKind == GraphColumnKind.None && !column.IsColumnSet
            && column.Type != SqlType.RowVersion && column.GeneratedAs == GeneratedAlwaysAsRow.None
            && !DropsAnyDuplicate(table))
        {
            throw SimulatedSqlException.CannotInsertNull(column.Name, QualifyForNullMessage(table), verb);
        }
    }

    /// <summary>
    /// Whether an INSERT without a column list fills <paramref name="column"/>:
    /// every column but the identity and the computed ones — and on an edge
    /// table the <c>$from_id</c> / <c>$to_id</c> pseudo-columns, which lead the
    /// list, while a graph table's other internal columns stay out (probed
    /// 2026-09-27 against SQL Server 2025).
    /// </summary>
    private static bool IsImplicitInsertColumn(HeapColumn column) => column.GraphKind switch
    {
        // A HIDDEN period column drops out of the positional list as well
        // (probed 2026-10-04 against SQL Server 2025).
        GraphColumnKind.None => column.Identity is null && column.Computed is null && !column.IsHidden,
        GraphColumnKind.FromIdComputed or GraphColumnKind.ToIdComputed => true,
        _ => false,
    };

    /// <summary>
    /// <b>Msg 11731</b> — a multi-row <c>VALUES</c> constructor may not
    /// reference a sequence that one of the target's unlisted columns also
    /// defaults from, because the row's single sequence value would have to
    /// serve both and real declines to define that for a row constructor.
    /// The <em>single-row</em> form is legal and shares one value across both
    /// references (probe-confirmed) — hence the row-count gate.
    /// <para>The DEFAULT side is matched by peeling parens / casts to a bare
    /// <c>NEXT VALUE FOR</c>, which is the shape a sequence default takes in
    /// practice; a sequence buried in a larger default expression
    /// (<c>NEXT VALUE FOR s + 1</c>) isn't detected.</para>
    /// </summary>
    private static void RejectSequenceDefaultOutsideColumnList(
        List<Expression[]> valueTuples,
        List<Schemas.Sequence> tupleSequences,
        HeapTable? destinationTable,
        HeapColumn[] destinationColumns)
    {
        if (valueTuples.Count < 2 || tupleSequences.Count == 0 || destinationTable is null)
            return;

        foreach (var column in destinationTable.Columns)
        {
            if (column.Default is not { } defaultExpression || DefaultSequenceOf(defaultExpression) is not { } sequence)
                continue;
            if (!tupleSequences.Contains(sequence))
                continue;
            var listed = false;
            foreach (var destination in destinationColumns)
            {
                if (ReferenceEquals(destination, column))
                {
                    listed = true;
                    break;
                }
            }
            if (!listed)
                throw SimulatedSqlException.SequenceDefaultColumnMustBeListed();
        }
    }

    /// <summary>
    /// Refuses, under <c>SET ROWCOUNT</c>, an INSERT that fills a column from a
    /// default drawing from a sequence, as one that draws itself is (Msg
    /// 11739, probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    private static void RejectSequenceDefaultUnderRowCount(ParserContext context, HeapTable? table, HeapColumn[] destinationColumns, List<Expression[]>? valueTuples)
    {
        if (table is null || context.Connection.RowCountLimit == 0)
            return;
        foreach (var column in table.Columns)
        {
            if (column.Default is null || DefaultSequenceOf(column.Default) is null)
                continue;
            var listed = Array.IndexOf(destinationColumns, column);
            if (listed < 0 || valueTuples?.Exists(tuple => tuple.Length > listed && tuple[listed] is Parser.Expressions.DefaultValueExpression) == true)
                throw SimulatedSqlException.NextValueForNotAllowedWithRowLimit();
        }
    }

    /// <summary>
    /// Peels parenthesization / pure conversions off a DEFAULT expression and
    /// returns the sequence it advances, or null when it isn't a bare
    /// <c>NEXT VALUE FOR</c>.
    /// </summary>
    private static Schemas.Sequence? DefaultSequenceOf(Expression defaultExpression)
    {
        var peeled = defaultExpression;
        while (peeled.PureConversionOperand is { } inner)
            peeled = inner;
        return (peeled as Parser.Expressions.NextValueFor)?.Sequence;
    }

    /// <summary>
    /// An <c>INSERT … VALUES</c> list is capped at 1000 rows (Msg 10738, while
    /// compiling); a <c>VALUES</c> table constructor in FROM, including one an
    /// <c>INSERT … SELECT</c> reads, is not (probe-confirmed against SQL
    /// Server 2025).
    /// </summary>
    private static void RejectTooManyValueRows(List<Expression[]> tuples)
    {
        if (tuples.Count > 1000)
            throw SimulatedSqlException.TooManyInsertRowValues();
    }

    /// <summary>
    /// Parses <c>VALUES</c> tuples, measures them against
    /// <paramref name="destinationColumns"/> (Msg 109 / 110 / 213, then
    /// Msg 10709 for ragged tuples) and evaluates them. Used by the
    /// INSTEAD OF INSERT path, whose destination is a view projection:
    /// <paramref name="identityOwner"/> names it when a surplus value would be
    /// its identity column's.
    /// </summary>
    private static List<SqlValue[]> EvaluateArityCheckedTuples(ParserContext context, HeapColumn[] destinationColumns, bool hasExplicitColumnList, string? identityOwner)
    {
        // A DEFAULT reads as NULL in what the trigger is handed (probed
        // 2026-12-29 against SQL Server 2025).
        var tuples = ParseValuesTuples(context, allowDefault: true);
        RejectTooManyValueRows(tuples);
        RejectValuesArityMismatch(tuples, destinationColumns, hasExplicitColumnList, identityOwner);
        RejectRaggedValueTuples(context, tuples);
        for (var i = 0; i < destinationColumns.Length; i++)
        {
            if (destinationColumns[i].Type == SqlType.RowVersion && tuples.Exists(tuple => tuple[i] is not Parser.Expressions.DefaultValueExpression && !IsConstantNull(tuple[i], context.Batch)))
                throw SimulatedSqlException.CannotInsertExplicitTimestamp();
        }
        RejectUnassignableValues(tuples, destinationColumns, context.Batch);
        Selection.ParseOptionalDmlOptionClause(context);
        // Only bound where nothing runs: a NEXT VALUE FOR draws as it's read.
        return context.Batch.IsSkipping ? [] : EvaluateParsedTuples(tuples, context.Batch, out _);
    }

    /// <summary>
    /// Whether each later row of <paramref name="tuples"/> reads its data with
    /// the rows ahead of it in, so that <c>VALUES (dbo.next_no()),
    /// (dbo.next_no())</c> counts up: a list calling a function that reads and
    /// that real doesn't inline, with no subquery in it and no function inlined
    /// as one, either of which has real compute the whole list first
    /// (probed 2026-12-31 against SQL Server 2025). So has a nonclustered
    /// <c>IGNORE_DUP_KEY</c> index, whose duplicates real drops ahead of the
    /// write. Under <c>IDENTITY_INSERT</c> (<paramref name="givesIdentity"/>) an
    /// <c>IDENT_CURRENT</c> reads so too, which is how Rails numbers the rows of
    /// its fixtures, where over values the table generates every row reads the
    /// one before the statement (probed 2027-01-01).
    /// </summary>
    private static bool ComputesInTurn(List<Expression[]> tuples, Simulation simulation, HeapTable target, bool givesIdentity)
    {
        if ((tuples.Count < 2 && !givesIdentity) || simulation.DeclaresDataMasks
            || target.KeyConstraints.Exists(static key => key is { IgnoreDupKey: true, IsClustered: false })
            || target.Indexes.Exists(static index => index is { IgnoreDupKey: true, IsClustered: false }))
        {
            return false;
        }
        var state = (Reads: false, Whole: false, GivesIdentity: givesIdentity);
        foreach (var tuple in tuples)
        {
            foreach (var cell in tuple)
            {
                if (cell is Parser.Expressions.Value or Parser.Expressions.VariableReference or Parser.Expressions.DefaultValueExpression)
                    continue;
                cell.Walk(ref state, static (node, shape, ref state) =>
                {
                    state.Whole |= shape.Locals.Exists(static local => local is Selection);
                    state.Reads |= state.GivesIdentity && node is Parser.Expressions.IdentCurrent;
                    if (node is Parser.Expressions.UserFunctionCall { Function: var called } call)
                    {
                        if (call.RunsUninlined)
                            state.Reads |= Schemas.SchemaBinding.MayReadData(called);
                        else
                            state.Whole |= Schemas.SchemaBinding.InlinesAsAQuery(called);
                    }
                    return !state.Whole;
                });
                if (state.Whole)
                    return false;
            }
        }
        return state.Reads;
    }

    // Whether a cell of a list that computes in turn is one that reads: of the
    // first row, only what its own identity is for.
    private static bool ReadsInTurn(Expression cell, bool first, bool givesIdentity)
    {
        if ((first && !givesIdentity) || cell is Parser.Expressions.Value or Parser.Expressions.VariableReference)
            return false;
        var state = (Reads: false, First: first, GivesIdentity: givesIdentity);
        cell.Walk(ref state, static (node, _, ref state) =>
            !(state.Reads |= (state.GivesIdentity && node is Parser.Expressions.IdentCurrent)
                || (!state.First && node is Parser.Expressions.UserFunctionCall { Function: var called } && Schemas.SchemaBinding.MayReadData(called))));
        return state.Reads;
    }

    /// <summary>Whether an <c>INSERT</c> gives its table's identity under <c>IDENTITY_INSERT</c> (<see cref="ExplicitIdentityOrdinal"/>).</summary>
    private static bool GivesIdentity(BatchContext batch, InsertPlan plan) => ExplicitIdentityOrdinal(batch, plan.DestinationTable, plan.DestinationColumns) >= 0;

    /// <summary>
    /// Evaluates already-parsed <c>VALUES</c> tuples to <see cref="SqlValue"/>
    /// rows. A <see cref="Parser.Expressions.DefaultValueExpression"/> cell (a
    /// <c>DEFAULT</c> keyword, only produced when <c>ParseValuesTuples</c> is
    /// called with <c>allowDefault: true</c>) carries no value of its own; it
    /// gets a throwaway NULL placeholder here — the INSERT row encoder detects
    /// the sentinel by position and resolves it against the target column's
    /// default before this placeholder is ever read.
    /// The rows land in <paramref name="rows"/> when given, so a caller sees
    /// those computed ahead of a failing one. <paramref name="inTurn"/> leaves
    /// a later row's reading cell for the row's own write
    /// (<see cref="ComputesInTurn"/>).
    /// </summary>
    private static List<SqlValue[]> EvaluateParsedTuples(List<Expression[]> tuples, BatchContext batch, out long[] tupleStamps, List<SqlValue[]>? rows = null, bool inTurn = false, bool givesIdentity = false)
    {
        var runtime = new RuntimeContext(name => throw SimulatedSqlException.UnboundColumnReference(name), batch);
        rows ??= new List<SqlValue[]>(tuples.Count);
        tupleStamps = new long[tuples.Count];
        var tupleIndex = 0;
        var declaresMasks = batch.Connection.Simulation.DeclaresDataMasks;
        foreach (var tuple in tuples)
        {
            // Per-row stamp bump so NEXT VALUE FOR advances on the next
            // tuple (and dedupes across multiple NEXT VALUE FOR instances
            // within one tuple). See BatchContext.CurrentRowStamp.
            // The stamp is recorded so the row-encode loop can re-enter this
            // row's evaluation context rather than starting a new one — a
            // DEFAULT-clause NEXT VALUE FOR has to return the *same* value the
            // tuple's own reference did (probe-confirmed).
            batch.BumpRowStamp();
            tupleStamps[tupleIndex++] = batch.CurrentRowStamp;
            var values = new SqlValue[tuple.Length];
            for (var i = 0; i < tuple.Length; i++)
            {
                try
                {
                    values[i] = tuple[i] is Parser.Expressions.DefaultValueExpression || (inTurn && ReadsInTurn(tuple[i], first: rows.Count == 0, givesIdentity))
                        ? SqlValue.Null(SqlType.Int32)
                        : tuple[i].Run(runtime);
                }
                catch (SimulatedSqlException failure) when (ConstantFolding.FoldsClrParseFailure(failure, tuple[i], batch))
                {
                    throw SimulatedSqlException.ClrTypeParseFoldedAtCompile(failure);
                }
                // A subquery reading a masked column inserts default() of the
                // value's type, whatever the column's own function (probed
                // 2026-09-27 against SQL Server 2025: a masked email column
                // inserts xxxx); a VALUES tuple has no other way to reach one.
                if (declaresMasks
                    && !values[i].IsNull
                    && DataMask.Of(tuple[i], static _ => null, typeOf: null) is { } mask
                    && DataMasking.Applies(batch, mask))
                {
                    values[i] = DataMasking.ForStorage(MaskingFunction.Default.Apply(values[i], values[i].Type));
                }
            }
            rows.Add(values);
        }
        return rows;
    }

    /// <summary>
    /// Runs a <c>VALUES</c> arity check — or the scan for an explicit value in
    /// an engine-written column, which real reports among them — recording
    /// its refusal, while a statement is read for its whole bind error report,
    /// rather than throwing: real reports it after every unbindable name, the
    /// column list's and the values' alike (probed 2026-09-27: `INSERT t (a,
    /// x1) VALUES (1, 2, 3)` is Msg 207 then Msg 110, and a ragged list's
    /// names come ahead of its Msg 10709).
    /// </summary>
    private static void ReportingArity(ParserContext context, Action check)
    {
        try
        {
            check();
        }
        catch (SimulatedSqlException arity) when (context.Batch.BindErrors is { } report && (context.Token is null || report.Covers(context.Token)))
        {
            // At the statement's line, which the cursor is past by now, save a
            // ragged list's, which is where the cursor is (probed 2026-12-29).
            var statementAt = arity.Number == 10709 ? (int?)null : context.Batch.CurrentStatement.StartIndex;
            if (statementAt is null || !report.RecordInStatementClause(arity, BindClause.InsertArity, statementAt))
                report.Record(arity, context.Token?.StartIndex ?? (report.Command.Length - 1), BindClause.InsertArity);
        }
    }

    /// <summary>
    /// Validates an <c>INSERT … VALUES</c> tuple width against the destination
    /// column list. Real SQL Server settles this while compiling the statement,
    /// so it fires from an untaken <c>IF</c> branch and aborts a
    /// <c>CREATE PROCEDURE</c> whose body carries it (probe-confirmed) — which
    /// is why the check reads the parsed tuples rather than the evaluated rows
    /// and runs regardless of <c>IsSkipping</c>.
    /// </summary>
    /// <remarks>
    /// Which error depends on whether the statement wrote its own column list:
    /// <list type="bullet">
    /// <item>explicit list — <strong>Msg 110</strong> when the tuple is wider
    /// than the list, <strong>Msg 109</strong> when it is narrower;</item>
    /// <item>implicit list — <strong>Msg 213</strong>, except that a surplus
    /// value against a table carrying an identity column reports
    /// <strong>Msg 8101</strong> instead, real reading the extra value as an
    /// attempt to supply the identity (probe-confirmed for any surplus, not
    /// merely one).</item>
    /// </list>
    /// Ragged tuples carry no single width to measure, so they skip this check
    /// and fall to Msg 10709 in <see cref="RejectRaggedValueTuples"/>.
    /// </remarks>
    private static void RejectValuesArityMismatch(
        List<Expression[]> valueTuples,
        HeapColumn[] destinationColumns,
        bool hasExplicitColumnList,
        string? identityOwner)
    {
        var arity = valueTuples[0].Length;
        for (var i = 1; i < valueTuples.Count; i++)
        {
            if (valueTuples[i].Length != arity)
                return;
        }

        if (arity == destinationColumns.Length)
            return;
        if (hasExplicitColumnList)
        {
            throw arity > destinationColumns.Length
                ? SimulatedSqlException.FewerInsertColumnsThanValues()
                : SimulatedSqlException.MoreInsertColumnsThanValues();
        }
        throw arity > destinationColumns.Length && identityOwner is not null
            ? SimulatedSqlException.ExplicitIdentityNeedsColumnList(identityOwner)
            : SimulatedSqlException.ColumnCountDoesNotMatchTableDefinition();
    }

    /// <summary>
    /// The rows of an <c>INSERT … VALUES</c> unify per column as a
    /// <c>UNION ALL</c>'s branches do before anything is written, so two
    /// <c>COLLATE</c> clauses that disagree in one column are <b>Msg 468</b>
    /// naming that operation, the later row's collation first (probed
    /// 2026-10-02 against SQL Server 2025).
    /// </summary>
    private static void RejectConflictingExplicitCollations(List<Expression[]> valueTuples)
    {
        if (valueTuples.Count < 2)
            return;
        for (var c = 0; c < valueTuples[0].Length; c++)
        {
            string? first = null;
            foreach (var tuple in valueTuples)
            {
                var name = c < tuple.Length && tuple[c] is Parser.Expressions.CollateExpression collate ? collate.ResolvedCollation.Name : null;
                if (name is null)
                    continue;
                first ??= name;
                if (!string.Equals(first, name, StringComparison.OrdinalIgnoreCase))
                    throw SimulatedSqlException.CollationConflict(name, first, "UNION ALL");
            }
        }
    }

    /// <summary>
    /// Mimics <strong>Msg 10709</strong>: the tuples of one <c>VALUES</c>
    /// constructor must all be the same width.
    /// </summary>
    private static void RejectRaggedValueTuples(ParserContext context, List<Expression[]> valueTuples)
    {
        var arity = valueTuples[0].Length;
        for (var i = 1; i < valueTuples.Count; i++)
        {
            if (valueTuples[i].Length != arity)
            {
                // At what follows the list, or its last row (probed 2026-12-29
                // against SQL Server 2025).
                var ragged = SimulatedSqlException.TableValueConstructorRowArityMismatch();
                throw (context.Token ?? context.LastToken) is { } follows ? ragged.PinLine(follows.LineNumber + context.Batch.LineOffset) : ragged;
            }
        }
    }

    /// <summary>
    /// Refuses a column list that names <paramref name="table"/>'s identity
    /// column with <c>IDENTITY_INSERT</c> off (Msg 544), or leaves it out with
    /// the option on (Msg 545).
    /// </summary>
    private static void RejectIdentityInsertState(BatchContext batch, HeapTable table, bool listed)
    {
        var on = ReferenceEquals(batch.Connection.IdentityInsertTable, table);
        if (listed && !on)
            throw SimulatedSqlException.CannotInsertExplicitIdentity(table.Name);
        if (!listed && on)
            throw SimulatedSqlException.ExplicitIdentityRequired(table.Name);
    }

    /// <summary>
    /// Rejects an explicit value landing in a column the engine writes itself
    /// — <strong>Msg 273</strong> for <c>rowversion</c>, <strong>Msg 13536</strong>
    /// for a <c>GENERATED ALWAYS</c> period column. Both columns are legal to
    /// name (and occupy a position in the implicit list); what they refuse is a
    /// value other than the <c>DEFAULT</c> keyword, which is the escape hatch
    /// each message's own text points at. A <c>SELECT</c> / <c>EXEC</c> source
    /// carries no DEFAULT keyword, so merely reaching such a column refuses.
    /// </summary>
    private static void RejectExplicitAutoGeneratedValues(
        HeapTable destinationTable,
        HeapColumn[] destinationColumns,
        List<Expression[]>? valueTuples,
        ParserContext context)
    {
        // A wrong number of values is refused alone (probed 2027-01-01
        // against SQL Server 2025).
        if (valueTuples?.TrueForAll(tuple => tuple.Length == valueTuples[0].Length && tuple.Length != destinationColumns.Length) == true)
            return;
        for (var i = 0; i < destinationColumns.Length; i++)
        {
            var column = destinationColumns[i];
            if (column.Type != SqlType.RowVersion && column.GeneratedAs == GeneratedAlwaysAsRow.None)
                continue;
            // Any one tuple supplying a real value is enough — real reports the
            // statement, not the row (probe-confirmed on a multi-row VALUES
            // whose first tuple defaulted the column and second didn't).
            var supplied = valueTuples is null;
            if (valueTuples is not null)
            {
                foreach (var tuple in valueTuples)
                {
                    // A constant NULL into a rowversion reads as DEFAULT, where
                    // a NULL variable is Msg 273 (probed 2026-10-01).
                    if (i < tuple.Length && tuple[i] is not Parser.Expressions.DefaultValueExpression
                        && !(column.Type == SqlType.RowVersion && IsConstantNull(tuple[i], context.Batch)))
                    {
                        supplied = true;
                        break;
                    }
                }
            }
            if (!supplied)
                continue;
            throw column.Type == SqlType.RowVersion
                ? SimulatedSqlException.CannotInsertExplicitTimestamp()
                : SimulatedSqlException.CannotInsertExplicitGeneratedAlways(QualifyTableName(destinationTable, context));
        }
    }

    /// <summary>
    /// Refuses a VALUES cell its column can't take without an explicit
    /// conversion (Msg 206 / 257, see <see cref="AssignmentRules"/>) — settled
    /// from the types, so a statement that inserts nothing still raises it.
    /// A row the arity checks refuse pairs no value with a column, so a
    /// statement holding one binds its cells' names but checks no value, where
    /// Msg 109, 110, 213 or 10709 follows the names in real's report (probed
    /// 2026-10-26 against SQL Server 2025).
    /// </summary>
    private static void RejectUnassignableValues(List<Expression[]> tuples, HeapColumn[] destinationColumns, BatchContext batch)
    {
        var paired = !tuples.Exists(tuple => tuple.Length != destinationColumns.Length);
        foreach (var tuple in tuples)
        {
            for (var i = 0; i < tuple.Length && i < destinationColumns.Length; i++)
            {
                if (tuple[i] is Parser.Expressions.DefaultValueExpression)
                    continue;
                var recorded = batch.BindErrors?.Count ?? 0;
                var type = tuple[i].GetSqlType(batch, static name => throw SimulatedSqlException.UnboundColumnReference(name));
                if (!paired || batch.BindErrors?.Count > recorded)
                    continue;
                try
                {
                    AssignmentRules.RequireAssignable(tuple[i], type, destinationColumns[i].Type);
                }
                catch (SimulatedSqlException error) when (batch.BindErrors?.TryRecordAssignmentCheck(error, tuple[i]) == true)
                {
                }
            }
        }
    }

    /// <summary>
    /// Whether <c>VALUES</c> column <paramref name="column"/> names its
    /// decimal-family type <c>numeric</c>: a single row's cell says, and a
    /// table constructor's column is named by its first decimal-family row,
    /// as a set operation's is.
    /// </summary>
    private static bool ValuesColumnReportsNumeric(List<Expression[]> tuples, int column, BatchContext batch)
    {
        foreach (var tuple in tuples)
        {
            var cell = tuple[column];
            if (tuples.Count == 1 || cell.GetSqlType(batch, NoColumnTypeResolver) is DecimalSqlType)
                return cell.ResultReportsNumeric;
        }
        return false;
    }

    /// <summary>
    /// A multi-row <c>VALUES</c> list is a table constructor: each column takes
    /// the type its rows unify to, as a <c>UNION ALL</c>'s branches do, before
    /// converting to the target — so <c>INSERT t (varchar_col) VALUES (1),
    /// ('a')</c> converts <c>'a'</c> to <c>int</c> and raises Msg 245, and
    /// <c>VALUES (1.50), ('2')</c> stores <c>2.00</c> (probed 2026-09-25
    /// against SQL Server 2025). A single row converts straight to the target.
    /// A <c>DEFAULT</c> cell and a bare <c>NULL</c> take no part. The types,
    /// null for a column left as it is, are for the cells
    /// <paramref name="inTurn"/> leaves to their row's write.
    /// </summary>
    private static SqlType?[]? UnifyValueRows(List<Expression[]> tuples, List<SqlValue[]> rows, BatchContext batch, bool inTurn, bool givesIdentity)
    {
        if (tuples.Count < 2 || rows.Count != tuples.Count)
            return null;
        var types = inTurn ? new SqlType?[tuples[0].Length] : null;
        var cells = new (SqlType Type, int IntegerLiteralDigits, Expression Source)[tuples.Count];
        for (var c = 0; c < tuples[0].Length; c++)
        {
            var count = 0;
            foreach (var tuple in tuples)
            {
                var cell = tuple[c];
                if (cell is not Parser.Expressions.DefaultValueExpression && !Expression.IsUntypedNullLiteral(cell))
                    cells[count++] = (cell.GetSqlType(batch, NoColumnTypeResolver), Expression.IntegerLiteralDigits(cell), cell);
            }
            if (count < 2)
                continue;
            var unified = SqlType.PromoteBranches(cells.AsSpan(0, count));
            _ = types?[c] = unified;
            for (var r = 0; r < rows.Count; r++)
            {
                if (tuples[r][c] is not Parser.Expressions.DefaultValueExpression && !rows[r][c].Type.Equals(unified) && !(inTurn && ReadsInTurn(tuples[r][c], first: r == 0, givesIdentity)))
                    rows[r][c] = rows[r][c].CoerceTo(unified);
            }
        }
        return types;
    }

    /// <summary>
    /// Reports whether any parsed <c>VALUES</c> tuple supplies the
    /// <c>DEFAULT</c> keyword in the position mapped to
    /// <paramref name="column"/> (identified by reference in
    /// <paramref name="destinationColumns"/>). Used to raise Msg 339 when an
    /// identity column receives an explicit <c>DEFAULT</c>.
    /// </summary>
    private static bool TupleColumnIsDefault(List<Expression[]> tuples, HeapColumn[] destinationColumns, HeapColumn column, BatchContext batch)
    {
        var position = -1;
        for (var i = 0; i < destinationColumns.Length; i++)
        {
            if (ReferenceEquals(destinationColumns[i], column))
            {
                position = i;
                break;
            }
        }
        if (position < 0)
            return false;
        foreach (var tuple in tuples)
        {
            if (position < tuple.Length && (tuple[position] is Parser.Expressions.DefaultValueExpression || IsConstantNull(tuple[position], batch)))
                return true;
        }
        return false;
    }

    /// <summary>Whether one of <paramref name="table"/>'s foreign keys references the table itself.</summary>
    private static bool ReferencesItself(HeapTable table)
    {
        foreach (var key in table.OutgoingForeignKeys)
        {
            if (ReferenceEquals(key.ReferencedTable, table))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Whether <paramref name="expression"/> is a written constant that folds
    /// to NULL (<c>NULL</c>, <c>CAST(NULL AS int)</c>) — what Msg 339 refuses
    /// as an explicit identity value while compiling, where a NULL only a run
    /// produces is Msg 515 (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    private static bool IsConstantNull(Expression? expression, BatchContext batch)
    {
        if (expression is Parser.Expressions.NamedExpression named)
            expression = named.Inner;
        return expression is not null
            && new NullabilityContext(batch, static _ => true, name => throw SimulatedSqlException.InvalidColumnName(name)).TryFold(expression, out var value)
            && value.IsNull;
    }

    /// <summary>
    /// <see cref="ParseSelectSource"/> for a source written in parentheses —
    /// <c>INSERT INTO t (cols) (SELECT …)</c> — which it reads through the
    /// closing ones.
    /// </summary>
    /// <remarks>
    /// The parens are only reachable once an explicit column list has been
    /// consumed: with no column list the leading <c>(</c> is read as the start
    /// of one, and the <c>SELECT</c> inside it is Msg 102 — which is what real
    /// reports for <c>INSERT INTO t (SELECT …)</c> too, from the same
    /// ambiguity (probe-confirmed against SQL Server 2025). Nesting is
    /// accepted to any depth, matching the parenthesized query expression
    /// real's grammar takes here.
    /// </remarks>
    private static Selection ParseParenthesizedSelectSource(
        ParserContext context,
        HeapColumn[] destinationColumns,
        bool hasExplicitColumnList,
        HeapColumn? identityColumn = null,
        HeapTable? destinationTable = null)
    {
        // Only the parentheses wrapping the whole source are the source's own:
        // in `(SELECT 1) UNION ALL (SELECT 2)` they open the first branch.
        var depth = Selection.CountWrappingParentheses(context);
        for (var i = 0; i < depth; i++)
            context.MoveNextRequired();
        if (context.Token is not (ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' }))
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // The parenthesized position is what makes the query parser read the
        // closing `)` as its terminator rather than as a stray token, and what
        // refuses the source query's own ORDER BY / FOR clause (Msg 156) while
        // anything nested inside it keeps the ordinary rules.
        var selection = ParseSelectSource(context, destinationColumns, hasExplicitColumnList, identityColumn, destinationTable, depth > 0 ? QueryPosition.ParenthesizedInsertSource : QueryPosition.InsertSource);

        while (depth > 0)
        {
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            depth--;
            context.MoveNextOptional();
        }
        return selection;
    }

    /// <summary>
    /// Parses the <c>SELECT</c>-source side of <c>INSERT … SELECT</c> and makes
    /// the checks real makes compiling it: the read permissions on what the
    /// query reads, then the projection-count vs insert-list count (Msg 120 /
    /// Msg 121, matching SQL Server's pre-execution diagnostic) and each
    /// column's assignment rule. <see cref="ReadSelectSource"/> runs it.
    /// </summary>
    private static Selection ParseSelectSource(
        ParserContext context,
        HeapColumn[] destinationColumns,
        bool hasExplicitColumnList,
        HeapColumn? identityColumn = null,
        HeapTable? destinationTable = null,
        QueryPosition position = QueryPosition.InsertSource,
        string? identityOwner = null)
    {
        if (identityColumn is not null)
            identityOwner ??= destinationTable?.Name;
        var selection = Selection.Parse(context, new QueryScope(position, null));
        if (context.Batch.CurrentStatement.ReadsNestedWrite && destinationTable is not null)
            RefuseNestedWriteTarget(context.Batch, destinationTable);

        PermissionEnforcement.CheckWhileParsing(context.Batch, new CompiledPermissionCheck(selection));

        // Msg 120 / 121 belong to the explicit-column-list form. Without one
        // the mismatch is measured against the table definition and reports
        // Msg 213 — or Msg 8101 when the surplus would reach an identity
        // column — exactly as the VALUES form does (probe-confirmed).
        var expectedColumnCount = destinationColumns.Length;
        if (selection.Schema.Length != expectedColumnCount)
        {
            if (hasExplicitColumnList)
            {
                throw selection.Schema.Length < expectedColumnCount
                    ? SimulatedSqlException.InsertSelectListFewerThanInsertList()
                    : SimulatedSqlException.InsertSelectListMoreThanInsertList();
            }
            throw selection.Schema.Length > expectedColumnCount && identityOwner is not null
                ? SimulatedSqlException.ExplicitIdentityNeedsColumnList(identityOwner)
                : SimulatedSqlException.ColumnCountDoesNotMatchTableDefinition();
        }
        RefuseImpliedComputedColumn(destinationColumns, hasExplicitColumnList);

        // Each projected column meets its target's one-way assignment rule
        // while compiling, over an empty rowset too; a bare NULL is exempt.
        for (var i = 0; i < expectedColumnCount; i++)
        {
            var projected = selection.ProjectionExpressions?[i] is Parser.Expressions.NamedExpression named ? named.Inner : selection.ProjectionExpressions?[i];
            if (identityColumn is not null && ReferenceEquals(destinationColumns[i], identityColumn) && IsConstantNull(projected, context.Batch))
                throw SimulatedSqlException.DefaultOrNullNotAllowedForIdentity();
            if (UndeclaredParameterDeduction.NoteExact(projected, destinationColumns[i].Type))
                continue;
            // A rowversion column refuses its value with Msg 273 alone (probed
            // 2026-10-19 against SQL Server 2025: a float there is no Msg 206).
            if (destinationColumns[i].Type == SqlType.RowVersion)
                continue;
            if (EncryptionDeduction.NoteAssigned(selection, i, destinationColumns[i].Type))
                continue;
            if (selection.ColumnIsUntypedNull is not { } untyped || !untyped[i])
            {
                try
                {
                    AssignmentRules.RequireAssignable(selection.Schema[i], destinationColumns[i].Type);
                }
                catch (SimulatedSqlException error) when (context.Batch.BindErrors?.TryRecordAssignmentCheck(error, projected) == true)
                {
                }
            }
        }
        return selection;
    }

    /// <summary>
    /// Runs an <c>INSERT … SELECT</c>'s parsed source query and buffers its
    /// rows so the per-row encode loop can run unchanged. Buffering also makes
    /// self-insert (<c>INSERT t SELECT … FROM t</c>) safe — the source
    /// materializes before any destination write.
    /// </summary>
    private static List<SqlValue[]> ReadSelectSource(
        ParserContext context,
        Selection selection,
        HeapColumn[] destinationColumns,
        HeapTable? destinationTable = null,
        int? rowLimit = null,
        List<long>? rowStamps = null)
    {
        // The arity checks are binding, so they ran as the source parsed;
        // running the query itself is not. A skipped statement's source SELECT
        // must not surface a runtime error (a division by zero, a conversion
        // failure) from a statement that conceptually never ran — least of all
        // during CREATE-time module binding.
        if (context.Batch.IsSkipping)
            return [];

        ConvertSelectSourceStartupValues(context, selection, destinationColumns, destinationTable);
        var rows = new List<SqlValue[]>();
        var explicitIdentity = destinationTable is null ? -1 : ExplicitIdentityOrdinal(context.Batch, destinationTable, destinationColumns);
        var failingRow = explicitIdentity >= 0
            ? new FailingRowIdentity(selection.ProjectionExpressions is { } cells && explicitIdentity < cells.Length ? cells[explicitIdentity] : null)
            : null;
        using var capture = ParserScope.Enter(ref context.Batch.FailingRowIdentity, failingRow);
        try
        {
            foreach (var row in SelectSourceRows(context, selection, destinationColumns, rowLimit))
            {
                rows.Add(row);
                rowStamps?.Add(context.Batch.CurrentRowStamp);
            }
            // A WHERE that is never true reads no source, but a nested write
            // runs all the same (probed 2026-12-27 against SQL Server 2025).
            if (context.Batch.CurrentStatement is { RunsNestedWrite: false, NestedWriteRun: null, NestedWritePlan: { } nested })
                _ = RunNestedWrite(context.Batch, nested);
            return rows;
        }
        catch (SimulatedSqlException sourceError) when (destinationTable is not null)
        {
            // A PERCENT cap the source plan didn't take is applied over the
            // whole read, which real finishes before its first row is written,
            // so a source failing partway draws nothing (probed 2026-10-11
            // against SQL Server 2025).
            var readsWhole = context.Batch.SourceTopPercent is { Plan: var percentPlan } && ReferenceEquals(percentPlan, selection);
            if (failingRow is not null)
            {
                if (!readsWhole)
                    ObserveExplicitIdentities(context.Batch, destinationTable, explicitIdentity, rows, sourceError.RaisedInRowProjection ? failingRow.Value : null);
            }
            else
            {
                UseUpIdentityValues(context.Batch, destinationTable, destinationColumns, readsWhole ? 0 : rows.Count + (sourceError.RaisedInRowProjection ? 1 + (sourceError.HeldRowsDrawn ?? 0) : 0));
            }
            throw;
        }
    }

    /// <summary>
    /// Meets each statement-wide value an <c>INSERT</c>'s source projects with
    /// its target column, as real's plan does as it starts.
    /// </summary>
    private static void ConvertSelectSourceStartupValues(ParserContext context, Selection selection, HeapColumn[] destinationColumns, HeapTable? destinationTable)
    {
        // A projected statement-wide value meets its target column as the plan
        // starts, so one too long for it raises Msg 2628 though no row
        // qualifies (probed 2026-09-26 against SQL Server 2025). A FROM-less
        // row converts there only when nothing can filter it out: a WHERE
        // that doesn't fold TRUE, a HAVING or TOP (0) leaves the conversion to
        // the row, so `SELECT 'toolong' WHERE 1 = 0` writes nothing and raises
        // nothing (probed 2026-10-06).
        var expectedColumnCount = destinationColumns.Length;
        if (destinationTable is not null
            && (selection.StartsConstants || (context.Batch.CurrentStatement.FoldsConstantsAtCompile() && selection.IsBareConstantRow))
            && selection.ProjectionExpressions is { } projections)
        {
            // The values convert in the column list's order, and one NULL for a
            // NOT NULL column stops them there, its row's Msg 515 coming first
            // (probed 2026-10-19: `SELECT CAST(NULL AS int), 'toolong'` into a
            // NOT NULL column and a varchar(3) is Msg 515, and over an empty
            // FROM raises nothing).
            var startupValues = new List<(HeapColumn Column, Expression Value)>();
            var runtime = new RuntimeContext(static _ => throw new InvalidOperationException("A startup value reads no column."), context.Batch);
            for (var i = 0; i < expectedColumnCount; i++)
            {
                var projected = projections[i] is Parser.Expressions.NamedExpression named ? named.Inner : projections[i];
                if (!ConstantFolding.IsStartupValue(projected))
                    continue;
                var column = destinationColumns[i];
                if (!column.Nullable && column.Identity is null && EvaluatesNull(projected, runtime))
                    break;
                startupValues.Add((column, projected));
            }
            try
            {
                ConvertStartupValues(context, destinationTable, startupValues);
            }
            catch (SimulatedSqlException) when (selection.IsSetOperationResult ? !selection.IsBareConstantRow : !selection.ReadsStorage)
            {
                // A FROM-less row, or a set operation's first row, converts
                // past its identity draw; a set operation over constants alone
                // is a constant scan, converted ahead of every draw.
                UseUpIdentityValues(context.Batch, destinationTable, destinationColumns, 1);
                throw;
            }
        }
    }

    /// <summary>Whether a startup value is NULL; one that raises is left for its conversion to raise.</summary>
    private static bool EvaluatesNull(Expression value, RuntimeContext runtime)
    {
        try
        {
            return value.Run(runtime).IsNull;
        }
        catch (SimulatedSqlException)
        {
            return false;
        }
    }

    /// <summary>
    /// The position in <paramref name="destinationColumns"/> of an identity an
    /// <c>INSERT</c> supplies under <c>IDENTITY_INSERT</c>, or -1 when it
    /// supplies none, the option is off for the table, or an <c>INSTEAD OF</c>
    /// trigger stands in for the write.
    /// </summary>
    private static int ExplicitIdentityOrdinal(BatchContext batch, HeapTable table, HeapColumn[] destinationColumns)
    {
        if (batch.IsSkipping || table.IdentityOrdinal < 0
            || !ReferenceEquals(batch.Connection.IdentityInsertTable, table)
            || HasInsteadOfTrigger(batch, table, TriggerActions.Insert))
        {
            return -1;
        }
        return Array.IndexOf(destinationColumns, table.Columns[table.IdentityOrdinal]);
    }

    /// <summary>
    /// Moves the identity of a failing <c>INSERT</c> under
    /// <c>IDENTITY_INSERT</c> as far as real's does: real writes each row's
    /// explicit value into the identity as the row reaches the insert, its
    /// identity cell computed ahead of its others, so the rows the source
    /// produced before the failure move it, and so does the failing row's own
    /// value when its error came from its select list (probed 2026-10-17
    /// against SQL Server 2025). A value that can't convert moves nothing.
    /// </summary>
    private static void ObserveExplicitIdentities(BatchContext batch, HeapTable table, int ordinal, List<SqlValue[]> rows, SqlValue? failingRowValue)
    {
        var identityColumn = table.Columns[table.IdentityOrdinal];
        foreach (var row in rows)
            Observe(row[ordinal]);
        if (failingRowValue is { } value)
            Observe(value);

        void Observe(SqlValue value)
        {
            try
            {
                if (CoerceForWrite(value, identityColumn, batch) is { IsNull: false } coerced)
                    identityColumn.Identity!.ObserveExplicit(IdentityState.FromSqlValue(coerced));
            }
            catch (SimulatedSqlException)
            {
                // The row fails converting its identity before it moves it.
            }
        }
    }

    /// <summary>
    /// How many rows an <c>INSERT</c>'s source query is read for: a
    /// <c>TOP (n)</c>'s count, or with no <c>TOP</c> a <c>SET ROWCOUNT</c>'s,
    /// after which real's plan stops reading, so a later row's error never
    /// raises (probed 2026-10-06 against SQL Server 2025). Null for no limit,
    /// and for a <c>PERCENT</c> one, which needs every row counted.
    /// </summary>
    private static int? SourceRowLimit(Selection.DmlTopLimit? top, BatchContext batch) =>
        batch.IsSkipping ? null
        : top is { } limit ? (limit.Percent ? null : Selection.ResolveDmlTopCap(limit, int.MaxValue, batch))
        : batch.Connection.RowCountLimit is > 0 and var rowCountLimit ? (int)Math.Min(rowCountLimit, int.MaxValue)
        : null;

    /// <summary>
    /// An <c>INSERT</c>'s source query's rows as it produces them, at most
    /// <paramref name="rowLimit"/> of them (<see cref="SourceRowLimit"/>).
    /// </summary>
    private static IEnumerable<SqlValue[]> SelectSourceRows(ParserContext context, Selection selection, HeapColumn[] destinationColumns, int? rowLimit)
    {
        var expectedColumnCount = destinationColumns.Length;
        var resultSet = selection.Execute(context.Batch);
        // A principal without UNMASK writes what it would read (probed
        // 2026-09-27 against SQL Server 2025).
        var masking = DataMasking.Applying(context.Batch, selection.ColumnMasks);
        if (rowLimit == 0)
            yield break;
        var read = 0;
        foreach (var rowBytes in resultSet.RowBytes)
        {
            var row = RowDecoder.DecodeRow(resultSet.Schema, rowBytes);
            if (masking is not null)
                row = DataMasking.MaskRowForStorage(row, masking, resultSet.Schema);
            // A decimal reaching a sql_variant column keeps the name its
            // projection carries, so it is wrapped while that is known.
            for (var i = 0; i < expectedColumnCount; i++)
            {
                if (destinationColumns[i].Type is SqlVariantSqlType && row[i] is { IsNull: false, Type: DecimalSqlType })
                    row[i] = SqlValue.NameVariantBase(row[i], SqlValue.FromVariant(row[i]), resultSet.ColumnReportsNumeric is { } numeric && numeric[i]);
            }
            yield return row;
            // Stopping before the next row is pulled keeps its projection
            // from running.
            if (++read == rowLimit)
                yield break;
        }
    }

    /// <summary>
    /// Parses and executes the <c>EXEC</c>-source side of <c>INSERT … EXEC</c>.
    /// The EXEC clause (a stored-procedure call or a parenthesized dynamic-SQL
    /// batch) runs through the shared EXEC machinery; every result set it
    /// yields is appended to the destination, so a multi-<c>SELECT</c> body
    /// lands all of its rows (probe-confirmed) and <c>@@ROWCOUNT</c> becomes
    /// the total across result sets. Non-tabular outcomes (a pure-DML
    /// procedure) contribute no rows and the INSERT succeeds with zero rows.
    /// Each result set's column count must match the INSERT target's column
    /// list — a mismatch raises <strong>Msg 213</strong> (State 7); value
    /// coercion into the target types happens later in the shared per-row
    /// encode loop, so a bad value surfaces the usual conversion error.
    /// An <c>INSERT … EXEC</c> reached while another is draining on the same
    /// connection raises <strong>Msg 8164</strong> (nesting is disallowed).
    /// </summary>
    /// <param name="context">The INSERT's parser, on its <c>EXEC</c>.</param>
    /// <param name="destinationColumns">The columns the rows fill.</param>
    /// <param name="endedBody">
    /// The error that ended the executed batch partway — a missing object a
    /// statement it deferred names — or null. Real inserts the rows the body
    /// returned before it, sends the error ahead of the INSERT's DONE, which
    /// then carries no count, and leaves <c>@@ERROR</c> reading it (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </param>
    /// <param name="holdsSession">
    /// Whether what the body sent opens a stretch holding a MARS session
    /// (<see cref="SimulatedStatementOutcome.OpensSessionHold"/>), which the
    /// INSERT's own outcome closes.
    /// </param>
    /// <remarks>
    /// The body runs on past an error that ends only its statement, as any
    /// called batch does, and its error reaches the client among its messages
    /// while the rows of its later statements are still inserted.
    /// </remarks>
    private static List<SqlValue[]> ExecuteExecSource(ParserContext context, HeapColumn[] destinationColumns, out SimulatedSqlException? endedBody, out bool holdsSession)
    {
        holdsSession = false;
        var batch = context.Batch;
        var connection = batch.Connection;
        // A function body refuses it whatever the target, a table variable's
        // included (probed 2026-10-04 against SQL Server 2025).
        FunctionBodyShape.NoteSideEffect(batch, "INSERT EXEC", FunctionBodyShape.ControlOperatorState);
        // A nested INSERT … EXEC fails as it runs, ending only its own
        // statement in the executed body (probed 2026-10-01 against SQL Server
        // 2025), so the body's compile walk passes it.
        if (connection.InsertExecActive && !batch.IsSkipping)
        {
            // The EXEC clause is read through, unrun, so the body resumes
            // past it rather than at its EXEC.
            var wasSkipping = batch.SkipModeFlag;
            batch.SkipModeFlag = true;
            try
            {
                foreach (var _ in connection.Simulation.ParseExec(batch, insertExecSource: true))
                {
                }
            }
            finally
            {
                batch.SkipModeFlag = wasSkipping;
            }
            throw SimulatedSqlException.InsertExecCannotBeNested();
        }

        endedBody = null;
        var rows = new List<SqlValue[]>();
        // A body compile walk reaching a nested one hands the flags back as
        // it found them, so the outer drain keeps refusing the nested run.
        var (outerActive, outerTarget) = (connection.InsertExecActive, connection.InsertExecTarget);
        connection.InsertExecActive = true;
        var target = connection.InsertExecTarget = new InsertExecTarget(destinationColumns, connection.CurrentTransaction?.TranCount ?? 1);
        var sentBefore = batch.PendingTriggerOutcomes?.Count ?? 0;
        var sentError = false;
        var enclosing = connection.CurrentTransaction;
        // In auto-commit the body runs inside the transaction real opens for
        // the INSERT, as a trigger body runs inside its firing statement's:
        // @@TRANCOUNT reads 1, its writes join the statement's and go with it,
        // and an error a TRY in it catches can doom that unit (probed
        // 2026-10-17 against SQL Server 2025).
        using var unit = connection.CurrentTransaction is null && connection.TriggerStatementUndoLog is null && batch.CurrentUndoLog is not null
            ? StatementUnitScope.Publish(batch)
            : default;
        try
        {
            foreach (var outcome in connection.Simulation.ParseExec(batch, insertExecSource: true))
            {
                // The procedure's messages and the errors it continued past
                // still reach the client, ahead of the INSERT's own outcome,
                // and on a connection that frames every statement so do its
                // statements' DONEINPROCs, none carrying a count — the rows
                // went to the table (probed 2026-09-28 against SQL Server
                // 2025).
                if (connection.FramesEveryStatement)
                {
                    if (FramedInsertExecOutcome(outcome) is { } framed)
                        (batch.PendingTriggerOutcomes ??= []).Add(framed);
                }
                else if (outcome is SimulatedErrorOutcome)
                {
                    SendAfterQueuedMessages(batch, outcome);
                }
                else if (outcome is SimulatedInfoOutcome info)
                {
                    // Behind an error already sent, a message keeps its place.
                    if (batch.PendingTriggerOutcomes is not null)
                        batch.PendingTriggerOutcomes.Add(info);
                    else
                        connection.PendingMessages.Enqueue(info.Message);
                }
                sentError |= outcome is SimulatedErrorOutcome;
                if (outcome is not SimulatedSqlResultSet resultSet)
                    continue;
                // A SELECT or FETCH of the body took its rows for the target
                // itself; any other producer's meet it here.
                if (!resultSet.TakenByInsertExec)
                    target.Take(resultSet, connection);
                rows.AddRange(resultSet.RowValues);
            }
            // A row the body's SELECT couldn't convert fails the INSERT whole,
            // whether a TRY in the body caught the error or not — every row of
            // every set left out — with a DONE carrying the error bit and no
            // error of its own, which SqlClient reports as its class-11 Msg 0
            // when nothing else was (probed 2026-10-17 against SQL Server
            // 2025); with a TRY open around it or XACT_ABORT on, the caller's
            // whole batch ends.
            if (target.RowsRefused)
            {
                rows.Clear();
                if (CallerEndedBySilentCompile(connection) is { } callerEnded)
                    throw callerEnded;
                throw SimulatedSqlException.InsertExecRowsRefused(afterReportedError: sentError);
            }
            // A doomed unit, by the body or before it, refuses the INSERT's
            // own write.
            else if (!batch.IsSkipping)
            {
                RejectWriteInDoomedTransaction(connection);
            }
        }
        catch (SimulatedSqlException ended) when (ended is { EndedCalledBatch: true, XactAbortPromoted: false, TerminatesBatch: false } && ContinuesCalledBatch(batch)
            // Under XACT_ABORT it ends the INSERT's batch and transaction, as
            // one of a bare EXEC does.
            && (!connection.XactAbort || ended.RaisedParsing || ended.EndsInsertExec))
        {
            // A result set the target can't take ends the INSERT with nothing
            // written, yet the statement doesn't fail: it reports no count,
            // and @@ERROR reads 0 after it (probed 2026-10-01 against SQL
            // Server 2025).
            if (ended.EndsInsertExec)
                rows.Clear();
            else
                endedBody = ended;
            SendAfterQueuedMessages(batch, new SimulatedErrorOutcome(ended, raisedWhileCompiling: true));
        }
        catch (SimulatedSqlException mismatch) when (mismatch.Number == 266 && connection.OpenTryFrames == 0)
        {
            // A body that leaves a transaction open is told so and the rows it
            // sent go in, the transaction staying open (probed 2026-12-27
            // against SQL Server 2025) and @@ERROR reading 266 (2027-01-01).
            mismatch.ResolveDiagnostics(batch.CurrentStatement.StartLine, batch.LineOffset, batch.ErrorProcedureName);
            SendAfterQueuedMessages(batch, new SimulatedErrorOutcome(mismatch));
            batch.CurrentStatement.ErrorLeft = mismatch.Number;
        }
        finally
        {
            connection.InsertExecActive = outerActive;
            connection.InsertExecTarget = outerTarget;
            if (enclosing is not null && ReferenceEquals(enclosing, connection.CurrentTransaction) && batch.CurrentUndoLog is { } undoLog)
                batch.CalledBatchWrote = (undoLog.Position, enclosing.PendingVersionEntries.Count);
            // What the body sent holds a MARS session while it goes out, the
            // statement's DONE closing the stretch: real runs the INSERT
            // atomically.
            if (connection.FramesEveryStatement && batch.PendingTriggerOutcomes is { } sent && sent.Count > sentBefore)
            {
                sent[sentBefore].OpensSessionHold = true;
                holdsSession = true;
            }
        }
        return rows;

        static void SendAfterQueuedMessages(BatchContext batch, SimulatedStatementOutcome outcome)
        {
            var pending = batch.PendingTriggerOutcomes ??= [];
            pending.AddRange(DrainPendingMessages(batch.Connection));
            pending.Add(outcome);
        }
    }

    /// <summary>
    /// An auto-commit statement's atomic scope published as the unit a body it
    /// runs works in, as a trigger's firing statement publishes its own (see
    /// <see cref="SimulatedDbConnection.TriggerStatementUndoLog"/>), and put
    /// back as it was when disposed; the default value publishes nothing.
    /// </summary>
    private readonly struct StatementUnitScope : IDisposable
    {
        private readonly SimulatedDbConnection? connection;
        private readonly Storage.UndoLog? log;
        private readonly List<Storage.PendingVersionEntry>? versionEntries;
        private readonly List<(Storage.LockResource Resource, Storage.LockMode Mode, SessionToken Owner)>? locks;
        private readonly List<(string Name, int UndoPosition, int VersionEntryCount)>? savepoints;
        private readonly bool doomed;

        private StatementUnitScope(SimulatedDbConnection connection)
        {
            this.connection = connection;
            this.log = connection.TriggerStatementUndoLog;
            this.versionEntries = connection.TriggerStatementVersionEntries;
            this.locks = connection.TriggerStatementLocks;
            this.savepoints = connection.TriggerUnitSavepoints;
            this.doomed = connection.TriggerUnitDoomed;
        }

        public static StatementUnitScope Publish(BatchContext batch)
        {
            var connection = batch.Connection;
            var scope = new StatementUnitScope(connection);
            connection.TriggerStatementUndoLog = batch.CurrentUndoLog;
            connection.TriggerStatementVersionEntries = batch.CurrentStatementVersionEntries;
            connection.TriggerStatementLocks = batch.StatementSchemaLocks;
            connection.TriggerUnitSavepoints = null;
            connection.TriggerUnitDoomed = false;
            return scope;
        }

        public void Dispose()
        {
            if (this.connection is not { } connection)
                return;
            connection.TriggerStatementUndoLog = this.log;
            connection.TriggerStatementVersionEntries = this.versionEntries;
            connection.TriggerStatementLocks = this.locks;
            connection.TriggerUnitSavepoints = this.savepoints;
            connection.TriggerUnitDoomed = this.doomed;
        }
    }

    /// <summary>
    /// What one of an <c>INSERT … EXEC</c> body's outcomes sends the client:
    /// its messages and the errors it continued past as they are, a statement's DONE without its count, and
    /// nothing for a result set's rows or a scope's close, which real frames
    /// as neither.
    /// </summary>
    private static SimulatedStatementOutcome? FramedInsertExecOutcome(SimulatedStatementOutcome outcome) => outcome switch
    {
        SimulatedInfoOutcome or SimulatedErrorOutcome => outcome,
        SimulatedQueryResult or SimulatedNonQuery => new SimulatedNonQuery(-1)
        {
            DoneKind = outcome.DoneKind == StatementDoneKind.NoDone ? StatementDoneKind.Select : outcome.DoneKind,
            InModule = true,
            CountSuppressed = false,
            TransactionEventMark = outcome.TransactionEventMark,
        },
        _ => null,
    };

    /// <summary>
    /// A <c>SELECT</c> whose rows an <c>INSERT … EXEC</c> takes meets the
    /// target columns' one-way assignment rule as it compiles — over an empty
    /// rowset too, at the <c>SELECT</c>'s own line inside the body — save a
    /// column that is a constant <c>NULL</c>, typed or not (probed 2026-09-28
    /// against SQL Server 2025). A set of another width is refused there too,
    /// and a <c>FOR XML</c> or <c>FOR JSON</c> document.
    /// </summary>
    internal static void RequireInsertExecAssignable(Selection selection, InsertExecTarget target, BatchContext batch)
    {
        var targets = target.Types;
        target.RequireWidth(selection.Schema.Length - selection.HiddenColumnCount);
        if (selection.CountsForClauseSourceRows)
            throw SimulatedSqlException.ForClauseNotAllowedInInsertExec(selection.ColumnNames[0] == Selection.ForJsonColumnName);
        for (var i = 0; i < targets.Length; i++)
        {
            if (selection.ColumnIsUntypedNull is { } untyped && untyped[i])
                continue;
            var projected = selection.ProjectionExpressions?[i] is Parser.Expressions.NamedExpression named ? named.Inner : selection.ProjectionExpressions?[i];
            if (projected is { IsWrittenConstant: true } && IsNullConstant(projected, batch))
                continue;
            try
            {
                AssignmentRules.RequireAssignable(selection.Schema[i], targets[i]);
            }
            catch (SimulatedSqlException refused)
            {
                // It ends the executed body and the INSERT, never the
                // caller's batch.
                refused.EndedCalledBatch = true;
                refused.EndsInsertExec = true;
                target.RowsRefused = true;
                throw;
            }
        }

        static bool IsNullConstant(Expression constant, BatchContext batch)
        {
            try
            {
                return constant.Run(new RuntimeContext(NoColumnResolver, batch)).IsNull;
            }
            catch (SimulatedSqlException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Looks up an INSERT column reference: against <paramref name="destinationTable"/>'s
    /// columns directly for a regular table target, or against
    /// <paramref name="destinationView"/>'s <see cref="View.OutputColumns"/>
    /// (translated through <see cref="View.BaseColumnOrdinals"/> to a base
    /// column) for a view target. A view-side reference that maps to a
    /// derived projection (ordinal <c>-1</c>) raises <strong>Msg 4406</strong>
    /// — the per-touched-column gate matching SQL Server's "INSERT through
    /// view with a derived field touched" rejection.
    /// </summary>
    private static HeapColumn ResolveInsertTargetColumn(string columnName, HeapTable destinationTable, View? destinationView, string writtenName)
    {
        if (destinationView is null)
        {
            return Array.Find(destinationTable.Columns, c => destinationTable.Names.Equals(c.Name, columnName))
                ?? (columnName.StartsWith('$') ? Array.Find(destinationTable.Columns, c => GraphColumns.IsPseudoColumnFor(c.Name, columnName))
                    ?? (HeapColumn.FindKeyPseudoColumn(destinationTable.Columns, new MultiPartName(columnName)) is var key and >= 0 ? destinationTable.Columns[key] : null) : null)
                ?? throw SimulatedSqlException.InvalidColumnName(columnName);
        }
        for (var i = 0; i < destinationView.OutputColumns.Length; i++)
        {
            if (destinationView.Names.Equals(destinationView.OutputColumns[i].Name, columnName))
            {
                var baseOrd = destinationView.BaseColumnOrdinals[i];
                return baseOrd < 0
                    ? throw SimulatedSqlException.ViewDmlTouchesDerivedField(writtenName)
                    : destinationTable.Columns[baseOrd];
            }
        }
        throw SimulatedSqlException.InvalidColumnName(columnName);
    }

    /// <summary>
    /// The columns a <c>MERGE</c>'s <c>INSERT</c> without a column list fills
    /// of a view: those an <c>INSERT</c> through it fills, a derived one
    /// counting too, which <paramref name="touchesDerived"/> tells (probed
    /// 2027-01-01 against SQL Server 2025).
    /// </summary>
    private static HeapColumn[] BuildMergeInsertColumnsForView(View destinationView, HeapTable baseTable, out bool touchesDerived)
    {
        touchesDerived = false;
        var implicitList = new List<HeapColumn>();
        for (var i = 0; i < destinationView.OutputColumns.Length; i++)
        {
            var baseOrd = destinationView.BaseColumnOrdinals[i];
            if (baseOrd < 0)
            {
                touchesDerived = true;
                implicitList.Add(new HeapColumn(destinationView.OutputColumns[i].Name, SqlType.Int32, null, nullable: true));
            }
            else if (IsImplicitlyInserted(baseTable.Columns[baseOrd], destinationView))
            {
                implicitList.Add(baseTable.Columns[baseOrd]);
            }
        }
        return [.. implicitList];
    }

    /// <summary>
    /// Implicit-column-list expansion for an INSERT through a view (no
    /// explicit <c>(col, …)</c> list after the view name): the view's
    /// columns mapped to their base ordinals, but for the identity and a
    /// HIDDEN one. A view's computed column counts, which then refuses the
    /// statement (<see cref="RefuseImpliedComputedColumn"/>), where a CTE's or
    /// a derived table's drops out as a table's does (probed 2027-01-01
    /// against SQL Server 2025).
    /// </summary>
    private static HeapColumn[] BuildImplicitInsertColumnsForView(View destinationView, HeapTable baseTable, string writtenName)
    {
        var implicitList = new List<HeapColumn>();
        for (var i = 0; i < destinationView.OutputColumns.Length; i++)
        {
            var baseOrd = destinationView.BaseColumnOrdinals[i];
            // A derived projection has no base column to position a value
            // against, so real refuses the whole column-list-less form rather
            // than skipping the slot — Msg 4406 whatever the value count
            // (probe-confirmed against both a matching and a mismatching one).
            if (baseOrd < 0)
                throw SimulatedSqlException.ViewDmlTouchesDerivedField(writtenName);
            var col = baseTable.Columns[baseOrd];
            // A projected rowversion / GENERATED ALWAYS column keeps its slot
            // and takes DEFAULT, as it does on a table target.
            if (IsImplicitlyInserted(col, destinationView))
                implicitList.Add(col);
        }
        return [.. implicitList];
    }

    /// <summary>Whether an <c>INSERT</c> through <paramref name="view"/> without a column list has a value for the base <paramref name="column"/>.</summary>
    private static bool IsImplicitlyInserted(HeapColumn column, View view) =>
        column is { Identity: null, IsHidden: false } && (column.Computed is null || view.UnstoredBody is null || view.CalledFunction is not null);

    /// <summary>
    /// Msg 271 where an <c>INSERT</c> through a view without a column list
    /// would fill a computed column: once the number of values agrees with the
    /// view's columns, or whatever it is for rows an <c>EXEC</c> returns and
    /// for a <c>VALUES</c> of several rows, which Msg 4406 then follows
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    private static void RefuseImpliedComputedColumn(HeapColumn[] destinationColumns, bool hasExplicitColumnList, string? severalRowsInto = null)
    {
        if (hasExplicitColumnList || Array.Find(destinationColumns, static column => column.Computed is not null && column.GraphKind == GraphColumnKind.None && !column.IsColumnSet) is not { } computed)
            return;
        var refused = SimulatedSqlException.ColumnCannotBeModified(computed.Name);
        throw severalRowsInto is null ? refused : SimulatedSqlException.Aggregate([refused, SimulatedSqlException.ViewDmlTouchesDerivedField(severalRowsInto)]);
    }

    private static string QualifyTableName(HeapTable table, ParserContext context) =>
        Simulation.QualifyTableName(table, context.CurrentDatabase);

    /// <summary>
    /// <paramref name="value"/>, a value a <c>SELECT</c> of an <c>INSERT …
    /// EXEC</c> body produces, converted to <paramref name="column"/>'s type
    /// as real converts it there: a string or binary too long for the column
    /// is the legacy Msg 8152, at a state naming the pair — 14 from
    /// <c>varchar</c> into <c>varchar</c>, 4 into <c>nvarchar</c>, 2 from
    /// <c>nvarchar</c> into <c>varchar</c>, 13 into <c>nvarchar</c>, 11 from a
    /// binary and 10 from a MAX type — leaving the transaction committable;
    /// any other conversion that fails is Msg 8114 state 1 naming the two
    /// types' bare words, which dooms it as under <c>XACT_ABORT</c>; and what
    /// a <c>CAST</c> answers otherwise stands — <c>'*'</c> for a number too
    /// wide for a <c>varchar</c>, a fraction cut from an integer (probed
    /// 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SqlValue ConvertForInsertExec(SqlValue value, HeapColumn column, SimulatedDbConnection connection)
    {
        if (value.IsNull)
            return value;
        if (column.MaxLength is int max && max != SqlType.MaxLengthSentinel && TruncationStateForInsertExec(value, column, max) is { } state && connection.AnsiWarnings)
            throw SimulatedSqlException.StringOrBinaryWouldBeTruncatedLegacy(state);
        try
        {
            return Parser.Expressions.Cast.ApplyCoercion(value, column.Type, column.MaxLength, column.Type.Collation);
        }
        catch (SimulatedSqlException failed) when (Parser.Expressions.Cast.IsConversionFailure(failed.Number))
        {
            throw SimulatedSqlException.ConvertingDataTypeError(value.Type, column.TypeName, state: 1).AbortingAsUnderXactAbort();
        }
    }

    /// <summary>
    /// The Msg 8152 state <see cref="ConvertForInsertExec"/> raises when
    /// <paramref name="value"/> overruns <paramref name="column"/>'s
    /// <paramref name="max"/> by more than trailing spaces or zero bytes; null
    /// when it fits, or isn't a string or binary meeting a column of its kind.
    /// </summary>
    private static byte? TruncationStateForInsertExec(SqlValue value, HeapColumn column, int max)
    {
        var target = column.Type;
        var source = value.Type;
        if (target is VarbinarySqlType or BinarySqlType)
        {
            if (source is not (VarbinarySqlType or BinarySqlType))
                return null;
            var bytes = value.AsBytes;
            if (bytes.Length <= max || !bytes.AsSpan(max).ContainsAnyExcept((byte)0))
                return null;
        }
        else if (target is VarcharSqlType or CharSqlType or NVarcharSqlType or NCharSqlType or SystemNameSqlType && source.Category == SqlTypeCategory.String && !source.IsLob)
        {
            var text = value.AsString;
            var kept = target is VarcharSqlType or CharSqlType
                ? Collation.ClipToByteBudget(text, max, target.Collation!.StorageEncoding).Length
                : Math.Min(text.Length, max);
            if (!text.AsSpan(kept).ContainsAnyExcept(' '))
                return null;
        }
        else
        {
            return null;
        }
        var nationalSource = source is NVarcharSqlType or NCharSqlType or SystemNameSqlType;
        return SqlType.IsMaxLength(source) ? (byte)10
            : source is VarbinarySqlType or BinarySqlType ? (byte)11
            : target is VarcharSqlType or CharSqlType ? (nationalSource ? (byte)2 : (byte)14)
            : nationalSource ? (byte)13 : (byte)4;
    }
}

/// <summary>
/// The columns an <c>INSERT … EXEC</c> writes, which each <c>SELECT</c> of the
/// body it executes converts its rows to as it produces them, as real does —
/// so a value that won't convert is that <c>SELECT</c>'s own error, raised at
/// its line inside the body, where a <c>TRY</c> catches it (probed 2026-10-17
/// against SQL Server 2025).
/// </summary>
internal sealed class InsertExecTarget(HeapColumn[] columns, int entryTranCount, bool takesRows = true)
{
    public readonly HeapColumn[] Columns = columns;

    public readonly SqlType[] Types = Array.ConvertAll(columns, column => column.Type);

    /// <summary>
    /// The session's transaction depth as the <c>INSERT</c> began, which a
    /// <c>COMMIT</c> in the body may not end (Msg 3916).
    /// </summary>
    public readonly int EntryTranCount = entryTranCount;

    /// <summary>
    /// Set once a row of the body's was refused — a conversion, a truncation,
    /// a type the target can't be assigned — which fails the whole
    /// <c>INSERT</c> however the body went on.
    /// </summary>
    public bool RowsRefused;

    /// <summary>Whether a <c>SELECT</c> run now produces rows for the target (<see cref="SimulatedDbConnection.ReadsRowsItself"/>).</summary>
    public readonly bool TakesRows = takesRows;

    /// <summary>The statement as a batch whose rows go elsewhere sees it.</summary>
    public InsertExecTarget ForOthersRows() => new(this.Columns, this.EntryTranCount, takesRows: false);

    /// <summary>
    /// Takes <paramref name="result"/>'s rows for the target: refuses a width
    /// other than its own, a <c>FETCH</c>'s hidden column aside, and converts
    /// each row (<see cref="Convert"/>).
    /// </summary>
    public void Take(SimulatedSqlResultSet result, SimulatedDbConnection connection)
    {
        this.RequireWidth(result.Schema.Length - result.HiddenColumnCount);
        _ = result.WithConvertedRows(row => this.Convert(row, connection)).MaterializeRows();
        result.TakenByInsertExec = true;
    }

    /// <summary>Refuses a result set of another width than the target's, noting the refusal.</summary>
    public void RequireWidth(int width)
    {
        if (width == this.Columns.Length)
            return;
        this.RowsRefused = true;
        throw SimulatedSqlException.InsertExecColumnCountMismatch();
    }

    /// <summary><paramref name="row"/> converted to <see cref="Types"/>, noting a refusal before it raises.</summary>
    public SqlValue[] Convert(SqlValue[] row, SimulatedDbConnection connection)
    {
        var converted = new SqlValue[this.Columns.Length];
        try
        {
            for (var i = 0; i < converted.Length; i++)
                converted[i] = Simulation.ConvertForInsertExec(row[i], this.Columns[i], connection);
        }
        catch (SimulatedSqlException)
        {
            this.RowsRefused = true;
            throw;
        }
        return converted;
    }
}
