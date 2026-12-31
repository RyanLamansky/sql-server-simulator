using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses and runs a <c>BEGIN TRY ... END TRY BEGIN CATCH ... END CATCH</c>
    /// block. The TRY body dispatches normally with
    /// <see cref="BatchContext.TryFrameDepth"/> bumped so the per-statement
    /// dispatch wrapper catches <see cref="SimulatedSqlException"/> and
    /// stores the error info into <see cref="BatchContext.InFlightError"/>
    /// instead of letting it propagate. When an error is caught the TRY body
    /// runs the remainder in skip-mode (via <see cref="BatchContext.ErrorSignaled"/>
    /// in <see cref="BatchContext.IsSkipping"/>), drains to <c>END TRY</c>,
    /// then the CATCH body dispatches with the error in flight.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Probed against SQL Server 2025 (2026-05-12). Catchable severities:
    /// 11-19 reach CATCH; severity 10 is informational and TRY keeps running;
    /// severity 20+ with WITH LOG is also caught when the simulator's
    /// existing factories raise it (the simulator's <c>SimulatedSqlException</c>
    /// carries a uniform severity class on each instance, so the
    /// per-statement wrapper catches them all uniformly).
    /// </para>
    /// <para>
    /// Statement-level atomicity preserved: a multi-row INSERT that fails
    /// on row 3 rolls back its partial heap writes via the existing undo log
    /// before the caught error materializes — probed and confirmed
    /// (CATCH sees zero rows in the destination).
    /// </para>
    /// <para>
    /// Nested TRY/CATCH: outer state (<see cref="BatchContext.InFlightError"/>,
    /// <see cref="BatchContext.ErrorSignaled"/>) is saved at entry and
    /// restored at exit so a re-throw from an inner CATCH (<c>THROW;</c>)
    /// surfaces to the outer CATCH via the normal exception path; the outer
    /// TRY's still-active <see cref="BatchContext.TryFrameDepth"/> catches it.
    /// </para>
    /// <para>
    /// Empty TRY body raises Msg 102 (probe-confirmed: real SQL Server
    /// reports "near 'try'"). Empty CATCH body is legal.
    /// </para>
    /// <para>
    /// A name missing in the TRY's own statements (Msg 208) goes past its
    /// CATCH, as on real, where one missing in dynamic SQL or a procedure the
    /// TRY calls is caught. A caught error leaves an explicit transaction open,
    /// doomed where <c>XACT_ABORT</c> or the error's kind says so
    /// (<c>XACT_STATE()</c> -1).
    /// </para>
    /// </remarks>
    private IEnumerable<SimulatedStatementOutcome> ParseTryCatch(BatchContext batch)
    {
        if (batch.ErrorSignaled)
        {
            foreach (var o in this.PassTryCatchOver(batch))
                yield return o;
            yield break;
        }
        var context = batch.Parser;
        // A BEGIN TRY or BEGIN CATCH the batch ends on is named by its BEGIN,
        // the block opener, rather than the last token read (probed 2026-09-25
        // against SQL Server 2025).
        var tryBegin = context.Token;
        context.MoveNextRequired(); // consume BEGIN
        context.MoveNextOptional(); // consume TRY
        if (context.Token is null)
            throw SimulatedSqlException.SyntaxErrorNear(tryBegin);

        // Drain leading separators inside TRY body. An empty body (BEGIN TRY
        // ; END TRY or BEGIN TRY END TRY) raises Msg 102 naming the TRY that
        // closes it (probed 2026-09-24 against SQL Server 2025).
        while (context.Token is Operator { Character: ';' })
            context.MoveNextOptional();
        if (IsEndTry(context))
            throw SimulatedSqlException.SyntaxErrorNear(context.GetNextRequired());

        // Save outer error state for nested TRY/CATCH: a re-throw from an
        // inner CATCH must surface to the outer CATCH with the re-thrown
        // error in flight, not the (possibly different) outer pre-state.
        // BEGIN TRY, a CATCH entered and END CATCH each close with a DONE of
        // their own (probed 2026-09-28 against SQL Server 2025).
        // Walked under NOEXEC, the construct closes its TRY block with an END
        // CATCH's DONE and opens its CATCH block whether anything was caught
        // or not (probed 2026-10-06 against SQL Server 2025).
        var unran = batch.FramesUnderNoExec;
        var frames = batch.Connection.FramesEveryStatement && (!batch.IsSkipping || unran);
        if (frames)
            yield return StatementDone(batch, StatementDoneKind.BeginTry);
        if (StructuralExecutionTimes(batch) is { } beginTryTimes)
            yield return beginTryTimes;

        var outerInFlight = batch.InFlightError;
        var outerErrorSignaled = batch.ErrorSignaled;
        EnterStatementNesting(batch, IfNestingCost);
        batch.InFlightError = null;
        batch.ErrorSignaled = false;

        // A described batch's CATCH is a path from where its TRY opens.
        var paths = batch.IsSkipping ? null : batch.Connection.DescribedPaths;
        var openBefore = paths?.Open == true;

        // BEGIN TRY is a statement of its own, which succeeds and touches no row.
        if (!batch.IsSkipping)
            (batch.Connection.LastStatementRowCount, batch.Connection.LastErrorNumber) = (0, 0);

        batch.TryFrameDepth++;
        var outerShowplanRefusal = batch.ShowplanRefusalLine;
        batch.ShowplanRefusalLine ??= tryBegin!.LineNumber;
        // The session-wide companion: whether an XACT_ABORT-promoted error
        // rolls back or merely dooms depends on any frame on the stack holding
        // a TRY, including one in a caller a procedure body can't see.
        batch.Connection.OpenTryFrames++;
        try
        {
            // TRY body dispatches normally. The per-statement wrapper
            // (DispatchOneStatement) catches SimulatedSqlException when
            // TryFrameDepth > 0; after a catch IsSkipping is true (via
            // ErrorSignaled) so the remainder of the body skip-parses to
            // advance the cursor to END TRY.
            foreach (var o in DispatchStatementsUntil(batch, endKeyword: Keyword.End))
                yield return o;
        }
        finally
        {
            batch.TryFrameDepth--;
            batch.Connection.OpenTryFrames--;
            batch.ShowplanRefusalLine = outerShowplanRefusal;
            batch.StatementNesting -= IfNestingCost;
        }

        // A GOTO out of the TRY body leaves the cursor mid-block with a jump
        // pending; the batch root does the jump, so abandon the rest of the
        // construct rather than demanding its END TRY. A RETURN leaves it there
        // too, as does an error that ended the batch in the TRY body — one no
        // TRY in its scope catches.
        if (batch.PendingGotoLabel is not null || batch.BatchAborted || batch.ReturnSignaled)
            yield break;

        // Consume END TRY.
        if (context.Token is not ReservedKeyword { Keyword: Keyword.End } endTry)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Try })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (unran)
            yield return StatementDone(batch, StatementDoneKind.EndCatch);
        // A function body refuses every delimiter, each where it stands.
        FunctionBodyShape.NoteSideEffect(batch, "END TRY", FunctionBodyShape.ControlOperatorState, endTry.LineNumber);

        // Expect BEGIN CATCH.
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Begin } catchBegin)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        FunctionBodyShape.NoteSideEffect(batch, "BEGIN CATCH", FunctionBodyShape.ControlOperatorState, catchBegin.LineNumber);
        context.MoveNextRequired();
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Catch })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
        if (context.Token is null)
            throw SimulatedSqlException.SyntaxErrorNear(catchBegin);
        // A CATCH may hold nothing, but not separators alone (probed
        // 2026-12-31 against SQL Server 2025).
        if (context.Token is Operator { Character: ';' })
            RefuseEmptyBlock(context);

        var didCatch = batch.ErrorSignaled;
        if (didCatch)
        {
            // Clear ErrorSignaled so CATCH body statements actually run
            // (IsSkipping was true while still inside TRY skip-mode draining;
            // CATCH dispatch wants normal execution). Bump CatchDepth so
            // ERROR_*() and THROW; know they're inside a CATCH.
            batch.ErrorSignaled = false;
            if (frames)
                yield return StatementDone(batch, StatementDoneKind.BeginCatch);
            if (StructuralExecutionTimes(batch, catchBegin.LineNumber) is { } catchTimes)
                yield return catchTimes;
            EnterStatementNesting(batch, IfNestingCost);
            batch.CatchDepth++;
            var enclosingCatchError = batch.Connection.EnclosingCatchError;
            batch.Connection.EnclosingCatchError = batch.InFlightError;
            try
            {
                foreach (var o in DispatchStatementsUntil(batch, endKeyword: Keyword.End))
                    yield return o;
            }
            finally
            {
                batch.CatchDepth--;
                batch.Connection.EnclosingCatchError = enclosingCatchError;
                batch.StatementNesting -= IfNestingCost;
            }
        }
        else
        {
            // No error caught — skip-dispatch CATCH body to advance the
            // cursor past END CATCH, or walk it under SET FMTONLY ON. Matches the "outer skipping" branch in
            // ParseWhileStatement. CatchDepth still bumps: it tracks LEXICAL
            // containment, and the bare-THROW rethrow check (Msg 10704) is a
            // compile-time structural rule that must accept a THROW inside a
            // skipped CATCH body — SSMS's Select-Top-1000 server-properties
            // batch has exactly that shape once its TRY body succeeds.
            if (unran)
                yield return StatementDone(batch, StatementDoneKind.BeginCatch);
            EnterStatementNesting(batch, IfNestingCost);
            var wasSkipModeFlag = batch.SkipModeFlag;
            batch.SkipModeFlag = !batch.Connection.FmtOnly || batch.IsSkipping;
            batch.CatchDepth++;
            var openAfterTry = paths?.Open == true;
            _ = paths?.Open = openBefore;
            try
            {
                foreach (var o in DispatchStatementsUntil(batch, endKeyword: Keyword.End))
                    yield return o;
            }
            finally
            {
                batch.CatchDepth--;
                batch.SkipModeFlag = wasSkipModeFlag;
                _ = paths?.Open |= openAfterTry;
                batch.StatementNesting -= IfNestingCost;
            }
        }

        // An error that ended the batch inside the CATCH body — an uncaught
        // THROW — left the cursor inside it, and the dispatch loop stops on
        // the flag without reading on to END CATCH; so does a RETURN or a GOTO
        // out of it, whose dispatch loop stops on the flag too.
        if (batch.BatchAborted || batch.ReturnSignaled || batch.PendingGotoLabel is not null)
        {
            batch.InFlightError = outerInFlight;
            batch.ErrorSignaled = outerErrorSignaled;
            yield break;
        }

        // Restore outer error state. For nested TRY/CATCH: if we caught and
        // ran the CATCH, the inner is done — outer state takes over. If the
        // inner CATCH re-threw (via THROW;), that throw was caught at the
        // dispatch wrapper using the outer TRY's still-active frame, which
        // already updated InFlightError + ErrorSignaled to the re-thrown
        // values; we shouldn't blow those away. Detect: if the new state
        // looks like a fresh throw (ErrorSignaled set after CATCH ran),
        // leave it; otherwise restore to outer's pre-state.
        if (!batch.ErrorSignaled)
        {
            batch.InFlightError = outerInFlight;
            batch.ErrorSignaled = outerErrorSignaled;
        }

        // Consume END CATCH.
        if (context.Token is not ReservedKeyword { Keyword: Keyword.End } endCatch)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Catch })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
        FunctionBodyShape.NoteSideEffect(batch, "END CATCH", FunctionBodyShape.ControlOperatorState, endCatch.LineNumber);
        // The construct's end leaves @@ROWCOUNT and @@ERROR at 0, caught error
        // or none, where a block or an IF leaves its last statement's (probed
        // 2026-10-08 and 2026-12-29 against SQL Server 2025).
        if (!batch.IsSkipping)
        {
            batch.Connection.LastStatementRowCount = 0;
            (batch.CurrentStatement.SuppressErrorReset, batch.CurrentStatement.ErrorLeft) = (false, 0);
        }
        if (frames)
            yield return StatementDone(batch, StatementDoneKind.EndCatch);
        if (StructuralExecutionTimes(batch, endCatch.LineNumber) is { } endCatchTimes)
            yield return endCatchTimes;
    }

    // Reads past a construct below an error an enclosing TRY caught, as past the
    // branch of an IF that isn't taken: it has no error of its own to begin
    // without, and would run its statements having forgotten that one.
    private IEnumerable<SimulatedStatementOutcome> PassTryCatchOver(BatchContext batch)
    {
        var wasSkipModeFlag = batch.SkipModeFlag;
        (batch.SkipModeFlag, batch.ErrorSignaled) = (true, false);
        try
        {
            foreach (var o in ParseTryCatch(batch))
                yield return o;
        }
        finally
        {
            (batch.SkipModeFlag, batch.ErrorSignaled) = (wasSkipModeFlag, true);
        }
    }

    /// <summary>True when the current token starts a <c>BEGIN TRY</c>.</summary>
    private static bool IsBeginTry(ParserContext context) =>
        context.Token is ReservedKeyword { Keyword: Keyword.Begin } && PeekAfterLead(context) is UnquotedString { ContextualKeyword: ContextualKeyword.Try };

    /// <summary>
    /// True when the current token is the start of an <c>END TRY</c> pair
    /// (used to detect an empty TRY body before dispatch begins).
    /// </summary>
    private static bool IsEndTry(ParserContext context)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.End })
            return false;
        var checkpoint = context.SaveCheckpoint();
        try
        {
            return context.MoveNext()
                && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Try };
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }
}
