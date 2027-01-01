using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Runs the <c>INSERT BULK [schema].[table] (col Type [COLLATE c], …)
    /// [WITH (opt, …)]</c> a <c>SqlBulkCopy</c> sends as a batch of its own: once
    /// to announce the load, which only checks it, and again once the
    /// <c>BulkLoadBCP</c> packet behind it has brought its rows, for which the
    /// result is returned.
    /// </summary>
    private SimulatedNonQuery? RunInsertBulkStatement(ParserContext context, BulkLoadRequest load)
    {
        var batch = context.Batch;
        var plan = ParseInsertBulk(context);
        batch.HasSessionScopedReference = true;
        if (batch.IsSkipping)
            return null;
        if (load.ReadRows is not { } readRows)
        {
            // A temporal table's period columns take no value of a load's either.
            if (plan.Table is { } written && Array.Exists(plan.TargetColumns, static column => column.GeneratedAs != GeneratedAlwaysAsRow.None))
                throw SimulatedSqlException.CannotInsertExplicitGeneratedAlways(QualifyTableName(written, context));
            load.Accepted = true;
            batch.CurrentStatement.DoneKind = StatementDoneKind.Batch;
            return null;
        }
        batch.Connection.Session.CurrentCommand = "BULK INSERT";
        List<SqlValue[]> rows;
        try
        {
            rows = readRows(plan);
        }
        catch (SimulatedSqlException refused) when (refused.Number == 4815)
        {
            NoteRefusedRequest(batch.Connection, refused);
            throw;
        }
        foreach (var row in rows)
        {
            for (var i = 0; i < row.Length; i++)
            {
                if (row[i].IsNotFinite)
                    throw SimulatedSqlException.BulkLoadValueNotFinite(plan.TargetColumns[i].Name);
            }
        }
        return new SimulatedNonQuery(this.InsertBulkBatch(context, plan, rows, plan.InsteadOfView, plan.ViewSlots)) { DoneKind = StatementDoneKind.BulkLoad };
    }

    /// <summary>
    /// Raises what a bulk load by a principal without the right to it does: it wants INSERT, and ALTER to keep the
    /// identity values it brings or to pass over the table's constraints or
    /// triggers.
    /// </summary>
    private static void RequireBulkLoadPermissions(BatchContext batch, MultiPartName name, BulkInsertPlan plan)
    {
        PermissionEnforcement.CheckWhileParsing(batch, "INSERT", name, plan.Table!);
        RequireBypassPermission(batch, name, plan, plan.Table!);
    }

    /// <summary>The ALTER half of <see cref="RequireBulkLoadPermissions"/>, which a load through a view wants on the table too: the simulator's own rule.</summary>
    private static void RequireBypassPermission(BatchContext batch, MultiPartName name, BulkInsertPlan plan, HeapTable table)
    {
        var identity = table.IdentityOrdinal;
        if (((identity >= 0 && Array.IndexOf(plan.TargetColumns, table.Columns[identity]) >= 0)
                || (!plan.CheckConstraints && !(table.CheckConstraints.IsEmpty && table.OutgoingForeignKeys.IsEmpty))
                || (!plan.FireTriggers && (HasInsteadOfTrigger(batch, table, TriggerActions.Insert) || HasAfterTrigger(batch, table, TriggerActions.Insert))))
            && !PermissionEnforcement.HasObjectAlter(batch, batch.DatabaseFor(table), table.ObjectId, table.SchemaId))
        {
            throw SimulatedSqlException.AlterTablePermissionDenied(name.ToString());
        }
    }

    // Only the target, its columns in order and the options that change what a
    // load does are read: a column's wire type repeats the table's own, and
    // KeepIdentity shows in the identity column's place in the list.
    private static BulkInsertPlan ParseInsertBulk(ParserContext context)
    {
        var batch = context.Batch;
        var collation = batch.CurrentDatabase.Collation;
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Bulk })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
        var name = BatchContext.ParseObjectName(context);
        View? view = null;
        if (!batch.TryResolveTable(name, out var table))
        {
            if (!batch.TryResolveView(name, out view))
                throw SimulatedSqlException.InvalidObjectName(name);
            batch.Connection.Simulation.BindWriteTarget(batch, view, name);
        }
        var columns = view?.OutputColumns ?? table!.Columns;

        context.MoveNextRequired();
        if (context.Token is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var named = new List<int>();
        while (true)
        {
            if (context.GetNextRequired() is not Name columnToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);

            var ordinal = Array.FindIndex(columns, c => collation.Equals(c.Name, columnToken.Value));
            if (ordinal < 0)
                throw SimulatedSqlException.InvalidColumnName(columnToken.Value);
            named.Add(ordinal);

            // Skip the column's type (and any COLLATE clause / parenthesized
            // length args) up to the next top-level ',' or the closing ')'.
            var depth = 0;
            var atDelimiter = false;
            while (!atDelimiter)
            {
                context.MoveNextRequired();
                switch (context.Token)
                {
                    case Operator { Character: '(' }:
                        depth++;
                        break;
                    case Operator { Character: ')' } when depth == 0:
                    case Operator { Character: ',' } when depth == 0:
                        atDelimiter = true;
                        break;
                    case Operator { Character: ')' }:
                        depth--;
                        break;
                }
            }

            if (context.Token is Operator { Character: ')' })
                break;
        }

        var keepNulls = false;
        var checkConstraints = false;
        var fireTriggers = false;
        var tableLock = false;
        var takesCiphertext = false;
        context.MoveNextOptional();
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            context.MoveNextRequired();
            if (context.Token is not Operator { Character: '(' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var depth = 0;
            var atEnd = false;
            while (!atEnd)
            {
                context.MoveNextRequired();
                switch (context.Token)
                {
                    case Operator { Character: '(' }:
                        depth++;
                        break;
                    case Operator { Character: ')' } when depth == 0:
                        atEnd = true;
                        break;
                    case Operator { Character: ')' }:
                        depth--;
                        break;
                    case Name option when depth == 0:
                        if (BuiltInToken.Equals(option.Value, "KEEP_NULLS"))
                            keepNulls = true;
                        else if (BuiltInToken.Equals(option.Value, "CHECK_CONSTRAINTS"))
                            checkConstraints = true;
                        else if (BuiltInToken.Equals(option.Value, "FIRE_TRIGGERS"))
                            fireTriggers = true;
                        else if (BuiltInToken.Equals(option.Value, "TABLOCK"))
                            tableLock = true;
                        else if (BuiltInToken.Equals(option.Value, "ALLOW_ENCRYPTED_VALUE_MODIFICATIONS"))
                            takesCiphertext = true;
                        break;
                }
            }
            context.MoveNextOptional();
        }

        if (view is not null)
            return ViewBulkLoad(batch, view, name, named, keepNulls, checkConstraints, fireTriggers, tableLock);

        RejectHistoryWrite(table!, batch, "INSERT");
        var plan = new BulkInsertPlan(table, BulkTargetColumns(table!, named), keepNulls, checkConstraints, fireTriggers, tableLock) { TakesCiphertext = takesCiphertext };
        RequireBulkLoadPermissions(batch, name, plan);
        return plan;
    }

    /// <summary>The columns a load names, by ordinal; a computed one takes no value (<strong>Msg 271</strong>).</summary>
    private static HeapColumn[] BulkTargetColumns(HeapTable table, List<int> ordinals)
    {
        var columns = new HeapColumn[ordinals.Count];
        for (var i = 0; i < columns.Length; i++)
        {
            columns[i] = table.Columns[ordinals[i]];
            if (columns[i].Computed is not null)
                throw SimulatedSqlException.ColumnCannotBeModified(columns[i].Name);
        }

        return columns;
    }

    /// <summary>
    /// An <c>INSERT BULK</c> into a view, whose <paramref name="named"/>
    /// columns say where the rows go as an INSERT's column list does: the one
    /// table they are of, unless an <c>INSTEAD OF</c> trigger takes them under
    /// <c>FIRE_TRIGGERS</c>, which it does of any view (probed 2026-12-28
    /// against SQL Server 2025).
    /// </summary>
    private static BulkInsertPlan ViewBulkLoad(BatchContext batch, View view, MultiPartName name, List<int> named, bool keepNulls, bool checkConstraints, bool fireTriggers, bool tableLock)
    {
        PermissionEnforcement.CheckWhileParsing(batch, "INSERT", name, view);
        if (fireTriggers && BulkTriggerView(batch, view, name, named) is var (triggerView, triggerOrdinals))
        {
            var viewSlots = new int[triggerView.OutputColumns.Length];
            Array.Fill(viewSlots, -1);
            for (var i = 0; i < triggerOrdinals.Length; i++)
                viewSlots[triggerOrdinals[i]] = i;
            var viewColumns = Array.ConvertAll(triggerOrdinals, ordinal => triggerView.OutputColumns[ordinal]);
            return new BulkInsertPlan(table: null, viewColumns, keepNulls, checkConstraints, fireTriggers, tableLock) { InsteadOfView = triggerView, ViewSlots = viewSlots };
        }

        if (view.PartitionedBase is { } partitioned)
            throw PartitionedBulkTarget(batch, partitioned, name);

        HeapTable table;
        List<int> ordinals = [];
        Func<SqlValue[], BatchContext, bool>? checkOption;
        if (view is { BaseTable: null, IsJoinUpdatable: true })
        {
            var chain = BuildJoinViewChain(batch, view, name.ToString());
            if (JoinViewInsertTarget(batch, chain, named.ConvertAll(ordinal => view.OutputColumns[ordinal].Name)) is not var (written, path, pathOrdinals))
                throw SimulatedSqlException.ViewUpdateAffectsMultipleTables(name.ToString());
            if (!batch.IsSkipping)
                CheckJoinViewInsertChain(batch, chain, path, written);
            (table, checkOption) = (written, JoinViewCheckOption(chain, path, written));
            ordinals.AddRange(pathOrdinals);
        }
        else
        {
            (table, checkOption) = (BulkLoadTableOf(view, name.ToString()), view.CheckOptionCheck);
            PermissionEnforcement.CheckWhileParsing(batch, CompiledPermissionCheck.BrokenChainWrite("INSERT", view, table));
            foreach (var ordinal in named)
                ordinals.Add(view.BaseColumnOrdinals[ordinal] is >= 0 and var written ? written : throw SimulatedSqlException.ViewDmlTouchesDerivedField(name.ToString()));
        }

        RejectHistoryWrite(table, batch, "INSERT");
        var plan = new BulkInsertPlan(table, BulkTargetColumns(table, ordinals), keepNulls, checkConstraints, fireTriggers, tableLock) { CheckOption = checkOption };
        RequireBypassPermission(batch, name, plan, table);
        return plan;
    }

    /// <summary>
    /// The view whose <c>INSTEAD OF</c> trigger takes a load's rows under
    /// <c>FIRE_TRIGGERS</c> — <paramref name="view"/> or one it reads — and
    /// where each of the <paramref name="named"/> columns is in it; null when
    /// there is none.
    /// </summary>
    private static (View View, int[] Ordinals)? BulkTriggerView(BatchContext batch, View view, MultiPartName name, List<int> named)
    {
        var triggerView = view;
        var level = InsteadOfLevel(batch, ref triggerView, ref name, TriggerActions.Insert);
        if (level is null && !HasInsteadOfTrigger(batch, view, TriggerActions.Insert))
        {
            return view is { BaseTable: null, IsJoinUpdatable: true }
                ? JoinViewInsertTrigger(batch, BuildJoinViewChain(batch, view, name.ToString()), named.ConvertAll(ordinal => view.OutputColumns[ordinal].Name))
                : null;
        }
        var ordinals = new int[named.Count];
        for (var i = 0; i < ordinals.Length; i++)
            ordinals[i] = level?.ViewOrdinalOf(batch.CurrentDatabase.Collation, view.OutputColumns[named[i]].Name) ?? named[i];
        return (triggerView, ordinals);
    }

    /// <summary>What refuses a load into a partitioned view: what keeps its members from being one, or <strong>Msg 4437</strong>.</summary>
    private static SimulatedSqlException PartitionedBulkTarget(BatchContext batch, View partitioned, MultiPartName name)
    {
        _ = AnalyzePartitionedView(batch, partitioned, PartitionedMembers(batch, partitioned, name.ToString(), PartitionedWrite.Insert));
        return SimulatedSqlException.PartitionedViewBulkTarget(PartitionedViewLabel(partitioned));
    }

    /// <summary>
    /// The table a load into a view of one table fills. A file's load fills
    /// every column, so a derived one refuses it as an INSERT without a column
    /// list is refused (Msg 4406).
    /// </summary>
    private static HeapTable BulkLoadTableOf(View view, string name) =>
        view.BaseTable ?? throw (view.DerivedOutputColumns is { } derived && Array.IndexOf(derived, true) >= 0
            ? SimulatedSqlException.ViewDmlTouchesDerivedField(view.UnionOwnerName ?? name)
            : NonUpdatableViewError(view, name));

    /// <summary>
    /// Writes one batch of a bulk load's decoded rows, in the column order of
    /// <see cref="BulkInsertPlan.TargetColumns"/>, inside the caller's
    /// <c>RunMutation</c>, and returns how many.
    /// </summary>
    /// <remarks>
    /// Bulk-load divergences from a normal INSERT, all probed against SQL
    /// Server 2025 (2026-07-18):
    /// <list type="bullet">
    /// <item>PRIMARY KEY / UNIQUE always enforce; NOT NULL always enforces.</item>
    /// <item>CHECK and FOREIGN KEY enforce only under the
    /// <c>CHECK_CONSTRAINTS</c> option; without it the constraints are left
    /// unchecked and marked <c>is_not_trusted = 1</c> on success.</item>
    /// <item>AFTER triggers fire only under <c>FIRE_TRIGGERS</c>.</item>
    /// <item>The identity column keeps its supplied values when it appears in
    /// the column list (KeepIdentity), otherwise the engine generates them.</item>
    /// <item>Without <c>KEEP_NULLS</c>, a NULL supplied for a column that has a
    /// DEFAULT gets the default; with it, the NULL is stored.</item>
    /// <item>Computed / rowversion / period columns are never sent by the
    /// client and are populated server-side, exactly as for INSERT.</item>
    /// </list>
    /// </remarks>
    private SimulatedNonQuery BulkInsertRows(BulkInsertPlan plan, List<SqlValue[]> rows, ParserContext context)
    {
        var batch = context.Batch;
        var table = plan.Table!;
        var identityOrdinal = table.IdentityOrdinal;
        var identityColumn = identityOrdinal >= 0 ? table.Columns[identityOrdinal] : null;
        var keepIdentity = identityColumn is not null && Array.Exists(plan.TargetColumns, c => ReferenceEquals(c, identityColumn));

        var targetOrdinals = new int[plan.TargetColumns.Length];
        for (var i = 0; i < plan.TargetColumns.Length; i++)
            targetOrdinals[i] = Array.IndexOf(table.Columns, plan.TargetColumns[i]);

        // FIRE_TRIGGERS hands the rows to an INSTEAD OF trigger rather than
        // the table; without it the load bypasses one as it does AFTER
        // triggers (probed 2026-09-29 against SQL Server 2025).
        var insteadOf = plan.FireTriggers && HasInsteadOfTrigger(batch, table, TriggerActions.Insert);
        var hasTriggers = plan.FireTriggers && (insteadOf || HasAfterTrigger(batch, table, TriggerActions.Insert));
        var triggerRows = hasTriggers ? new List<SqlValue[]>(rows.Count) : null;
        var nullResolver = new RuntimeContext(name => throw SimulatedSqlException.InvalidColumnName(name), batch);
        // SCOPE_IDENTITY() and @@IDENTITY read the last identity a load
        // generated, as after an INSERT, and stay as they were when it kept
        // the file's (probed 2026-09-29 against SQL Server 2025 through BULK
        // INSERT).
        Int128? lastIdentity = null;
        // What the load wrote, which an IGNORE_DUP_KEY index's skipped rows
        // don't count toward.
        var inserted = 0;
        // One encoded-row buffer for the whole load — Insert copies into the page.
        byte[]? encoded = null;
        var keyGuard = insteadOf || rows.Count == 0 ? null : BeginUniqueKeyGuard(batch, table);

        if (!insteadOf)
            batch.AcquireBulkLoadLock(table, plan.TableLock);
        foreach (var sourceRow in rows)
        {
            batch.PollCancellation();
            batch.BumpRowStamp();
            var rowValues = new SqlValue[table.Columns.Length];
            for (var i = 0; i < rowValues.Length; i++)
                rowValues[i] = SqlValue.Null(table.Columns[i].Type);

            // Columns absent from the bulk column list take their DEFAULT.
            for (var i = 0; i < table.Columns.Length; i++)
            {
                var column = table.Columns[i];
                if (column.Default is null || Array.IndexOf(targetOrdinals, i) >= 0)
                    continue;
                rowValues[i] = CoerceForInsert(column.Default.Run(nullResolver), column);
            }

            for (var i = 0; i < plan.TargetColumns.Length; i++)
            {
                var targetColumn = plan.TargetColumns[i];
                var ordinal = targetOrdinals[i];
                var source = sourceRow[i];

                // KEEP_NULLS off: a NULL supplied for a column with a DEFAULT
                // gets the default rather than being stored as NULL.
                if (source.IsNull && !plan.KeepNulls && targetColumn.Default is not null)
                {
                    rowValues[ordinal] = CoerceForInsert(targetColumn.Default.Run(nullResolver), targetColumn);
                    continue;
                }

                source = EnforceMaxLength(source, targetColumn, table, batch);
                rowValues[ordinal] = CoerceForInsert(source, targetColumn);
                if (ReferenceEquals(targetColumn, identityColumn))
                    identityColumn!.Identity!.ObserveExplicit(IdentityState.FromSqlValue(rowValues[ordinal]));
            }

            if (identityColumn is not null && !keepIdentity)
            {
                rowValues[identityOrdinal] = CoerceForIdentity(GenerateIdentity(identityColumn), identityColumn);
            }

            if (table.GraphKind != GraphTableKind.None)
                SettleGraphColumns(table, rowValues, plan.TargetColumns, batch);

            for (var i = 0; i < table.Columns.Length; i++)
            {
                if (table.Columns[i].Type == SqlType.RowVersion)
                    rowValues[i] = SqlValue.FromRowVersion(context.Batch.DatabaseFor(table).AllocateRowVersion());
            }

            StampInsertedPeriod(table, rowValues, batch);

            EvaluateComputedColumns(table, rowValues, batch);
            if (insteadOf)
            {
                triggerRows!.Add(rowValues);
                continue;
            }
            EnforceNotNull(table, rowValues);
            if (plan.CheckConstraints)
                EnforceCheckConstraints(table, rowValues, batch);
            // Whatever the load passes over, a view's CHECK OPTION holds
            // (probed 2026-12-28 against SQL Server 2025).
            if (plan.CheckOption is { } checkOption && !checkOption(rowValues, batch))
                throw SimulatedSqlException.ViewCheckOptionViolation();
            RowSecurity.EnforceBlock(batch, table, BlockOperation.AfterInsert, rowValues);

            var storedValues = ProjectStoredValues(table, rowValues);
            if (keyGuard?.Restart() == true)
                ForgetComputedKeySets(batch, table);
            if (EnforceRowKeys(table, rowValues, storedValues, batch) == RowKeyVerdict.SkipDuplicate)
            {
                continue;
            }

            table.OwningDatabase?.RejectWriteWhenReadOnly();
            var length = RowEncoder.EncodeRowInto(table.StoredColumns, storedValues, table.Heap, ref encoded);
            if (!InsertCheckedRow(batch, table, rowValues, storedValues, encoded.AsSpan(0, length), batch.CurrentUndoLog, keyGuard))
                continue;
            if (plan.CheckConstraints)
                EnforceOutgoingForeignKeys(table, [rowValues], context, "INSERT");
            table.ChangeTracking?.RecordRow(batch, table, rowValues, ChangeTrackingOperation.Insert);
            ChangeDataCapture.Insert(batch, table, rowValues);
            if (identityColumn is not null && !keepIdentity)
                lastIdentity = IdentityState.FromSqlValue(rowValues[identityOrdinal]);
            inserted++;

            triggerRows?.Add((SqlValue[])rowValues.Clone());
        }

        if (insteadOf)
        {
            // As with AFTER triggers, an empty load fires nothing.
            if (triggerRows!.Count == 0)
                return new SimulatedNonQuery(0);
            batch.Connection.LastStatementRowCount = triggerRows.Count;
            _ = this.TryFireInsteadOfTrigger(batch, table, TriggerActions.Insert, table.Columns, insertedRows: triggerRows, deletedRows: null, affectedRowCount: triggerRows.Count);
            return new SimulatedNonQuery(rows.Count);
        }

        if (lastIdentity is not null)
            batch.Connection.RecordInsertIdentity(lastIdentity);

        // Default bulk (no CHECK_CONSTRAINTS) leaves the table's CHECK and
        // outgoing FK constraints unvalidated against the streamed rows, so
        // real SQL Server marks them untrusted. Runs only on a successful
        // batch — a mid-batch failure rolls back via RunMutation's undo log.
        if (!plan.CheckConstraints)
        {
            foreach (var check in table.CheckConstraints)
                check.IsNotTrusted = true;
            foreach (var fk in table.OutgoingForeignKeys)
                fk.IsNotTrusted = true;
        }

        if (triggerRows is { Count: > 0 })
        {
            batch.Connection.LastStatementRowCount = triggerRows.Count;
            this.FireTriggers(batch, table, TriggerActions.Insert, insertedRows: triggerRows, deletedRows: null, affectedRowCount: triggerRows.Count);
        }

        return new SimulatedNonQuery(inserted);
    }
}

