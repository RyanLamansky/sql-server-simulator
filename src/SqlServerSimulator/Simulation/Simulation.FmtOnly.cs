using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;

namespace SqlServerSimulator;

// SET FMTONLY ON: the batch is described rather than run. SqlClient asks for it
// with CommandBehavior.SchemaOnly and SqlBulkCopy, and the engine itself for
// sp_describe_first_result_set, sp_prepare and an OPENQUERY's columns.
partial class Simulation
{
    /// <summary>What a statement does under <c>SET FMTONLY ON</c>.</summary>
    private enum FmtOnlyTreatment
    {
        /// <summary>Nothing: it is read for its syntax and passed over.</summary>
        PassOver,

        /// <summary>Its result set goes out without a row and its write isn't made.</summary>
        Describe,

        /// <summary>It runs, as a variable's assignment does, or its parts are walked, whichever way it would have branched.</summary>
        Walk,
    }

    /// <summary>
    /// How the statement at the cursor is treated while the session is under
    /// <c>SET FMTONLY ON</c>. Real walks the batch in its text's order and
    /// meets every statement once: both branches of an <c>IF</c>, a loop's
    /// body, a <c>CATCH</c> block, what a <c>RETURN</c>, <c>GOTO</c>,
    /// <c>BREAK</c> or <c>THROW</c> would have left behind, and the body of
    /// every procedure and dynamic batch. Queries and writes give their
    /// columns, variables take their values, and nothing else has any effect:
    /// not DDL, not <c>BEGIN TRAN</c>, not another <c>SET</c>, not
    /// <c>PRINT</c> (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    private static FmtOnlyTreatment TreatmentUnderFmtOnly(ParserContext context, bool atBatchStart) => context.Token switch
    {
        Operator { Character: '(' } => FmtOnlyTreatment.Describe,
        UnquotedString when BrokerStatementAt(context) is not BrokerStatement.None and var broker =>
            broker == BrokerStatement.Receive ? FmtOnlyTreatment.Describe : FmtOnlyTreatment.PassOver,
        UnquotedString { ContextualKeyword: ContextualKeyword.Disable or ContextualKeyword.Enable or ContextualKeyword.Throw } => FmtOnlyTreatment.PassOver,
        Name or AtPrefixedString => atBatchStart && !IsLabelDeclaration(context) ? FmtOnlyTreatment.Walk : FmtOnlyTreatment.PassOver,
        ReservedKeyword { Keyword: var keyword } => keyword switch
        {
            Keyword.Begin => PeekAfterLead(context) is ReservedKeyword { Keyword: Keyword.Distributed or Keyword.Tran or Keyword.Transaction }
                || BrokerStatementAt(context) is not BrokerStatement.None
                    ? FmtOnlyTreatment.PassOver
                    : FmtOnlyTreatment.Walk,
            Keyword.Declare => PeekAfterLead(context) is AtPrefixedString ? FmtOnlyTreatment.Walk : FmtOnlyTreatment.PassOver,
            Keyword.Delete or Keyword.Insert or Keyword.Merge or Keyword.Select => FmtOnlyTreatment.Describe,
            Keyword.Exec or Keyword.Execute => PeekAfterLead(context) is ReservedKeyword { Keyword: Keyword.As } ? FmtOnlyTreatment.PassOver : FmtOnlyTreatment.Walk,
            Keyword.If or Keyword.While => FmtOnlyTreatment.Walk,
            // SET FMTONLY OFF ends the walk wherever it stands: hence the
            // IF 1 = 0 SET FMTONLY OFF a procedure opens with to run for real
            // when it would only be described.
            Keyword.Set => PeekAfterLead(context) switch
            {
                AtPrefixedString => FmtOnlyTreatment.Walk,
                Name { Value: var option } when BuiltInToken.Equals(option, "FMTONLY") => FmtOnlyTreatment.Walk,
                _ => FmtOnlyTreatment.PassOver,
            },
            Keyword.Update => OpensUpdateStatistics(context) ? FmtOnlyTreatment.PassOver : FmtOnlyTreatment.Describe,
            Keyword.WaitFor => BrokerStatementAt(context) == BrokerStatement.WaitForReceive ? FmtOnlyTreatment.Describe : FmtOnlyTreatment.PassOver,
            _ => FmtOnlyTreatment.PassOver,
        },
        _ => FmtOnlyTreatment.PassOver,
    };

