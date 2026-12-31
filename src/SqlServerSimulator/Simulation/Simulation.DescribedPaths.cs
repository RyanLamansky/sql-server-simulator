using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;

namespace SqlServerSimulator;

// How SET FMTONLY ON's walk follows a described batch's code paths
// (FirstResultSetPaths) for sp_describe_first_result_set.
partial class Simulation
{
    /// <summary>The most of a statement a describe refusal quotes.</summary>
    private const int DescribedStatementLength = 100;

    /// <summary>
    /// What the statement at the cursor does to the paths reaching it, and how
    /// it is treated: a query or a call no open path reaches is passed over.
    /// </summary>
    private static FmtOnlyTreatment FollowPaths(BatchContext batch, FirstResultSetPaths paths, FmtOnlyTreatment treatment)
    {
        var context = batch.Parser;
        paths.Statements++;
        switch (context.Token)
        {
            case UnquotedString { Value: var label } when IsLabelDeclaration(context):
                paths.Arrive(label);
                break;
            case UnquotedString { ContextualKeyword: ContextualKeyword.Throw }:
                FailPaths(context, paths);
                break;
            case ReservedKeyword { Keyword: Keyword.Begin } when treatment == FmtOnlyTreatment.Walk:
                paths.Statements--;
                return treatment;
            case ReservedKeyword { Keyword: Keyword.Break or Keyword.Continue }:
                paths.Open = false;
                break;
            case ReservedKeyword { Keyword: Keyword.Dbcc or Keyword.Fetch or Keyword.Restore } when paths.Open:
                RefuseUnreadRows(batch);
                break;
            case ReservedKeyword { Keyword: Keyword.Goto } when PeekAfterLead(context) is Name target:
                paths.JumpTo(target.Value);
                break;
            case ReservedKeyword { Keyword: Keyword.RaisError } when RaisesAnError(context):
                FailPaths(context, paths);
                break;
            case ReservedKeyword { Keyword: Keyword.Return }:
                paths.Return();
                break;
            // Describing outlasts a SET FMTONLY OFF.
            case ReservedKeyword { Keyword: Keyword.Set } when PeekAfterLead(context) is not AtPrefixedString:
                return FmtOnlyTreatment.PassOver;
            case ReservedKeyword { Keyword: Keyword.Declare or Keyword.If or Keyword.Set or Keyword.While }:
                return treatment;
            default:
                break;
        }
        return paths.Open ? treatment : FmtOnlyTreatment.PassOver;
    }

    /// <summary>Ends the open paths in the error the statement at the cursor raises, which as the batch's last words, outside an <c>ELSE</c>, is its end.</summary>
    private static void FailPaths(ParserContext context, FirstResultSetPaths paths)
    {
        var raise = context.SaveCheckpoint();
        do
            context.MoveNextOptional();
        while (!IsStatementBoundary(context.Token) || context.Token is ReservedKeyword { Keyword: Keyword.With });
        while (context.Token is Operator { Character: ';' } or ReservedKeyword { Keyword: Keyword.End }
            && PeekAfterLead(context) is not UnquotedString { ContextualKeyword: ContextualKeyword.Try or ContextualKeyword.Catch })
        {
            context.MoveNextOptional();
        }
        if (context.Token is null && paths.ElseBranches == 0)
            paths.Return();
        else
            paths.Fail();
        context.RestoreCheckpoint(raise);
    }