/// <summary>
/// The parsed <c>INSERT BULK</c> preamble: the destination table, the ordered
/// target columns from its column list, and the semantic <c>WITH</c> options.
/// KeepIdentity is derived from the identity column's presence in
/// <see cref="TargetColumns"/> rather than carried as a flag.
/// </summary>
internal sealed class BulkInsertPlan(HeapTable? table, HeapColumn[] targetColumns, bool keepNulls, bool checkConstraints, bool fireTriggers, bool tableLock)
{
    /// <summary>The table written; null where the rows go to <see cref="InsteadOfView"/>'s trigger alone.</summary>
    public readonly HeapTable? Table = table;

    public readonly HeapColumn[] TargetColumns = targetColumns;

    public readonly bool KeepNulls = keepNulls;

    public readonly bool CheckConstraints = checkConstraints;

    public readonly bool FireTriggers = fireTriggers;

    /// <summary>Whether the load asks for the whole table (<see cref="BatchContext.AcquireBulkLoadLock"/>).</summary>
    public readonly bool TableLock = tableLock;

    /// <summary>Whether a <c>varbinary</c> sent for an encrypted column is taken as its ciphertext (<c>ALLOW_ENCRYPTED_VALUE_MODIFICATIONS</c>).</summary>
    public bool TakesCiphertext;

    /// <summary>The <c>WITH CHECK OPTION</c> of the view the load goes through, or of one beneath it.</summary>
    public Func<SqlValue[], BatchContext, bool>? CheckOption;

    /// <summary>The view whose <c>INSTEAD OF</c> trigger takes the rows, under <c>FIRE_TRIGGERS</c>.</summary>
    public View? InsteadOfView;

    /// <summary>For each column of <see cref="InsteadOfView"/>, the place of its value in a row, or -1.</summary>
    public int[] ViewSlots = [];
}

/// <summary>What the TDS endpoint asks of the <c>INSERT BULK</c> it has the engine run.</summary>
internal sealed class BulkLoadRequest(Func<BulkInsertPlan, List<SqlValue[]>>? readRows)
{
    /// <summary>Decodes the rows the client has sent for the load given; null while it is only announced.</summary>
    public readonly Func<BulkInsertPlan, List<SqlValue[]>>? ReadRows = readRows;

    /// <summary>Set once an announced load has been found in order, for its rows to be sent.</summary>
    public bool Accepted;
}
