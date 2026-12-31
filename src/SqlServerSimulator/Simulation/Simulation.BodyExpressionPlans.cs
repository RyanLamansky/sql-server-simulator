using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses the value or condition at the cursor with <paramref name="parse"/>
    /// — a <c>SET</c>'s or <c>DECLARE</c>'s value, a <c>RETURN</c>'s, an
    /// <c>IF</c>'s or <c>WHILE</c>'s condition — or, in a scalar function's
    /// body, takes the tree an earlier call's parse of the same text built and
    /// jumps past its tokens. Only <c>SELECT</c> and DML statements have plans,
    /// so a body of <c>DECLARE</c> / <c>SET</c> / <c>IF</c> / <c>RETURN</c>
    /// otherwise reads every expression again per call, and per row of a query
    /// calling it; the statements around the expression still dispatch as
    /// written, so the per-statement clock, <c>@@ROWCOUNT</c>, the nesting
    /// level and how an error is attributed are the parsed body's.
    /// </summary>
    /// <remarks>
    /// Kept only for a tree whose parse does nothing else
    /// (<see cref="BooleanExpression.ParsesWithoutEffects"/>) and parsed
    /// outside skip mode, on the function itself
    /// (<see cref="Schemas.ScalarFunction.BodyExpressions"/>), and taken again
    /// under the schema version, database and parse-time settings it parsed
    /// under — in skip mode too, where the walk of an untaken branch would
    /// parse it to the same tree. A function body's variables are its
    /// parameters and its own declarations, so a name binds alike on every
    /// call.
    /// </remarks>
    private static T ParseBodyExpression<T>(ParserContext context, Func<ParserContext, T> parse)
        where T : ExpressionNode
    {
        var batch = context.Batch;
        if (batch.CreateTimeBinding
            || batch.BindErrors is not null
            || batch.DependencySink is not null
            || batch.FunctionBodyShape is not null
            || batch.InlinedCalls is not null
            || context.CurrentDatabase is not { } database)
        {
            return parse(context);
        }
        if (batch.UdfFrame is not { Function: { } function })
            return context.Connection.Simulation.ParseValueByPlan(context, database, parse);
        var connection = context.Connection;
        var start = context.SaveCheckpoint();
        var schemaVersion = Volatile.Read(ref connection.Simulation.SchemaVersion);
        if (function.BodyExpressions.TryGetValue(start.MemoPosition, out var plan)
            && plan.Parsed is T kept
            && plan.SchemaVersion == schemaVersion
            && ReferenceEquals(plan.Database, database)
            && plan.CompatibilityLevel == database.CompatibilityLevel
            && ReferenceEquals(plan.CollationName, database.CollationName)
            && plan.QuotedIdentifiers == context.QuotedIdentifiers
            && plan.AnsiNulls == connection.AnsiNulls
            && plan.ConcatNullYieldsNull == connection.ConcatNullYieldsNull
            && plan.DateText.Equals(connection.DateTextSettings)
            && context.CanJumpTo(plan.End))
        {
            context.JumpTo(plan.End);
            context.SimpleParameterizationBlocked |= plan.BlocksSimpleParameterization;
            return kept;
        }
        var blocked = context.SimpleParameterizationBlocked;
        var messages = connection.PendingMessages.Count;
        var parsed = connection.Simulation.ParseValueByPlan(context, database, parse);
        if (!batch.IsSkipping
            && context.HoldsTokenSequence
            && connection.PendingMessages.Count == messages
            && Volatile.Read(ref connection.Simulation.SchemaVersion) == schemaVersion
            && BooleanExpression.ParsesWithoutEffects(parsed))
        {
            function.KeepBodyExpression(start.MemoPosition, new BodyExpressionPlan(
                parsed, context.SaveCheckpoint(), schemaVersion, database, context, context.SimpleParameterizationBlocked && !blocked));
        }
        return parsed;
    }

    /// <summary>
    /// Parses the value or condition at the cursor, or replays the statement
    /// plan an earlier run's parse of it filed — which, unlike a tree
    /// <see cref="ParseBodyExpression"/> keeps, takes its locks and checks its
    /// permissions again: <c>RETURN (SELECT …)</c>, <c>IF EXISTS (…)</c>,
    /// <c>SET @d = DATEADD(…)</c>. In a module's body any of them, and
    /// elsewhere one that holds a subquery, whose parse is worth a batch's
    /// set of plans.
    /// </summary>
    private T ParseValueByPlan<T>(ParserContext context, Database database, Func<ParserContext, T> parse)
        where T : ExpressionNode
    {
        var batch = context.Batch;
        if (!MayCacheStatementPlan(context) || (batch is { UdfFrame: null, ProcFrame: null, TriggerFrame: null } && !HoldsSubquery(context)))
            return parse(context);
        var start = context.SaveCheckpoint();
        var entry = this.CurrentStatementPlan(context, start);
        if (entry is { Value: T kept } && context.CanJumpTo(entry.End))
        {
            context.JumpTo(entry.End);
            if (entry.ReplayParse(context))
            {
                _ = Interlocked.Increment(ref this.ValuePlanHits);
                return kept;
            }
            context.RestoreCheckpoint(start);
        }
        if (entry is not null)
            return parse(context);

        var enteredSessionScoped = batch.HasSessionScopedReference;
        batch.HasSessionScopedReference = false;
        var schemaVersion = Volatile.Read(ref this.SchemaVersion);
        var recording = BeginStatementRecording(batch);
        try
        {
            var parsed = parse(context);
            context.ReleaseViewBodies();
            // One whose parse has no effects a function keeps by itself, at no
            // replay's cost.
            if (batch.UdfFrame is not null && BooleanExpression.ParsesWithoutEffects(parsed))
                return parsed;
            if (recording.TakeParse(context, batch.ReplayLockLog, batch.CurrentStatement) && !ReadsMaskedVariable(parsed))
                recording.Value = parsed;
            else
                recording.Declined = true;
            return parsed;
        }
        finally
        {
            batch.ReplayLockLog = null;
            batch.HasSessionScopedReference |= enteredSessionScoped;
            EndStatementTempTables(batch);
            this.EndStatementRecording(batch, recording, start, schemaVersion, database);
        }
    }

    // A variable's mask is what this run assigned it.
    private static bool ReadsMaskedVariable(ExpressionNode parsed)
    {
        var masked = false;
        parsed.Walk(ref masked, static (node, _, ref masked) => !(masked |= node is VariableReference { Mask: not null }));
        return masked;
    }

    /// <summary>Whether a <c>SELECT</c> stands in parentheses ahead of where the statement at the cursor ends.</summary>
    private static bool HoldsSubquery(ParserContext context)
    {
        var start = context.SaveCheckpoint();
        var depth = 0;
        var found = false;
        while (!found && context.Token is { } token && (depth > 0 || !IsStatementBoundary(token)))
        {
            switch (token)
            {
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case Operator { Character: ')' }:
                    depth--;
                    break;
                case ReservedKeyword { Keyword: Keyword.Select }:
                    found = true;
                    break;
            }
            context.MoveNextOptional();
        }
        context.RestoreCheckpoint(start);
        return found;
    }
}
