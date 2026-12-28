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
            if (Array.Exists(plan.TargetColumns, static column => column.GeneratedAs != GeneratedAlwaysAsRow.None))
                throw SimulatedSqlException.CannotInsertExplicitGeneratedAlways(QualifyTableName(plan.Table, context));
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
        return new SimulatedNonQuery(RunMutation(context, parser => this.BulkInsertRows(plan, rows, parser)).RecordsAffected) { DoneKind = StatementDoneKind.BulkLoad };
    }

    /// <summary>
    /// Raises what a bulk load by a principal without the right to it does: it wants INSERT, and ALTER to keep the
    /// identity values it brings or to pass over the table's constraints or
    /// triggers.
    /// </summary>
    private static void RequireBulkLoadPermissions(BatchContext batch, MultiPartName name, BulkInsertPlan plan)
    {
        var table = plan.Table;
        PermissionEnforcement.CheckWhileParsing(batch, "INSERT", name, table);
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
        if (!batch.TryResolveTable(name, out var table))
            throw SimulatedSqlException.InvalidObjectName(name);

        context.MoveNextRequired();
        if (context.Token is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var targetColumns = new List<HeapColumn>();
        while (true)
        {
            if (context.GetNextRequired() is not Name columnToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);

            targetColumns.Add(table.Columns.FirstOrDefault(c => collation.Equals(c.Name, columnToken.Value))
                ?? throw SimulatedSqlException.InvalidColumnName(columnToken.Value));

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

        RejectHistoryWrite(table, batch, "INSERT");
        var plan = new BulkInsertPlan(table, [.. targetColumns], keepNulls, checkConstraints, fireTriggers, tableLock) { TakesCiphertext = takesCiphertext };
        RequireBulkLoadPermissions(batch, name, plan);
        return plan;
    }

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
        var table = plan.Table;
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

                source = EnforceMaxLength(source, targetColumn, table, batch.Connection);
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
internal sealed class BulkInsertPlan(HeapTable table, HeapColumn[] targetColumns, bool keepNulls, bool checkConstraints, bool fireTriggers, bool tableLock)
{
    public readonly HeapTable Table = table;

    public readonly HeapColumn[] TargetColumns = targetColumns;

    public readonly bool KeepNulls = keepNulls;

    public readonly bool CheckConstraints = checkConstraints;

    public readonly bool FireTriggers = fireTriggers;

    /// <summary>Whether the load asks for the whole table (<see cref="BatchContext.AcquireBulkLoadLock"/>).</summary>
    public readonly bool TableLock = tableLock;

    /// <summary>Whether a <c>varbinary</c> sent for an encrypted column is taken as its ciphertext (<c>ALLOW_ENCRYPTED_VALUE_MODIFICATIONS</c>).</summary>
    public bool TakesCiphertext;
}

/// <summary>What the TDS endpoint asks of the <c>INSERT BULK</c> it has the engine run.</summary>
internal sealed class BulkLoadRequest(Func<BulkInsertPlan, List<SqlValue[]>>? readRows)
{
    /// <summary>Decodes the rows the client has sent for the load given; null while it is only announced.</summary>
    public readonly Func<BulkInsertPlan, List<SqlValue[]>>? ReadRows = readRows;

    /// <summary>Set once an announced load has been found in order, for its rows to be sent.</summary>
    public bool Accepted;
}
