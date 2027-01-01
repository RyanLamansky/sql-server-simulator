using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses <c>ALTER TABLE [schema.]name [WITH CHECK | WITH NOCHECK] ADD
    /// &lt;element&gt; [, …]</c>, where each element is a column definition or
    /// a <c>[CONSTRAINT name] (PRIMARY KEY | UNIQUE | FOREIGN KEY | CHECK |
    /// DEFAULT)</c> body, in any mix and order. Cursor on the <c>ADD</c>
    /// keyword on entry.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Real applies the list as a whole rather than in writing order: every
    /// column is added first, so a constraint may name a column defined after
    /// it, and a table-level <c>PRIMARY KEY</c> over an added column makes it
    /// NOT NULL (probed 2026-09-25 against SQL Server 2025). So the list is
    /// read once — column definitions collected, each constraint element
    /// parsed in skip mode with its start remembered — then the columns are
    /// added and each constraint element re-parsed at its start and applied.
    /// The statement is atomic: an element that raises leaves none of the
    /// others behind (probe-confirmed for a binder error and for a CHECK the
    /// existing rows violate).
    /// </para>
    /// <para>
    /// <c>WITH NOCHECK</c> applies only to FK and CHECK adds — it bypasses
    /// existing-row validation and sets the constraint's <c>IsNotTrusted</c>
    /// flag. <c>WITH CHECK</c> is the default. PK / UQ always validate
    /// existing data; PK additionally rejects nullable columns (Msg 8111)
    /// and rejects a second PK on the table (Msg 1779).
    /// </para>
    /// </remarks>
    private static bool TryParseAlterTableAddConstraint(ParserContext context, MultiPartName tableName, bool withNoCheck)
    {
        // Cursor on ADD; advance to the next element.
        context.MoveNextRequired();

        if (AtPeriodClause(context))
            return ParseAddPeriod(context, tableName);

        // `ALTER TABLE … ADD` takes no COLUMN keyword — unlike `DROP COLUMN` /
        // `ALTER COLUMN`, the ADD form names the column directly. Real SQL
        // Server rejects `ADD COLUMN c TYPE` with Msg 156 near COLUMN
        // (probe-confirmed against SQL Server 2025).
        if (context.Token is ReservedKeyword { Keyword: Keyword.Column } columnKeyword)
            throw SimulatedSqlException.SyntaxErrorNearKeyword(columnKeyword);

        var batch = context.Batch;
        AddedColumns? columns = null;
        // A foreign key goes last, as it may rest on a key the list adds.
        List<ParserContext.Checkpoint> constraintStarts = [], foreignKeyStarts = [];
        List<string>? primaryKeyColumns = null;
        List<string>? constraintNames = null;
        var (primaryKeys, clusteredKeys) = (0, 0);
        var onlineBefore = context.OnlineIndexBuildsParsed;
        var items = 0;
        while (true)
        {
            items++;
            if (AtPeriodClause(context))
            {
                // A period declared beside the columns it pairs, as CREATE
                // TABLE declares one (probed 2026-10-04 against SQL Server 2025).
                (columns ??= new AddedColumns(context, tableName)).PendingPeriod.Add(ParsePeriodColumnNames(context));
            }
            else if (context.Token is Name or UnquotedString && !IsEdgeConstraintAhead(context))
            {
                (columns ??= new AddedColumns(context, tableName)).ParseOne(context);
            }
            else
            {
                var start = context.SaveCheckpoint();
                (IsForeignKeyAhead(context) ? foreignKeyStarts : constraintStarts).Add(start);
                context.RestoreCheckpoint(start);
                // Two elements naming one constraint alike are Msg 8168 (probed
                // 2026-10-01 against SQL Server 2025).
                if (context.Token is ReservedKeyword { Keyword: Keyword.Constraint } && context.GetNextOptional() is Name named)
                {
                    if ((constraintNames ??= []).Exists(name => context.DeclaredNames.Equals(name, named.Value)))
                        throw SimulatedSqlException.DuplicateNameInStatement(named.Value);
                    constraintNames.Add(named.Value);
                    context.RestoreCheckpoint(start);
                }
                clusteredKeys += IsClusteredKeyAhead(context) ? 1 : 0;
                context.RestoreCheckpoint(start);
                primaryKeys += NotePrimaryKeyColumns(context, ref primaryKeyColumns) ? 1 : 0;
                context.RestoreCheckpoint(start);
                var wasSkipping = batch.SkipModeFlag;
                batch.SkipModeFlag = true;
                try
                {
                    _ = ParseOneAddedConstraint(context, tableName, withNoCheck);
                }
                finally
                {
                    batch.SkipModeFlag = wasSkipping;
                }
            }
            if (context.Token is not Operator { Character: ',' })
                break;
            context.MoveNextRequired();
        }

        // An online constraint is added alone (probed 2026-10-07 against SQL
        // Server 2025: beside a column, its own or another, or a second
        // constraint), refused as the batch compiles.
        if ((items > 1 || columns is not null) && context.OnlineIndexBuildsParsed > onlineBefore)
            throw SimulatedSqlException.OnlineConstraintNotAlone();
        // Two primary keys in one list, whatever the table has (probed
        // 2026-12-30 against SQL Server 2025).
        if (primaryKeys + (columns?.PendingKeys.FindAll(static key => key.Kind == KeyConstraintKind.PrimaryKey).Count ?? 0) > 1)
            throw SimulatedSqlException.MultiplePrimaryKey(tableName.Leaf);
        if (clusteredKeys + (columns?.PendingKeys.FindAll(static key => key.Clustered == true).Count ?? 0) > 1)
            throw SimulatedSqlException.MultipleClusteredConstraints(tableName.Leaf);
        if (batch.IsSkipping)
        {
            // The list binds as the batch compiles, against the table as it
            // stands then, and not as a module holding it is created (probed
            // 2026-12-30 against SQL Server 2025).
            if (batch.CompilingForRun && batch.TryResolveTable(tableName, out var compiled))
            {
                if (columns is not null)
                    _ = BindAddedColumns(context, columns, primaryKeyColumns, constraintNames);
                else
                    RejectNullablePrimaryKeyColumns(compiled, primaryKeyColumns, added: null);
                HeapColumn?[] visible = [.. compiled.Columns, .. columns?.HeapColumns ?? []];
                var resume = context.SaveCheckpoint();
                foreach (var start in constraintStarts.Concat(foreignKeyStarts))
                {
                    context.RestoreCheckpoint(start);
                    _ = ParseOneAddedConstraint(context, tableName, withNoCheck, bindsAgainst: visible);
                }
                context.RestoreCheckpoint(resume);
            }
            return true;
        }

        var end = context.SaveCheckpoint();
        var undo = AlterTableAddUndo.Capture(context, tableName);
        AddedColumnsUndo? columnsUndo = null;
        try
        {
            if (columns is not null)
            {
                columns.AddsConstraints = constraintStarts.Count != 0;
                columnsUndo = ApplyAddedColumns(context, columns, primaryKeyColumns, constraintNames);
                ApplyAddedPeriod(context, columns);
            }
            foreach (var start in constraintStarts)
            {
                context.RestoreCheckpoint(start);
                _ = ParseOneAddedConstraint(context, tableName, withNoCheck);
            }
            if (columns is { OwnForeignKeys: { Count: > 0 } own })
            {
                var resolved = columns.Table.OutgoingForeignKeys.Items.Length;
                ResolveForeignKeys(columns.Table, own, context);
                foreach (var foreignKey in columns.Table.OutgoingForeignKeys.Items.AsSpan(resolved))
                    ValidateExistingRowsForForeignKey(context, columns.Table, foreignKey);
            }
            foreach (var start in foreignKeyStarts)
            {
                context.RestoreCheckpoint(start);
                _ = ParseOneAddedConstraint(context, tableName, withNoCheck);
            }
        }
        catch
        {
            undo.Restore();
            columnsUndo?.Restore();
            throw;
        }
        context.RestoreCheckpoint(end);
        return true;
    }

    /// <summary>Whether the element at the cursor is a <c>FOREIGN KEY</c>. Leaves the cursor anywhere; the caller restores it.</summary>
    private static bool IsForeignKeyAhead(ParserContext context)
    {
        if (context.Token is ReservedKeyword { Keyword: Keyword.Constraint })
        {
            _ = context.GetNextOptional();
            context.MoveNextOptional();
        }
        return context.Token is ReservedKeyword { Keyword: Keyword.Foreign };
    }

    /// <summary>
    /// Whether the element at the cursor is a key written <c>CLUSTERED</c>.
    /// Leaves the cursor anywhere; the caller restores it.
    /// </summary>
    private static bool IsClusteredKeyAhead(ParserContext context)
    {
        if (context.Token is ReservedKeyword { Keyword: Keyword.Constraint })
        {
            _ = context.GetNextRequired();
            context.MoveNextRequired();
        }
        if (context.Token is ReservedKeyword { Keyword: Keyword.Primary })
            context.MoveNextRequired();
        else if (context.Token is not ReservedKeyword { Keyword: Keyword.Unique })
            return false;
        return context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Clustered };
    }

    /// <summary>
    /// When the element at the cursor is a <c>PRIMARY KEY</c>, adds the names
    /// in its column list to <paramref name="names"/>, so the columns the same
    /// ADD list defines can be made NOT NULL before they're added, and answers
    /// whether it is one. Leaves the cursor anywhere; the caller restores it.
    /// </summary>
    private static bool NotePrimaryKeyColumns(ParserContext context, ref List<string>? names)
    {
        if (context.Token is ReservedKeyword { Keyword: Keyword.Constraint })
        {
            _ = context.GetNextRequired();
            context.MoveNextRequired();
        }
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Primary }
            || context.GetNextOptional() is not ReservedKeyword { Keyword: Keyword.Key })
        {
            return false;
        }
        context.MoveNextOptional();
        if (context.Token is ReservedKeyword { Keyword: Keyword.Clustered or Keyword.NonClustered })
            context.MoveNextOptional();
        if (context.Token is not Operator { Character: '(' })
            return true;
        while (context.GetNextOptional() is Name column)
        {
            (names ??= []).Add(column.Value);
            if (context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Asc or Keyword.Desc })
                context.MoveNextOptional();
            if (context.Token is not Operator { Character: ',' })
                break;
        }
        return true;
    }

    /// <summary>
    /// Parses one constraint element of an <c>ALTER TABLE … ADD</c> list.
    /// <paramref name="bindsAgainst"/> is the table's columns and those the
    /// list adds, while the batch compiles: a CHECK or a DEFAULT binds then.
    /// </summary>
    private static bool ParseOneAddedConstraint(ParserContext context, MultiPartName tableName, bool withNoCheck, HeapColumn?[]? bindsAgainst = null)
    {
        // Optional explicit CONSTRAINT name.
        string? explicitName = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Constraint })
        {
            if (context.GetNextRequired() is not Name nameToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            explicitName = nameToken.Value;
            context.MoveNextRequired();
        }

        // A history table takes neither a CHECK nor a PRIMARY KEY (probed
        // 2026-10-04 against SQL Server 2025).
        if (!context.Batch.IsSkipping && context.Token is ReservedKeyword { Keyword: Keyword.Check or Keyword.Primary } kind
            && context.Batch.TryResolveTable(tableName, out var historyTable) && historyTable.IsHistoryTable)
        {
            throw SimulatedSqlException.HistoryTableConstraint(kind.Keyword == Keyword.Primary, QualifyTableName(historyTable, context.Batch.DatabaseFor(historyTable)));
        }

        return context.Token switch
        {
            ReservedKeyword { Keyword: Keyword.Check } => ParseAddCheckConstraint(context, tableName, explicitName, withNoCheck, bindsAgainst),
            ReservedKeyword { Keyword: Keyword.Foreign } => ParseAddForeignKeyConstraint(context, tableName, explicitName, withNoCheck),
            ReservedKeyword { Keyword: Keyword.Primary or Keyword.Unique } => ParseAddKeyConstraint(context, tableName, explicitName),
            ReservedKeyword { Keyword: Keyword.Default } => ParseAddDefaultConstraint(context, tableName, explicitName, bindsAgainst),
            ReservedKeyword { Keyword: Keyword.Index } when explicitName is null => ParseAddIndex(context, tableName),
            UnquotedString { Value: var word } when word.Equals("CONNECTION", StringComparison.OrdinalIgnoreCase) => ParseAddEdgeConstraint(context, tableName, explicitName, withNoCheck),
            _ => throw SimulatedSqlException.SyntaxErrorNear(context),
        };
    }

    /// <summary>
    /// <c>ALTER TABLE … ADD [CONSTRAINT name] CONNECTION (…)</c>. Without
    /// <c>WITH NOCHECK</c> the table's existing edges must already satisfy it.
    /// </summary>
    private static bool ParseAddEdgeConstraint(ParserContext context, MultiPartName tableName, string? explicitName, bool withNoCheck)
    {
        var pending = ParseEdgeConstraint(context, explicitName);
        // On a table that isn't an edge table it stops the batch while it
        // compiles, at state 0 (probed 2026-10-11 against SQL Server 2025).
        if (context.Batch.TryResolveTable(tableName, out var compiled) && compiled.GraphKind != GraphTableKind.Edge)
            throw SimulatedSqlException.EdgeConstraintOnNonEdgeTableWhileCompiling(compiled.Name, state: 0);
        if (context.Batch.IsSkipping)
            return true;
        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        AssertConstraintNameUnique(table, explicitName, context.Batch);
        var constraint = ResolveEdgeConstraints(context, table, [pending])[0];
        if (!withNoCheck)
            ValidateExistingEdges(context, table, constraint);
        constraint.IsNotTrusted = withNoCheck;
        table.EdgeConstraints.Add(constraint);
        return true;
    }

    /// <summary>
    /// Checks every edge <paramref name="table"/> holds against
    /// <paramref name="constraint"/> alone — Msg 547 naming it for the first
    /// that fails, as an <c>ALTER TABLE</c> statement.
    /// </summary>
    private static void ValidateExistingEdges(ParserContext context, HeapTable table, EdgeConstraint constraint)
    {
        var saved = table.EdgeConstraints.Items;
        table.EdgeConstraints.Refill([constraint]);
        var wasDisabled = constraint.IsDisabled;
        constraint.IsDisabled = false;
        try
        {
            foreach (var (_, _, bytes) in table.Heap.EnumerateRowsWithAddress())
                EnforceEdgeConstraints(table, DecodeFullRow(table, bytes), context, "ALTER TABLE");
        }
        finally
        {
            constraint.IsDisabled = wasDisabled;
            table.EdgeConstraints.Refill(saved);
        }
    }

    /// <summary>
    /// The constraint state an <c>ALTER TABLE … ADD</c> list has to put back
    /// when an element raises: the three constraint lists' lengths and each
    /// existing column's DEFAULT, which a <c>DEFAULT … FOR</c> element writes
    /// onto the column instance rather than into a list. The columns the list
    /// adds come back through <see cref="AddedColumnsUndo"/>.
    /// </summary>
    private sealed class AlterTableAddUndo(
        HeapTable? table,
        int keyCount,
        int checkCount,
        int foreignKeyCount,
        (HeapColumn Column, Expression? Default, DefaultConstraint? Constraint)[] defaults)
    {
        internal static AlterTableAddUndo Capture(ParserContext context, MultiPartName tableName)
        {
            if (context.Batch.IsSkipping || !context.Batch.TryResolveTable(tableName, out var table))
                return new AlterTableAddUndo(null, 0, 0, 0, []);
            var defaults = new (HeapColumn, Expression?, DefaultConstraint?)[table.Columns.Length];
            for (var i = 0; i < defaults.Length; i++)
                defaults[i] = (table.Columns[i], table.Columns[i].Default, table.Columns[i].DefaultConstraint);
            return new AlterTableAddUndo(
                table, table.KeyConstraints.Items.Length, table.CheckConstraints.Items.Length, table.OutgoingForeignKeys.Items.Length, defaults);
        }

        internal void Restore()
        {
            if (table is null)
                return;
            while (table.KeyConstraints.Items.Length > keyCount)
                table.KeyConstraints.RemoveAt(table.KeyConstraints.Items.Length - 1);
            while (table.CheckConstraints.Items.Length > checkCount)
                table.CheckConstraints.RemoveAt(table.CheckConstraints.Items.Length - 1);
            while (table.OutgoingForeignKeys.Items.Length > foreignKeyCount)
            {
                var stale = table.OutgoingForeignKeys.Items[^1];
                table.OutgoingForeignKeys.RemoveAt(table.OutgoingForeignKeys.Items.Length - 1);
                _ = stale.ReferencedTable.IncomingForeignKeys.Remove(stale);
            }
            foreach (var (column, defaultExpression, constraint) in defaults)
            {
                column.Default = defaultExpression;
                column.DefaultConstraint = constraint;
            }
        }
    }

    /// <summary>
    /// Parses a CHECK clause inline and applies it. <c>WITH NOCHECK</c>
    /// bypasses existing-row validation.
    /// </summary>
    private static bool ParseAddCheckConstraint(ParserContext context, MultiPartName tableName, string? explicitName, bool withNoCheck, HeapColumn?[]? bindsAgainst)
    {
        // Inline equivalent of ParseInlineCheckPredicate without the trailing
        // MoveNextRequired — ADD CHECK at end-of-batch has no follow-on
        // token, so the required advance would throw.
        context.MoveNextRequired();
        var notForReplication = TryConsumeNotForReplication(context);
        if (context.Token is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        var predicateStart = context.Token.StartIndex;
        BooleanExpression predicate;
        using (ParserScope.Enter(ref context.DeclaredColumnTypes, context.Batch.TryResolveTable(tableName, out var declaringTable) ? DeclaredColumnTypesOf(context, declaringTable.Columns, null) : null))
        using (ParserScope.Enter(ref context.ColumnsDatabase, TableDatabaseFor(context.Batch, tableName.Leaf, context.Batch.DatabaseForName(tableName))))
            predicate = ParseCheckExpression(context, DeclaringTable.Table);

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var definition = context.CanonicalDefinitionFrom(predicateStart, predicate: true) ?? $"({context.SourceTextFrom(predicateStart)})";
        context.MoveNextOptional();
        RefuseNextValueAfterCheck(context);

        if (context.Batch.IsSkipping)
        {
            // The predicate binds as the batch compiles, against the table as
            // it stands then — a column an earlier statement of the batch adds
            // is Msg 207, an un-taken branch's check included — while one over
            // a table the batch creates waits for its statement (probed
            // 2026-10-19 against SQL Server 2025).
            if (bindsAgainst is not null)
            {
                BindCheckConstraint(context.Batch, bindsAgainst, predicate, tableName.Leaf);
                RejectCheckOverNonPersistedComputedColumn(context.DeclaredNames, tableName.Leaf, bindsAgainst, predicate);
            }
            return true;
        }
        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        AssertConstraintNameUnique(table, explicitName, context.Batch);
        // A CHECK may not read a non-persisted computed column — Msg 1764,
        // raised whether or not WITH NOCHECK skipped the data validation.
        BindCheckConstraint(context.Batch, table.Columns, predicate, table.Name);
        RejectCheckOverNonPersistedComputedColumn(table.Names, table.Name, table.Columns, predicate);
        var column = SingleCheckedColumn(table.Names, predicate);
        column = Array.Find(table.Columns, candidate => table.Names.Equals(candidate.Name, column))?.Name ?? column;
        var name = explicitName ?? AutoCheckName(table.Name, column, table.CheckConstraints.Items.Length);
        var constraint = new CheckConstraint(name, predicate, column, TableDatabaseFor(context.Batch, table.Name, table.OwningDatabase ?? context.CurrentDatabase).AllocateObjectId(), context.Batch.CurrentStatement.UtcNow)
        {
            IsSystemNamed = explicitName is null,
            IsNotTrusted = withNoCheck || notForReplication,
            NotForReplication = notForReplication,
            Definition = definition,
        };
        if (!withNoCheck)
            ValidateExistingRowsForCheckConstraint(context, table, constraint);
        table.CheckConstraints.Add(constraint);
        return true;
    }

    /// <summary>
    /// Parses a <c>FOREIGN KEY (cols) REFERENCES parent(cols) [ON DELETE …]
    /// [ON UPDATE …]</c> clause and routes through the existing
    /// <see cref="ResolveForeignKeys"/> pipeline (a single-element pending
    /// list). The resolver handles parent-table / referenced-key validation
    /// and the cascade-cycle gate. Existing-data validation runs afterward
    /// unless <c>WITH NOCHECK</c>.
    /// </summary>
    private static bool ParseAddForeignKeyConstraint(ParserContext context, MultiPartName tableName, string? explicitName, bool withNoCheck)
    {
        // FOREIGN KEY (cols) REFERENCES parent (cols)
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Key })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var childColumnNames = new List<string>();
        do
        {
            if (context.GetNextRequired() is not Name childCol)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            childColumnNames.Add(childCol.Value);
            context.MoveNextRequired();
        } while (context.Token is Operator { Character: ',' });
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.References })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
        var referencedTable = BatchContext.TemporaryTableName(context, BatchContext.ParseObjectName(context));
        var referencedColumns = new List<string>();
        context.MoveNextOptional();
        if (context.Token is Operator { Character: '(' })
        {
            do
            {
                if (context.GetNextRequired() is not Name refCol)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                referencedColumns.Add(refCol.Value);
                context.MoveNextRequired();
            } while (context.Token is Operator { Character: ',' });
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
        }
        RejectUnusableForeignKeyLists(context.DeclaredNames, tableName.Leaf, childColumnNames, referencedColumns);
        var (delAction, updAction, notForReplication) = ParseOnDeleteOnUpdateActions(context);

        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        AssertConstraintNameUnique(table, explicitName, context.Batch);

        // Resolve child column names → full ordinals against the live table.
        var childOrdinals = new int[childColumnNames.Count];
        for (var c = 0; c < childColumnNames.Count; c++)
        {
            var found = -1;
            for (var i = 0; i < table.Columns.Length; i++)
            {
                if (table.Names.Equals(table.Columns[i].Name, childColumnNames[c]))
                {
                    found = i;
                    break;
                }
            }
            if (found < 0)
            {
                var fkName = explicitName ?? AutoForeignKeyName(table.Name, [.. childColumnNames], 0);
                throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.ForeignKeyInvalidColumn(childColumnNames[c], table.Name, fkName));
            }
            childOrdinals[c] = found;
        }

        var pending = new PendingForeignKey(
            explicitName,
            [.. childColumnNames],
            childOrdinals,
            referencedTable,
            [.. referencedColumns],
            delAction,
            updAction,
            notForReplication);

        var beforeCount = table.OutgoingForeignKeys.Items.Length;
        ResolveForeignKeys(table, [pending], context);
        if (table.OutgoingForeignKeys.Items.Length == beforeCount)
            return true;
        var newFk = table.OutgoingForeignKeys.Items[beforeCount];
        newFk.IsNotTrusted |= withNoCheck;
        if (!withNoCheck)
            ValidateExistingRowsForForeignKey(context, table, newFk);
        return true;
    }

    /// <summary>Whether the rest of an <c>ALTER TABLE … ADD</c> list, from the cursor on, holds a <c>UNIQUE CLUSTERED</c> constraint.</summary>
    private static bool AddsClusteredFurtherOn(ParserContext context)
    {
        if (context.Token is not Operator { Character: ',' })
            return false;
        var checkpoint = context.SaveCheckpoint();
        try
        {
            Token? before = null;
            for (var depth = 0; context.Token is { } token && token is not Operator { Character: ';' }; before = token, context.MoveNextOptional())
            {
                depth += token switch { Operator { Character: '(' } => 1, Operator { Character: ')' } => -1, _ => 0 };
                if (depth == 0 && token is ReservedKeyword { Keyword: Keyword.Clustered } && before is ReservedKeyword { Keyword: Keyword.Unique })
                    return true;
            }
            return false;
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Parses a <c>PRIMARY KEY (cols)</c> or <c>UNIQUE (cols)</c> clause and
    /// applies it. PK rejects nullable columns (Msg 8111) and a second PK on
    /// the same table (Msg 1779). Existing data is scanned for duplicates
    /// (Msg 1505 on collision).
    /// </summary>
    private static bool ParseAddKeyConstraint(ParserContext context, MultiPartName tableName, string? explicitName)
    {
        // As in CREATE TABLE's table-level form, the WITH clause comes after
        // the column list and is read below, not by this lookahead.
        var (kind, clustered, modifiers) = ParseInlineKeyKindAndModifiers(context);
        if (context.Token is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var columnNames = new List<string>();
        var descending = new List<bool>();
        do
        {
            if (context.GetNextRequired() is not Name col)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            columnNames.Add(col.Value);
            context.MoveNextRequired();
            // Direction is metadata only (no stored row order), but it
            // surfaces as sys.index_columns.is_descending_key — probe-confirmed
            // for the ALTER form as well as the CREATE TABLE one.
            descending.Add(context.Token is ReservedKeyword { Keyword: Keyword.Desc });
            if (context.Token is ReservedKeyword { Keyword: Keyword.Asc or Keyword.Desc })
                context.MoveNextRequired();
        } while (context.Token is Operator { Character: ',' });
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();

        // SSMS emits `ADD CONSTRAINT name UNIQUE NONCLUSTERED (cols) WITH
        // (PAD_INDEX = OFF, …) ON [PRIMARY]`. The placement trailer matters
        // only for a partition scheme; of the index options only
        // IGNORE_DUP_KEY lands.
        var indexOptions = ParseOptionalIndexWithClause(context, IndexOptionStatement.AlterTable, rangeIndex: !modifiers.IsHash)
            .WithDataSpace(ParseOptionalDataSpaceClause(context, out _));
        if (modifiers.IsHash)
            indexOptions = indexOptions.AsHash();

        // Before the table is looked up, as the statement compiles (probed
        // 2026-12-30 against SQL Server 2025).
        for (var c = 1; c < columnNames.Count; c++)
        {
            if (columnNames.FindIndex(name => context.DeclaredNames.Equals(name, columnNames[c])) < c)
                throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.DuplicateIndexColumn(columnNames[c], state: 1));
        }

        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());

        // Resolve column names → full ordinals; UQ/PK column missing → Msg 1911.
        var fullOrdinals = new int[columnNames.Count];
        for (var c = 0; c < columnNames.Count; c++)
        {
            var found = -1;
            for (var i = 0; i < table.Columns.Length; i++)
            {
                if (table.Names.Equals(table.Columns[i].Name, columnNames[c]))
                {
                    found = i;
                    break;
                }
            }
            if (found < 0 && columnNames[c].StartsWith('$'))
                found = Array.FindIndex(table.Columns, column => GraphColumns.IsPseudoColumnFor(column.Name, columnNames[c]));
            if (found < 0)
                throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.IndexColumnMissing(columnNames[c]));
            fullOrdinals[c] = found;
        }

        if (kind == KeyConstraintKind.PrimaryKey)
        {
            foreach (var existing in table.KeyConstraints)
            {
                if (existing.Kind == KeyConstraintKind.PrimaryKey)
                    throw SimulatedSqlException.PrimaryKeyAlreadyExists(table.Name);
            }
            foreach (var ord in fullOrdinals)
            {
                if (table.Columns[ord].Nullable && !IsTypeNoKeyTakes(table.Columns[ord]))
                    throw SimulatedSqlException.PrimaryKeyOnNullableColumn(table.Name);
            }
        }

        // A second primary key is refused ahead of its name's collision
        // (probed 2026-10-19 against SQL Server 2025).
        AssertConstraintNameUnique(table, explicitName, context.Batch);

        var name = explicitName ?? AutoConstraintName(table.Name, kind, fullOrdinals, table.Columns);
        var storageOrdinals = new int[fullOrdinals.Length];
        for (var i = 0; i < fullOrdinals.Length; i++)
        {
            var col = table.Columns[fullOrdinals[i]];
            RejectRandomizedKeyColumn(col, table.Name, viaConstraint: true);
            if (IsTypeNoKeyTakes(col))
                throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.KeyColumnInvalidType(col.Name, table.Name));
            // A PRIMARY KEY over a sparse column raised Msg 8111 above, since a
            // sparse column is always nullable (probed 2026-09-30 against SQL
            // Server 2025).
            if (col.IsSparse)
                throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.KeyColumnInvalidType(col.Name, table.Name, state: 2));
            // A non-persisted computed column is a legal UNIQUE key — its value
            // is evaluated per row by the enforcement paths — subject to the
            // determinism / precision gate CREATE INDEX applies. PRIMARY KEY on
            // one already raised Msg 8111 above (computed columns are nullable
            // by default and the existing nullable check catches it —
            // probe-confirmed at ALTER ADD, the wording differs from CREATE
            // TABLE's Msg 1711).
            RejectComputedKeyColumnNotIndexable(context.Batch, table, col, name, viaConstraint: true);
            storageOrdinals[i] = table.StorageOrdinals[fullOrdinals[i]];
        }

        // A PRIMARY KEY written without CLUSTERED over a table that already has
        // a clustered index, or gets one further on in the statement, takes a
        // nonclustered one (probed 2026-10-05 and 2027-01-01 against SQL
        // Server 2025).
        var isClustered = clustered ?? (kind == KeyConstraintKind.PrimaryKey
            && !table.KeyConstraints.Exists(static k => k.IsClustered) && !table.Indexes.Exists(static ix => ix.IsClustered)
            && !AddsClusteredFurtherOn(context));
        RejectIndexShapeForTable(table, explicitName, isClustered, isColumnstore: false, indexOptions, hasFilter: false, hasInclude: false);
        if (IsCompressedOverSparse(table.Columns, indexOptions))
            throw SimulatedSqlException.FollowedByConstraintNotCreated(SimulatedSqlException.CompressedIndexOverSparseColumns(name));

        // One clustered index per table, counting a clustered PK / UNIQUE
        // constraint as well as a CREATE CLUSTERED INDEX. Real raises Msg 1902
        // here naming the existing one, the same message the CREATE INDEX path
        // uses (probe-confirmed; the all-inline CREATE TABLE case takes the
        // distinct Msg 8112 instead, since neither entry exists yet to name).
        if (isClustered)
        {
            var existingClustered =
                table.KeyConstraints.FirstOrDefault(k => k.IsClustered)?.Name
                ?? table.Indexes.FirstOrDefault(ix => ix.IsClustered)?.Name;
            if (existingClustered is not null)
                throw SimulatedSqlException.FollowedByConstraintNotCreated(SimulatedSqlException.MoreThanOneClusteredIndex(table.Name, existingClustered));
        }

        var constraint = new KeyConstraint(kind, name, storageOrdinals, fullOrdinals, TableDatabaseFor(context.Batch, table.Name, table.OwningDatabase ?? context.CurrentDatabase).AllocateObjectId(), isClustered, indexOptions, context.Batch.CurrentStatement.UtcNow, [.. descending]);
        var placement = PlacementFor(context.Batch, table, constraint.WrittenDataSpace);
        var filegroup = FilegroupFor(context.Batch, table, constraint.WrittenDataSpace);
        RequirePartitionColumnInUniqueKey(placement, table, fullOrdinals, name, isConstraint: true);
        ValidateExistingRowsForKeyConstraint(table, constraint, context.Batch);
        if (placement is null)
            RejectIndexOnEmptyFilegroup(context.Batch, table, filegroup);
        table.KeyConstraints.Add(constraint);
        table.SettleIndexIds();
        NoteIndexBuild(context.Batch, table, isClustered ? null : constraint.IndexId);
        table.NoteStatisticsCreated(constraint.Name, context.CurrentDatabase.Collation);
        BuildStatistics(context.Batch, table, statistic => isClustered ? statistic.User is null : ReferenceEquals(statistic.State, constraint.Statistics));
        constraint.KeyMayExceedLimit = WarnOfWideIndexKey(context.Batch, table.Columns, fullOrdinals, constraint.Name, isClustered);
        table.KeysMayExceedLimit |= constraint.KeyMayExceedLimit;
        if (isClustered)
        {
            table.Partitioning = placement;
            table.FilegroupId = filegroup;
        }
        else
        {
            constraint.Partitioning = placement;
            constraint.FilegroupId = filegroup;
        }
        return true;
    }

    /// <summary>
    /// Parses <c>ALTER TABLE … ADD CONSTRAINT name DEFAULT (expr) FOR col</c>
    /// and applies it. The column must exist (Msg 1752 otherwise) and must
    /// not already have a default (Msg 1781). Auto-names when CONSTRAINT name
    /// is omitted (matches inline-DEFAULT-at-CREATE naming).
    /// </summary>
    private static bool ParseAddDefaultConstraint(ParserContext context, MultiPartName tableName, string? explicitName, HeapColumn?[]? bindsAgainst)
    {
        // The DEFAULT value's parentheses are optional — real SQL Server
        // accepts both `DEFAULT (0) FOR col` and the bare `DEFAULT 0 FOR col`.
        context.MoveNextRequired();
        var parenthesized = context.Token is Operator { Character: '(' };
        if (parenthesized)
            context.MoveNextRequired();
        var expressionStart = context.Token!.StartIndex;
        Expression expression;
        using (ParserScope.Enter(ref context.ColumnsDatabase, TableDatabaseFor(context.Batch, tableName.Leaf, context.Batch.DatabaseForName(tableName))))
            expression = ParseDefaultClauseExpression(context, DeclaringTable.Table, tempTable: tableName.Leaf.StartsWith('#'));
        string definition;
        if (parenthesized)
        {
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            definition = context.CanonicalDefinitionFrom(expressionStart, predicate: false) ?? $"({context.SourceTextFrom(expressionStart)})";
            context.MoveNextRequired();
        }
        else
        {
            // Expression.Parse leaves the cursor on the token after the value
            // (the FOR keyword); SourceTextFrom slices to that token, so it
            // captures exactly the value text. Wrap it to mirror the stored
            // parenthesized definition.
            definition = context.CanonicalDefinitionFrom(expressionStart, predicate: false) ?? $"({context.SourceTextFrom(expressionStart)})";
        }
        if (context.Token is not ReservedKeyword { Keyword: Keyword.For })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Name columnNameToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var columnName = columnNameToken.Value;
        context.MoveNextOptional();
        // `WITH VALUES` is accepted after `FOR column` and changes nothing:
        // the column's existing rows keep their values (probed 2026-10-01
        // against SQL Server 2025).
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            var beforeWith = context.SaveCheckpoint();
            if (context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Values })
                context.MoveNextOptional();
            else
                context.RestoreCheckpoint(beforeWith);
        }

        if (context.Batch.IsSkipping)
        {
            // What the column can't hold is refused as the batch compiles,
            // where what no DEFAULT may sit on waits for the statement.
            var bound = bindsAgainst is null ? null : Array.Find(bindsAgainst, column => column is not null && context.DeclaredNames.Equals(column.Name, columnName));
            if (bound is { Computed: null, IsSparse: false, Default: null, Identity: null, Type: not (EncryptedSqlType or VectorSqlType or RowVersionSqlType) })
                RequireDefaultFits(context.Batch, expression, bound.Type);
            return true;
        }

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        AssertConstraintNameUnique(table, explicitName, context.Batch);

        HeapColumn? targetColumn = null;
        foreach (var c in table.Columns)
        {
            if (table.Names.Equals(c.Name, columnName))
            {
                targetColumn = c;
                break;
            }
        }
        if (targetColumn is null)
            throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.DefaultColumnInvalid(columnName, table.Name));
        if (targetColumn.Type is EncryptedSqlType)
            throw SimulatedSqlException.DefaultOnEncryptedColumn(targetColumn.Name, table.Name);
        if (targetColumn.Type is VectorSqlType)
            throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.DefaultColumnInvalid(targetColumn.Name, table.Name, 1));
        // What a DEFAULT declared with the column is refused for, one added to
        // it is too (probed 2026-12-30 against SQL Server 2025).
        if (targetColumn.Computed is not null && !targetColumn.IsColumnSet)
            throw SimulatedSqlException.ConstraintRefusedCompiling(SimulatedSqlException.DefaultColumnInvalid(targetColumn.Name, table.Name));
        if (targetColumn.Type == SqlType.RowVersion)
            throw SimulatedSqlException.DefaultOnTimestampColumn(table.Name, targetColumn.Name);
        if (targetColumn.IsSparse || targetColumn.IsColumnSet)
            throw SimulatedSqlException.SparseColumnWithDefault(targetColumn.Name, table.Name);
        if (targetColumn.Default is not null)
            throw SimulatedSqlException.ColumnAlreadyHasDefault();
        if (targetColumn.Identity is not null)
            throw SimulatedSqlException.DefaultOnIdentityColumn(table.Name, targetColumn.Name);
        RequireDefaultFits(context.Batch, expression, targetColumn.Type);

        var name = explicitName ?? AutoDefaultName(table.Name, targetColumn.Name);
        targetColumn.Default = expression;
        targetColumn.DefaultConstraint = new DefaultConstraint(
            name,
            expression,
            TableDatabaseFor(context.Batch, table.Name, table.OwningDatabase ?? context.CurrentDatabase).AllocateObjectId(),
            isSystemNamed: explicitName is null,
            definition: definition,
            createDate: context.Batch.CurrentStatement.UtcNow);
        return true;
    }

    /// <summary>
    /// Rejects an explicit constraint name another object in the table's
    /// schema holds — a constraint on any of its tables, or a table, view or
    /// other object, since they share one namespace — with Msg 2714 then
    /// Msg 1750; another schema may hold the same name (probed 2026-09-24
    /// against SQL Server 2025). A temp table's constraint names, which real
    /// checks across <c>tempdb</c>, aren't checked.
    /// </summary>
    private static void AssertConstraintNameUnique(HeapTable table, string? candidateName, BatchContext batch)
    {
        if (candidateName is null)
            return;
        if (table.Name.StartsWith('#'))
            ClaimTemporaryConstraintName(batch, candidateName);
        if (table.OwningDatabase is not { } database)
            return;
        foreach (var (_, schema) in database.Schemas)
        {
            if (schema.SchemaId == table.SchemaId && schema.HasNameInSharedNamespace(candidateName))
                throw SimulatedSqlException.ConstraintNameTaken(candidateName);
        }
    }

    private static string AutoDefaultName(string tableName, string columnName, int tempNamePadding = 16)
    {
        var h = Fnv1a32.Initial;
        h.MixTableSeed(tableName);
        h.Mix(columnName);
        return FormatAutoConstraintName("DF__", tableName, columnName, h.Value, tempNamePadding);
    }

    /// <summary>
    /// Linear-scan validation of existing rows against a new PK / UQ
    /// constraint. Raises Msg 1505 on the first duplicate key tuple.
    /// </summary>
    private static void ValidateExistingRowsForKeyConstraint(HeapTable table, KeyConstraint constraint, BatchContext batch)
    {
        // Hashed rather than compared against every prior key — see
        // ValidateExistingRowsForUniqueIndex for why.
        var seen = new HashSet<SqlValueKey>();
        var storedColumns = table.StoredColumns;
        var lobStore = table.Heap;
        SqlValue[]? fullRow = null;
        SqlValue[]? lowestDuplicate = null;
        foreach (var rowBytes in table.Heap.EnumerateRows())
        {
            SqlValue[] key;
            if (constraint.KeysAreStored)
            {
                key = new SqlValue[constraint.StorageOrdinals.Length];
                for (var k = 0; k < constraint.StorageOrdinals.Length; k++)
                    key[k] = RowDecoder.DecodeColumn(storedColumns, rowBytes, constraint.StorageOrdinals[k], lobStore);
            }
            else
            {
                // A key naming a non-persisted computed column exists only on
                // an evaluated full row.
                fullRow = DecodeFullRowWithComputed(table, rowBytes, batch, ref fullRow);
                key = ReadKeyByFullOrdinals(constraint.FullOrdinals, fullRow);
            }

            // The duplicate quoted is the first in key order (see CompareIndexKeys).
            if (!seen.Add(new SqlValueKey(key)) && (lowestDuplicate is null || CompareIndexKeys(key, lowestDuplicate, constraint.IsDescending) < 0))
                lowestDuplicate = key;
        }
        if (lowestDuplicate is not null)
        {
            // A memory-optimized table reports the duplicate as an insert
            // would, naming the table alone (probed 2026-10-02 against SQL
            // Server 2025).
            throw table.IsMemoryOptimized
                ? SimulatedSqlException.ViolationOfKeyConstraint(constraint.Kind == KeyConstraintKind.PrimaryKey ? "PRIMARY KEY" : "UNIQUE KEY", constraint.Name, table.Name, FormatIndexKeyValues(lowestDuplicate))
                : SimulatedSqlException.FollowedByConstraintNotCreated(SimulatedSqlException.DuplicateKeyOnCreate(QualifiedForViolation(table), constraint.Name, FormatIndexKeyValues(lowestDuplicate)));
        }
    }

    /// <summary>
    /// Linear-scan validation against a new CHECK predicate. Raises Msg 547
    /// with the "ALTER TABLE statement" prefix variant when any existing row
    /// evaluates the predicate to <c>false</c>. UNKNOWN passes (matches the
    /// existing CHECK-NULL-semantics rule).
    /// </summary>
    private static void ValidateExistingRowsForCheckConstraint(ParserContext context, HeapTable table, CheckConstraint constraint)
    {
        if (table.Heap.RowCount == 0)
            return;
        foreach (var rowBytes in table.Heap.EnumerateRows())
        {
            var rowValues = new SqlValue[table.Columns.Length];
            for (var c = 0; c < table.Columns.Length; c++)
            {
                var so = table.StorageOrdinals[c];
                rowValues[c] = so < 0
                    ? SqlValue.Null(table.Columns[c].Type)
                    : RowDecoder.DecodeColumn(table.StoredColumns, rowBytes, so, table.Heap);
            }

            SqlValue ResolveByName(MultiPartName reference)
            {
                for (var k = 0; k < table.Columns.Length; k++)
                {
                    if (table.Names.Equals(table.Columns[k].Name, reference.Leaf))
                        return rowValues[k];
                }
                throw SimulatedSqlException.InvalidColumnName(reference);
            }

            var runtime = new RuntimeContext(ResolveByName, context.Batch);
            if (constraint.Predicate.Run(runtime) == false)
            {
                throw SimulatedSqlException.AlterCheckConstraintConflict(
                    constraint.Name,
                    DatabaseNameFor(table),
                    SchemaQualifiedName(table, table.OwningDatabase),
                    constraint.InlineColumn);
            }
        }
    }

    /// <summary>
    /// Linear-scan validation against a new FK. Raises Msg 547 with the
    /// "ALTER TABLE statement" prefix variant on the first orphan child row.
    /// NULL in any FK column skips the check (matches existing FK
    /// enforcement rule).
    /// </summary>
    private static void ValidateExistingRowsForForeignKey(ParserContext context, HeapTable table, ForeignKey fk)
    {
        if (table.Heap.RowCount == 0)
            return;
        foreach (var rowBytes in table.Heap.EnumerateRows())
        {
            var childKey = new SqlValue[fk.ChildColumnOrdinals.Length];
            var anyNull = false;
            for (var k = 0; k < fk.ChildColumnOrdinals.Length; k++)
            {
                var fullOrdinal = fk.ChildColumnOrdinals[k];
                var so = table.StorageOrdinals[fullOrdinal];
                var v = so < 0
                    ? SqlValue.Null(table.Columns[fullOrdinal].Type)
                    : RowDecoder.DecodeColumn(table.StoredColumns, rowBytes, so, table.Heap);
                if (v.IsNull)
                {
                    anyNull = true;
                    break;
                }
                childKey[k] = v;
            }
            if (anyNull)
                continue;
            if (!ParentRowMatches(fk, childKey))
            {
                var (parentQualified, childColumnPhrase) = FormatForeignKeyTarget(fk, context.CurrentDatabase);
                throw SimulatedSqlException.AlterForeignKeyConflict(
                    fk.Name, DatabaseNameFor(table), parentQualified, childColumnPhrase, fk.IsSelfReferencing);
            }
        }
    }

    private static bool ParentRowMatches(ForeignKey fk, SqlValue[] childKey)
    {
        var parent = fk.ReferencedTable;
        foreach (var parentRowBytes in parent.Heap.EnumerateRows())
        {
            var match = true;
            for (var k = 0; k < fk.ReferencedColumnOrdinals.Length; k++)
            {
                var parentOrdinal = fk.ReferencedColumnOrdinals[k];
                var so = parent.StorageOrdinals[parentOrdinal];
                var v = so < 0
                    ? SqlValue.Null(parent.Columns[parentOrdinal].Type)
                    : RowDecoder.DecodeColumn(parent.StoredColumns, parentRowBytes, so, parent.Heap);
                if (!v.Equals(childKey[k]))
                {
                    match = false;
                    break;
                }
            }
            if (match)
                return true;
        }
        return false;
    }

    private static (string Parent, string? ColumnPhrase) FormatForeignKeyTarget(ForeignKey fk, Database database)
    {
        var parentName = SchemaQualifyTableName(fk.ReferencedTable, database);
        if (fk.ReferencedColumnOrdinals.Length == 1)
        {
            var col = fk.ReferencedTable.Columns[fk.ReferencedColumnOrdinals[0]].Name;
            return (parentName, col);
        }
        return (parentName, null);
    }

    /// <summary>One name of an <c>ALTER TABLE … DROP</c>'s list.</summary>
    private readonly struct DroppedItem(string name, bool isColumn, bool ifExists, DroppedIndexOptions indexOptions)
    {
        public readonly string Name = name;

        public readonly bool IsColumn = isColumn;

        /// <summary>Whether <c>IF EXISTS</c> stands ahead of this very name, the only one it covers.</summary>
        public readonly bool IfExists = ifExists;

        /// <summary>What the <c>WITH (…)</c> after a constraint's name asks of the index a key drops.</summary>
        public readonly DroppedIndexOptions IndexOptions = indexOptions;
    }

    /// <summary>The options of a dropped key's index that a nonclustered one refuses.</summary>
    [Flags]
    private enum DroppedIndexOptions : byte
    {
        None,

        /// <summary><c>ONLINE = ON</c>.</summary>
        Online = 1,

        /// <summary><c>MAXDOP</c> or <c>MOVE TO</c>.</summary>
        ClusteredOnly = 2,
    }

    /// <summary>
    /// Parses <c>ALTER TABLE [schema.]name DROP { [CONSTRAINT] [IF EXISTS]
    /// name | COLUMN [IF EXISTS] name } [, …]</c>, cursor on <c>DROP</c> on
    /// entry, and works through the list in the order it is written, each item
    /// meeting what those ahead of it left: <c>DROP CONSTRAINT ck, COLUMN
    /// a</c> takes the column its constraint held. One that fails undoes the
    /// statement (probed 2026-10-01 and 2026-12-31 against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// Name lookup walks all four constraint families on the target table:
    /// <see cref="HeapTable.KeyConstraints"/>, <see cref="HeapTable.CheckConstraints"/>,
    /// <see cref="HeapTable.OutgoingForeignKeys"/>, and each column's
    /// <see cref="HeapColumn.DefaultConstraint"/>.
    /// </remarks>
    private static bool TryParseAlterTableDropConstraint(ParserContext context, MultiPartName tableName)
    {
        context.MoveNextRequired();
        if (AtPeriodClause(context))
            return ParseDropPeriod(context, tableName);
        if (context.Token is ReservedKeyword { Keyword: Keyword.Index })
            return TryParseAlterTableDropIndexes(context, tableName);

        var items = ParseDroppedItems(context);
        if (context.Batch.IsSkipping)
            return true;
        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());

        var changed = false;
        var mark = new DdlUndoMark(context.Batch);
        for (var i = 0; i < items.Length;)
        {
            var end = i + 1;
            while (end < items.Length && items[end].IsColumn == items[i].IsColumn)
                end++;
            // The first of several changes is undone if a later one fails.
            if (i == 0 && end < items.Length)
                RecordTableDdlUndo(context, table);
            try
            {
                changed |= items[i].IsColumn ? DropColumns(context, table, items.AsSpan(i, end - i)) : DropConstraints(context, tableName, table, items.AsSpan(i, end - i));
            }
            catch (SimulatedSqlException) when (i > 0)
            {
                mark.Undo();
                throw;
            }
            i = end;
        }
        if (!changed)
            LetChangedTableNameGo(context.Batch);
        return true;
    }

    /// <summary>
    /// Reads the list, cursor on its first token. A name with no
    /// <c>COLUMN</c> or <c>CONSTRAINT</c> of its own is what the one before it
    /// is, the first a constraint, and has no <c>IF EXISTS</c>.
    /// </summary>
    private static DroppedItem[] ParseDroppedItems(ParserContext context)
    {
        var items = new List<DroppedItem>();
        var isColumn = false;
        while (true)
        {
            var ifExists = false;
            if (context.Token is ReservedKeyword { Keyword: Keyword.Column or Keyword.Constraint } kind)
            {
                isColumn = kind.Keyword == Keyword.Column;
                if (context.GetNextRequired() is ReservedKeyword { Keyword: Keyword.If })
                {
                    if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Exists })
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    ifExists = true;
                    context.MoveNextRequired();
                }
            }
            // A graph pseudo-column is no column to name here: Msg 102 at it
            // (probed 2026-10-05 against SQL Server 2025).
            if (context.Token is not Name name || (isColumn && name is UnquotedString { Value: ['$', ..] }))
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            items.Add(new(name.Value, isColumn, ifExists, isColumn ? DroppedIndexOptions.None : ReadDroppedIndexOptions(context)));
            if (context.Token is not Operator { Character: ',' })
                break;
            context.MoveNextRequired();
        }
        // Nothing follows the list, and a token that does is the syntax error
        // at it ahead of any name the list misses (probed 2026-10-21 against
        // SQL Server 2025: `DROP COLUMN missing b` is near 'b').
        if (!EndsStatement(context.Token) && !IsLabelDeclaration(context))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        for (var i = 1; i < items.Count; i++)
        {
            if (items.FindIndex(item => context.DeclaredNames.Equals(item.Name, items[i].Name)) < i)
                throw SimulatedSqlException.DuplicateNameInStatement(items[i].Name);
        }
        return items.Count > 1 && items.Exists(static item => item.IndexOptions.HasFlag(DroppedIndexOptions.Online))
            ? throw SimulatedSqlException.OnlineChangeStandsAlone()
            : [.. items];
    }

    /// <summary>
    /// Reads the <c>WITH (…)</c> of the index a dropped key constraint goes
    /// with. None changes what the simulator does, but a nonclustered index
    /// refuses all but <c>ONLINE = OFF</c> and a compression (probed
    /// 2026-12-31 against SQL Server 2025).
    /// </summary>
    private static DroppedIndexOptions ReadDroppedIndexOptions(ParserContext context)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            return DroppedIndexOptions.None;
        var start = context.SaveCheckpoint();
        _ = ParseOptionalIndexWithClause(context);
        var end = context.Token?.StartIndex ?? int.MaxValue;
        var after = context.SaveCheckpoint();
        context.RestoreCheckpoint(start);
        var options = DroppedIndexOptions.None;
        while (context.Token is { } token && token.StartIndex < end)
        {
            var online = IsKeyWord(token, "ONLINE");
            if (IsKeyWord(token, "MAXDOP") || IsKeyWord(token, "MOVE"))
                options |= DroppedIndexOptions.ClusteredOnly;
            context.MoveNextOptional();
            if (online && context.Token is Operator { Character: '=' })
            {
                context.MoveNextOptional();
                if (context.Token is ReservedKeyword { Keyword: Keyword.On })
                    options |= DroppedIndexOptions.Online;
            }
        }
        context.RestoreCheckpoint(after);
        return options;
    }

    /// <summary>
    /// Drops the constraints <paramref name="items"/> names: every one is
    /// found first, one that isn't being Msg 3728 and one a foreign key
    /// references Msg 3725. False when an <c>IF EXISTS</c> left none to drop.
    /// </summary>
    private static bool DropConstraints(ParserContext context, MultiPartName tableName, HeapTable table, ReadOnlySpan<DroppedItem> items)
    {
        var planned = new List<DropConstraintAction>();
        foreach (var item in items)
        {
            var name = item.Name;
            var action = FindConstraintByName(table, name);
            if (action.Family == DropConstraintFamily.None)
            {
                if (item.IfExists)
                    continue;
                throw context.Batch.TryResolveSchema(tableName, out var schema) && schema.HasConstraintNamed(name)
                    ? SimulatedSqlException.ConstraintNotOfTable(name, table.Name)
                    : SimulatedSqlException.NotAConstraint(name);
            }
            if (action.Family == DropConstraintFamily.Key && IsKeyReferencedByForeignKey(table, action.Key!, out var refTable, out var refFkName))
                throw SimulatedSqlException.ConstraintReferencedByForeignKey(action.Key!.Name, refTable, refFkName);
            if (action.Key is { } keyedIndex && table.FullTextIndex is { } fullText
                && context.Batch.CurrentDatabase.Collation.Equals(keyedIndex.Name, fullText.KeyIndexName))
            {
                throw SimulatedSqlException.FullTextKeyConstraintDropped(keyedIndex.Name, table.Name);
            }
            if (action.Key is { } captureKey && table.CaptureInstances.Length != 0
                && context.Connection.Simulation.CaptureGoesBy(context.Batch, table, captureKey.Name))
            {
                throw SimulatedSqlException.CdcKeyInUse(captureKey.Name, $"{QuoteIdentifier(SchemaNameOf(context.Batch.DatabaseFor(table), table))}.{QuoteIdentifier(table.Name)}");
            }
            if (action.Key is { Kind: KeyConstraintKind.PrimaryKey } && table.ChangeTracking is not null)
                throw SimulatedSqlException.ChangeTrackedPrimaryKeyDrop(action.Key.Name, table.Name);
            if (action.Key is { Kind: KeyConstraintKind.PrimaryKey } && (!table.XmlIndexes.IsEmpty || !table.SpatialIndexes.IsEmpty))
                throw SimulatedSqlException.PrimaryKeyDropBlockedByXmlOrSpatialIndex(action.Key.Name);
            if (action.Key is { Kind: KeyConstraintKind.PrimaryKey } && !table.JsonIndexes.IsEmpty)
                throw SimulatedSqlException.PrimaryKeyDropBlockedByJsonIndex(action.Key.Name);
            if (action.Key is { Kind: KeyConstraintKind.PrimaryKey } && !table.VectorIndexes.IsEmpty)
                throw SimulatedSqlException.PrimaryKeyDropBlockedByVectorIndex(action.Key.Name);
            if (action.Key is { IsClustered: false } && item.IndexOptions != DroppedIndexOptions.None)
            {
                throw item.IndexOptions.HasFlag(DroppedIndexOptions.Online)
                    ? SimulatedSqlException.FollowedByConstraintNotDropped(SimulatedSqlException.OnlyClusteredIndexDropsOnline())
                    : SimulatedSqlException.DropNonClusteredWithClusteredClause(action.Key.Name);
            }
            planned.Add(action);
            context.AlterTableActions?.DroppedConstraints.Add(name);
        }

        foreach (var action in planned)
            ApplyDropConstraint(context.Batch, table, action);
        return planned.Count > 0;
    }

    /// <summary>
    /// Parses <c>ALTER TABLE … (CHECK | NOCHECK) CONSTRAINT (ALL | name [,…])</c>.
    /// Cursor on <c>CHECK</c> or <c>NOCHECK</c> on entry. <paramref name="disable"/>
    /// flips <see cref="ForeignKey.IsDisabled"/> / <see cref="CheckConstraint.IsDisabled"/>;
    /// <paramref name="revalidate"/> (only true under <c>WITH CHECK</c>
    /// prefix) re-runs the existing-row scan and clears <see cref="ForeignKey.IsNotTrusted"/>
    /// / <see cref="CheckConstraint.IsNotTrusted"/> on success.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Behavior matrix (probe-confirmed against SQL Server 2025):
    /// </para>
    /// <list type="bullet">
    /// <item><c>NOCHECK CONSTRAINT name</c> → IsDisabled = true, IsNotTrusted = true.</item>
    /// <item><c>CHECK CONSTRAINT name</c> (bare) → IsDisabled = false; IsNotTrusted untouched (stays true if the constraint had been disabled before).</item>
    /// <item><c>WITH CHECK CHECK CONSTRAINT name</c> → IsDisabled = false; revalidate existing rows. On Msg 547 conflict, raise; on success, IsNotTrusted = false.</item>
    /// </list>
    /// <para>
    /// <c>ALL</c> targets every FK + CHECK on the table. Multi-name
    /// resolution is atomic: any missing name (Msg 4917) prevents all
    /// mutations.
    /// </para>
    /// </remarks>
    private static bool TryParseAlterTableTrustToggle(ParserContext context, MultiPartName tableName, bool disable, bool revalidate)
    {
        // Cursor on CHECK or NOCHECK; advance to CONSTRAINT.
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Constraint })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
        var allMode = false;
        var names = new List<string>();
        if (context.Token is ReservedKeyword { Keyword: Keyword.All })
        {
            allMode = true;
            context.MoveNextOptional();
        }
        else
        {
            if (context.Token is not Name firstName)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            names.Add(firstName.Value);
            context.MoveNextOptional();
            while (context.Token is Operator { Character: ',' })
            {
                if (context.GetNextRequired() is not Name next)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                names.Add(next.Value);
                context.MoveNextOptional();
            }
        }

        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        if (context.AlterTableActions is { } actions)
        {
            actions.Toggle = disable ? "Disable" : "Enable";
            actions.ToggleNames = allMode ? null : names;
        }

        // Two-pass resolve: gather targets first; any miss raises Msg 4917
        // before any mutation (atomicity).
        var fkTargets = new List<ForeignKey>();
        var ckTargets = new List<CheckConstraint>();
        var edgeTargets = new List<EdgeConstraint>();
        if (allMode)
        {
            fkTargets.AddRange(table.OutgoingForeignKeys);
            ckTargets.AddRange(table.CheckConstraints);
            edgeTargets.AddRange(table.EdgeConstraints);
            if (fkTargets.Count + ckTargets.Count + edgeTargets.Count == 0)
                VersionStore.KeepDefinitions(context.Batch);
        }
        else
        {
            foreach (var name in names)
            {
                var matchedFk = false;
                foreach (var fk in table.OutgoingForeignKeys)
                {
                    if (table.Names.Equals(fk.Name, name))
                    {
                        fkTargets.Add(fk);
                        matchedFk = true;
                        break;
                    }
                }
                if (matchedFk)
                    continue;
                var matchedCk = false;
                foreach (var ck in table.CheckConstraints)
                {
                    if (table.Names.Equals(ck.Name, name))
                    {
                        ckTargets.Add(ck);
                        matchedCk = true;
                        break;
                    }
                }
                if (matchedCk)
                    continue;
                // An edge constraint toggles as the other two do (probed
                // 2026-09-27 against SQL Server 2025).
                if (table.EdgeConstraints.Find(edge => context.Batch.CurrentDatabase.Collation.Equals(edge.Name, name)) is not { } matchedEdge)
                {
                    var collation = context.Batch.CurrentDatabase.Collation;
                    throw table.KeyConstraints.Exists(key => collation.Equals(key.Name, name))
                        || Array.Exists(table.Columns, column => column.DefaultConstraint is { } defaultConstraint && collation.Equals(defaultConstraint.Name, name))
                        ? SimulatedSqlException.ConstraintCannotBeToggled(name)
                        : SimulatedSqlException.ConstraintDoesNotExist(name);
                }
                edgeTargets.Add(matchedEdge);
            }
        }

        // Apply. For revalidate, the scan runs against each target with
        // IsDisabled cleared, through the validation helpers ADD CONSTRAINT
        // uses. Either direction of the toggle
        // advances the constraint's own modify_date (probe-confirmed; the
        // parent table's advances too, through the ALTER TABLE path).
        var toggledAt = context.Batch.CurrentStatement.UtcNow;
        foreach (var fk in fkTargets)
        {
            if (disable)
            {
                fk.IsDisabled = true;
                fk.IsNotTrusted = true;
            }
            else
            {
                if (revalidate)
                {
                    // Temporarily lift IsDisabled so the validation scan
                    // doesn't accidentally early-exit on the table's other
                    // disabled constraints (the helper only scans this FK).
                    ValidateExistingRowsForForeignKey(context, table, fk);
                    fk.IsNotTrusted = fk.NotForReplication;
                }
                fk.IsDisabled = false;
            }
            fk.ModifyDate = toggledAt;
        }
        foreach (var ck in ckTargets)
        {
            if (disable)
            {
                ck.IsDisabled = true;
                ck.IsNotTrusted = true;
            }
            else
            {
                if (revalidate)
                {
                    ValidateExistingRowsForCheckConstraint(context, table, ck);
                    ck.IsNotTrusted = ck.NotForReplication;
                }
                ck.IsDisabled = false;
            }
            ck.ModifyDate = toggledAt;
        }
        foreach (var edge in edgeTargets)
        {
            if (disable)
            {
                edge.IsDisabled = true;
                edge.IsNotTrusted = true;
            }
            else
            {
                if (revalidate)
                {
                    ValidateExistingEdges(context, table, edge);
                    edge.IsNotTrusted = false;
                }
                edge.IsDisabled = false;
            }
            edge.ModifyDate = toggledAt;
        }
        return true;
    }

    private enum DropConstraintFamily { None, Key, Check, ForeignKey, Default, Edge }

    private sealed class DropConstraintAction(DropConstraintFamily family, KeyConstraint? key, CheckConstraint? check, ForeignKey? foreignKey, HeapColumn? defaultColumn, EdgeConstraint? edge = null)
    {
        public readonly DropConstraintFamily Family = family;
        public readonly KeyConstraint? Key = key;
        public readonly CheckConstraint? Check = check;
        public readonly ForeignKey? ForeignKey = foreignKey;
        public readonly HeapColumn? DefaultColumn = defaultColumn;
        public readonly EdgeConstraint? Edge = edge;
    }

    private static DropConstraintAction FindConstraintByName(HeapTable table, string name)
    {
        var collation = table.Names;
        foreach (var k in table.KeyConstraints)
        {
            if (collation.Equals(k.Name, name))
                return new DropConstraintAction(DropConstraintFamily.Key, k, null, null, null);
        }
        foreach (var ck in table.CheckConstraints)
        {
            if (collation.Equals(ck.Name, name))
                return new DropConstraintAction(DropConstraintFamily.Check, null, ck, null, null);
        }
        foreach (var fk in table.OutgoingForeignKeys)
        {
            if (collation.Equals(fk.Name, name))
                return new DropConstraintAction(DropConstraintFamily.ForeignKey, null, null, fk, null);
        }
        foreach (var col in table.Columns)
        {
            if (col.DefaultConstraint is { } df && collation.Equals(df.Name, name))
                return new DropConstraintAction(DropConstraintFamily.Default, null, null, null, col);
        }
        foreach (var ec in table.EdgeConstraints)
        {
            if (collation.Equals(ec.Name, name))
                return new DropConstraintAction(DropConstraintFamily.Edge, null, null, null, null, ec);
        }
        return new DropConstraintAction(DropConstraintFamily.None, null, null, null, null);
    }

    /// <summary>
    /// True iff some incoming FK is bound to a PK / UQ of the given table. Returns the offending child-table name + FK name for the Msg 3725
    /// payload via out params on the first match.
    /// </summary>
    private static bool IsKeyReferencedByForeignKey(HeapTable table, KeyConstraint key, out string referencingTable, out string referencingFkName)
    {
        table.SettleIndexIds();
        foreach (var fk in table.IncomingForeignKeys)
        {
            if (fk.KeyIndexId == key.IndexId)
            {
                referencingTable = fk.ChildTable.Name;
                referencingFkName = fk.Name;
                return true;
            }
        }
        referencingTable = "";
        referencingFkName = "";
        return false;
    }

    private static void ApplyDropConstraint(BatchContext batch, HeapTable table, DropConstraintAction action)
    {
        HoldTemporaryConstraintNames(batch, table, action.Key?.Name ?? action.Check?.Name ?? action.DefaultColumn?.DefaultConstraint?.Name ?? "");
        switch (action.Family)
        {
            case DropConstraintFamily.Key:
                table.SettleIndexIds();
                _ = table.KeyConstraints.Remove(action.Key!);
                if (action.Key!.IsClustered)
                    NoteClusteredIndexDropped(batch, table);
                break;
            case DropConstraintFamily.Check:
                _ = table.CheckConstraints.Remove(action.Check!);
                break;
            case DropConstraintFamily.ForeignKey:
                _ = table.OutgoingForeignKeys.Remove(action.ForeignKey!);
                _ = action.ForeignKey!.ReferencedTable.IncomingForeignKeys.Remove(action.ForeignKey!);
                break;
            case DropConstraintFamily.Default:
                action.DefaultColumn!.Default = null;
                action.DefaultColumn.DefaultConstraint = null;
                break;
            case DropConstraintFamily.Edge:
                _ = table.EdgeConstraints.Remove(action.Edge!);
                break;
        }
    }

    /// <summary>
    /// Parses <c>ALTER TABLE … ADD PERIOD FOR SYSTEM_TIME (startCol, endCol)</c>
    /// — the inverse of <see cref="ParseDropPeriod"/>, and the statement WWI's
    /// <c>DataLoadSimulation.ReactivateTemporalTablesAfterDataLoad</c> re-arms
    /// its temporal tables with. Both named columns become <c>GENERATED ALWAYS
    /// AS ROW START | END</c>, so <c>sys.periods</c> gains its row and an
    /// <c>INSERT</c> that omits them fills them the way a versioned table's
    /// does. Naming the same column twice is legal, as it is on real.
    /// </summary>
    /// <remarks>
    /// The checks run in real's own probed order: the table already carrying a
    /// period is <b>Msg 13597</b> ahead of everything; then, start column then
    /// end column, the column must exist (<b>Msg 4924</b> — a computed column
    /// counts as absent), be <c>datetime2</c> (<b>Msg 13501</b>) and be NOT NULL
    /// (<b>Msg 13587</b>); then the two precisions must agree (<b>Msg 13513</b>);
    /// then no existing row may carry an end value short of the maximum its
    /// precision can hold (<b>Msg 13575</b>, which an empty table passes).
    /// </remarks>
    private static bool ParseAddPeriod(ParserContext context, MultiPartName tableName)
    {
        var (startName, endName) = ParsePeriodColumnNames(context);
        // Another element after the period makes it one of an ADD list.
        if (context.Token is Operator { Character: ',' })
        {
            context.MoveNextRequired();
            var added = new AddedColumns(context, tableName);
            added.PendingPeriod.Add((startName, endName));
            while (true)
            {
                added.ParseOne(context);
                if (context.Token is not Operator { Character: ',' })
                    break;
                context.MoveNextRequired();
            }
            if (context.Batch.IsSkipping)
                return true;
            var columnsUndo = ApplyAddedColumns(context, added, primaryKeyColumns: null, constraintNames: null);
            try
            {
                ApplyAddedPeriod(context, added);
            }
            catch
            {
                columnsUndo.Restore();
                throw;
            }
            return true;
        }

        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        if (table.PeriodColumns is not null)
            throw SimulatedSqlException.TemporalPeriodAlreadyDefined(QualifyTableName(table, context.CurrentDatabase));

        var collation = table.Names;
        var startOrdinal = RequirePeriodColumn(table, collation, startName, tableName.Leaf, missingState: 5);
        var endOrdinal = RequirePeriodColumn(table, collation, endName, tableName.Leaf, missingState: 6);
        if (((DateTime2SqlType)table.Columns[startOrdinal].Type).precision
            != ((DateTime2SqlType)table.Columns[endOrdinal].Type).precision)
        {
            throw SimulatedSqlException.TemporalPeriodColumnPrecisionMismatch();
        }

        RequireEveryRowAtMaxPeriodEnd(table, endOrdinal, QualifyTableName(table, context.CurrentDatabase));
        RequireNoOpenRowStartingInFuture(context, table, startOrdinal);

        // End first, so the degenerate `(vf, vf)` real accepts leaves the one
        // column marked ROW START, as real leaves it.
        var columns = (HeapColumn[])table.Columns.Clone();
        columns[endOrdinal] = WithGeneratedAlways(columns[endOrdinal], GeneratedAlwaysAsRow.End);
        columns[startOrdinal] = WithGeneratedAlways(columns[startOrdinal], GeneratedAlwaysAsRow.Start);
        table.Columns = columns;
        table.PeriodColumns = (startOrdinal, endOrdinal);
        table.RecomputeStorageProjections();
        return true;
    }

    /// <summary>
    /// Whether the cursor is on the <c>PERIOD</c> that opens <c>PERIOD FOR
    /// SYSTEM_TIME</c>: the word isn't reserved, and names a column or a
    /// constraint anywhere else.
    /// </summary>
    private static bool AtPeriodClause(ParserContext context) =>
        context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Period } && PeekKeyword(context) == Keyword.For;

    /// <summary>
    /// Reads <c>PERIOD FOR SYSTEM_TIME (start, end)</c> from the <c>PERIOD</c>
    /// word, leaving the cursor on the token after the closing parenthesis.
    /// </summary>
    private static (string Start, string End) ParsePeriodColumnNames(ParserContext context)
    {
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.For })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not UnquotedString { ContextualKeyword: ContextualKeyword.System_Time })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Name startName)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Name endName)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
        return (startName.Value, endName.Value);
    }

    /// <summary>
    /// Settles the period an <c>ALTER TABLE … ADD</c> list declared beside its
    /// <c>GENERATED ALWAYS AS ROW START | END</c> columns, once they are added:
    /// the pair is checked as <c>CREATE TABLE</c> checks one — a generated
    /// column without a period is Msg 13509 — and the rows the defaults filled
    /// meet <c>ADD PERIOD</c>'s own conditions.
    /// </summary>
    private static void ApplyAddedPeriod(ParserContext context, AddedColumns columns)
    {
        var table = columns.Table;
        RejectRepeatedLedgerColumns(table.Columns);
        if (columns.PendingPeriod.Count == 0 && !Array.Exists(table.Columns, static column => column.GeneratedAs.IsPeriod()))
            return;
        if (table.PeriodColumns is not null && columns.PendingPeriod.Count > 0)
            throw SimulatedSqlException.TemporalPeriodAlreadyDefined(QualifyTableName(table, context.CurrentDatabase));
        if (table.PeriodColumns is not null)
            return;
        if (ResolvePeriodColumns(context.CurrentDatabase.Collation, [.. table.Columns], columns.PendingPeriod) is not { } period)
            return;
        var qualified = QualifyTableName(table, context.CurrentDatabase);
        RequireEveryRowAtMaxPeriodEnd(table, period.EndOrdinal, qualified);
        RequireNoOpenRowStartingInFuture(context, table, period.StartOrdinal);
        table.PeriodColumns = period;
    }

    /// <summary>
    /// Raises Msg 13542 when an open row — every row, once the end check has
    /// passed — starts its period after the statement's time (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    private static void RequireNoOpenRowStartingInFuture(ParserContext context, HeapTable table, int startOrdinal)
    {
        var now = context.Batch.CurrentStatement.UtcNow;
        var storageOrdinal = table.StorageOrdinals[startOrdinal];
        foreach (var row in table.Heap.EnumerateRows())
        {
            var value = RowDecoder.DecodeColumn(table.StoredColumns, row, storageOrdinal, table.Heap);
            if (!value.IsNull && value.AsDateTime2 > now)
                throw SimulatedSqlException.AddPeriodStartInFuture(QualifyTableName(table, context.CurrentDatabase));
        }
    }

    /// <summary>
    /// The ordinal of <paramref name="columnName"/> on <paramref name="table"/>,
    /// checked against everything a period column has to be. A computed column
    /// reports as absent — real doesn't offer one as a candidate.
    /// </summary>
    private static int RequirePeriodColumn(HeapTable table, Collation collation, string columnName, string tableLeaf, byte missingState)
    {
        for (var i = 0; i < table.Columns.Length; i++)
        {
            var column = table.Columns[i];
            if (!collation.Equals(column.Name, columnName) || column.Computed is not null)
                continue;
            // ADD PERIOD reports the type at state 3 (probed 2026-10-04 against
            // SQL Server 2025).
            if (column.Type is not DateTime2SqlType)
                throw SimulatedSqlException.TemporalGeneratedColumnInvalidType(column.Name, state: 3);
            return column.Nullable
                ? throw SimulatedSqlException.TemporalPeriodColumnNullable(column.Name, state: 3)
                : i;
        }

        throw SimulatedSqlException.AddPeriodColumnDoesNotExist(columnName, tableLeaf, missingState);
    }

    /// <summary>
    /// Raises Msg 13575 when any existing row's end-of-period value falls short
    /// of the maximum its declared precision can hold — real's own precondition
    /// for adopting the column as a row-end (probe-confirmed at both
    /// <c>datetime2(7)</c> and <c>datetime2(3)</c>, and an empty table passes).
    /// </summary>
    private static void RequireEveryRowAtMaxPeriodEnd(HeapTable table, int endOrdinal, string qualifiedTableName)
    {
        var endType = (DateTime2SqlType)table.Columns[endOrdinal].Type;
        var maxEnd = System.DateTime.MaxValue.AddTicks(-(System.DateTime.MaxValue.Ticks % endType.ticksPerUnit));
        var storageOrdinal = table.StorageOrdinals[endOrdinal];
        foreach (var row in table.Heap.EnumerateRows())
        {
            var value = RowDecoder.DecodeColumn(table.StoredColumns, row, storageOrdinal, table.Heap);
            if (value.IsNull || value.AsDateTime2 != maxEnd)
                throw SimulatedSqlException.AddPeriodEndNotMaxDatetime(qualifiedTableName);
        }
    }

    /// <summary>
    /// A copy of <paramref name="column"/> carrying <paramref name="generatedAs"/>,
    /// the inverse of <see cref="WithoutGeneratedAlways"/> and keeping the same
    /// <c>column_id</c> the drop preserves.
    /// </summary>
    private static HeapColumn WithGeneratedAlways(HeapColumn column, GeneratedAlwaysAsRow generatedAs) =>
        new(column.Name,
            column.Type,
            column.MaxLength,
            column.Nullable,
            identity: column.Identity,
            defaultExpression: column.Default,
            generatedAs: generatedAs,
            collation: column.Collation,
            isRowGuidCol: column.IsRowGuidCol,
            spelledNumeric: column.SpelledNumeric)
        {
            DefaultConstraint = column.DefaultConstraint,
            BoundDefault = column.BoundDefault,
            BoundRule = column.BoundRule,
            ColumnId = column.ColumnId,
            IsSparse = column.IsSparse,
            MaskingFunction = column.MaskingFunction,
            Sensitivity = column.Sensitivity,
        };

    /// <summary>
    /// Parses <c>ALTER TABLE … DROP PERIOD FOR SYSTEM_TIME</c>. The period row
    /// goes and its two columns become ordinary ones — they keep their type and
    /// nullability but lose <c>GENERATED ALWAYS AS ROW START | END</c>, so
    /// <c>sys.periods</c> empties and <c>sys.tables.temporal_type</c> reads
    /// <c>NON_TEMPORAL_TABLE</c> (probe-confirmed). Storage is untouched: both
    /// columns were stored either way.
    /// </summary>
    /// <remarks>
    /// Two refusals, both probe-confirmed verbatim and both naming the table
    /// three-part: <b>Msg 13592</b> while system versioning is still on — the
    /// period is what versioning reads, so <c>SET (SYSTEM_VERSIONING = OFF)</c>
    /// has to come first — and <b>Msg 13593</b> when there is no period, which a
    /// table that never had one and one already dropped report alike.
    /// </remarks>
    private static bool ParseDropPeriod(ParserContext context, MultiPartName tableName)
    {
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.For })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not UnquotedString { ContextualKeyword: ContextualKeyword.System_Time })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();

        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        var qualified = QualifyTableName(table, context.CurrentDatabase);
        if (table.SystemVersioning is not null)
            throw SimulatedSqlException.CannotDropPeriodWhileVersioned(qualified);
        if (table.PeriodColumns is not { } period)
            throw SimulatedSqlException.PeriodDoesNotExist(qualified);

        var columns = (HeapColumn[])table.Columns.Clone();
        columns[period.StartOrdinal] = WithoutGeneratedAlways(columns[period.StartOrdinal]);
        columns[period.EndOrdinal] = WithoutGeneratedAlways(columns[period.EndOrdinal]);
        table.Columns = columns;
        table.PeriodColumns = null;
        table.PeriodInheritedFromBase = false;
        table.RecomputeStorageProjections();
        return true;
    }

    /// <summary>
    /// A copy of <paramref name="column"/> with its <c>GENERATED ALWAYS AS ROW
    /// START | END</c> marker cleared, keeping everything the catalog reports
    /// about it otherwise — including its <c>column_id</c>, which real preserves
    /// across the drop.
    /// </summary>
    private static HeapColumn WithoutGeneratedAlways(HeapColumn column) =>
        new(column.Name,
            column.Type,
            column.MaxLength,
            column.Nullable,
            identity: column.Identity,
            defaultExpression: column.Default,
            collation: column.Collation,
            isRowGuidCol: column.IsRowGuidCol,
            spelledNumeric: column.SpelledNumeric)
        {
            DefaultConstraint = column.DefaultConstraint,
            BoundDefault = column.BoundDefault,
            BoundRule = column.BoundRule,
            ColumnId = column.ColumnId,
            IsSparse = column.IsSparse,
            MaskingFunction = column.MaskingFunction,
            Sensitivity = column.Sensitivity,
        };
}