    /// <summary>
    /// Describes the query, data-modifying statement or <c>RECEIVE</c> at the cursor: a query
    /// answers its metadata with no rows — an assignment sends none, and
    /// assigns where it reads no table — and a write parses in skip mode, so
    /// its syntax errors still surface, and closes as real closes the
    /// suppressed statement.
    /// </summary>
    private static SimulatedStatementOutcome? RunUnderFmtOnly(BatchContext batch)
    {
        var context = batch.Parser;
        var connection = context.Connection;
        if (context.Token is Operator or ReservedKeyword { Keyword: Keyword.Select })
        {
            var metadataSelection = ParseClientQuery(context, context.SaveCheckpoint());
            connection.LastStatementRowCount = 0;
            if (metadataSelection.IsAssignmentOnly)
            {
                if (metadataSelection.ReferencedSecurables is not { Count: > 0 })
                    _ = metadataSelection.Execute(batch).DrainRows();
                return null;
            }
            if (metadataSelection.IntoTarget is null)
            {
                return new SimulatedSqlResultSet(metadataSelection.Schema, metadataSelection.ColumnNames, new List<byte[]>())
                {
                    ColumnNullability = metadataSelection.ColumnNullability,
                    ColumnReportsNumeric = metadataSelection.ColumnReportsNumeric,
                    ColumnAliasTypes = metadataSelection.ColumnAliasTypes,
                    ColumnIdentitySources = metadataSelection.ColumnIdentitySources,
                    ColumnWireFlags = metadataSelection.ColumnWireFlags,
                    LegacyLobTables = metadataSelection.LegacyLobTables,
                    HiddenColumnCount = metadataSelection.HiddenColumnCount,
                    ColumnOrigins = Selection.BaseColumnOrigins(metadataSelection),
                    ColumnIsComputed = Selection.ComputedColumnsOf(metadataSelection),
                    IsGrouped = metadataSelection.IsGrouped,
                    Browse = metadataSelection.Browse,
                    ColumnMasks = metadataSelection.ColumnMasks,
                };
            }
            else
            {
                // SELECT … INTO closes with a DONE counting 0, as the
                // suppressed DML below does.
                return new SimulatedNonQuery(0) { CountSuppressed = connection.NoCount, DoneKind = StatementDoneKind.SelectInto };
            }
        }

        // Parse the DML under skip mode so the cursor advances and syntax
        // errors still surface, but no heap write happens.
        batch.SkipModeFlag = true;
        SimulatedStatementOutcome suppressed;
        try
        {
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.Insert }:
                    suppressed = RunMutation(context, ParseInsert);
                    break;
                case ReservedKeyword { Keyword: Keyword.Update }:
                    suppressed = RunMutation(context, ParseUpdate);
                    break;
                case ReservedKeyword { Keyword: Keyword.Delete }:
                    suppressed = RunMutation(context, ParseDelete);
                    break;
                case var receive when receive is not ReservedKeyword { Keyword: Keyword.Merge }:
                    suppressed = RunBrokerStatement(context, BrokerStatementAt(context));
                    break;
                default:
                    suppressed = RunMutation(context, ParseMerge);
                    if (context.Token is not Operator { Character: ';' })
                        throw SimulatedSqlException.MergeMustBeTerminated();
                    break;
            }
        }
        finally
        {
            batch.SkipModeFlag = false;
        }

        // Real closes the suppressed statement with a DONE counting 0, or,
        // for an OUTPUT clause, with its empty result set (probed 2026-09-28
        // against SQL Server 2025); under NOCOUNT it counts nothing, a SET
        // NOCOUNT of the described batch being passed over (probed 2026-12-30).
        connection.LastStatementRowCount = 0;
        return suppressed is SimulatedSqlResultSet output
            ? new SimulatedSqlResultSet(output.Schema, output.ColumnNames, new List<byte[]>(), recordsAffected: 0) { ColumnNullability = output.ColumnNullability, ColumnWireFlags = output.ColumnWireFlags }
            : new SimulatedNonQuery(0) { CountSuppressed = connection.NoCount };
    }

    /// <summary>
    /// What a write passed over answers: the empty result set of an
    /// <c>OUTPUT</c> clause sending its rows, where <c>SET FMTONLY ON</c>
    /// asks for it, and otherwise nothing.
    /// </summary>
    private static SimulatedStatementOutcome SkippedWrite(BatchContext batch, OutputProjection? output) =>
        batch.Connection.FmtOnly && output is { HasTarget: false }
            ? new SimulatedSqlResultSet(output.Schema, output.ColumnNames, new List<byte[]>(), recordsAffected: 0) { ColumnNullability = output.Nullability, ColumnMasks = output.Masks, ColumnWireFlags = output.WireFlags }
            : new SimulatedNonQuery(0);

    /// <summary>
    /// Whether <paramref name="statement"/> is one query or data-modifying
    /// statement and nothing else, a <c>BEGIN … END</c> around it apart: the
    /// only text <c>sp_prepare</c> answers with columns (probed 2026-12-28
    /// against SQL Server 2025, where two queries, an <c>IF</c>, a
    /// <c>DECLARE</c> ahead of one or an <c>EXEC</c> answer none).
    /// </summary>
    internal bool IsOneQueryOrWrite(string statement, SimulatedDbConnection connection)
    {
        if (statement.Length == 0)
            return false;
        using var command = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // The prepared statement is the application's input; its words are read, and nothing is run.
        command.CommandText = statement;
#pragma warning restore CA2100
        var parser = new BatchContext(command).Parser;
        parser.MoveNextOptional();
        var blocks = 0;
        for (; parser.Token is ReservedKeyword { Keyword: Keyword.Begin } or Operator { Character: ';' }; parser.MoveNextOptional())
        {
            if (parser.Token is ReservedKeyword)
                blocks++;
        }
        if (parser.Token is not (Operator { Character: '(' } or ReservedKeyword { Keyword: Keyword.Delete or Keyword.Insert or Keyword.Merge or Keyword.Select or Keyword.Update or Keyword.With })
            || OpensUpdateStatistics(parser))
        {
            return false;
        }
        StatementLifecycle.SkipToNextStatement(parser, parser.SaveCheckpoint());
        for (; parser.Token is Operator { Character: ';' } || (blocks != 0 && parser.Token is ReservedKeyword { Keyword: Keyword.End }); parser.MoveNextOptional())
        {
            if (parser.Token is ReservedKeyword)
                blocks--;
        }
        return parser.Token is null;
    }

    /// <summary>
    /// Whether a system procedure is asked for its columns under <c>SET
    /// FMTONLY ON</c>: one that only reports, whose rows are then held back.
    /// Real walks into the body of every one, so that one which changes
    /// anything changes nothing and sends nothing.
    /// </summary>
    private static bool ReportsUnderFmtOnly(string systemProcName) => systemProcName is
        "sp_column_privileges" or "sp_columns" or "sp_columns_100" or "sp_columns_170" or "sp_columns_90" or "sp_columns_managed"
        or "sp_databases" or "sp_datatype_info" or "sp_datatype_info_100" or "sp_datatype_info_170" or "sp_datatype_info_90"
        or "sp_depends" or "sp_fkeys" or "sp_indexcolumns_managed" or "sp_indexes_managed" or "sp_linkedservers" or "sp_lock"
        or "sp_pkeys" or "sp_procedure_params_100_managed" or "sp_procedure_params_managed" or "sp_server_info" or "sp_spaceused"
        or "sp_special_columns" or "sp_special_columns_100" or "sp_special_columns_90"
        or "sp_sproc_columns" or "sp_sproc_columns_100" or "sp_sproc_columns_90" or "sp_statistics" or "sp_statistics_100" or "sp_stored_procedures"
        or "sp_table_privileges" or "sp_table_type_columns_100" or "sp_table_type_pkeys" or "sp_table_types"
        or "sp_tablecollations" or "sp_tablecollations_100" or "sp_tablecollations_90" or "sp_tables" or "sp_who" or "sp_who2"
        || systemProcName.StartsWith("sp_help", StringComparison.Ordinal)
        || IsOleDbRowsetProcedure(systemProcName);

    /// <summary>
    /// Runs the call of a system procedure at the cursor under <c>SET FMTONLY
    /// ON</c>: described, passed over, or — a dynamic batch's — walked.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> CallSystemProcedureUnderFmtOnly(BatchContext batch, string systemProcName, bool implicitExec, bool insertExecSource)
    {
        var reports = ReportsUnderFmtOnly(systemProcName);
        batch.SkipModeFlag = !reports;
        try
        {
            foreach (var outcome in this.ParseExec(batch, implicitExec, insertExecSource, settledUnderFmtOnly: true))
            {
                if (outcome is SimulatedSqlResultSet described)
                {
                    described.ReplaceRows([]);
                    if (batch.Connection.DescribedPaths is { } paths)
                    {
                        paths.Meet(described, StatementText(batch), systemProcName);
                        continue;
                    }
                }
                yield return outcome;
            }
            // An extended procedure's rows are its own code's to know.
            if (batch.Connection.DescribedPaths is not null && systemProcName.StartsWith("xp_", StringComparison.Ordinal))
                throw SimulatedSqlException.DescribedExtendedProcedure(StatementText(batch), DescribedProcedure(batch));
        }
        finally
        {
            batch.SkipModeFlag = false;
        }
    }
}
