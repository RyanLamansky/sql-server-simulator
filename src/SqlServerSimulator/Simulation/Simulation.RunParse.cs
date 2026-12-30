using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;

namespace SqlServerSimulator;

// The batch compile walk's parse of a statement as the run would parse it,
// which the run replays rather than parsing the statement a second time — see
// docs/plan-cache.md#the-compile-walk-against-the-run.
partial class Simulation
{
    /// <summary>
    /// Parses the <c>SELECT</c> statement at the compile walk's cursor as the
    /// run would — the walk's skip mode and create-time binding set aside, the
    /// locks, permission checks and statistics the parse would take only
    /// logged (<see cref="BatchContext.ParsesForRun"/>) — and files the parse
    /// as the statement's plan on the running batch (<see cref="BatchContext.WalkPlans"/>),
    /// which the run replays where it would have parsed the statement again.
    /// Answers the parsed query, or null, the cursor back at
    /// <paramref name="start"/>, for the walk to parse the statement its own
    /// way: a statement whose parse could send what a compile sends — a hint,
    /// a user function, a temporary table, a sequence — or act on the server,
    /// one under settings a replay wouldn't run under, and one the parse
    /// refuses, which the walk's own parse reports as it does.
    /// </summary>
    private Selection? TryParseQueryForRun(BatchContext walk, ParserContext.Checkpoint start)
    {
        var context = walk.Parser;
        if (walk.CompiledFor is not { PlanCacheKey: { } key, CachedPlanOrigin: CachedPlanOrigin.ClientBatch } running
            || !ParsesForRunUnder(walk, key)
            || !ReadsAsPlainQuery(context.MemoizedTokensAhead()))
        {
            return null;
        }

        var schemaVersion = Volatile.Read(ref this.SchemaVersion);
        var database = context.CurrentDatabase;
#if DEBUG
        var before = RunParseAudit.Snapshot(walk);
#endif
        var parserState = context.SaveStatementState();
        var heldLocks = walk.StatementSchemaLocks.Count;
        var scope = new RunParseScope(walk);
        var recording = BeginStatementRecording(walk);
        recording.Statement = start;
        // A temporary table turns the attempt away as any session-scoped
        // reference does, rather than binding the plan to it.
        walk.StatementTempTables = null;
        try
        {
            var selection = ParseSelectStatement(context, browse: false);
            // A view's body binds in a batch of its own, which hands a join
            // hint's warning on for the compile to send.
            if (context.ForBrowseSeen || context.JoinOrderEnforced || selection.IntoTarget is not null
                || !recording.TakeParse(context, walk.ReplayLockLog, walk.CurrentStatement)
                || Volatile.Read(ref this.SchemaVersion) != schemaVersion)
            {
                Abandon(walk, start, parserState, heldLocks);
                return null;
            }
            recording.Query = selection;
            (running.WalkPlans ??= [])[start.MemoPosition] = new StatementPlanEntry(recording, schemaVersion, database);
            if (walk.DeferredStatistics is { } statistics)
                (running.RunParseStatistics ??= [])[start.MemoPosition] = statistics;
            return selection;
        }
        catch (Exception refused) when (refused is SimulatedSqlException or RunParseDeclinedException or NotSupportedException)
        {
            Abandon(walk, start, parserState, heldLocks);
            if (refused is SimulatedSqlException { EndedLockWait: true })
                throw;
            return null;
        }
        finally
        {
            scope.Leave(walk);
#if DEBUG
            EndPrincipalWatch(recording);
            if (recording.Query is not null)
                PlanCacheCaptureAudit.VerifyPrincipalIndependent(recording.PrincipalRead, key.CommandText);
            else
                RunParseAudit.Verify(walk, before);
#endif
        }
    }

    /// <summary>Whether <paramref name="name"/> names a table as the walk stands, which the statement's own parse waits to find where another session is changing it.</summary>
    private static bool SeesTable(BatchContext walk, MultiPartName name)
    {
        using var leavesWait = ParserScope.Enter(ref walk.LeavesNameWait, true);
        return walk.TryResolveSchema(name, out var schema) && schema.HeapTables.ContainsKey(name.Leaf);
    }