    /// <summary>Whether the <c>RAISERROR</c> at the cursor writes a severity that is an error's.</summary>
    private static bool RaisesAnError(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        try
        {
            return context.GetNextOptional() is Operator { Character: '(' }
                && context.GetNextOptional() is not null
                && context.GetNextOptional() is Operator { Character: ',' }
                && context.GetNextOptional() is Numeric { Value: { IsNull: false } severity }
                && severity.CoerceTo(Storage.SqlType.Int32).AsInt32 > 10;
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Refuses the statement at the cursor where it sends its client rows that
    /// describing doesn't read: a <c>FETCH</c> with no <c>INTO</c>, a
    /// <c>DBCC</c> command that reports a rowset, or a <c>RESTORE</c> that
    /// reads a backup.
    /// </summary>
    private static void RefuseUnreadRows(BatchContext batch)
    {
        var context = batch.Parser;
        var start = context.SaveCheckpoint();
        var keyword = ((ReservedKeyword)context.Token!).Keyword;
        var command = context.GetNextOptional();
        var takesRow = false;
        for (var token = command; token is not null && !(token is Operator { Character: ';' } || IsStatementBoundary(token)); token = context.GetNextOptional())
            takesRow |= token is ReservedKeyword { Keyword: Keyword.Into };
        var sendsRows = keyword switch
        {
            Keyword.Fetch => !takesRow,
            Keyword.Dbcc => command is Name { Value: var dbcc } && BuiltInToken.EqualsAny(dbcc, "INPUTBUFFER", "SHOW_STATISTICS", "SQLPERF", "TRACESTATUS", "USEROPTIONS"),
            _ => command is Name { Value: var restore } && BuiltInToken.EqualsAny(restore, "FILELISTONLY", "HEADERONLY", "LABELONLY", "VERIFYONLY"),
        };
        if (sendsRows)
            throw SimulatedSqlException.DescribedUnsupportedStatement(StatementText(batch), DescribedProcedure(batch));
        context.RestoreCheckpoint(start);
    }

    /// <summary>The procedure a describe refusal names the statement being dispatched in, empty in the batch itself and its dynamic SQL.</summary>
    private static string DescribedProcedure(BatchContext batch) => batch.ProcFrame is { IsDynamicSql: false } body ? body.ProcedureName : "";

    /// <summary>The statement being dispatched as a describe refusal quotes it, the cursor past its end.</summary>
    private static string StatementText(BatchContext batch)
    {
        var text = batch.Parser.Command.SentText.AsSpan(batch.CurrentStatement.StartIndex..Math.Max(batch.CurrentStatement.StartIndex, batch.Parser.PreviousTokenEnd));
        return text[..Math.Min(text.Length, DescribedStatementLength)].ToString();
    }

    /// <summary>
    /// Describes the query or write at the cursor for the open paths, which it
    /// closes where it sends a result set or misses an object. One reading a
    /// temporary table is refused, whether or not the table is there, unless
    /// it is the whole batch.
    /// </summary>
    private static void DescribeOnPaths(BatchContext batch, FirstResultSetPaths paths)
    {
        var context = batch.Parser;
        var start = context.SaveCheckpoint();
        SimulatedStatementOutcome? described = null;
        SimulatedSqlException? missing = null;
        try
        {
            described = RunUnderFmtOnly(batch);
        }
        catch (SimulatedSqlException error) when (error.Number == 208)
        {
            missing = error;
            StatementLifecycle.SkipToNextStatement(context, start);
        }

        if (context.NamesTemporaryTable(batch.CurrentStatement.StartIndex) && !(paths.Statements == 1 && batch.ProcFrame is not { IsDynamicSql: false } && NothingFollows(context)))
            throw SimulatedSqlException.DescribedTemporaryTable(StatementText(batch), DescribedProcedure(batch));
        if (missing is not null)
        {
            missing.ResolveDiagnostics(batch.CurrentStatement.StartLine, batch.LineOffset, batch.ErrorProcedureName);
            paths.Miss(missing);
        }
        else if (described is SimulatedQueryResult set)
        {
            if (batch.DescribedParameters is { Names.Count: > 0 } undeclared && context.ColumnsReadAny(undeclared.Names, batch.CurrentStatement.StartIndex))
                throw SimulatedSqlException.DescribedUndeclaredParameter(StatementText(batch));
            paths.Meet(set, StatementText(batch), DescribedProcedure(batch));
        }
    }

    private static bool NothingFollows(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        while (context.Token is Operator { Character: ';' })
            context.MoveNextOptional();
        var ended = context.Token is null;
        context.RestoreCheckpoint(checkpoint);
        return ended;
    }

    /// <summary>Follows the open paths through the <c>EXEC</c> at the cursor and the body it calls.</summary>
    private IEnumerable<SimulatedStatementOutcome> CallOnPaths(BatchContext batch, FirstResultSetPaths paths, bool implicitExec)
    {
        var outer = paths.EnterBody();
        try
        {
            using var call = this.ParseExec(batch, implicitExec).GetEnumerator();
            while (true)
            {
                try
                {
                    if (!call.MoveNext())
                        break;
                }
                catch (SimulatedSqlException missing) when (missing.Number == 2812)
                {
                    missing.ResolveDiagnostics(batch.CurrentStatement.StartLine, batch.LineOffset, batch.ErrorProcedureName);
                    paths.Miss(missing);
                    break;
                }
                yield return call.Current;
            }
        }
        finally
        {
            paths.LeaveBody(outer);
        }
    }

    /// <summary>
    /// Whether a call the described batch makes, parsed to its end, is settled
    /// without its body: by the result sets its <c>WITH RESULT SETS</c>
    /// declares. Text only the call's execution knows is refused.
    /// </summary>
    private static bool CallIsDescribed(BatchContext batch, ResultSetsContract? resultSets, bool runsVariable)
    {
        if (batch.Connection.DescribedPaths is not { } paths)
            return false;
        if (resultSets?.Shapes is { } shapes)
        {
            if (shapes is [var first, ..])
            {
                paths.Meet(new SimulatedSqlResultSet(first.Types, first.Names, new List<byte[]>()) { ColumnNullability = first.Nullability, ColumnReportsNumeric = first.ReportsNumeric },
                    StatementText(batch), DescribedProcedure(batch));
            }
            return true;
        }
        return runsVariable ? throw SimulatedSqlException.DescribedDynamicSql(StatementText(batch), DescribedProcedure(batch)) : false;
    }

    /// <summary>
    /// The one shape the first result sets of the batch's paths have between
    /// them, as describing answers it: the longer of two lengths of a
    /// variable-length type, nullable where either is, and unnamed where the
    /// names differ, in their case too. Any other difference is a conflict.
    /// </summary>
    private static List<Storage.SqlValue[]> DescribeCommonShape(List<(SimulatedQueryResult Set, string Statement, string Procedure)> sets, BatchContext batch, int browseMode)
    {
        var (first, statement, procedure) = sets[0];
        var common = DescribeColumns(first, batch, browseMode);
        foreach (var (set, otherStatement, otherProcedure) in sets.Skip(1))
        {
            var other = DescribeColumns(set, batch, browseMode);
            if (other.Count != common.Count || !common.Zip(other).All(static pair => Merge(pair.First, pair.Second)))
                throw SimulatedSqlException.DescribedSetsConflict((statement, procedure), (otherStatement, otherProcedure));
        }
        // A cursor's rows each end in their status.
        if (browseMode == 2)
        {
            var status = DescribeColumn(new SimulatedSqlResultSet([Storage.SqlType.Int32], ["ROWSTAT "], new List<byte[]>()) { ColumnNullability = [false], ColumnWireFlags = [ColumnCharacter.Derived] }, 0, batch, browseMode);
            (status[0], status[1]) = (Storage.SqlValue.FromBoolean(true), Storage.SqlValue.FromInt32(common.Count + 1));
            common.Add(status);
        }
        return common;

        static bool Merge(Storage.SqlValue[] column, Storage.SqlValue[] other)
        {
            var (type, name, length, precision, scale, collation) = (4, 5, 6, 7, 8, 9);
            var sameLength = column[length].AsInt16 == other[length].AsInt16;
            if (column[type].AsInt32 != other[type].AsInt32 || column[precision].AsByte != other[precision].AsByte || column[scale].AsByte != other[scale].AsByte
                || !Same(column[collation], other[collation])
                || !(sameLength || column[type].AsInt32 is VarbinaryTypeId or VarcharTypeId or NVarcharTypeId))
            {
                return false;
            }
            if (!sameLength && column[length].AsInt16 != -1 && (other[length].AsInt16 == -1 || other[length].AsInt16 > column[length].AsInt16))
                (column[name], column[length], column[TdsLengthOrdinal]) = (other[name], other[length], other[TdsLengthOrdinal]);
            if (!column[3].AsBoolean && other[3].AsBoolean)
                (column[3], column[TdsTypeOrdinal]) = (other[3], other[TdsTypeOrdinal]);
            if (!Same(column[2], other[2]))
                column[2] = Storage.SqlValue.Null(DescribeName);
            for (var userType = 10; userType < 15; userType++)
            {
                if (!column[userType].IsNull && (other[userType].IsNull || !column[userType].Equals(other[userType])))
                    column[userType] = Storage.SqlValue.Null(DescribeSchema[userType]);
            }
            return true;
        }

        static bool Same(Storage.SqlValue a, Storage.SqlValue b) => a.IsNull ? b.IsNull : !b.IsNull && string.Equals(a.AsString, b.AsString, StringComparison.Ordinal);
    }

    private const int VarbinaryTypeId = 165;
    private const int VarcharTypeId = 167;
    private const int NVarcharTypeId = 231;
    private const int TdsTypeOrdinal = 35;
    private const int TdsLengthOrdinal = 36;

    private static List<Storage.SqlValue[]> DescribeColumns(SimulatedQueryResult set, BatchContext batch, int browseMode)
    {
        var columns = new List<Storage.SqlValue[]>(set.Schema.Length);
        for (var i = 0; i < set.Schema.Length; i++)
            columns.Add(DescribeColumn(set, i, batch, browseMode));
        return columns;
    }
}