    /// <summary>
    /// Parses the <c>INSERT</c>, <c>UPDATE</c> or <c>DELETE</c> statement at
    /// the compile walk's cursor as the run would, as
    /// <see cref="TryParseQueryForRun"/> parses a query, inside the mutation
    /// scope the walk's own parse runs in, and files the parse as the
    /// statement's plan for the run to replay. The parse ends at the
    /// statement's split point (<see cref="NoteDmlPlan"/>), which hands the
    /// walk back the execution half, run skipped as after the walk's own
    /// parse; a statement that turns the attempt away short of its split
    /// point parses the walk's way instead, by <paramref name="parse"/>, from
    /// where it began.
    /// </summary>
    private SimulatedStatementOutcome ParseWriteForRun(ParserContext context, Func<ParserContext, SimulatedStatementOutcome> parse)
    {
        var walk = context.Batch;
        // A target the walk doesn't see as a table — one the batch creates
        // ahead of the statement, a view, a synonym — would turn the attempt
        // away as its parse resolved it.
        if (walk.CompiledFor is not { PlanCacheKey: { } key, CachedPlanOrigin: CachedPlanOrigin.ClientBatch } running
            || !ParsesForRunUnder(walk, key)
            || PlainWriteTarget(context.MemoizedTokensAhead()) is not { } target
            || !SeesTable(walk, target))
        {
            return RunMutation(context, parse);
        }

        var start = context.SaveCheckpoint();
        var schemaVersion = Volatile.Read(ref this.SchemaVersion);
        var database = context.CurrentDatabase;
#if DEBUG
        var before = RunParseAudit.Snapshot(walk);
#endif
        var parserState = context.SaveStatementState();
        var heldLocks = walk.StatementSchemaLocks.Count;
        var scope = new RunParseScope(walk);
        var recording = BeginStatementRecording(walk);
        recording.Statement = start;
        walk.StatementTempTables = null;
        walk.DmlPlanRecording = recording;
        walk.WriteParseForRun = scope;
        SimulatedStatementOutcome outcome;
        try
        {
            outcome = RunMutation(context, parse);
        }
        catch (Exception refused) when (!scope.Left && refused is SimulatedSqlException or RunParseDeclinedException or NotSupportedException)
        {
            walk.WriteParseForRun = null;
            walk.DmlPlanRecording = null;
            scope.Leave(walk);
            Abandon(walk, start, parserState, heldLocks);
#if DEBUG
            EndPrincipalWatch(recording);
            RunParseAudit.Verify(walk, before);
#endif
            if (refused is SimulatedSqlException { EndedLockWait: true })
                throw;
            return RunMutation(context, parse);
        }
        finally
        {
            walk.WriteParseForRun = null;
            walk.DmlPlanRecording = null;
            scope.Leave(walk);
        }
#if DEBUG
        if (recording.Plan is null)
            throw new InvalidOperationException("A write parsed for its run ran without reaching its split point.");
        PlanCacheCaptureAudit.VerifyPrincipalIndependent(recording.PrincipalRead, key.CommandText);
#endif
        // A plan the schema changed under while the walk parsed it is the
        // run's to parse.
        if (recording.Plan is not null && Volatile.Read(ref this.SchemaVersion) == schemaVersion)
        {
            (running.WalkPlans ??= [])[start.MemoPosition] = new StatementPlanEntry(recording, schemaVersion, database);
            if (scope.Statistics is { } statistics)
                (running.RunParseStatistics ??= [])[start.MemoPosition] = statistics;
        }
        return outcome;
    }

    /// <summary>
    /// Takes the compile walk's parse of the statement at <paramref name="start"/>,
    /// whose replay has taken its locks, as the run's own: loads the
    /// statistics its parse would have, and files it in the plan cache as
    /// that parse would have been.
    /// </summary>
    private void AdoptWalkPlan(BatchContext batch, ParserContext.Checkpoint start, StatementPlanEntry entry)
    {
        if (batch.RunParseStatistics?.Remove(start.MemoPosition, out var statistics) == true)
        {
            foreach (var (table, ordinal) in statistics)
                LoadQueryStatistics(batch, table, ordinal);
        }
        this.PublishStatementPlan(batch, start.MemoPosition, entry);
        _ = Interlocked.Increment(ref this.WalkPlanReplays);
    }

    /// <summary>
    /// Puts the compile walk back where it stood at <paramref name="start"/>
    /// for its own parse of the statement, which the abandoned parse for the
    /// run may have left partway: the parser's state, the statement's frame,
    /// and the Sch-S locks taken past the <paramref name="heldLocks"/> it held,
    /// which the walk's own parse takes again.
    /// </summary>
    private static void Abandon(BatchContext walk, ParserContext.Checkpoint start, in ParserContext.StatementState state, int heldLocks)
    {
        walk.Parser.RestoreStatementState(state, start);
        var frame = walk.CurrentStatement;
        var serial = frame.DispatchSerial;
        frame.BeginDispatch();
        frame.DispatchSerial = serial;
        // A write's target notes these as it resolves, which the statement's
        // start cleared (StatementContext.BeginExecution).
        frame.RemoteWrite = null;
        frame.RemoteWriteAlias = null;
        walk.ReleaseStatementSchemaStabilitySince(heldLocks);
    }

    /// <summary>
    /// Whether the compile walk, where it stands, parses as the run whose plan
    /// cache it fills would: the settings the cache key took and the ones the
    /// cache stays out of as <see cref="MayCacheStatementPlan"/> judges them,
    /// with nothing the walk's own parse settles beside binding — no binder
    /// error gathered yet, which fails the batch anyway, no <c>FIPS_FLAGGER</c>
    /// and no security policy, whose predicates the walk binds with the batch —
    /// and no <c>CREATE</c>, <c>ALTER</c> or <c>DROP</c> walked ahead, whose run
    /// leaves any plan parsed past it stale by the time the run reaches it.
    /// </summary>
    private static bool ParsesForRunUnder(BatchContext walk, PlanCacheKey key)
    {
        var connection = walk.Connection;
        var context = walk.Parser;
        return walk.CreateTimeBindErrors is not { Count: > 0 }
            && !walk.BatchAborted
            && !walk.WalkMetDdl
            && walk.BindErrors is null
            && walk.FunctionBodyShape is null
            && walk.DependencySink is null
            && walk.ProcFrame is null
            && walk.TriggerFrame is null
            && context.CteBindings is null
            && connection.FipsFlagger == FipsLevel.Off
            && !connection.Simulation.DeclaresSecurityPolicies
            && connection.SessionIsolationLevel == System.Data.IsolationLevel.ReadCommitted
            && !connection.ImplicitTransactions && !connection.NoExec && connection.Showplan == ShowplanMode.None && !connection.ParseOnly && !connection.FmtOnly
            && !connection.StatisticsIo && !connection.StatisticsTime && !connection.NoBrowseTable
            && key.QuotedIdentifiers == context.QuotedIdentifiers
            && key.DateText.Equals(connection.DateTextSettings)
            && key.AnsiNulls == connection.AnsiNulls
            && key.ConcatNullYieldsNull == connection.ConcatNullYieldsNull
            && connection.CurrentDatabase is { } database
            && string.Equals(key.DatabaseName, database.Name, StringComparison.Ordinal)
            && string.Equals(key.DefaultSchemaName, walk.DefaultSchemaName, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether the statement <paramref name="tokens"/> open with — a
    /// <c>SELECT</c>, ending at a separator, a keyword starting another
    /// statement or the text's end — reads only tables and views by one- or
    /// two-part names in its <c>FROM</c> clause through the clauses of a plain
    /// query, calling no function but a built-in one: nothing whose parse
    /// sends what a compile sends or touches what belongs to the session.
    /// </summary>
    private static bool ReadsAsPlainQuery(ReadOnlySpan<Token> tokens) =>
        tokens is [ReservedKeyword { Keyword: Keyword.Select }, ..] && ReadsAsPlainClauses(tokens, 0, writes: false, out var readsFrom) && readsFrom;

    /// <summary>
    /// The table or view the statement <paramref name="tokens"/> open with
    /// writes, named by one or two parts, when it writes it with no
    /// <c>TOP</c>, hint, <c>OUTPUT</c> clause or <c>FROM</c> clause of its
    /// own: an <c>INSERT</c> of a column list's <c>VALUES</c>, plain query or
    /// <c>DEFAULT VALUES</c>, an <c>UPDATE</c>'s <c>SET</c> list and filter,
    /// or a <c>DELETE</c>'s filter — each read as a plain query's clauses
    /// (<see cref="ReadsAsPlainQuery"/>), a <c>DEFAULT</c> among them. Null
    /// for any other statement.
    /// </summary>
    private static MultiPartName? PlainWriteTarget(ReadOnlySpan<Token> tokens)
    {
        if (tokens is not [ReservedKeyword { Keyword: Keyword.Insert or Keyword.Update or Keyword.Delete } verb, ..])
            return null;
        var at = 1;
        if (at < tokens.Length && tokens[at] is ReservedKeyword { Keyword: var preposition }
            && preposition == verb.Keyword switch { Keyword.Insert => Keyword.Into, Keyword.Delete => Keyword.From, _ => Keyword._ })
        {
            at++;
        }
        MultiPartName target = default;
        for (var parts = 1; ; parts++)
        {
            if (at >= tokens.Length || tokens[at] is not Name name || name.Value.StartsWith('#'))
                return null;
            target = parts == 1 ? new MultiPartName(name.Value) : target.WithAddedPart(name.Value);
            if (++at >= tokens.Length || tokens[at] is not Operator { Character: '.' })
                break;
            if (parts == 2)
                return null;
            at++;
        }
        if (verb.Keyword == Keyword.Insert && at < tokens.Length && tokens[at] is Operator { Character: '(' })
        {
            do
            {
                if (++at >= tokens.Length || tokens[at] is not Name column || column.Value.StartsWith('$'))
                    return null;
            }
            while (++at < tokens.Length && tokens[at] is Operator { Character: ',' });
            if (at >= tokens.Length || tokens[at] is not Operator { Character: ')' })
                return null;
            at++;
        }
        var plain = verb.Keyword switch
        {
            Keyword.Insert => at < tokens.Length && tokens[at] switch
            {
                ReservedKeyword { Keyword: Keyword.Values } => ReadsAsPlainClauses(tokens, at + 1, writes: true, out _),
                ReservedKeyword { Keyword: Keyword.Select } => ReadsAsPlainClauses(tokens, at, writes: false, out var readsFrom) && readsFrom,
                ReservedKeyword { Keyword: Keyword.Default } => at + 1 < tokens.Length && tokens[at + 1] is ReservedKeyword { Keyword: Keyword.Values }
                    && ReadsAsPlainClauses(tokens, at + 2, writes: true, out _),
                _ => false,
            },
            Keyword.Update => at < tokens.Length && tokens[at] is ReservedKeyword { Keyword: Keyword.Set } && ReadsAsPlainClauses(tokens, at + 1, writes: true, out _),
            _ => ReadsAsPlainClauses(tokens, at, writes: true, out _),
        };
        return plain ? target : null;
    }

    /// <summary>
    /// Whether <paramref name="tokens"/> from <paramref name="start"/> to the
    /// statement's end — a separator, a keyword starting another statement or
    /// the text's end — read as a plain query's clauses: tables and views by
    /// one- or two-part names, no function but a built-in one, no hint.
    /// <paramref name="readsFrom"/> answers whether they hold a <c>FROM</c>
    /// clause outside parentheses. With <paramref name="writes"/> they are
    /// a write's, which takes a <c>DEFAULT</c> and neither an <c>OUTPUT</c>
    /// clause nor a <c>FROM</c> clause of its own.
    /// </summary>
    private static bool ReadsAsPlainClauses(ReadOnlySpan<Token> tokens, int start, bool writes, out bool readsFrom)
    {
        var depth = 0;
        var cases = 0;
        readsFrom = false;
        Token? previous = null;
        for (var i = start; i < tokens.Length; previous = tokens[i++])
        {
            switch (tokens[i])
            {
                case Operator { Character: '(' }:
                    // A name called in a FROM clause is a rowset function, and
                    // a dotted name called anywhere a user function or a method.
                    if (previous is Name && (IsFromSourceLead(tokens, i - 1) || (i >= 2 && tokens[i - 2] is Operator { Character: '.' })))
                        return false;
                    depth++;
                    break;
                case Operator { Character: ')' }:
                    if (--depth < 0)
                        return false;
                    break;
                case Operator { Character: ';' } when depth == 0:
                    return true;
                case Operator { Character: '.' } when previous is Operator { Character: '.' } || (i >= 2 && tokens[i - 2] is Operator { Character: '.' }):
                    // A third name part: another database's, or a server's.
                    return false;
                case ReservedKeyword { Keyword: var keyword }:
                    // A join hint — HASH, LOOP, MERGE, REMOTE between the join's
                    // type and JOIN — has a compile send its warning.
                    if (keyword switch
                    {
                        Keyword.Join => previous is UnquotedString && i >= 2 && IsJoinType(tokens[i - 2]),
                        Keyword.Merge => IsJoinType(previous),
                        _ => false,
                    })
                    {
                        return false;
                    }
                    if (depth == 0 && cases == 0 && i > start && EndsQuery(keyword, previous))
                        return true;
                    if (!IsPlainQueryKeyword(keyword) && !(writes && keyword == Keyword.Default))
                        return false;
                    if (keyword == Keyword.Case)
                    {
                        cases++;
                    }
                    else if (keyword == Keyword.End)
                    {
                        cases--;
                    }
                    else if (keyword == Keyword.From && depth == 0)
                    {
                        if (writes)
                            return false;
                        readsFrom = true;
                    }
                    break;
                case UnquotedString { ContextualKeyword: ContextualKeyword.Output } when writes && depth == 0:
                    return false;
                case AtPrefixedString when IsFromSourceLead(tokens, i):
                    return false;
                case Name name when name.Value.StartsWith('#') || name.Value.StartsWith('$'):
                    return false;
                case UnterminatedToken:
                    return false;
            }
        }
        return true;
    }

    /// <summary>Whether <paramref name="token"/> is a join's type, which a join hint follows.</summary>
    private static bool IsJoinType(Token? token) =>
        token is ReservedKeyword { Keyword: Keyword.Inner or Keyword.Left or Keyword.Right or Keyword.Full or Keyword.Outer };

    /// <summary>Whether the token at <paramref name="index"/> names a FROM source: it follows <c>FROM</c>, <c>JOIN</c> or <c>APPLY</c>.</summary>
    private static bool IsFromSourceLead(ReadOnlySpan<Token> tokens, int index) =>
        index > 0 && tokens[index - 1] switch
        {
            ReservedKeyword { Keyword: Keyword.From or Keyword.Join } => true,
            UnquotedString word => word.Span.Equals("APPLY", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };

    /// <summary>
    /// Whether <paramref name="keyword"/>, met outside parentheses and any
    /// <c>CASE</c> after <paramref name="previous"/>, ends the query: a
    /// <c>SELECT</c> no set operator leads, an <c>ELSE</c> or <c>END</c> of the
    /// statement holding it, a <c>FETCH</c> no <c>ROWS</c> leads, and a keyword
    /// only a statement begins with. Any other keyword continues it.
    /// </summary>
    private static bool EndsQuery(Keyword keyword, Token? previous) => keyword switch
    {
        Keyword.Select => previous is not ReservedKeyword { Keyword: Keyword.Union or Keyword.All or Keyword.Except or Keyword.Intersect },
        Keyword.Fetch => previous is not UnquotedString,
        Keyword.Alter or Keyword.Backup or Keyword.Begin or Keyword.Break or Keyword.Bulk or Keyword.Checkpoint or Keyword.Close
            or Keyword.Commit or Keyword.Continue or Keyword.Create or Keyword.Dbcc or Keyword.Deallocate or Keyword.Declare
            or Keyword.Delete or Keyword.Deny or Keyword.Drop or Keyword.Dump or Keyword.Else or Keyword.End or Keyword.Exec
            or Keyword.Execute or Keyword.Goto or Keyword.Grant or Keyword.If or Keyword.Insert or Keyword.Kill or Keyword.Load
            or Keyword.Merge or Keyword.Open or Keyword.Print or Keyword.RaisError or Keyword.ReadText or Keyword.Reconfigure
            or Keyword.Restore or Keyword.Return or Keyword.Revert or Keyword.Revoke or Keyword.Rollback or Keyword.Save
            or Keyword.Set or Keyword.SetUser or Keyword.Shutdown or Keyword.Truncate or Keyword.Update or Keyword.UpdateText
            or Keyword.Use or Keyword.WaitFor or Keyword.While or Keyword.WriteText => true,
        _ => false,
    };

    /// <summary>The reserved keywords a plain query's clauses are made of.</summary>
    private static bool IsPlainQueryKeyword(Keyword keyword) => keyword is
        Keyword.All or Keyword.And or Keyword.Any or Keyword.As or Keyword.Asc or Keyword.Between or Keyword.By
        or Keyword.Case or Keyword.Coalesce or Keyword.Collate or Keyword.Convert or Keyword.Cross
        or Keyword.Current_Date or Keyword.Current_Time or Keyword.Current_Timestamp or Keyword.Current_User
        or Keyword.Desc or Keyword.Distinct or Keyword.Else or Keyword.End or Keyword.Escape or Keyword.Except
        or Keyword.Exists or Keyword.Fetch or Keyword.From or Keyword.Full or Keyword.Group or Keyword.Having
        or Keyword.In or Keyword.Inner or Keyword.Intersect or Keyword.Is or Keyword.Join or Keyword.Left
        or Keyword.Like or Keyword.Not or Keyword.Null or Keyword.NullIf or Keyword.On or Keyword.Or
        or Keyword.Order or Keyword.Outer or Keyword.Over or Keyword.Percent or Keyword.Right or Keyword.Select
        or Keyword.Session_User or Keyword.Some or Keyword.System_user or Keyword.Then or Keyword.Top
        or Keyword.Try_Convert or Keyword.Union or Keyword.User or Keyword.When or Keyword.Where;
}
