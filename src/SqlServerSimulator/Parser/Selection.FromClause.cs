using System.Collections.Frozen;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// FROM-clause parsing: sources, joins and APPLY, derived tables and VALUES constructors, column-alias lists and aliases.
internal sealed partial class Selection
{
    /// <summary>
    /// Scans forward from the cursor for this SELECT's own <c>FROM</c> keyword
    /// and returns a checkpoint positioned on it, or <see langword="null"/>
    /// when the statement has no FROM (<c>SELECT 1</c>) or the scan leaves the
    /// statement first. The cursor is left where it started — this only looks.
    /// </summary>
    /// <remarks>
    /// Paren depth keeps nested constructs out of the match: a scalar subquery
    /// or derived table in the select list carries its own FROM, and only a
    /// depth-0 keyword belongs to this SELECT. A depth-0 set-operation keyword
    /// ends the search, because a FROM after it belongs to the next branch;
    /// a closing paren that drops depth below zero means the enclosing
    /// subquery ended first.
    /// </remarks>
    private static ParserContext.Checkpoint? FindOwnFromClause(ParserContext context)
    {
        var start = context.SaveCheckpoint();
        try
        {
            var parenDepth = 0;
            var previousWasDistinct = false;
            while (true)
            {
                // `IS [NOT] DISTINCT FROM` puts a FROM keyword at depth 0 that
                // is part of an expression, not a clause. It always follows
                // DISTINCT directly, whereas `SELECT DISTINCT … FROM` has the
                // select list in between, so one token of history separates
                // them. Every other FROM-bearing construct (TRIM / EXTRACT /
                // SUBSTRING's ANSI forms) is parenthesized and so is already
                // excluded by depth.
                var tokenIsDistinct = context.Token is ReservedKeyword { Keyword: Keyword.Distinct };
                switch (context.Token)
                {
                    case null:
                        return null;
                    case Operator { Character: '(' }:
                        parenDepth++;
                        break;
                    case Operator { Character: ')' }:
                        if (--parenDepth < 0)
                            return null;
                        break;
                    case Operator { Character: ';' }:
                        return null;
                    case ReservedKeyword { Keyword: Keyword.From } when parenDepth == 0 && !previousWasDistinct:
                        return context.SaveCheckpoint();
                    case ReservedKeyword { Keyword: Keyword.Union or Keyword.Except or Keyword.Intersect } when parenDepth == 0:
                        return null;
                    // A FROM comes ahead of the WHERE, and a statement keyword
                    // outside parentheses starts the next statement of a batch
                    // written without semicolons, whose FROM isn't this one's
                    // (`FETCH NEXT FROM c`); a CASE has its own ELSE and END,
                    // and a function's clause may be a WITH.
                    case ReservedKeyword { Keyword: Keyword.Where } when parenDepth == 0:
                        return null;
                    case ReservedKeyword { Keyword: not (Keyword.Else or Keyword.End or Keyword.With) } when parenDepth == 0 && Simulation.IsStatementBoundary(context.Token):
                        return null;
                }

                previousWasDistinct = tokenIsDistinct;
                if (!context.MoveNext())
                    return null;
            }
        }
        finally
        {
            context.RestoreCheckpoint(start);
        }
    }

    /// <summary>
    /// An alias-form <c>UPDATE</c>'s <c>FROM</c> clause, parsed ahead of the
    /// <c>SET</c> list so a subquery there binds against the statement's
    /// sources, and the checkpoint just past it where the statement resumes.
    /// </summary>
    internal sealed class PreParsedFrom(List<FromSource> sources, List<JoinSpec> joins, ParserContext.Checkpoint after, PartialScopeBinding? binding = null)
    {
        public readonly List<FromSource> Sources = sources;
        public readonly List<JoinSpec> Joins = joins;
        public readonly ParserContext.Checkpoint After = after;

        /// <summary>The clause's names bound against part of it, which a target the statement appends pins again.</summary>
        public readonly PartialScopeBinding? Binding = binding;
    }

    /// <summary>
    /// Parses an alias-form <c>UPDATE</c>'s own <c>FROM</c> clause ahead of its
    /// <c>SET</c> list, entered and left with the cursor on the <c>SET</c>
    /// keyword, so a <c>SET</c> subquery reading the target's alias binds
    /// (probed 2026-09-28 against SQL Server 2025: EF Core's <c>UPDATE [b] SET
    /// [b].[n] = (SELECT COUNT(*) FROM [p] WHERE [b].[Id] = [p].[BlogId]) FROM
    /// [Blogs] AS [b]</c>) — or, <paramref name="fromCursor"/>, a
    /// <c>DELETE</c>'s, entered and left on the token after its target, ahead
    /// of the <c>OUTPUT</c> clause binding against the table it names.
    /// Speculative in the way the <c>SELECT</c> pre-pass is: null when there is
    /// no such clause or it doesn't parse on its own, and the statement then
    /// parses it in place.
    /// </summary>
    internal static PreParsedFrom? PreParseMutationFrom(ParserContext context, bool fromCursor = false)
    {
        var atSet = context.SaveCheckpoint();
        if ((!fromCursor && !context.MoveNext()) || FindOwnFromClause(context) is not { } fromCheckpoint)
        {
            context.RestoreCheckpoint(atSet);
            return null;
        }
        context.RestoreCheckpoint(fromCheckpoint);
        context.Batch.BindErrors?.EnterClause(context.Token, BindClause.From);
        var sources = new List<FromSource>();
        var joins = new List<JoinSpec>();
        using var mutationFrom = ParserScope.Enter(ref context.AllowNextValueForInFromClause, true);
        try
        {
            var binding = ParseSourcesAndJoins(context, QueryScope.Statement, sources, joins);
            return new PreParsedFrom(sources, joins, context.SaveCheckpoint(), binding);
        }
        catch (Exception ex) when (ex is SimulatedSqlException { EndedLockWait: false } or NotSupportedException)
        {
            return null;
        }
        finally
        {
            context.RestoreCheckpoint(atSet);
        }
    }

    /// <summary>Whether the <c>UPDATE</c> whose <c>SET</c> the cursor is on has a <c>FROM</c> clause of its own.</summary>
    internal static bool HasFromClause(ParserContext context)
    {
        var atSet = context.SaveCheckpoint();
        var found = context.MoveNext() && FindOwnFromClause(context) is not null;
        context.RestoreCheckpoint(atSet);
        return found;
    }

    /// <summary>
    /// Raises the error for which <see cref="PreParseMutationFrom"/> found no
    /// <c>FROM</c> clause at the cursor, a missing table's say.
    /// </summary>
    internal static void RaiseMutationFromError(ParserContext context)
    {
        var from = context.SaveCheckpoint();
        using var mutationFrom = ParserScope.Enter(ref context.AllowNextValueForInFromClause, true);
        _ = ParseSourcesAndJoins(context, QueryScope.Statement, [], []);
        context.RestoreCheckpoint(from);
    }

    /// <summary>
    /// Parses the FROM clause: the leftmost source plus zero or more JOIN
    /// clauses, followed by the optional WHERE / GROUP BY / HAVING /
    /// ORDER BY tail. Builds the <see cref="FromSource"/>[] /
    /// <see cref="JoinSpec"/>[] pair the projector consumes, and registers
    /// the multi-source type resolver in
    /// <see cref="ParserContext.OuterTypeResolver"/> so any subqueries
    /// inside WHERE / HAVING / ON predicates see the chained scope stack.
    /// </summary>
    /// <remarks>
    /// On entry, <see cref="ParserContext.Token"/> is the FROM keyword.
    /// On return, the cursor is positioned past the WHERE / GROUP BY /
    /// HAVING / ORDER BY tail, ready for the outer dispatch loop to
    /// observe the next un-consumed token.
    /// </remarks>
    private static void ParseFromSourceAndJoins(
        ParserContext context,
        QueryScope scope,
        List<FromSource> sources,
        List<JoinSpec> joins,
        FromClause fromClause,
        bool allowOrderBy)
    {
        var remoteSourcesBefore = context.RemoteSourcesParsed;
        _ = ParseSourcesAndJoins(context, scope, sources, joins);
        fromClause.ReadsRemoteSource = context.RemoteSourcesParsed > remoteSourcesBefore;

        // Now register the multi-source type resolver and parse WHERE / etc.
        ConsumeWhereOrderByWithOuterScope(context, fromClause, [.. sources], [.. joins], allowOrderBy, scope);
    }

    /// <summary>
    /// Pure source-and-joins parser, separable from WHERE / ORDER BY
    /// consumption. Used by both <see cref="ParseFromSourceAndJoins"/> (which
    /// adds WHERE consumption on top) and the UPDATE / DELETE mutation paths
    /// (which handle WHERE separately because the leading-identifier target
    /// binding has to happen first). Enters with the cursor on the
    /// <c>FROM</c> keyword (or, in mutation context, on the FROM keyword
    /// position); leaves the cursor at the lookahead-after-last-source token
    /// (typically WHERE, end-of-statement, or set-op chain). Returns the
    /// clause's <see cref="PartialScopeBinding"/>, already pinned, which a
    /// joined write appending a target the clause didn't name pins again.
    /// </summary>
    internal static PartialScopeBinding ParseSourcesAndJoins(
        ParserContext context,
        QueryScope scope,
        List<FromSource> sources,
        List<JoinSpec> joins)
    {
        var binding = new PartialScopeBinding(context.PartialScopeReferences);
        using var fromBinding = ParserScope.Enter(ref context.FromBinding, binding);
        // A FROM clause at any nesting depth is what makes a function body's
        // rejected SELECT real's Msg 444 state 2 rather than state 3.
        FunctionBodyShape.NoteRowsetRead(context);
        using var clause = ParserScope.Enter(ref context.InliningClause, InliningClause.Other);
        // Every column reference a non-APPLY source's own arguments name, kept
        // until the whole FROM is parsed — a source may name a sibling written
        // after it, so the check can't run per source. Local to this FROM, so a
        // nested one validates against its own sources.
        var siblingCandidates = new List<Reference>();
        ParseExplicitJoinChain(context, scope, sources, joins, siblingCandidates);

        // Comma-separated FROM (ANSI-89 syntax) binds at lower precedence than
        // explicit JOINs: `FROM a, b JOIN c ON p` means `a CROSS JOIN (b JOIN c
        // ON p)`. Each comma starts a fresh explicit-join chain; a Cross
        // JoinSpec splices the chains together so the runtime JoinDriver folds
        // them into a Cartesian product (filtered later by WHERE). The comma
        // itself isn't consumed here — ParseSingleFromSource starts with
        // GetNextRequired() to advance past whatever preceding token it was
        // handed (FROM / JOIN keyword / comma), so leave the cursor on the ',
        // for the chain's first ParseSingleFromSource call.
        // A chain with a RIGHT or FULL join in it, which keeps rows its own left
        // side has no match for, is a group as if parenthesized, the comma
        // multiplying the rows it comes to: folded in one with what is ahead of
        // the comma, `o, r FULL JOIN s` kept those no pair of `o` and `r` matched
        // (probed 2026-12-29 against SQL Server 2025).
        while (context.Token is Operator { Character: ',' })
        {
            var comma = new JoinSpec(JoinKind.Cross, onPredicate: null) { IsComma = true };
            joins.Add(comma);
            var (firstSource, firstJoin) = (sources.Count, joins.Count);
            ParseExplicitJoinChain(context, scope, sources, joins, siblingCandidates);
            if (joins.FindIndex(firstJoin, static join => join.Kind is JoinKind.Right or JoinKind.Full) >= 0)
                comma.GroupCount = sources.Count - firstSource;
        }

        RejectSiblingReferences(siblingCandidates, sources, scope.OuterTypeResolver);
        var chainStart = 0;
        var applied = 0;
        for (var s = 0; s < sources.Count; s++)
        {
            sources[s].WrittenPlace = s;
            if (s > 0 && joins[s - 1].IsComma)
                chainStart = s;
            else if (s > 0 && joins[s - 1].Kind is JoinKind.CrossApply or JoinKind.OuterApply)
                applied = Math.Max(applied, s + joins[s - 1].GroupCount);
            if (s < applied)
                sources[s].SeesFrom = chainStart;
        }
        binding.Pin(sources);
        return binding;
    }

    /// <summary>
    /// Appends <paramref name="added"/> to the FROM clause's sources, refusing
    /// it first when its exposed name repeats an earlier source's — an
    /// unaliased table exposes its name's last part, whatever schema or
    /// database the name carries; an alias, or a CTE's own name, is a
    /// correlation name; a source with neither (an unaliased rowset function)
    /// exposes nothing. Checked as each source joins, so it outranks an error
    /// in that source's own ON predicate (probed 2026-09-26 against SQL Server
    /// 2025).
    /// </summary>
    private static void AddSource(ParserContext context, List<FromSource> sources, FromSource added)
    {
        if (added.Qualifier is { } exposed)
        {
            var collation = context.Batch.CurrentDatabase.Collation;
            var addedTable = ExposedTableName(collation, added);
            foreach (var earlier in sources)
            {
                if (earlier.Qualifier is null || !collation.Equals(earlier.Qualifier, exposed))
                    continue;
                var earlierTable = ExposedTableName(collation, earlier);
                var collision = (addedTable, earlierTable) switch
                {
                    (null, null) => SimulatedSqlException.CorrelationNameRepeated(exposed),
                    (null, { } table) => SimulatedSqlException.CorrelationNameMatchesTable(exposed, table),
                    ({ } table, null) => SimulatedSqlException.CorrelationNameMatchesTable(earlier.Qualifier, table),
                    ({ } later, { } first) => SimulatedSqlException.SameExposedNames(later, first),
                };
                // Read for a whole bind error report, the statement binds on so
                // the ON predicates ahead of the collision report too.
                if (context.Batch.BindErrors is not { } report || !report.Covers(context.Token))
                    throw collision;
                report.RecordCollision(collision, context.Token!.StartIndex);
                break;
            }
        }
        sources.Add(added);
    }

    /// <summary>
    /// The object name, as written, that <paramref name="source"/> exposes
    /// because it carries no alias; null for an aliased source or a CTE
    /// reference. An alias spelled as the object's own last part reads as no
    /// alias.
    /// </summary>
    private static string? ExposedTableName(Collation collation, FromSource source)
    {
        if (source is { BackingTable: null, BackingView: null, BackingCatalogView: null } || source.WrittenObjectName is not { } written)
            return null;
        var lastDot = written.LastIndexOf('.');
        return collation.Equals(written[(lastDot + 1)..], source.Qualifier) ? written : null;
    }

    private static void ParseExplicitJoinChain(
        ParserContext context,
        QueryScope scope,
        List<FromSource> sources,
        List<JoinSpec> joins,
        List<Reference> siblingCandidates)
    {
        // A chain's ON predicates see its own sources alone — not an earlier
        // comma-separated item's, nor an enclosing chain's when this one is a
        // group (probed 2026-09-24 against SQL Server 2025: each is Msg 4104).
        var scopeStart = sources.Count;

        // A parenthesized join group as the leftmost item — `(A JOIN B ON …)
        // [LEFT] JOIN C …` — is a pure grammar grouping: a left-deep spine
        // already groups its left operand, so the group's interior sources /
        // joins splice directly into this chain with no group marker.
        if (NextSourceIsJoinGroup(context))
            ParseJoinGroup(context, scope, sources, joins, siblingCandidates);
        else if (NextSourceIsVectorSearch(context))
            AddVectorSearch(context, sources, joins, scope.OuterTypeResolver);
        else
            AddSource(context, sources, ParseSourceNotingReads(context, scope, sources, siblingCandidates));

        ParseJoinClauses(context, scope, sources, joins, siblingCandidates, scopeStart, nested: false);
    }

    /// <summary>
    /// Parses the JOIN clauses after a chain's leftmost source.
    /// ParseSingleFromSource ends with the cursor at the lookahead-after-source
    /// token (e.g. WHERE, ORDER, JOIN, INNER, LEFT, CROSS, etc.), so this loops
    /// while it sees a JOIN-introducing keyword, and stops at anything else — an
    /// <c>ON</c> included, which is how a nested chain hands the <c>ON</c> it
    /// doesn't own back to the join that does. <paramref name="scopeStart"/> is
    /// the chain's first source, the earliest an ON predicate may see;
    /// <paramref name="nested"/> marks an unparenthesized inner chain, where an
    /// ON after a cross join or APPLY is the enclosing join's.
    /// </summary>
    private static void ParseJoinClauses(
        ParserContext context,
        QueryScope scope,
        List<FromSource> sources,
        List<JoinSpec> joins,
        List<Reference> siblingCandidates,
        int scopeStart,
        bool nested)
    {
        while (TryParseJoinKeyword(context, out var kind, out var algorithm, out var remote))
        {
            // The join this keyword introduces lands at this index whichever
            // shape its right operand takes; the hint goes on it as the
            // iteration ends, a continue or a return included.
            var hintedJoin = joins.Count;
            try
            {
                if (kind is JoinKind.CrossApply or JoinKind.OuterApply)
                {
                    if (NextSourceIsVectorSearch(context))
                    {
                        AddAppliedVectorSearch(context, sources, joins, kind, scope, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources)[scopeStart..].ToArray());
                    }
                    else if (NextSourceIsJoinGroup(context))
                    {
                        AddAppliedGroup(context, scope, sources, joins, kind, scopeStart);
                    }
                    else
                    {
                        var leftSources = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources)[scopeStart..].ToArray();
                        using var nullability = EnterAppliedNullability(context, leftSources, joins);
                        AddSource(context, sources, ParseLateralSourceNotingReads(context, scope, leftSources));
                        joins.Add(new JoinSpec(kind, onPredicate: null));
                    }
                    if (context.Token is ReservedKeyword { Keyword: Keyword.On } onToken)
                    {
                        if (nested || context.OnEndsTableSource)
                            return;
                        throw SimulatedSqlException.SyntaxErrorNearKeyword(onToken);
                    }
                    continue;
                }

                // A parenthesized join group as this join's right operand —
                // `A LEFT JOIN (B JOIN C ON c1) ON c2` — changes associativity from
                // the default left-deep fold: the interior join binds first, then
                // this ON joins the accumulated left spine against the whole group
                // (an outer-join miss NULL-fills every group slot). The interior
                // sources / joins are spliced by ParseJoinGroup; the connecting
                // JoinSpec (carrying GroupCount) is inserted at the group's leading
                // slot, ahead of the interior joins ParseJoinGroup appended.
                // A VECTOR_SEARCH is a two-member group of its own: the ON joins
                // the spine against the distance rowset and the table together.
                if (NextSourceIsVectorSearch(context))
                {
                    var searchJoinIndex = joins.Count;
                    AddVectorSearch(context, sources, joins, scope.OuterTypeResolver);
                    BooleanExpression? searchOn = null;
                    if (kind == JoinKind.Cross)
                    {
                        if (context.Token is ReservedKeyword { Keyword: Keyword.On } searchOnToken)
                        {
                            if (nested || context.OnEndsTableSource)
                            {
                                joins.Insert(searchJoinIndex, new JoinSpec(kind, null) { GroupCount = 2 });
                                return;
                            }
                            throw SimulatedSqlException.SyntaxErrorNearKeyword(searchOnToken);
                        }
                    }
                    else
                    {
                        if (context.Token is not ReservedKeyword { Keyword: Keyword.On })
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        searchOn = ParseJoinOn(context, scope, sources, scopeStart);
                    }
                    joins.Insert(searchJoinIndex, new JoinSpec(kind, searchOn) { GroupCount = 2, ScopeStart = scopeStart, ScopeEnd = sources.Count });
                    continue;
                }

                if (NextSourceIsJoinGroup(context))
                {
                    var groupStart = sources.Count;
                    // The connecting join is inserted ahead of the interior joins
                    // ParseJoinGroup appends. Capture the insertion index now: the
                    // flat `joins.Count == sources.Count - 1` invariant doesn't hold
                    // mid-parse of an enclosing group (its own connecting join is
                    // inserted only after this nested group finishes), so
                    // `groupStart - 1` would misplace the join under nesting.
                    var groupJoinIndex = joins.Count;
                    ParseJoinGroup(context, scope, sources, joins, siblingCandidates);
                    // Another join before this one's ON nests as it does below,
                    // the group its left side.
                    if (kind != JoinKind.Cross && context.Token is not ReservedKeyword { Keyword: Keyword.On })
                        ParseJoinClauses(context, scope, sources, joins, siblingCandidates, groupStart, nested: true);
                    var groupCount = sources.Count - groupStart;
                    BooleanExpression? groupOn = null;
                    if (kind == JoinKind.Cross)
                    {
                        if (context.Token is ReservedKeyword { Keyword: Keyword.On })
                        {
                            if (nested || context.OnEndsTableSource)
                            {
                                joins.Insert(groupJoinIndex, new JoinSpec(kind, null) { GroupCount = groupCount });
                                return;
                            }
                            throw SimulatedSqlException.SyntaxErrorNearKeyword((ReservedKeyword)context.Token);
                        }
                    }
                    else if (context.Token is not ReservedKeyword { Keyword: Keyword.On })
                    {
                        // A group takes no alias: `(…) AS x` → Msg 156 near the AS
                        // keyword, a bare-name alias → Msg 102, matching real.
                        throw context.Token is ReservedKeyword aliasKeyword
                            ? SimulatedSqlException.SyntaxErrorNearKeyword(aliasKeyword)
                            : SimulatedSqlException.SyntaxErrorNear(context);
                    }
                    else
                    {
                        context.MoveNextRequired();
                        groupOn = ParseOnPredicateWithScope(context, sources, scopeStart, scope.OuterTypeResolver);
                    }
                    joins.Insert(groupJoinIndex, new JoinSpec(kind, groupOn) { GroupCount = groupCount, ScopeStart = scopeStart, ScopeEnd = sources.Count });
                    continue;
                }

                // Joined-source derived tables can also correlate, but the JoinDriver
                // path for non-leftmost LateralPlan sources doesn't apply ON
                // predicates or LEFT-fill. Keep the chained outer-type-resolver in
                // play so a correlated derived table here is at least diagnosed
                // (NotSupportedException at execute time) rather than silently
                // resolving against a wrong scope.
                var rightStart = sources.Count;
                var joinIndex = joins.Count;
                AddSource(context, sources, ParseSourceNotingReads(context, scope, sources, siblingCandidates));
                BooleanExpression? on = null;
                if (kind == JoinKind.Cross)
                {
                    if (context.Token is ReservedKeyword { Keyword: Keyword.On })
                    {
                        if (nested || context.OnEndsTableSource)
                        {
                            joins.Add(new JoinSpec(kind, null));
                            return;
                        }
                        throw SimulatedSqlException.SyntaxErrorNearKeyword((ReservedKeyword)context.Token);
                    }
                }
                else
                {
                    if (context.Token is not ReservedKeyword { Keyword: Keyword.On })
                    {
                        // Another join before this one's ON: `A LEFT JOIN B JOIN C
                        // ON c1 ON c2` nests as `A LEFT JOIN (B JOIN C ON c1) ON c2`
                        // does, the inner chain taking the first ON and this join
                        // the next (probed 2026-09-24 against SQL Server 2025).
                        ParseJoinClauses(context, scope, sources, joins, siblingCandidates, rightStart, nested: true);
                        if (joins.Count == joinIndex || context.Token is not ReservedKeyword { Keyword: Keyword.On })
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        joins.Insert(joinIndex, new JoinSpec(kind, ParseJoinOn(context, scope, sources, scopeStart)) { GroupCount = sources.Count - rightStart, ScopeStart = scopeStart, ScopeEnd = sources.Count });
                        continue;
                    }
                    on = ParseJoinOn(context, scope, sources, scopeStart);
                }
                joins.Add(new JoinSpec(kind, on) { ScopeStart = scopeStart, ScopeEnd = sources.Count });
            }
            finally
            {
                if (hintedJoin < joins.Count)
                {
                    joins[hintedJoin].Algorithm = algorithm;
                    joins[hintedJoin].Remote = remote;
                }
            }
        }
    }

    /// <summary>
    /// Parses a join's <c>ON</c> predicate, the cursor on the <c>ON</c>. An ON
    /// predicate rejects NEXT VALUE FOR (Msg 11720), like the other clauses
    /// real names in that message.
    /// </summary>
    private static BooleanExpression ParseJoinOn(ParserContext context, QueryScope scope, List<FromSource> sources, int scopeStart)
    {
        context.MoveNextRequired();
        using var rejection = context.EnterNextValueForScope(NextValueForScope.Clause);
        return ParseOnPredicateWithScope(context, sources, scopeStart, scope.OuterTypeResolver);
    }

    /// <summary>
    /// Parses a FROM source's argument list with the source's scope as the
    /// outer scope of any subquery inside it, so a subquery argument under
    /// <c>APPLY</c> correlates to the left side as a bare column argument
    /// does (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static T InArgumentScope<T>(ParserContext context, QueryScope scope, Func<T> parse)
    {
        if (scope.OuterTypeResolver is null)
            return parse();
        using var outer = ParserScope.Enter(ref context.OuterTypeResolver, scope.OuterTypeResolver);
        return parse();
    }

    /// <summary>
    /// Refuses a name in <paramref name="argument"/>, a FROM source's, that
    /// <paramref name="outerTypeResolver"/> (an <c>APPLY</c>'s left side and
    /// the enclosing queries) doesn't know, which a call that only runs its
    /// argument would otherwise find in a source before the comma (Msg 4104)
    /// or miss in a statement that isn't run.
    /// </summary>
    private static void BindRowsetArgument(ParserContext context, Expression? argument, Func<MultiPartName, SqlType>? outerTypeResolver) =>
        _ = argument?.GetSqlType(context.Batch, outerTypeResolver ?? (static name => throw SimulatedSqlException.UnboundColumnReference(name)));

    /// <summary>
    /// <paramref name="plan"/>, a built-in rowset function's, reading what its
    /// <paramref name="arguments"/> read of the outer rows, with every
    /// column masked by <c>default()</c> where one of
    /// <paramref name="arguments"/> reads a masked column, as a user
    /// function's are (unprobed, the stricter reading).
    /// </summary>
    private static Selection OverArguments(ParserContext context, Selection plan, params Expression?[] arguments)
    {
        plan.freeNames = ReachOfValues(arguments);
        if (ArgumentMask(context, arguments) is { } mask)
            Array.Fill(plan.ColumnMasks = new DataMask?[plan.Schema.Length], mask);
        return plan;
    }

    /// <summary>
    /// Has an <c>APPLY</c>'s right side read its left sources' nullability
    /// (<see cref="ParserContext.AppliedColumnIsNullable"/>), a column on an
    /// outer join's NULL-filled side reading nullable. The joins among the left
    /// sources are the last of <paramref name="joins"/>, an enclosing group's
    /// own being inserted only as it ends.
    /// </summary>
    private static ParserScope<Func<MultiPartName, bool>?> EnterAppliedNullability(ParserContext context, FromSource[] leftSources, List<JoinSpec> joins)
    {
        var outer = context.AppliedColumnIsNullable;
        return ParserScope.Enter(ref context.AppliedColumnIsNullable, name =>
        {
            var (source, column) = FindSourceColumn(leftSources, name);
            return source < 0
                ? outer?.Invoke(name) ?? true
                : leftSources[source].Columns[column].Nullable || NullFilledSources(leftSources, [.. joins.TakeLast(leftSources.Length - 1)])[source];
        });
    }

    /// <summary>
    /// Whether a rowset function's <paramref name="argument"/> reads as
    /// nullable, which its column then does too.
    /// </summary>
    private static bool ArgumentIsNullable(ParserContext context, Expression argument, Func<MultiPartName, SqlType> resolveColumnType) =>
        argument.ResultIsNullable(new NullabilityContext(context.Batch, context.AppliedColumnIsNullable ?? (static _ => true), resolveColumnType));

    private static DataMask? ArgumentMask(ParserContext context, params ReadOnlySpan<Expression?> arguments)
    {
        if (!context.Batch.Connection.Simulation.TracksColumnReads)
            return null;
        DataMask? mask = null;
        foreach (var argument in arguments)
        {
            if (argument is not null && DataMask.Of(argument, context.OuterMaskResolver ?? (static _ => null), typeOf: null) is { } read)
                mask = DataMask.Merge(mask, read.AsDefault());
        }
        return mask;
    }

    /// <summary>
    /// Notes the columns <paramref name="argument"/>, one of a FROM source's
    /// arguments, reads of the queries around the source, whose column-level
    /// SELECT check asks about them (<see cref="FromSource.NestedReads"/>): the
    /// value reaches the source as the query runs, and nothing else binds the
    /// name while it compiles. A name <paramref name="enclosing"/> doesn't
    /// answer is refused where it is read.
    /// </summary>
    private static void NoteArgumentReads(Expression? argument, Func<MultiPartName, SqlType>? enclosing)
    {
        if (enclosing is null)
            return;
        argument?.VisitColumnReferences(name =>
        {
            try
            {
                _ = enclosing(name);
            }
            catch (SimulatedSqlException)
            {
            }
        });
    }

    /// <summary>
    /// Parses a JOIN's <c>ON</c> predicate with the sources parsed so far
    /// installed as the enclosing scope, so a subquery inside the predicate
    /// types its own projection against them — the same chaining
    /// <see cref="ConsumeWhereOrderByWithOuterScope"/> gives the WHERE clause.
    /// SMO's index-scripting query nests
    /// <c>(select min(index_id) from sys.indexes where object_id =
    /// tbl.object_id)</c> inside an ON, which needs the outer <c>tbl</c> in
    /// scope for the inner query to bind.
    /// </summary>
    private static BooleanExpression ParseOnPredicateWithScope(ParserContext context, List<FromSource> sources, int scopeStart, Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        var scope = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources)[scopeStart..].ToArray();
        var binding = context.FromBinding!;
        // An aggregate the ON would own — written there, or moved there from a
        // subquery reading only the join's columns — is Msg 1015; one reading
        // only an enclosing query's columns belongs to that query.
        var onAggregates = new List<AggregateExpression>();
        BooleanExpression predicate;
        using (ParserScope.Enter(ref context.OuterTypeResolver, binding.ResolverOver(scope, outerTypeResolver)))
        using (ParserScope.Enter(ref context.PartialScopeReferences, binding.References()))
        // A MATCH in an ON binds too, against the ON's own sources, every one
        // of them joined (Msg 13920).
        using (ParserScope.Enter(ref context.MatchScope, new Expressions.MatchScope { Sources = scope, AllJoined = true }))
        // A CONTAINS / FREETEXT and a spatial column's property form bind
        // against the ON's sources as they do against a WHERE's.
        using (ParserScope.Enter(ref context.ScopeSources, scope))
        using (ParserScope.Enter(ref context.AggregateCollector, onAggregates))
        using (SourceBindingMemo.Enter(scope))
        {
            predicate = BooleanExpression.SimplifyForFilter(BooleanExpression.Parse(context), context);
        }
        binding.AddOn(predicate, scope, outerTypeResolver);
        if (onAggregates.Count > 0)
            RehomeAggregatesOverOuterScope(context.Batch, [.. sources], onAggregates, outerTypeResolver);
        RefuseClauseAggregates(context.Batch, onAggregates, static () => SimulatedSqlException.AggregateInOnClause());
        return predicate;
    }

    /// <summary>
    /// Peeks whether the FROM source about to be parsed is a parenthesized
    /// join group — an opening <c>(</c> whose first interior token is not
    /// <c>SELECT</c> (a derived table), <c>VALUES</c> (a table-value
    /// constructor), a DML keyword (a nested statement, refused there) or
    /// <c>WITH</c> (a CTE prefix, which no query in a
    /// parenthesized position may carry — routing it to the derived-table
    /// branch is what gets it real's Msg 156 instead of a join group's
    /// Msg 102), nor a parenthesized query (<see cref="LeadsParenthesizedQuery"/>,
    /// a derived table over a set operation of parenthesized branches).
    /// Entered with the cursor on the token preceding the source
    /// (<c>FROM</c> / a JOIN keyword / a comma / the group's own <c>(</c> when
    /// this is an interior leftmost), matching the one-token lookahead
    /// <see cref="ParseSingleFromSource"/> consumes; the checkpoint is restored
    /// so the dispatch is non-destructive.
    /// </summary>
    private static bool NextSourceIsJoinGroup(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var opensGroup = context.GetNextOptional() switch
        {
            Operator { Character: '(' } => context.GetNextOptional() switch
            {
                null or ReservedKeyword { Keyword: Keyword.Select or Keyword.Values or Keyword.With or Keyword.Insert or Keyword.Update or Keyword.Delete or Keyword.Merge } => false,
                Operator { Character: '(' } => !LeadsParenthesizedQuery(context, closeCounts: true),
                _ => true,
            },
            // ODBC's outer-join escape, `{oj <join chain>}`, groups its chain
            // as parentheses do, and any other word there is refused by name
            // (probed 2026-10-26 against SQL Server 2025).
            Operator { Character: '{' } => context.GetNextOptional() is Name,
            _ => false,
        };
        context.RestoreCheckpoint(checkpoint);
        return opensGroup;
    }

    /// <summary>
    /// Parses a parenthesized join group — <c>( &lt;join chain&gt; )</c>, or
    /// ODBC's <c>{oj &lt;join chain&gt;}</c> — by
    /// recursively parsing the interior chain into the same
    /// <paramref name="sources"/> / <paramref name="joins"/> lists as the
    /// enclosing FROM, so the group's members occupy their own flat slots and
    /// resolve by their own qualifiers outside the parens (a grammar grouping,
    /// not a derived-table scope). Entered with the cursor on the token
    /// preceding the opening <c>(</c>; leaves it on the lookahead token past
    /// the closing <c>)</c>. A group must contain at least one join — SQL
    /// Server rejects a parenthesized single source (<c>(t)</c>) with Msg 102.
    /// </summary>
    private static void ParseJoinGroup(
        ParserContext context,
        QueryScope scope,
        List<FromSource> sources,
        List<JoinSpec> joins,
        List<Reference> siblingCandidates)
    {
        var joinsBefore = joins.Count;
        context.MoveNextRequired();
        var closer = ')';
        if (context.Token is Operator { Character: '{' })
        {
            if (context.GetNextRequired() is Name { Value: var word } && !word.Equals("oj", StringComparison.OrdinalIgnoreCase))
                throw SimulatedSqlException.NotARecognizedOdbcOuterJoinOption(word);
            closer = '}';
        }
        ParseExplicitJoinChain(context, scope, sources, joins, siblingCandidates);
        if (joins.Count == joinsBefore || context.Token is not Operator { Character: var closing } || closing != closer)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
    }

    /// <summary>What a group applied to a left side asked beyond its own sources, and what of it went past that side too.</summary>
    private sealed class AppliedGroupReads
    {
        public int Asked;
        public int Passed;
    }

    // Apart from its caller, whose closures hold the parsing context, which a
    // plan's own may not.
    private static Func<MultiPartName, SqlType> ResolverCounting(AppliedGroupReads counted, PartialScopeBinding binding, FromSource[] leftSources, Func<MultiPartName, SqlType>? outer)
    {
        var fromLeft = binding.ResolverOver(leftSources, name =>
        {
            counted.Passed++;
            return outer is null ? throw SimulatedSqlException.UnboundColumnReference(name) : outer(name);
        });
        return name =>
        {
            counted.Asked++;
            return fromLeft(name);
        };
    }

    /// <summary>
    /// Parses a parenthesized join group as an <c>APPLY</c>'s right side,
    /// <c>a CROSS APPLY (b JOIN c ON c.k = a.k)</c>: its <c>ON</c>s, bodies and
    /// functions' arguments see the sources from <paramref name="leftStart"/> as an
    /// enclosing query's, and not one another's sources but as they do in any group
    /// (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static void AddAppliedGroup(ParserContext context, QueryScope scope, List<FromSource> sources, List<JoinSpec> joins, JoinKind kind, int leftStart)
    {
        var leftSources = sources[leftStart..].ToArray();
        var binding = context.FromBinding!;
        var (groupStart, joinIndex) = (sources.Count, joins.Count);
        var counted = new AppliedGroupReads();
        var groupScope = scope.WithOuter(ResolverCounting(counted, binding, leftSources, scope.OuterTypeResolver));
        var siblingCandidates = new List<Reference>();
        using (EnterAppliedNullability(context, leftSources, joins))
        using (ParserScope.Enter(ref context.PartialScopeReferences, binding.References()))
        {
            _ = AcrossApplyBoundary(context, leftSources, () =>
            {
                ParseJoinGroup(context, groupScope, sources, joins, siblingCandidates);
                return true;
            });
        }
        var group = sources.GetRange(groupStart, sources.Count - groupStart);
        RejectSiblingReferences(siblingCandidates, group, groupScope.OuterTypeResolver);
        // An ON's own references bind only as the query compiles, so those its
        // join's sources don't answer are looked for here.
        var tables = group.TrueForAll(static source => source.BackingTable is not null && source.LateralPlan is null);
        var readsLeft = counted.Asked != counted.Passed || !tables;
        for (var j = joinIndex; j < joins.Count; j++)
        {
            var join = joins[j];
            join.AppliedTo = [.. join.AppliedTo ?? [], (leftStart, groupStart)];
            if (readsLeft || join.OnPredicate is not { } on)
                continue;
            var own = (Sources: join.ScopeEnd < 0 ? [.. group] : sources[join.ScopeStart..join.ScopeEnd].ToArray(), Missed: false);
            on.Walk(ref own, static (node, _, ref own) =>
            {
                own.Missed |= node is Reference { ReferencedName: var name } && TryResolveSourceColumn(own.Sources, name) is null;
                return !own.Missed;
            });
            readsLeft = own.Missed;
        }
        // Over tables alone, joined each to those before it, the group's chain
        // goes on from the left side's as it stands, and is planned as one.
        var chains = tables && kind == JoinKind.CrossApply && joins.FindIndex(joinIndex, static join => join.Kind is JoinKind.Right or JoinKind.Full || join.GroupCount > 1) < 0;
        joins.Insert(joinIndex, chains
            ? new JoinSpec(JoinKind.Cross, onPredicate: null)
            : new JoinSpec(kind, onPredicate: null) { GroupCount = group.Count, RunsPerLeftRow = readsLeft });
    }

    /// <summary>
    /// Parses a nested query body — a derived table or an <c>APPLY</c> right
    /// side — with <c>NEXT VALUE FOR</c> refused inside it (real's Msg 11719,
    /// see <see cref="ParserContext.NextValueForRejection"/>). The refusal is
    /// suppressed for an <c>UPDATE</c> / <c>DELETE</c>'s own <c>FROM</c>
    /// clause, which real exempts: probed 2026-08-05, an
    /// <c>UPDATE t SET … FROM (SELECT NEXT VALUE FOR s AS n) d</c> runs and
    /// draws its value where the same derived table under a <c>SELECT</c>,
    /// an <c>INSERT … SELECT</c> or a <c>MERGE … USING</c> is refused.
    /// </summary>
    private static Selection ParseNestedQueryRejectingNextValueFor(
        ParserContext context,
        QueryScope scope)
    {
        using var rejection = ParserScope.Save(ref context.NextValueForRejection);
        if (!context.AllowNextValueForInFromClause)
            context.RaiseNextValueForFloor(NextValueForScope.Nested);
        using var nesting = Expression.EnterNesting(context, Expression.DerivedTableNestingCost);
        using var derivedLevel = Expression.EnterExpressionLevels(context, 1);
        return Selection.Parse(context, scope);
    }

    /// <summary>
    /// <see cref="ParseSourceCollectingColumnReads"/> keeping what the source
    /// reads on it (<see cref="FromSource.OwnReads"/>) where no query
    /// expression is gathering its reads: a joined write's <c>FROM</c>.
    /// </summary>
    private static FromSource ParseSourceNotingReads(ParserContext context, QueryScope scope, List<FromSource> sourcesSoFar, List<Reference> siblingCandidates)
    {
        if (context.SecurableSink is not null)
            return ParseSourceCollectingColumnReads(context, scope, sourcesSoFar, siblingCandidates);
        using var securables = ParserScope.Enter(ref context.SecurableSink, []);
        using var columns = ParserScope.Enter(ref context.ReadColumnSink, []);
        return KeepingReads(context, ParseSourceCollectingColumnReads(context, scope, sourcesSoFar, siblingCandidates));
    }

    /// <summary><see cref="ParseSourceNotingReads"/> for an <c>APPLY</c>'s right side.</summary>
    private static FromSource ParseLateralSourceNotingReads(ParserContext context, QueryScope scope, FromSource[] leftSources)
    {
        if (context.SecurableSink is not null)
            return WithColumnNames(context, ParseLateralFromSource(context, scope, leftSources));
        using var securables = ParserScope.Enter(ref context.SecurableSink, []);
        using var columns = ParserScope.Enter(ref context.ReadColumnSink, []);
        return KeepingReads(context, WithColumnNames(context, ParseLateralFromSource(context, scope, leftSources)));
    }

    private static FromSource KeepingReads(ParserContext context, FromSource source)
    {
        // A refusal a query expression holds until its statement has parsed
        // has none to hold it here.
        if (context.PendingBindError is { } owed)
        {
            context.PendingBindError = null;
            throw owed;
        }
        if (context.SecurableSink is { Count: > 0 } securables)
            source.OwnReads = (securables, context.ReadColumnSink!);
        return source;
    }

    /// <summary>
    /// Parses one <b>non-APPLY</b> FROM source with its own column references
    /// collected into <paramref name="siblingCandidates"/>. Only a source
    /// carrying <em>arguments</em> — a table-valued function, <c>STRING_SPLIT</c>
    /// / <c>OPENJSON</c> / <c>GENERATE_SERIES</c>, a <c>VALUES</c> constructor —
    /// contributes anything: a plain table names no expression, and a derived
    /// table or view body suspends the sink while its own parse runs.
    /// <see cref="ParseLateralFromSource"/> deliberately doesn't collect —
    /// <c>APPLY</c> is exactly the form that grants laterality.
    /// </summary>
    private static FromSource ParseSourceCollectingColumnReads(
        ParserContext context,
        QueryScope scope,
        List<FromSource> sourcesSoFar,
        List<Reference> siblingCandidates)
    {
        var collectedBefore = siblingCandidates.Count;
        using var sink = ParserScope.Enter(ref context.FromSourceColumnSink, siblingCandidates);
        try
        {
            return ParseSingleFromSource(context, scope);
        }
        catch (SimulatedSqlException ex) when (ex.Number == InvalidColumnNameNumber)
        {
            // A generator types its arguments as it parses them, so a sibling
            // reference that an enclosing scope can't answer raises the plain
            // "invalid column name" from inside that parse — before the
            // whole-FROM check below can see the sibling set. Re-report it as
            // the Msg 4104 real gives when the offending name is qualified by
            // a source already written to the left of this one.
            RejectSiblingReferences(siblingCandidates.GetRange(collectedBefore, siblingCandidates.Count - collectedBefore),
                sourcesSoFar, scope.OuterTypeResolver);
            throw;
        }
    }

    /// <summary>Msg 207's number, so the generator-argument catch above reads as what it matches.</summary>
    private const int InvalidColumnNameNumber = 207;

    /// <summary>
    /// SQL Server binds a non-<c>APPLY</c> FROM source's arguments in a scope
    /// that holds none of the FROM's own sources — only <c>APPLY</c> makes the
    /// right side lateral — so a reference landing on a sibling can't bind.
    /// Probed against SQL Server 2025 (2026-08-05) across <c>STRING_SPLIT</c>,
    /// <c>OPENJSON</c>, an inline and a multi-statement TVF and a <c>VALUES</c>
    /// constructor, as a <c>JOIN</c> / <c>CROSS JOIN</c> / comma / <c>LEFT
    /// JOIN</c> right side and as the leftmost source naming a later sibling:
    /// every one is <b>Msg 4104</b>, class 16 state 1, naming the written
    /// multi-part identifier — while the <em>unqualified</em> spelling is
    /// <b>Msg 207</b> on the leaf, because the name simply resolves to nothing
    /// in that scope. The same source under <c>CROSS</c> / <c>OUTER APPLY</c>,
    /// and one reading an <em>enclosing</em> query's column, both answer.
    /// <para>
    /// Real follows the 4104 with the argument's own type complaint (Msg 8116,
    /// "void type", for <c>STRING_SPLIT</c>); the simulator raises the leading
    /// error alone, as it does for every multi-error statement response.
    /// </para>
    /// </summary>
    private static void RejectSiblingReferences(
        List<Reference> siblingCandidates,
        List<FromSource> sources,
        Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        foreach (var candidate in siblingCandidates)
        {
            var name = candidate.ReferencedName;
            if (name.ImmediateQualifier is not null)
            {
                // A qualifier naming one of this FROM's sources is out of
                // scope here whether or not the column exists, which is why
                // `t.nosuch` is 4104 rather than 207. An enclosing query's
                // source of that name answers instead: `FROM t s WHERE EXISTS
                // (SELECT 1 FROM STRING_SPLIT(s.v, ',') s)` (probed 2026-12-30
                // against SQL Server 2025).
                foreach (var source in sources)
                {
                    if (source.IsNamedBy(name) && !OuterScopeResolves(outerTypeResolver, name))
                        throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString());
                }

                continue;
            }

            // Unqualified: real reports the plain "invalid column name",
            // because the leaf resolves to nothing once the siblings are out
            // of scope. An enclosing scope that can answer it keeps it legal.
            if (!SomeSourceCarriesColumn(sources, name.Leaf) || OuterScopeResolves(outerTypeResolver, name))
                continue;

            throw SimulatedSqlException.InvalidColumnName(name);
        }
    }

    private static bool SomeSourceCarriesColumn(List<FromSource> sources, string leaf)
    {
        foreach (var source in sources)
        {
            for (var column = 0; column < source.ColumnNames.Length; column++)
            {
                if (source.IsColumn(column, leaf))
                    return true;
            }
        }
        return false;
    }

    private static bool OuterScopeResolves(Func<MultiPartName, SqlType>? outerTypeResolver, MultiPartName name)
    {
        if (outerTypeResolver is null)
            return false;
        try
        {
            _ = outerTypeResolver(name);
            return true;
        }
        catch (SimulatedSqlException)
        {
            return false;
        }
    }

    /// <summary>
    /// Parses the right side of <c>CROSS APPLY</c> / <c>OUTER APPLY</c>:
    /// <c>(SELECT ...) [AS alias]</c>. The inner SELECT is parsed with a
    /// chained outer-type resolver over <paramref name="leftSources"/> — its
    /// own chain's sources to its left, not an earlier comma-separated item's
    /// (Msg 4104, probed 2026-10-08 against SQL Server 2025) — so its body's
    /// references to the left side resolve at parse time, recorded for the
    /// clause's <see cref="PartialScopeBinding"/>. Unlike
    /// <see cref="ParseSingleFromSource"/>, the inner is left as a deferred
    /// <see cref="Selection"/> plan on the returned <see cref="FromSource"/>;
    /// the join driver re-executes it per outer row.
    /// </summary>
    private static FromSource ParseLateralFromSource(
        ParserContext context,
        QueryScope scope,
        FromSource[] leftSources)
    {
        var binding = context.FromBinding!;
        using var region = ParserScope.Enter(ref context.PartialScopeReferences, binding.References());

        // Peek next token. A parenthesized derived table `(SELECT ...)`
        // stays on the dedicated path so the chained outer-type resolver
        // can be wired into the inner Selection's parse. A leading Name
        // that resolves to a TVF parses with the left sources in scope;
        // any other name is a plain table or view.
        var checkpoint = context.SaveCheckpoint();
        var next = context.GetNextRequired();

        // OPENQUERY, OPENXML and the full-text rowsets are reserved keywords
        // (not Names), so none can ride the name-string dispatch below. None
        // correlates to the left APPLY sources — OPENQUERY's arguments are a
        // server identifier and a constant pass-through string, OPENXML's a
        // session document handle and its patterns, a CONTAINSTABLE's
        // condition a literal or variable — so route them straight back
        // through ParseSingleFromSource.
        if (next is ReservedKeyword { Keyword: Keyword.OpenQuery or Keyword.OpenXml or Keyword.OpenRowSet or Keyword.OpenDataSource or Keyword.ContainsTable or Keyword.FreeTextTable })
        {
            context.RestoreCheckpoint(checkpoint);
            return ParseSingleFromSource(context, scope);
        }

        // `CROSS APPLY @x.nodes('…')` shreds a variable, which needs no left scope.
        if (next is AtPrefixedString && IsXmlNodesCallAhead(context))
            return ParseXmlNodesSource(context, []);

        // `CROSS APPLY ::fn_virtualfilestats(…)` takes the legacy prefix as
        // the FROM clause does.
        if (next is Operator { Character: ':' })
        {
            var chainedResolverForPrefix = binding.ResolverOver(leftSources, scope.OuterTypeResolver);
            context.RestoreCheckpoint(checkpoint);
            return AcrossApplyBoundary(context, leftSources, () => ParseSingleFromSource(context, scope.WithOuter(chainedResolverForPrefix)));
        }

        if (next is Name nextName)
        {
            // An argument reading the left side's masked column masks the
            // function's columns.
            var argumentOuterMask = context.OuterMaskResolver;
            using var argumentMask = ParserScope.Save(ref context.OuterMaskResolver);
            if (context.Batch.Connection.Simulation.TracksColumnReads)
                context.OuterMaskResolver = name => ScopedColumnMask(leftSources, name, argumentOuterMask);
            // The right-side source's column references can correlate to the
            // left sources of the APPLY — wire the chained resolver up front
            // so OPENJSON / STRING_SPLIT / user TVF parse-time GetSqlType
            // calls reach them.
            var chainedResolverForName = binding.ResolverOver(leftSources, scope.OuterTypeResolver);

            // Built-in rowset functions (OPENJSON, STRING_SPLIT,
            // GENERATE_SERIES) share the same APPLY-friendly shape as user-
            // defined inline TVFs — route them back through
            // ParseSingleFromSource. Case-insensitive match to mirror real
            // SQL Server's grammar.
            if (string.Equals(nextName.Value, "OPENJSON", StringComparison.OrdinalIgnoreCase)
                || string.Equals(nextName.Value, "STRING_SPLIT", StringComparison.OrdinalIgnoreCase)
                || string.Equals(nextName.Value, "GENERATE_SERIES", StringComparison.OrdinalIgnoreCase)
                || IsChangeTableName(nextName.Value)
                || IsGenerateChunksName(nextName.Value, context)
                || IsRegexpRowsetName(nextName.Value, context))
            {
                context.RestoreCheckpoint(checkpoint);
                return AcrossApplyBoundary(context, leftSources, () => ParseSingleFromSource(context, scope.WithOuter(chainedResolverForName)));
            }

            // Peek the resolved object name to decide between TVF route
            // and reject-as-syntax-error.
            var afterNameCheckpoint = context.SaveCheckpoint();
            var resolvedName = BatchContext.ParseObjectName(context);

            // xmlexpr.nodes('xquery') rowset source: the parsed object name's
            // leaf is the `nodes` method with a `(` following (ParseObjectName
            // leaves the cursor on the last segment, so peek one token past it).
            // The xml target — which may correlate to the left APPLY sources —
            // is re-parsed as an expression and the matched nodes drive a
            // lateral plan.
            if (resolvedName.Leaf.Equals("nodes", StringComparison.Ordinal))
            {
                var afterNodesLeaf = context.SaveCheckpoint();
                var followedByParen = context.MoveNext() && context.Token is Operator { Character: '(' };
                context.RestoreCheckpoint(afterNodesLeaf);
                if (followedByParen)
                {
                    context.RestoreCheckpoint(afterNameCheckpoint);
                    return ParseXmlNodesSource(context, leftSources, chainedResolverForName);
                }
            }

            var resolvedIsTvf = IsSysRowsetFunction(resolvedName)
                || context.Batch.TryResolveTableValuedFunction(resolvedName, out _)
                || (context.Batch.TryResolveCatalogView(resolvedName, out var resolvedCatalogView, out _)
                    && resolvedCatalogView.Name.StartsWith("fn_", StringComparison.OrdinalIgnoreCase));
            // A '(' after the name marks a function-call shape (TVF invocation).
            // ParseObjectName leaves the cursor on the leaf; peek one past it.
            var isFunctionCallShape = context.MoveNext() && context.Token is Operator { Character: '(' };
            context.RestoreCheckpoint(checkpoint);
            if (resolvedIsTvf)
            {
                return AcrossApplyBoundary(context, leftSources, () => ParseSingleFromSource(context, scope.WithOuter(chainedResolverForName)));
            }
            // A function-call shape that didn't resolve to a known TVF is a
            // deferred name-resolution error (Msg 208), not a syntax error:
            // real SQL Server binds the TVF name lazily, so an un-taken IF
            // branch naming an unknown function compiles and is discarded.
            // A scalar function named as a rowset is an object the reference
            // can't use, state 224 (probed 2026-10-04 against SQL Server 2025).
            if (isFunctionCallShape && context.Batch.TryResolveFunction(resolvedName, out var applied) && applied is ScalarFunction)
                throw SimulatedSqlException.InvalidObjectName(resolvedName, state: 224);
            if (isFunctionCallShape && context.Batch.IsSkipping)
            {
                InlinedScalarCalls.NoteMissingObject(context.Batch, resolvedName, context.Token?.LineNumber ?? 0);
                // The compile pass carries on past the missing function so a
                // syntax error later in the statement outranks its Msg 208,
                // as it does for a missing table (probed 2026-09-29).
                context.RestoreCheckpoint(afterNameCheckpoint);
                _ = BatchContext.ParseObjectName(context);
                context.MoveNextRequired();
                SkipBalancedParens(context);
                context.Batch.CurrentStatement.BindsDeferredSource = true;
                var placeholderAlias = ConsumeOptionalAlias(context);
                return FromSource.DeferredPlaceholder(placeholderAlias ?? resolvedName.Leaf);
            }
            if (isFunctionCallShape)
                throw SimulatedSqlException.InvalidObjectName(resolvedName);
            // A table or view after APPLY reads as a cross / outer join with
            // nothing to correlate (probed 2026-10-02 against SQL Server 2025:
            // `CROSS APPLY t`, `OUTER APPLY dbo.t AS x`; EF Core emits the
            // latter for a nested SelectMany).
            return ParseSingleFromSource(context, scope);
        }
        if (next is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var afterApplyParen = context.GetNextRequired();

        var chainedResolver = binding.ResolverOver(leftSources, scope.OuterTypeResolver);

        // CROSS / OUTER APPLY (VALUES (…), (…)) alias(cols): the table value
        // constructor's rows can reference the left APPLY sources — the SSMS
        // dm_os_host_info server-properties shape. The chained resolver wires
        // that correlation in at parse and (via ForValuesConstructor) runtime.
        if (afterApplyParen is ReservedKeyword { Keyword: Keyword.Values })
        {
            // A cell reading the left side's masked column masks the column it feeds.
            var valuesOuterMask = context.OuterMaskResolver;
            using var outerMask = ParserScope.Save(ref context.OuterMaskResolver);
            if (context.Batch.Connection.Simulation.TracksColumnReads)
                context.OuterMaskResolver = name => ScopedColumnMask(leftSources, name, valuesOuterMask);
            return AcrossApplyBoundary(context, leftSources, () => ParseValuesDerivedTable(context, chainedResolver));
        }

        if (afterApplyParen is not (ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' }))
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // The body projects the left side's masked columns as its own.
        var savedOuterMask = context.OuterMaskResolver;
        Selection lateralPlan;
        using (ParserScope.Save(ref context.OuterMaskResolver))
        using (ParserScope.Enter(ref context.CarriesDeferredReads, !context.BrowseFlattenFrom && context.MayCarryDeferredReads))
        using (ParserScope.Enter(ref context.InParenthesizedBranch, false))
        {
            if (context.Batch.Connection.Simulation.TracksColumnReads)
                context.OuterMaskResolver = name => ScopedColumnMask(leftSources, name, savedOuterMask);
            lateralPlan = AcrossApplyBoundary(context, leftSources, () => ParseNestedQueryRejectingNextValueFor(context, QueryScope.Nested(QueryPosition.Derived, chainedResolver)));
        }

        // Msg 1033, as for any derived table (probed 2026-10-21 against SQL
        // Server 2025: `CROSS APPLY (SELECT … ORDER BY id) x`).
        if (lateralPlan.HasOrderBy && !lateralPlan.HasTopOrOffsetOrFetch)
            throw SimulatedSqlException.OrderByInvalidInCte();

        var schema = lateralPlan.Schema;
        var lateralHidden = lateralPlan.TrailingHiddenColumnCount;
        var lateralColumns = new HeapColumn[schema.Length];
        for (var ci = 0; ci < lateralColumns.Length; ci++)
            lateralColumns[ci] = new HeapColumn(string.Empty, schema[ci], maxLength: null, nullable: lateralPlan.ColumnNullability?[ci] ?? true, isHidden: ci >= lateralColumns.Length - lateralHidden) { AliasType = lateralPlan.ColumnAliasTypes?[ci], IdentitySource = lateralPlan.ColumnIdentitySources?[ci], DerivedMask = lateralPlan.ColumnMasks?[ci], XmlSchemaCollection = lateralPlan.ColumnXmlTypings?[ci].Collection, XmlDocument = lateralPlan.ColumnXmlTypings?[ci].Document ?? false };

        var alias = ConsumeOptionalAlias(context);
        var columnNames = ResolveDerivedTableColumnNames(context, lateralPlan.ColumnNames[..^lateralHidden], alias);
        if (lateralHidden > 0)
            columnNames = [.. columnNames, .. Enumerable.Range(columnNames.Length, lateralHidden).Select(lateralPlan.TrailingHiddenName)];

        return new FromSource(
            qualifier: alias,
            columnNames: columnNames,
            columns: lateralColumns,
            storedSchema: lateralColumns,
            storageOrdinals: null,
            lobStore: null,
            rows: [],
            lateralPlan: lateralPlan,
            lateralIsQueryBody: true,
            derivedTable: alias is null ? null : new DerivedTableBinding(lateralPlan, alias, columnNames, context.CurrentDatabase, correlated: true));
    }

    /// <summary>
    /// Parses an <c>APPLY</c>'s right side through <paramref name="parse"/>
    /// with an <see cref="ApplyAggregateBoundary"/> as its enclosing
    /// collector: an aggregate moving out of the right side stops there when
    /// it reads <paramref name="leftSources"/> (Msg 4101) and otherwise goes on
    /// to the query holding the <c>APPLY</c>. One a function argument registers
    /// directly makes the same move once the parse is done.
    /// </summary>
    private static T AcrossApplyBoundary<T>(ParserContext context, FromSource[] leftSources, Func<T> parse)
    {
        var boundary = new ApplyAggregateBoundary(leftSources, context.AggregateCollector);
        T parsed;
        // The left side encloses the right for what correlates to it — a
        // `.nodes()` column the right side may read only through a method.
        context.EnclosingScopes.Add(leftSources);
        var pushedApplyLeft = context.ApplyLeftScopes.Add(leftSources);
        try
        {
            using (ParserScope.Enter(ref context.AggregateCollector, boundary))
            {
                parsed = parse();
            }
        }
        finally
        {
            context.EnclosingScopes.RemoveAt(context.EnclosingScopes.Count - 1);
            if (pushedApplyLeft)
                _ = context.ApplyLeftScopes.Remove(leftSources);
        }
        foreach (var aggregate in boundary)
        {
            if (!MoveToEnclosingQuery(context.Batch, aggregate, boundary))
                throw new NotSupportedException("An aggregate in an APPLY's function argument, with no enclosing query collecting aggregates, isn't modeled.");
        }
        return parsed;
    }

    /// <summary>
    /// Records a real table / view / TVF read on the active securable sink for
    /// the execution-time SELECT permission check, and hands back the
    /// <see cref="Schemas.Synonym"/> the reference was written as (null for a
    /// direct one) so the caller can stamp it on the built
    /// <see cref="FromSource"/>. A synonym is recorded as the securable in place
    /// of the object behind it — real checks the synonym and never the base.
    /// Skips temp tables (<c>#foo</c>) — those aren't permission-checked — and
    /// records nothing when no sink is active (a module body, or a context that
    /// isn't tracking reads); the synonym is resolved either way, since the
    /// joined UPDATE / DELETE paths read it off the source without a sink.
    /// </summary>
    internal static Schemas.Synonym? RecordSecurableRead(ParserContext context, Schemas.SchemaObject obj, MultiPartName name, Selection? moduleBody = null)
    {
        var synonym = context.Batch.TryResolveSynonym(name, out var resolved) ? resolved : null;
        context.PartitionedWriteReads?.Add(obj);
        if (context.SecurableSink is { } sink && !name.Leaf.StartsWith('#'))
        {
            var securable = (Schemas.SchemaObject?)synonym ?? obj;
            var database = context.Batch.DatabaseFor(securable);
            // An unqualified name reports the schema it resolved into — the
            // principal's default one, not necessarily dbo.
            var schemaName = name.Count >= 2 && !name.SchemaOmitted ? name.ImmediateQualifier! : SchemaNameOf(database, securable.SchemaId);
            sink.Add(new ReferencedSecurable(database, securable, schemaName, module: moduleBody is null ? null : obj as Schemas.View, moduleBody: moduleBody));
        }
        return synonym;
    }

    /// <summary>The name of <paramref name="database"/>'s schema <paramref name="schemaId"/>.</summary>
    private static string SchemaNameOf(Database database, int schemaId)
    {
        if (schemaId != Database.DboSchemaId)
        {
            foreach (var (_, schema) in database.Schemas)
            {
                if (schema.SchemaId == schemaId)
                    return schema.Name;
            }
        }
        return Database.DefaultSchemaName;
    }

    /// <summary>
    /// Folds a separately-parsed plan's securable and read-column lists into the
    /// active sinks, so the reads of a body that owns its own lists — a CTE, the
    /// only such source — are checked as part of the referencing statement.
    /// A column set that is already empty, or that merges with an empty one,
    /// stays empty: that is the <c>COUNT(*)</c> shape, which requires SELECT on
    /// every column and so absorbs any narrower set.
    /// </summary>
    internal static void FoldSecurables(ParserContext context, Selection plan)
    {
        if (context.SecurableSink is not { } sink || plan.ReferencedSecurables is not { } securables)
            return;
        sink.AddRange(securables);
        if (context.ReadColumnSink is not { } columnSink || plan.ReadColumnsByObject is not { } readColumns)
            return;
        foreach (var (objectId, target) in readColumns)
        {
            if (!columnSink.TryGetValue(objectId, out var existing))
            {
                columnSink[objectId] = target;
            }
            else if (existing.Ordinals.Count != 0)
            {
                if (target.Ordinals.Count == 0)
                    existing.Ordinals.Clear();
                else
                    existing.Ordinals.UnionWith(target.Ordinals);
            }
        }
    }

    /// <summary>
    /// Parses one FROM source (see <see cref="ParseSingleFromSourceCore"/>)
    /// and applies any trailing <c>PIVOT</c> / <c>UNPIVOT</c> table operator.
    /// The postfix wrapper lives here so both the leftmost source and every
    /// join-right source pick up PIVOT / UNPIVOT without changing their call
    /// sites; the cursor-after-source contract is preserved either way (a
    /// PIVOT / UNPIVOT clause consumes through its own alias and stops at the
    /// next lookahead token).
    /// </summary>
    private static FromSource ParseSingleFromSource(ParserContext context, QueryScope scope)
    {
        var source = WithColumnNames(context, ParseSingleFromSourceCore(context, scope));
        if (source.LateralPlan is { } derivedQuery && scope.Position == QueryPosition.Statement)
            EncryptionDeduction.NoteDerivedSource(context.Batch, source.Qualifier, source.ColumnNames, derivedQuery);
        if (source.BackingTable is { } readTable && context.Batch.Connection.Simulation.DeclaresSecurityPolicies)
            RowSecurity.BindAtCompile(context.Batch, readTable);
        // FOR SYSTEM_TIME belongs straight after a table's or view's name, so
        // one past an alias or hints — or after any other source — is a syntax
        // error at FOR (probed 2026-10-04 against SQL Server 2025).
        if (context.Token is ReservedKeyword { Keyword: Keyword.For } forKeyword)
        {
            var atFor = context.SaveCheckpoint();
            var followsSystemTime = context.GetNextOptional() is UnquotedString { ContextualKeyword: ContextualKeyword.System_Time };
            context.RestoreCheckpoint(atFor);
            if (followsSystemTime)
                throw SimulatedSqlException.SyntaxErrorNearText(forKeyword.Source.ToString());
        }
        return ApplyOptionalPivotUnpivot(context, source, scope.OuterTypeResolver);
    }

    /// <summary>
    /// <paramref name="source"/> with its columns' names under the collation
    /// that decides them (<see cref="FromSource.Named"/>): the database of a
    /// function, none for a system view's or function's, which tell
    /// no case apart, and for a query's own or a rowset function's the
    /// database the query is written in (probed 2026-12-28 against SQL Server
    /// 2025).
    /// </summary>
    private static FromSource WithColumnNames(ParserContext context, FromSource source) => source.Named(
        source.BackingCatalogView is not null || source.IsSystemRowset ? null
        : (source.CalledFunction?.Schema.Database ?? context.CurrentDatabase).Naming);

    /// <summary>
    /// Parses one FROM source: a table name (with optional alias) or a
    /// derived-table <c>(SELECT ...)</c> (with optional alias). On entry
    /// the cursor is on the FROM or JOIN keyword (caller advances past it
    /// internally via <see cref="ParserContext.GetNextRequired"/>); on
    /// return, the cursor is at the first un-consumed token after the
    /// source — typically WHERE / ORDER / a JOIN keyword / ON / etc.
    /// </summary>
    /// <remarks>
    /// Every level of nested derived tables holds this frame and
    /// <see cref="ParseParenthesizedSource"/>'s while the next level parses, so
    /// each source kind parses in a method of its own, and a derived table's
    /// body binds as a source in yet another (<see cref="DerivedTableSource"/>)
    /// once its parse returns: one method holding every kind's locals made
    /// each level several times as deep.
    /// </remarks>
    private static FromSource ParseSingleFromSourceCore(ParserContext context, QueryScope scope)
    {
        var token = context.GetNextRequired();
        return token is Operator { Character: '(' }
            ? ParseParenthesizedSource(context, scope)
            : ParseUnparenthesizedSource(context, scope, token);
    }

    /// <summary>
    /// Parses a FROM source that doesn't open with a parenthesis — a table,
    /// view, CTE, table variable, rowset function or catalog view — whose
    /// first token, <paramref name="token"/>, the cursor is on.
    /// </summary>
    private static FromSource ParseUnparenthesizedSource(ParserContext context, QueryScope scope, Token token)
    {
        // A nested DML source feeding a linked server's table is refused
        // before its own grammar is judged.
        if (token is ReservedKeyword { Keyword: Keyword.Insert or Keyword.Update or Keyword.Delete or Keyword.Merge }
            && context.Batch.CurrentStatement.RemoteWrite is not null)
        {
            throw SimulatedSqlException.RemoteDmlTargetWithOutput();
        }
        // Every source but a derived table or VALUES — a table, view, CTE,
        // table variable, rowset function or catalog view — opens the
        // statement's transaction; a derived table opens it only through a
        // source of its own.
        context.Batch.CurrentStatement.MarkOpensTransaction();
        if (token is Operator { Character: ':' })
            token = ParseLegacyFunctionPrefix(context);
        switch (token)
        {
            // A leading `.` opens a name whose db/schema positions are omitted
            // (`.[sys].[all_columns]`, `..t`) — SqlClient 7.x's SqlBulkCopy
            // metadata query reads `FROM .[sys].[all_columns]`. It routes
            // through the ordinary table path (ParseObjectName drops the empty
            // leading segments); the 1-part built-in rowset functions below
            // never carry a leading dot, so they stay gated on a Name token.
            case Name:
            case Operator { Character: '.' }:
                if (token is not Name tableName)
                    goto AfterBuiltInRowsetDispatch;

                // Built-in rowset-function dispatch wins over CTE / table
                // lookup. Case-insensitive match on the function name; each
                // parser enforces its trailing `(`. SQL Server reserves these
                // names as built-in rowset functions, so unconditional name-
                // dispatch matches real-server behavior — a CTE / table with
                // one of these names would already conflict on a real server.
                // None can carry a schema qualifier (a 2-part `dbo.OPENJSON`
                // wouldn't match a single Name token), matching real SQL
                // Server's grammar, so dispatch fires before ParseObjectName
                // / cursor advance.
                if (string.Equals(tableName.Value, "OPENJSON", StringComparison.OrdinalIgnoreCase))
                    return BuiltInRowsetSource(context, InArgumentScope(context, scope, () => ParseOpenJson(context, scope.OuterTypeResolver)), writtenName: null, qualified: false, constructsColumns: true);

                if (string.Equals(tableName.Value, "STRING_SPLIT", StringComparison.OrdinalIgnoreCase))
                    return BuiltInRowsetSource(context, InArgumentScope(context, scope, () => ParseStringSplit(context, scope.OuterTypeResolver)), tableName.Value, qualified: false, constructsColumns: true);

                // GENERATE_SERIES: single-column (`value`) plan, SQL Server 2022+.
                if (string.Equals(tableName.Value, "GENERATE_SERIES", StringComparison.OrdinalIgnoreCase))
                    return BuiltInRowsetSource(context, InArgumentScope(context, scope, () => ParseGenerateSeries(context, scope.OuterTypeResolver)), tableName.Value, qualified: false, constructsColumns: true);

                if (IsGenerateChunksName(tableName.Value, context))
                    return BuiltInRowsetSource(context, InArgumentScope(context, scope, () => ParseGenerateChunks(context, scope.OuterTypeResolver)), writtenName: null, qualified: false, constructsColumns: true);

                if (IsChangeTableName(tableName.Value))
                    return InArgumentScope(context, scope, () => ParseChangeTableSource(context, scope));

                // The two REGEXP rowset members ship only at compatibility
                // level 170; below it the name falls through to the ordinary
                // object-name path, which raises the Msg 208 real raises.
                if (IsRegexpRowsetName(tableName.Value, context))
                {
                    return BuiltInRowsetSource(context, InArgumentScope(context, scope, () => string.Equals(tableName.Value, "REGEXP_MATCHES", StringComparison.OrdinalIgnoreCase)
                        ? ParseRegexpMatches(context, scope.OuterTypeResolver)
                        : ParseRegexpSplitToTable(context, scope.OuterTypeResolver)), tableName.Value, qualified: false, constructsColumns: true);
                }

                // fn_listextendedproperty: 7-arg system TVF projecting the
                // (objtype, objname, name, value) tuples for extended
                // properties matching the filter.
                if (string.Equals(tableName.Value, "fn_listextendedproperty", StringComparison.OrdinalIgnoreCase))
                    return BuiltInRowsetSource(context, ParseListExtendedProperty(context), tableName.Value, qualified: false);

                // Multi-part name parse: advances the cursor past the last
                // dotted segment, leaving Token on the first non-name token
                // (alias / AS / WHERE / JOIN / etc.). CTE binding only fires
                // for a single-segment leaf (CTE names can't be schema-
                // qualified — they're aliases, not real tables).
            AfterBuiltInRowsetDispatch:
                var beforeObjectName = context.SaveCheckpoint();
                var objectNameLine = context.Token is { } objectNameToken ? context.LineOf(objectNameToken) : 0;
                var objectName = BatchContext.ParseObjectName(context);
                objectName = BatchContext.TemporaryTableName(context, objectName, readsOrWrites: true);
                if (objectName.Count == 4)
                {
                    // A table-valued function's name stays a remote call's,
                    // refused below, whichever server it names.
                    var afterName = context.SaveCheckpoint();
                    if (!context.MoveNext() || context.Token is not Operator { Character: '(' })
                        objectName = context.Batch.WithoutLocalServer(objectName);
                    context.RestoreCheckpoint(afterName);
                }

                // `FROM t.x.nodes('…') n(c)` in a subquery shreds a column of
                // an enclosing query, as an APPLY's right side shreds one of
                // its left side (probed 2026-10-02 against SQL Server 2025).
                if (objectName.Count > 1 && objectName.Leaf.Equals("nodes", StringComparison.Ordinal))
                {
                    var afterNodesLeaf = context.SaveCheckpoint();
                    var followedByParen = context.MoveNext() && context.Token is Operator { Character: '(' };
                    context.RestoreCheckpoint(afterNodesLeaf);
                    if (followedByParen)
                    {
                        context.RestoreCheckpoint(beforeObjectName);
                        return ParseXmlNodesSource(context, [], scope.OuterTypeResolver);
                    }
                }

                // A synonym over a four-part name reads the linked server's
                // table under the synonym's name (probed 2026-10-05 against
                // SQL Server 2025).
                string? linkedSynonymName = null;
                if (objectName.Count < 4 && context.Batch.TryResolveSynonym(objectName, out var linkedSynonym) && context.Batch.WithoutLocalServer(linkedSynonym.BaseObject) is { Count: 4 } linkedName)
                {
                    linkedSynonymName = objectName.Leaf;
                    objectName = linkedName;
                }

                // fn_virtualfilestats: a 2-arg system TVF invoked bare or
                // `sys.`-qualified. Handled after ParseObjectName (unlike the
                // 1-part rowset functions above) precisely because it accepts
                // the `sys.` schema qualifier, so the 2-part name must be
                // parsed first. Wins over catalog-view / table lookup.
                if (BuiltInToken.Equals(objectName.Leaf, "fn_virtualfilestats")
                    && (objectName.Count == 1
                        || (objectName.Count == 2 && BuiltInToken.Equals(objectName.ImmediateQualifier, "sys"))))
                {
                    return BuiltInRowsetSource(context, ParseVirtualFileStats(context, objectName.ToString()), objectName.Leaf, qualified: objectName.Count > 1);
                }

                // The two permission functions take the same bare or `sys.`
                // forms.
                if (objectName.Count == 1 || (objectName.Count == 2 && BuiltInToken.Equals(objectName.ImmediateQualifier, "sys")))
                {
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_builtin_permissions"))
                        return BuiltInRowsetSource(context, ParseBuiltinPermissions(context, objectName.Leaf), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_my_permissions"))
                        return BuiltInRowsetSource(context, ParseMyPermissions(context, objectName.Leaf), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_validate_plan_guide"))
                        return BuiltInRowsetSource(context, ParseValidatePlanGuide(context, objectName.ToString()), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_trace_gettable"))
                        return BuiltInRowsetSource(context, ParseTraceGetTable(context, "sys.fn_trace_gettable"), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_trace_getinfo"))
                        return BuiltInRowsetSource(context, ParseTraceGetInfo(context, "sys.fn_trace_getinfo"), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_trace_geteventinfo"))
                        return BuiltInRowsetSource(context, ParseTraceGetEventInfo(context, "sys.fn_trace_geteventinfo"), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_trace_getfilterinfo"))
                        return BuiltInRowsetSource(context, ParseTraceGetFilterInfo(context, "sys.fn_trace_getfilterinfo"), objectName.Leaf, qualified: objectName.Count > 1);
                }

                // The dependency DMVs, the describe DMV, dm_exec_sql_text,
                // dm_exec_input_buffer, dm_exec_cursors and
                // dm_io_virtual_file_stats are system TVFs, `sys.`-qualified like
                // fn_virtualfilestats and dispatched on the same terms.
                // A three-part name runs the function in the named database,
                // its arguments still evaluating in the session's (probed
                // 2026-10-16 against SQL Server 2025: from master,
                // db.sys.dm_db_stats_properties(OBJECT_ID('dbo.t'), 1) finds
                // nothing and OBJECT_ID('db.dbo.t') finds the statistic).
                Database? sysRowsetDatabase = null;
                if (IsSysRowsetFunction(objectName) && !BatchContext.IsSystemSpelling(context.CurrentDatabase, objectName))
                    throw SimulatedSqlException.InvalidObjectName(objectName);
                if (IsSysRowsetFunction(objectName) && objectName.Count == 3
                    && context.Batch.Connection.Simulation.Databases.TryGetValue(objectName[0], out var namedDatabase))
                {
                    sysRowsetDatabase = namedDatabase;
                }
                if ((objectName.Count == 2 || sysRowsetDatabase is not null) && BuiltInToken.Equals(objectName.ImmediateQualifier, "sys"))
                {
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_listextendedproperty"))
                        return BuiltInRowsetSource(context, InDatabase(ParseListExtendedProperty(context), sysRowsetDatabase), objectName.Leaf, qualified: true);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_sql_referencing_entities"))
                        return BuiltInRowsetSource(context, InDatabase(ParseSqlReferencingEntities(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_sql_referenced_entities"))
                        return BuiltInRowsetSource(context, InDatabase(ParseSqlReferencedEntities(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_describe_first_result_set"))
                        return BuiltInRowsetSource(context, InDatabase(ParseDescribeFirstResultSet(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_describe_first_result_set_for_object"))
                        return BuiltInRowsetSource(context, InDatabase(ParseDescribeFirstResultSetForObject(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_sql_text"))
                        return BuiltInRowsetSource(context, InDatabase(ParseSqlText(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_plan_attributes"))
                        return BuiltInRowsetSource(context, InDatabase(ParsePlanAttributes(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_query_plan"))
                        return BuiltInRowsetSource(context, InDatabase(ParseQueryPlan(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_text_query_plan"))
                        return BuiltInRowsetSource(context, InDatabase(ParseTextQueryPlan(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_query_statistics_xml"))
                        return BuiltInRowsetSource(context, InDatabase(ParseQueryStatisticsXml(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_input_buffer"))
                        return BuiltInRowsetSource(context, InDatabase(ParseInputBuffer(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_exec_cursors"))
                        return BuiltInRowsetSource(context, InDatabase(ParseExecCursors(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_fts_parser"))
                        return BuiltInRowsetSource(context, InDatabase(ParseFtsParser(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_io_virtual_file_stats"))
                        return BuiltInRowsetSource(context, InDatabase(ParseVirtualFileStatsDmv(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_db_log_info"))
                        return BuiltInRowsetSource(context, InDatabase(ParseLogInfoDmv(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_db_log_stats"))
                        return BuiltInRowsetSource(context, InDatabase(ParseLogStatsDmv(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_os_file_exists"))
                        return BuiltInRowsetSource(context, ParseSystemTvf(context, objectName.ToString(), sysRowsetDatabase, 1, Simulation.FileExistsColumns, static (batch, args) => Simulation.FileExistsRows(batch, args[0])), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "dm_os_volume_stats"))
                        return BuiltInRowsetSource(context, InDatabase(ParseVolumeStatsDmv(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_get_audit_file") || BuiltInToken.Equals(objectName.Leaf, "fn_get_audit_file_v2"))
                        return BuiltInRowsetSource(context, InDatabase(ParseAuditFile(context, objectName.ToString(), v2: objectName.Leaf.Length > "fn_get_audit_file".Length), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (BuiltInToken.Equals(objectName.Leaf, "fn_xe_file_target_read_file"))
                        return BuiltInRowsetSource(context, InDatabase(ParseXeFileTargetReadFile(context, objectName.ToString()), sysRowsetDatabase), objectName.Leaf, qualified: objectName.Count > 1);
                    if (ParseIndexDmv(context, objectName.Leaf, objectName.ToString(), sysRowsetDatabase) is { } indexDmv)
                        return BuiltInRowsetSource(context, indexDmv, objectName.Leaf, qualified: objectName.Count > 1);
                    if (ParseFullTextKeywordDmv(context, objectName.Leaf, objectName.ToString(), sysRowsetDatabase) is { } keywordDmv)
                        return BuiltInRowsetSource(context, keywordDmv, objectName.Leaf, qualified: objectName.Count > 1);
                }

                // Linked-server fork: four-part `server.db.schema.t` routes
                // to the matching <see cref="LinkedServer"/>'s remote
                // <see cref="HeapTable"/>. The lateral plan opens a fresh
                // remote connection at execute time and issues
                // `SELECT * FROM [db].[schema].[t]` through the remote's
                // full pipeline. An unknown leading segment falls through
                // to the standard Msg 208 path (this branch returns false
                // only when the remote table isn't found; the 4-part-name
                // case never falls through to CTE / view / TVF / heap
                // lookups since those are 1- to 3-part forms).
                if (objectName.Count == 4)
                {
                    // A four-part name called as a function is refused
                    // outright (probed 2026-10-05 against SQL Server 2025).
                    var callCheckpoint = context.SaveCheckpoint();
                    var called = context.MoveNext() && context.Token is Operator { Character: '(' };
                    context.RestoreCheckpoint(callCheckpoint);
                    if (called)
                        throw SimulatedSqlException.RemoteTableValuedFunctionCall();
                    context.Batch.BeginImplicitTransaction();

                    // The alias an UPDATE or DELETE named as its target makes
                    // this source the linked server's stand-in for the write.
                    if (context.Batch.CurrentStatement.RemoteWriteAlias is { } targetAlias)
                    {
                        var aliasCheckpoint = context.SaveCheckpoint();
                        var writtenAlias = ConsumeOptionalAlias(context);
                        context.RestoreCheckpoint(aliasCheckpoint);
                        if (writtenAlias is not null && context.CurrentDatabase.Collation.Equals(writtenAlias, targetAlias)
                            && RemoteWrite.ForTarget(context.Batch, objectName, context.Batch.CurrentStatement.RemoteWriteAliasKind) is { } remoteTarget)
                        {
                            return RemoteTargetSource(context, remoteTarget, ConsumeOptionalAlias(context), objectName.ToString());
                        }
                    }

                    if (!context.Batch.TryResolveLinkedServerTable(objectName, out var linkedServer, out var remoteName, out var remoteColumns, out var remoteDbName, out var remoteSchemaName))
                    {
                        if (TryRemoteCatalogViewSource(context, objectName) is { } catalogSource)
                        {
                            context.RemoteSourcesParsed++;
                            return catalogSource;
                        }
                        // Real checks the server's metadata compiling the
                        // batch, so a branch the batch never takes raises it.
                        // The provider lists a synonym as an object without
                        // columns (probed 2026-10-06 against SQL Server 2025).
                        var unresolvedServer = RemoteWrite.ResolveServer(context.Batch, objectName[0]);
                        if (RemoteWrite.NamesRemoteSynonym(unresolvedServer, objectName))
                            throw SimulatedSqlException.RemoteObjectHasNoColumns(unresolvedServer, RemoteWrite.QuotedName(objectName));
                        throw SimulatedSqlException.RemoteTableNotFound(unresolvedServer, RemoteWrite.QuotedName(objectName), objectName[0]);
                    }
                    _ = RemoteWrite.ResolveServer(context.Batch, objectName[0]);
                    if (!context.Batch.IsSkipping && context.Connection.CurrentTransaction is { IsDistributed: true })
                        RemoteWrite.RequireNoTransaction(context.Batch, linkedServer);
                    RemoteWrite.RequireResumableTransaction(context.Batch, linkedServer);
                    var linkedColumnNames = new string[remoteColumns.Length];
                    for (var ci = 0; ci < linkedColumnNames.Length; ci++)
                        linkedColumnNames[ci] = remoteColumns[ci].Name;
                    var linkedAlias = ConsumeOptionalAlias(context);
                    context.RemoteSourcesParsed++;
                    _ = ParseOptionalTableHints(context);
                    var remoteDatabase = linkedServer.Target.Databases.GetValueOrDefault(remoteDbName);
                    return new FromSource(
                        qualifier: linkedAlias ?? linkedSynonymName ?? remoteName,
                        columnNames: linkedColumnNames,
                        columns: remoteColumns,
                        storedSchema: remoteColumns,
                        storageOrdinals: null,
                        lobStore: null,
                        rows: [],
                        lateralPlan: Selection.ForLinkedServer(linkedServer, remoteDbName, remoteSchemaName, remoteName, remoteColumns))
                    {
                        ColumnNaming = remoteDatabase?.Naming,
                        RemoteTable = remoteDatabase is not null
                            && remoteDatabase.Schemas.TryGetValue(remoteSchemaName, out var remoteSchema)
                            && remoteSchema.HeapTables.TryGetValue(remoteName, out var remoteTable)
                                ? (linkedServer, remoteTable)
                                : null,
                    };
                }

                if (objectName.Count == 1
                    && context.CteBindings is { } cteBindings
                    && cteBindings.TryGetValue(objectName.Leaf, out var cteBinding))
                {
                    // Recursive-part self-reference: the body parser has
                    // captured the anchor's schema and toggled
                    // IsRecursivePartParse. The FromSource pulls rows from
                    // the binding's per-iteration rowset slot, which the
                    // recursive Selection rebinds between iterations.
                    if (cteBinding.IsRecursivePartParse && cteBinding.Schema is { } recursiveSchema)
                    {
                        cteBinding.SelfReferenceCountInCurrentBranch++;
                        context.RecursiveReferencesParsed++;
                        var recursiveColumns = new HeapColumn[recursiveSchema.Length];
                        for (var ci = 0; ci < recursiveColumns.Length; ci++)
                            recursiveColumns[ci] = new HeapColumn(string.Empty, recursiveSchema[ci], maxLength: null, nullable: true) { DerivedMask = DataMask.WithClassified(cteBinding.Masks?[ci], []) };
                        var recursiveAlias = ConsumeOptionalAlias(context);
                        return new FromSource(
                            qualifier: recursiveAlias ?? cteBinding.Name,
                            columnNames: cteBinding.ColumnNames,
                            columns: recursiveColumns,
                            storedSchema: recursiveColumns,
                            storageOrdinals: null,
                            lobStore: null,
                            rows: SelfReferenceRows(cteBinding),
                            writtenObjectName: cteBinding.Name)
                        {
                            SelfReference = cteBinding,
                        };
                    }

                    if (cteBinding.Plan is null)
                        throw SimulatedSqlException.RecursiveCteMissingUnionAll(cteBinding.Name);

                    // A CTE body parses before the referencing statement's sink
                    // exists, so it owns its reads and they reach no check site
                    // of their own. Folding them into the statement's list is
                    // what puts them through the ordinary execution-time SELECT
                    // check — real checks a CTE body's reads against the caller
                    // like any other source (probe-confirmed, Msg 229 naming the
                    // base object).
                    FoldSecurables(context, cteBinding.Plan);

                    // A name the CTE projects twice is refused where it is
                    // read, as a derived table's is — an unused CTE reports
                    // Msg 422 instead (probed 2026-09-24).
                    _ = RejectRepeatedColumnName(context, cteBinding.ColumnNames, cteBinding.Name);

                    var cteColumns = new HeapColumn[cteBinding.Plan.Schema.Length];
                    var cteHidden = cteBinding.Plan.TrailingHiddenColumnCount;
                    for (var ci = 0; ci < cteColumns.Length; ci++)
                    {
                        cteColumns[ci] = new HeapColumn(string.Empty, cteBinding.Plan.Schema[ci], maxLength: null, nullable: cteBinding.Plan.ColumnNullability?[ci] ?? true, isHidden: ci >= cteColumns.Length - cteHidden, spelledNumeric: cteBinding.Plan.ColumnReportsNumeric is { } cteNumeric && cteNumeric[ci])
                        {
                            IsUntypedNull = cteBinding.Plan.ColumnIsUntypedNull is { } cteNulls && cteNulls[ci],
                            AliasType = cteBinding.Plan.ColumnAliasTypes?[ci],
                            XmlSchemaCollection = cteBinding.Plan.ColumnXmlTypings?[ci].Collection,
                            XmlDocument = cteBinding.Plan.ColumnXmlTypings?[ci].Document ?? false,
                            IdentitySource = cteBinding.Plan.ColumnIdentitySources?[ci],
                            PassesRowGuid = cteBinding.Plan.ColumnsPassingRowGuid?[ci] ?? false,
                            DerivedMask = cteBinding.Plan.ColumnMasks?[ci],
                        };
                    }

                    // A FOR SYSTEM_TIME after it is read and refused as the
                    // batch compiles, naming the CTE (probed 2026-10-06 against
                    // SQL Server 2025).
                    var cteForPath = ParseOptionalForPath(context);
                    if (ParseOptionalForSystemTimeClause(context) is not null)
                        throw SimulatedSqlException.ForSystemTimeRequiresVersionedTable(cteBinding.Name, state: 1);

                    var cteAlias = ConsumeOptionalAlias(context);
                    // A WITH and a name after a CTE reference is the start of
                    // another CTE the statement ran into (Msg 336); a WITH and
                    // a hint list is taken, a FORCESEEK and the lock hints
                    // reaching the body's tables (probed 2026-10-07 and
                    // 2026-12-25 against SQL Server 2025).
                    TableHintInfo? cteHints = null;
                    if (context.Token is ReservedKeyword { Keyword: Keyword.With })
                    {
                        var afterWith = context.SaveCheckpoint();
                        if (context.GetNextOptional() is Name nextCte)
                            throw SimulatedSqlException.CteAfterUnterminatedStatement(nextCte.Value);
                        var hintList = context.Token is Operator { Character: '(' };
                        context.RestoreCheckpoint(afterWith);
                        if (hintList)
                            cteHints = ParseOptionalTableHints(context);
                    }
                    // A parenthesized list after it is the legacy hint form
                    // once an alias is written, and an argument list (Msg 215)
                    // without one, even for a hint name (probed 2026-10-01
                    // against SQL Server 2025).
                    if (context.Token is Operator { Character: '(' })
                    {
                        if (cteAlias is null)
                            RefuseArgumentList(context, cteBinding.Name, reportsNames: false);
                        cteHints = ParseOptionalTableHints(context, commitOnLegacyParen: true);
                    }

                    context.CteReadSink?.Add((cteBinding, (cteHints ?? default).LockHints));
                    cteBinding = Simulation.CteUnderLockHints(context, cteBinding, cteHints ?? default);
                    var ctePlan = cteBinding.Plan!;

                    var cteSource = new FromSource(
                        qualifier: cteAlias ?? cteBinding.Name,
                        columnNames: cteBinding.ColumnNames,
                        columns: cteColumns,
                        storedSchema: cteColumns,
                        storageOrdinals: null,
                        lobStore: null,
                        rows: [],
                        lateralPlan: ctePlan,
                        lateralIsQueryBody: true,
                        // A CTE is an object with a name of its own, so real's
                        // diagnostics report the CTE rather than the alias the
                        // reference wrote — `FROM c AS q` names `c` (probed
                        // 2026-08-08, GROUP BY containment and XQuery alike).
                        writtenObjectName: cteBinding.Name,
                        cte: cteBinding)
                    {
                        ForPath = cteForPath,
                        BrowseBody = context.BrowseFlattenFrom ? ctePlan : null,
                        GraphIdentityTable = ctePlan.GraphIdentityColumnCount > 0 ? ctePlan.GraphIdentityTable : null,
                        ForcedSeekThrough = cteHints is { ForceSeek: true } ? cteHints : null,
                        ReadsPastLocks = cteHints is { ReadPast: true },
                        ReferenceLockHints = cteHints?.LockHints ?? default,
                    };
                    cteBinding.Readers.Add(cteSource);
                    return cteSource;
                }

                // Past a CTE the name is an object — a table, view, table
                // variable, catalog view or function — which opens an implicit
                // transaction.
                context.Batch.BeginImplicitTransaction();

                // Catalog views (sys.tables / sys.objects / sys.schemas)
                // route to a virtual FromSource whose rows project from live
                // metadata at execution time — wrapped as a LateralPlan so
                // each Execute re-runs the generator and picks up CREATE /
                // DROP changes from earlier in the same batch.
                // A Service Broker queue reads as a rowset of its messages too.
                // And so does one a synonym names (probed 2026-12-27 against SQL
                // Server 2025).
                if (context.Batch.TryResolveQueueRowset(objectName, out var catalogView, out var catalogTargetDb)
                    || context.Batch.TryResolveCatalogView(objectName, out catalogView, out catalogTargetDb)
                    || context.Batch.TryResolveCatalogViewThroughSynonym(objectName, out catalogView, out catalogTargetDb))
                {
                    var catalogColumnNames = new string[catalogView.Columns.Length];
                    for (var ci = 0; ci < catalogColumnNames.Length; ci++)
                        catalogColumnNames[ci] = catalogView.Columns[ci].Name;
                    // A system table-valued function is registered as a catalog
                    // view but carries an empty argument list at the call site
                    // (e.g. `sys.fn_helpcollations()`). Consume the `()` so the
                    // cursor lands on the closing `)` for ConsumeOptionalAlias,
                    // mirroring the user-TVF branch below; without it the `)` is
                    // stranded and a draining dispatch loop re-parses it into a
                    // spurious "Incorrect syntax near ')'". A non-empty leading
                    // `(` is an old-style table hint (e.g. `(NOLOCK)`) — left for
                    // ParseOptionalTableHints, and a plain catalog view
                    // (`sys.tables`) has no parens at all.
                    var afterCatalogName = context.SaveCheckpoint();
                    context.MoveNextOptional();
                    var openedParentheses = context.Token is Operator { Character: '(' };
                    if (openedParentheses
                        && context.GetNextOptional() is Operator { Character: ')' })
                    {
                        // Cursor now rests on the closing `)`.
                    }
                    else if (catalogView.Name.StartsWith("fn_", StringComparison.OrdinalIgnoreCase))
                    {
                        // A function takes its parentheses: real settles both
                        // misses while compiling, whatever follows (probed
                        // 2026-10-11 against SQL Server 2025).
                        var missed = openedParentheses
                            ? SimulatedSqlException.TooManyArgumentsToFunction(objectName.ToString(), 3)
                            : SimulatedSqlException.ParametersNotSuppliedForFunction(objectName.ToString());
                        throw objectName.Count > 1 ? missed.PinLine(12) : missed;
                    }
                    else
                    {
                        context.RestoreCheckpoint(afterCatalogName);
                    }

                    var catalogAlias = ConsumeOptionalAlias(context);
                    if (catalogView.Name.StartsWith("fn_", StringComparison.OrdinalIgnoreCase))
                    {
                        if (catalogAlias is null)
                            RejectRowsetFunctionWith(context);
                        RejectRowsetColumnAliasList(context, objectName.Leaf, qualified: objectName.Count > 1);
                    }
                    // Catalog views are read-only metadata so the hints have no
                    // semantic effect, but the name-validation gate must still
                    // run (probe-confirmed against SQL Server 2025: Msg 321 on
                    // an unrecognized hint name applies to sys.* targets too).
                    // An index hint is ignored with real's view warning, Msg
                    // 4430 (probed 2026-10-05 against SQL Server 2025).
                    // NOLOCK reads past another transaction's uncommitted
                    // definition change (BatchContext.AwaitCatalogDefinitions).
                    var catalogHints = catalogView.Name.StartsWith("fn_", StringComparison.OrdinalIgnoreCase)
                        ? default
                        : ParseOptionalTableHints(context, commitOnLegacyParen: catalogAlias is not null);
                    if (catalogHints.IndexArguments is not null && !context.Batch.IsSkipping)
                        context.Connection.PendingMessages.Enqueue(SimulatedSqlException.ViewIndexHintsIgnoredMessage(context.Batch, objectName.ToString()));
                    if (catalogView.EnforcesJoinOrder)
                        context.JoinOrderEnforced = true;
                    return new FromSource(
                        qualifier: catalogAlias ?? (context.Batch.TryResolveSynonym(objectName, out _) ? objectName.Leaf : catalogView.Name),
                        columnNames: catalogColumnNames,
                        columns: catalogView.ColumnsIn(catalogTargetDb),
                        storedSchema: catalogView.ColumnsIn(catalogTargetDb),
                        storageOrdinals: null,
                        lobStore: null,
                        rows: [],
                        lateralPlan: Selection.ForCatalogView(catalogView, catalogTargetDb, catalogHints.NoLock),
                        materializeOnce: true,
                        backingCatalogView: catalogView,
                        backingCatalogDatabase: catalogTargetDb,
                        writtenObjectName: objectName.ToString(),
                        unaliasedName: catalogAlias is null ? FromSource.Resolved(objectName, context.Batch.CurrentDatabase) : null);
                }

                // View resolution: `FROM schema.view [alias]` or
                // `FROM view [alias]` (unqualified). Routes before table
                // lookup so a view with the same name as a table (rare —
                // collisions raise Msg 2714 at CREATE) wins; in practice
                // the name namespace is shared, so either resolver finds
                // the right object. Views are re-parsed and executed per
                // call via Selection.ForView (a lateral plan); the body's
                // own FROM sources resolve in a child batch isolated from
                // the caller's parser cursor.
                if (context.Batch.TryResolveView(objectName, out var resolvedView))
                {
                    // FOR SYSTEM_TIME after a view's name applies to the tables
                    // its body reads (probed 2026-10-04 against SQL Server 2025).
                    var viewForPath = ParseOptionalForPath(context);
                    var viewSystemTime = ParseOptionalForSystemTimeClause(context);
                    var viewFlattens = context.BrowseFlattenFrom;
                    var viewGraphIdentity = !viewFlattens && context.GraphIdentityPassthrough;
                    var viewAlias = viewSystemTime is null ? ConsumeOptionalAlias(context) : ConsumeOptionalAliasAtCurrent(context);
                    var viewHints = ParseOptionalFromSourceHints(context, viewAlias is not null, objectName.ToString());
                    var bodyLockHints = viewHints.LockHints.Beneath(context.Batch.InheritedLockHints);
                    var viewColumns = context.Batch.Connection.Simulation.BindViewColumns(context.Batch, resolvedView, objectName, out var viewBody, viewSystemTime, viewFlattens, viewGraphIdentity,
                        carriesDeferredReads: !viewFlattens && !viewGraphIdentity && context.MayCarryDeferredReads, lockHints: bodyLockHints, isRead: true);
                    // A body a browse statement flattens trails the view's own
                    // columns with its base tables' hidden ones, and a body
                    // carrying a graph table's identity with that.
                    if (viewBody is { TrailingHiddenColumnCount: > 0 and var viewHidden } && viewBody.Schema.Length - viewHidden == viewColumns.Length)
                    {
                        viewColumns = [
                            .. viewColumns,
                            .. Enumerable.Range(viewColumns.Length, viewHidden).Select(i => new HeapColumn(viewBody.TrailingHiddenName(i), viewBody.Schema[i], maxLength: null, nullable: viewBody.ColumnNullability is not { } carried || i >= carried.Length || carried[i], isHidden: true)),
                        ];
                    }
                    else
                    {
                        viewGraphIdentity = false;
                    }
                    var viewColumnNames = new string[viewColumns.Length];
                    for (var ci = 0; ci < viewColumnNames.Length; ci++)
                        viewColumnNames[ci] = viewColumns[ci].Name;
                    // NOEXPAND reads an indexed view's materialized index
                    // rather than expanding its body, which is one of the
                    // operations real's SET-option gate covers — Msg 1934
                    // under the enclosing statement's verb (probe-confirmed
                    // for both a QUOTED_IDENTIFIER OFF and an ANSI_WARNINGS
                    // OFF session). A plain reference to the same view is
                    // never gated, and create-time body binding is exempt the
                    // way the write and XML-method gates are. The simulator
                    // always expands, so the hint has no other effect.
                    if (viewHints.NoExpand
                        && !resolvedView.Indexes.IsEmpty
                        && !context.Batch.CreateTimeBinding
                        && Simulation.IncorrectSetOptionNames(context) is { } noExpandSetOptions)
                    {
                        throw SimulatedSqlException.IncorrectSetOptions(context.Batch.CurrentStatement.StatementVerb, noExpandSetOptions);
                    }
                    ValidateViewIndexHints(context, resolvedView, viewHints, objectName.ToString(), objectNameLine);
                    var viewSynonym = RecordSecurableRead(context, resolvedView, objectName, viewBody);
                    var viewPlan = Selection.ForView(resolvedView, viewColumns, systemTime: viewSystemTime, browseFlatten: viewFlattens, graphIdentity: viewGraphIdentity, lockHints: bodyLockHints, recursion: context.RecursionOfStatement()).DeferringAs(viewBody);
                    // Its tables' history repeats their keys.
                    viewPlan.OutputKeys = viewSystemTime is null ? viewBody?.OutputKeys : null;
                    viewPlan.OutputForms = viewBody?.OutputForms;
                    viewPlan.SortedOutputs = viewBody?.SortedOutputs;
                    viewPlan.FiltersRows = viewBody?.FiltersRows == true;
                    viewPlan.YieldsOneRow = viewBody?.YieldsOneRow == true;
                    viewPlan.YieldsOneRowAtMost = viewSystemTime is null ? viewBody?.YieldsOneRowAtMost == true : viewPlan.YieldsOneRow;
                    var viewSource = new FromSource(
                        qualifier: viewAlias ?? objectName.Leaf,
                        columnNames: viewColumnNames,
                        columns: viewColumns,
                        storedSchema: viewColumns,
                        storageOrdinals: null,
                        lobStore: null,
                        rows: [],
                        lateralPlan: viewPlan,
                        backingView: resolvedView,
                        viaSynonym: viewSynonym,
                        autoElementName: viewAlias ?? (viewSynonym?.BaseObject ?? objectName).Written,
                        writtenObjectName: objectName.ToString(),
                        unaliasedName: viewAlias is null ? FromSource.Resolved(objectName, context.Batch.CurrentDatabase) : null)
                    {
                        ForPath = viewForPath,
                        BrowseBody = viewFlattens ? viewBody : null,
                        ViewColumnWireFlags = viewBody?.ColumnWireFlags,
                        GraphIdentityTable = viewGraphIdentity ? viewBody!.GraphIdentityTable : null,
                        BodySeekShape = viewBody?.SeekShape,
                        ForcedSeekThrough = viewHints is { ForceSeek: true, NoExpand: false } ? viewHints : null,
                        ReadsPastLocks = viewHints.ReadPast,
                        ReferenceLockHints = viewHints.LockHints,
                        BodyLockHints = bodyLockHints,
                        ForcedViewIndexSeek = viewHints is { ForceSeek: true, NoExpand: true } ? viewHints : null,
                    };
                    if (viewSource.BodySeekShape is not null)
                        (context.BodySeekShapeHolders ??= []).Add(viewSource);
                    return viewSource;
                }

                // TVF call from FROM clause: `FROM schema.fn(args) [alias]`.
                // Detected when the resolved function is an inline or
                // multi-statement TVF AND `(` follows the name (cursor is on
                // the name leaf post-ParseObjectName; peek the next token via
                // a checkpoint). A ScalarFunction here falls through to the
                // table-lookup branch and surfaces Msg 208 (probe-confirmed:
                // real SQL Server treats `FROM dbo.scalar_fn(...)` as a
                // missing-object error, not a kind-mismatch).
                if (context.Batch.TryResolveTableValuedFunction(objectName, out var function))
                {
                    var checkpoint = context.SaveCheckpoint();
                    context.MoveNextOptional();
                    if (context.Token is Operator { Character: '(' })
                    {
                        context.MoveNextRequired();
                        var tvfArgs = InArgumentScope(context, scope, () => Expressions.UserFunctionCall.ParseFunctionArguments(function, context, objectName));
                        foreach (var argument in tvfArgs)
                        {
                            NoteArgumentReads(argument, scope.OuterTypeResolver);
                            BindRowsetArgument(context, argument, scope.OuterTypeResolver);
                        }
                        // ParseFunctionArguments leaves the cursor on the closing `)`.
                        var tvfAlias = ConsumeOptionalAlias(context);
                        if (tvfAlias is null)
                            RejectRowsetFunctionWith(context);
                        // A user function's columns take no alias list, with or
                        // without an alias before it (probed 2026-10-04 and
                        // 2026-10-08 against SQL Server 2025).
                        if (context.Token is Operator { Character: '(' })
                        {
                            throw context.GetNextRequired() switch
                            {
                                ReservedKeyword { Keyword: Keyword.Index or Keyword.HoldLock } hint => SimulatedSqlException.TableHintNeedsWithKeyword(hint.Source),
                                Name => SimulatedSqlException.TableValuedFunctionColumnAlias(function.Name),
                                _ => SimulatedSqlException.SyntaxErrorNear(context),
                            };
                        }
                        Simulation.RequireEncryptedArguments(context.Batch, function, tvfArgs, scope.OuterTypeResolver);
                        // Ahead of the function's columns, whose table a change
                        // would otherwise reach between them and its lock.
                        // Bound where the walk reports what the body refuses
                        // and where a running statement locks its tables, not
                        // under every other parse of a body that names it,
                        // which would double at each level.
                        if (function is InlineTableValuedFunction expanded
                            && (context.Batch.IsSkipping || context.Batch.BoundFor is not null || context.Batch is { BindsOnly: false, RunsBoundBody: false }))
                        {
                            Simulation.BindInlineTvfBody(context.Batch, expanded, tvfArgs, objectName);
                        }
                        var outputColumns = function switch
                        {
                            InlineTableValuedFunction inline => Simulation.InlineTvfColumns(context.Batch, inline, objectName),
                            ClrTableValuedFunction clr => clr.OutputColumns,
                            _ => ((MultiStatementTableValuedFunction)function).OutputColumns,
                        };
                        // An argument reading a masked column taints every column the
                        // function returns, as default() (probed 2026-09-29 against SQL
                        // Server 2025: an email() argument reads `xxxx` too).
                        if (context.Batch.Connection.Simulation.TracksColumnReads && context.OuterMaskResolver is { } argumentMasks)
                        {
                            DataMask? taint = null;
                            foreach (var argument in tvfArgs)
                            {
                                if (argument is not null && DataMask.Of(argument, argumentMasks, typeOf: null) is { } argumentMask)
                                    taint = DataMask.Merge(taint, argumentMask.AsDefault());
                            }
                            if (taint is not null)
                                outputColumns = [.. outputColumns.Select(column => column.WithDerivedMask(DataMask.Merge(column.DerivedMask, taint)))];
                        }
                        _ = RecordSecurableRead(context, function, objectName);
                        _ = context.IndexedViewShapeCollector?.TableValuedFunction ??= $"{function.Schema.Name}.{function.Name}";
                        // An inline function's body expands into the query, and
                        // the scalar functions it calls inline with it.
                        if (function is InlineTableValuedFunction noted)
                            InlinedScalarCalls.Note(context, noted);
                        // A browse statement flattens an inline function as it
                        // does a view, its body carrying its tables' hidden
                        // browse columns after the function's own.
                        var inlineBrowseBody = function is InlineTableValuedFunction browsed && context.BrowseFlattenFrom
                            ? Simulation.InlineTvfBrowseBody(context.Batch, browsed, tvfArgs, objectName)
                            : null;
                        if (inlineBrowseBody is { TrailingHiddenColumnCount: > 0 and var inlineHidden } && inlineBrowseBody.Schema.Length - inlineHidden == outputColumns.Length)
                        {
                            outputColumns = [
                                .. outputColumns,
                                .. Enumerable.Range(outputColumns.Length, inlineHidden).Select(i => new HeapColumn(inlineBrowseBody.TrailingHiddenName(i), inlineBrowseBody.Schema[i], maxLength: null, nullable: true, isHidden: true)),
                            ];
                        }
                        else if (inlineBrowseBody is not null && inlineBrowseBody.Schema.Length != outputColumns.Length)
                        {
                            inlineBrowseBody = null;
                        }
                        var lateralPlan = function switch
                        {
                            InlineTableValuedFunction inlineTvf when inlineBrowseBody is not null => Selection.ForInlineTvf(inlineTvf, tvfArgs, objectName, outputColumns, browseFlatten: true, lockHints: context.Batch.InheritedLockHints, recursion: context.RecursionOfStatement()),
                            InlineTableValuedFunction inlineTvf => Selection.ForInlineTvf(inlineTvf, tvfArgs, objectName, outputColumns, lockHints: context.Batch.InheritedLockHints, recursion: context.RecursionOfStatement()).DeferringAs(Simulation.InlineTvfOfferBody(context.Batch, inlineTvf, tvfArgs, objectName)),
                            ClrTableValuedFunction clrTvf => Selection.ForClrTvf(context.Batch, clrTvf, tvfArgs),
                            _ => Selection.ForMultiStatementTvf((MultiStatementTableValuedFunction)function, tvfArgs),
                        };
                        return new FromSource(
                            qualifier: tvfAlias ?? function.Name,
                            columnNames: [.. outputColumns.Select(c => c.Name)],
                            columns: outputColumns,
                            storedSchema: outputColumns,
                            storageOrdinals: null,
                            lobStore: null,
                            rows: [],
                            lateralPlan: lateralPlan,
                            unaliasedName: tvfAlias is null ? FromSource.Resolved(objectName, context.Batch.CurrentDatabase) : null)
                        {
                            // A joined write may name the call by its alias,
                            // writing through it as through a view (probed
                            // 2026-10-06 against SQL Server 2025).
                            FunctionWriteView = function is InlineTableValuedFunction writable
                                && context.Batch.CurrentStatement.StatementVerb is "UPDATE" or "DELETE"
                                && Array.TrueForAll(tvfArgs, static argument => argument is not Expressions.TableValuedArgument) && ReachOfValues(tvfArgs) is []
                                ? Simulation.FunctionDmlView(context.Batch, writable, tvfArgs, objectName)
                                : null,
                            UnwritableFunctionName = function is not InlineTableValuedFunction && context.Batch.CurrentStatement.StatementVerb is "UPDATE" or "DELETE"
                                ? objectName.ToString()
                                : null,
                            InlineCall = function is InlineTableValuedFunction called ? (called, tvfArgs, objectName) : null,
                            CalledFunction = function,
                            BrowseBody = inlineBrowseBody,
                            // Only a browse statement's, whose plan is never
                            // cached, holds the return table's shape.
                            BrowseReturnTable = context.BrowseFlattenFrom && function is MultiStatementTableValuedFunction multiStatement ? (multiStatement.CatalogShape(), objectName.ToString()) : null,
                        };
                    }
                    // A table-valued function takes its parentheses (probed
                    // 2026-10-11 against SQL Server 2025).
                    if (!context.Batch.IsSkipping)
                    {
                        throw objectName.Count > 1
                            ? SimulatedSqlException.ParametersNotSuppliedForFunction(objectName.ToString()).PinLine(12)
                            : SimulatedSqlException.ParametersNotSuppliedForFunction(objectName.ToString());
                    }
                    context.RestoreCheckpoint(checkpoint);
                }

                if (!context.Batch.TryResolveTable(objectName, out var heapTable))
                {
                    // Skip mode: real SQL Server defers name binding, so a table
                    // referenced by an un-taken branch compiles and is discarded.
                    // Substitute a placeholder source so the rest of the
                    // statement (including any trailing ELSE / END the recovery
                    // scan would otherwise orphan) parses to completion. Consume
                    // an optional TVF-style argument group, alias, and hints so
                    // the cursor lands past the source. The statement never
                    // executes, so the placeholder's shape is immaterial.
                    if (context.Batch.IsSkipping)
                    {
                        InlinedScalarCalls.NoteMissingObject(context.Batch, objectName, context.Token?.LineNumber ?? 0);
                        var probe = context.SaveCheckpoint();
                        context.MoveNextOptional();
                        if (context.Token is Operator { Character: '(' })
                        {
                            var arguments = context.SaveCheckpoint();
                            if (context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Select or Keyword.Values })
                                throw SimulatedSqlException.SyntaxErrorNear(context);
                            context.RestoreCheckpoint(arguments);
                            SkipBalancedParens(context);
                        }
                        else
                        {
                            context.RestoreCheckpoint(probe);
                        }
                        context.Batch.CurrentStatement.BindsDeferredSource = true;
                        _ = ParseOptionalForPath(context);
                        // A clause leaves the cursor on the token after it, where an
                        // absent one leaves it on the name (see the resolved path below).
                        var beforeClause = context.Token?.StartIndex;
                        _ = ParseOptionalForSystemTime(context, heapTable: null);
                        var placeholderAlias = context.Token?.StartIndex == beforeClause
                            ? ConsumeOptionalAlias(context)
                            : ConsumeOptionalAliasAtCurrent(context);
                        ParseOptionalTableSample(context, objectName.ToString());
                        _ = ParseOptionalFromSourceHints(context, placeholderAlias is not null, objectName.ToString());
                        return FromSource.DeferredPlaceholder(placeholderAlias ?? objectName.Leaf);
                    }
                    // A scalar function named as a rowset is an object the
                    // reference can't use, state 224 (probed 2026-10-04
                    // against SQL Server 2025).
                    if (context.Batch.TryResolveFunction(objectName, out var notRowset) && notRowset is ScalarFunction)
                        throw SimulatedSqlException.InvalidObjectName(objectName, state: 224);
                    throw context.Batch.UnresolvableObjectName(objectName);
                }

                // A disabled clustered index makes the table unreachable on real,
                // so a query naming it fails before anything else about the source
                // is considered.
                Simulation.RejectDisabledClusteredIndex(context.Batch, heapTable);

                var heapColumnNames = new string[heapTable.Columns.Length];
                for (var ci = 0; ci < heapColumnNames.Length; ci++)
                    heapColumnNames[ci] = heapTable.Columns[ci].Name;

                // Optional FOR SYSTEM_TIME clause between the table name and
                // any alias. Only legal on a system-versioned parent; a
                // non-temporal target is Msg 13544.
                var forPath = ParseOptionalForPath(context);
                var temporalRowSource = forPath ? null : ParseOptionalForSystemTime(context, heapTable, qualified: objectName.Count > 1);
                var clauseParsed = temporalRowSource is not null;
                // A FOR SYSTEM_TIME a view reference carries applies to every
                // system-versioned table its body reads, one of which may not
                // carry its own (Msg 13590; probed 2026-10-04 against SQL
                // Server 2025), reported at line 12 of the view that carries
                // it wherever the clause sits in its definition (probed
                // 2026-10-17).
                if (context.Batch.InheritedSystemTime is { } inherited && heapTable is { SystemVersioning: { } inheritedHistory, PeriodColumns: { } inheritedPeriod })
                {
                    if (clauseParsed)
                        throw SimulatedSqlException.ForSystemTimeAppliedTwice(objectName.ToString()).PinLine(12);
                    inherited.Applied = true;
                    temporalRowSource = new TemporalRowSource(heapTable, inheritedHistory, inheritedPeriod, inherited.Kind,
                        inherited.Lower is { } inheritedLower ? new Value(inheritedLower) : null,
                        inherited.Upper is { } inheritedUpper ? new Value(inheritedUpper) : null);
                }

                // FOR SYSTEM_TIME leaves the cursor at the post-clause lookahead
                // token (its ALL / AS-OF-expr parse already advanced past the
                // clause), whereas the no-clause path leaves it on the table
                // name leaf. ConsumeOptionalAlias advances before checking, so
                // after a temporal clause the current token is already the alias
                // candidate — consume it in place; otherwise use the advancing
                // form. Without this the token after a trailing WHERE / alias is
                // stranded and a draining consumer re-parses it into a spurious
                // syntax error.
                var heapAlias = clauseParsed
                    ? ConsumeOptionalAliasAtCurrent(context)
                    : ConsumeOptionalAlias(context);
                ParseOptionalTableSample(context, objectName.ToString());
                var heapHints = ParseOptionalFromSourceHints(context, heapAlias is not null, objectName.ToString());
                // NOEXPAND names an indexed view, which a table is not
                // (probed 2026-10-04 against SQL Server 2025).
                if (heapHints.NoExpand)
                    throw SimulatedSqlException.NoExpandHintInvalid(objectName.ToString(), state: 2).PinLine(objectNameLine + context.Batch.LineOffset);
                if (heapHints.BulkLoadOnlyHint is { } bulkLoadHint)
                    throw SimulatedSqlException.BulkTableHintInvalid(bulkLoadHint, objectName.ToString());
                // A module body's hints are checked when it first runs, not at
                // its CREATE (probed 2026-10-05 against SQL Server 2025).
                if (!(context.Batch.CreateTimeBinding && !context.Batch.CompilingForRun) && context.DefiningModuleQuery == DefiningModuleQuery.None)
                    ValidateIndexHintArguments(context.Batch.CurrentDatabase.Collation, heapHints, heapTable, IndexHintTableName(objectName, heapTable));
                heapHints = WithInheritedLockHints(context, heapHints, heapTable);
                ValidateLockGranularityHints(context, heapHints, heapTable, objectName);
                ValidateForceSeekColumns(context.Batch.CurrentDatabase.Collation, heapHints, heapTable);
                if (context.Batch.IndexedViewReads is { } viewReads)
                    heapTable = viewReads.Read(heapTable, ref heapHints);
                // Acquire table-level IS/IX/S/X (based on hints +
                // isolation level) and capture the per-row plan. Temporal
                // FOR SYSTEM_TIME sources bypass the per-row probe (they
                // materialize through a separate path that doesn't expose
                // RIDs).
                var heapPlan = context.Batch.AcquireDataLockIfApplicable(heapTable, heapHints, isWrite: false);
                var heapSynonym = RecordSecurableRead(context, heapTable, objectName);
                var heapQualifier = heapAlias ?? objectName.Leaf;
                var heapRows = temporalRowSource
                    ?? (heapPlan is { NoLockReader: true, Site: null }
                        ? new UnlockedScanRows(heapTable)
                        : (PerExecutionRows)new LockCheckedScanRows(heapTable, heapPlan));

                return new FromSource(
                    qualifier: heapQualifier,
                    columnNames: heapColumnNames,
                    columns: heapTable.Columns,
                    storedSchema: heapTable.StoredColumns,
                    storageOrdinals: heapTable.StorageOrdinals,
                    lobStore: heapTable.Heap,
                    rows: heapRows,
                    backingTable: heapTable,
                    heapPlan: temporalRowSource is null ? heapPlan : null,
                    viaSynonym: heapSynonym,
                    autoElementName: heapAlias ?? (heapSynonym?.BaseObject ?? objectName).Written,
                    writtenObjectName: objectName.ToString(),
                    unaliasedName: heapAlias is null ? FromSource.Resolved(objectName, context.Batch.CurrentDatabase) : null)
                {
                    ForPath = forPath,
                    ForcedAccessPath = heapHints.ForceSeek || heapHints.IndexArguments is { Count: > 1 } || (heapHints.ForceScan && heapHints.IndexArguments is { Count: > 0 }) ? heapHints : null,
                    WrittenHints = heapHints,
                };

            // Table-variable source: <c>FROM @t [alias]</c>. Routes through
            // BatchContext.TableVariables instead of the regular schema dict;
            // missing @t raises Msg 1087 (distinct from regular tables'
            // Msg 208) since the user's spelling tells us they meant a
            // table variable, not a missing table.
            case AtPrefixedString:
                // `@x.nodes('…')` shreds an xml variable (or parameter); a
                // variable needs no APPLY-left scope for its target.
                if (IsXmlNodesCallAhead(context))
                    return ParseXmlNodesSource(context, []);
                var tvName = BatchContext.ParseObjectName(context, acceptTableVariable: true);
                if (!context.Batch.TryResolveTable(tvName, out var tvTable))
                    throw SimulatedSqlException.MustDeclareTableVariable(tvName.Leaf);
                context.Batch.BeginImplicitTransaction();
                var tvColumnNames = new string[tvTable.Columns.Length];
                for (var ci = 0; ci < tvColumnNames.Length; ci++)
                    tvColumnNames[ci] = tvTable.Columns[ci].Name;
                var tvAlias = ConsumeOptionalAlias(context);
                RejectTableVariableHints(context);
                return new FromSource(
                    qualifier: tvAlias ?? tvName.Leaf,
                    columnNames: tvColumnNames,
                    columns: tvTable.Columns,
                    storedSchema: tvTable.StoredColumns,
                    storageOrdinals: tvTable.StorageOrdinals,
                    lobStore: tvTable.Heap,
                    rows: new UnlockedScanRows(tvTable),
                    backingTable: tvTable,
                    // Locking nothing, as a #temp table's read does, it seeks
                    // its keys as one does.
                    heapPlan: DataLockPlan.Bypass,
                    writtenObjectName: tvName.Leaf);

            case ReservedKeyword { Keyword: Keyword.OpenXml }:
                // OPENXML dispatch: the pre-OPENJSON XML rowset, read over a
                // document sp_xml_preparedocument put in the session's store.
                // OPENXML is a reserved keyword, so it arrives here rather than
                // in the Name case that carries OPENJSON. ParseOpenXml consumes
                // the argument list and the optional WITH clause, leaving the
                // cursor one past the source (BuiltInRowsetSource's contract).
                return BuiltInRowsetSource(context, ParseOpenXml(context), writtenName: null, qualified: false);

            // A schema-bound body may reach none of the three ad hoc rowsets,
            // refused as the parser meets the keyword (probed 2026-10-04
            // against SQL Server 2025).
            case ReservedKeyword { Keyword: Keyword.OpenQuery or Keyword.OpenRowSet or Keyword.OpenDataSource } when context.SchemaBoundBody != SchemaBoundBody.None:
                throw SimulatedSqlException.SyntaxNotAllowedInSchemaBoundObject("Openrowset/Openquery/Opendatasource", 3);

            case ReservedKeyword { Keyword: Keyword.OpenQuery }:
                // OPENQUERY dispatch: an ad-hoc pass-through rowset over a
                // linked server — a sibling of the four-part-name read that
                // rides the same remote-execution seam. OPENQUERY is a
                // reserved keyword, so it arrives here rather than in the
                // Name case. ParseOpenQuery enforces the
                // `( server , 'query' )` grammar, resolves the linked server
                // (Msg 7202 on miss), and discovers the result-set schema by
                // running the query once on the remote.
                {
                    // The alias an UPDATE or DELETE named as its target makes
                    // this OPENQUERY the statement's write target.
                    if (context.Batch.CurrentStatement.RemoteWriteAlias is { } openQueryTargetAlias)
                    {
                        var targetCheckpoint = context.SaveCheckpoint();
                        var (targetServer, targetQuery) = ParseOpenQueryArguments(context);
                        context.MoveNextOptional();
                        if (ConsumeOptionalAliasAtCurrent(context) is { } writtenTargetAlias && context.CurrentDatabase.Collation.Equals(writtenTargetAlias, openQueryTargetAlias))
                        {
                            var openQueryTarget = RemoteWrite.ForOpenQuery(context.Batch, targetServer, targetQuery, context.Batch.CurrentStatement.RemoteWriteAliasKind);
                            return RemoteTargetSource(context, openQueryTarget, writtenTargetAlias, openQueryTarget.Proxy.Name);
                        }
                        context.RestoreCheckpoint(targetCheckpoint);
                    }

                    var openQueryPlan = ParseOpenQuery(context);
                    context.RemoteSourcesParsed++;
                    var openQueryAlias = ConsumeOptionalAliasAtCurrent(context);
                    // A column-alias list — `OPENQUERY(...) q(c1, c2)` — is not
                    // allowed on OPENQUERY (real SQL Server: Msg 102 near the
                    // first alias identifier). The general FROM parser tolerates
                    // a trailing column-alias list by ignoring it; reject it
                    // here so the columns keep coming from the remote result set
                    // rather than being silently renamed away.
                    if (context.Token is Operator { Character: '(' })
                    {
                        context.MoveNextRequired();
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    }
                    var openQueryColumns = new HeapColumn[openQueryPlan.Schema.Length];
                    for (var ci = 0; ci < openQueryColumns.Length; ci++)
                        openQueryColumns[ci] = new HeapColumn(openQueryPlan.ColumnNames[ci], openQueryPlan.Schema[ci], maxLength: null, nullable: openQueryPlan.ColumnNullability?[ci] ?? true, spelledNumeric: openQueryPlan.ColumnReportsNumeric?[ci] ?? false);
                    return new FromSource(
                        qualifier: openQueryAlias,
                        columnNames: openQueryPlan.ColumnNames,
                        columns: openQueryColumns,
                        storedSchema: openQueryColumns,
                        storageOrdinals: null,
                        lobStore: null,
                        rows: [],
                        lateralPlan: openQueryPlan);
                }

            // OPENROWSET: a data file through BULK, or an ad hoc provider
            // rowset — see Selection.OpenRowset.cs.
            case ReservedKeyword { Keyword: Keyword.OpenRowSet }:
                return ParseOpenRowsetSource(context);

            case ReservedKeyword { Keyword: Keyword.OpenDataSource }:
                throw ParseOpenDataSource(context);

            // CONTAINSTABLE / FREETEXTTABLE dispatch: the rowset forms of the
            // two full-text predicates, projecting KEY and RANK. Both names are
            // reserved keywords, so they arrive here rather than in the Name
            // case that carries OPENJSON.
            case ReservedKeyword { Keyword: Keyword.ContainsTable or Keyword.FreeTextTable } ftRowset:
                return BuiltInRowsetSource(context, ParseFullTextTable(context, ftRowset.Keyword == Keyword.FreeTextTable), writtenName: null, qualified: false, constructsColumns: true);

            case ReservedKeyword
            {
                Keyword: Keyword.SemanticKeyPhraseTable or Keyword.SemanticSimilarityTable
                    or Keyword.SemanticSimilarityDetailsTable
            } semanticRowset:
                throw new NotSupportedException(
                    $"Semantic search rowset functions ({semanticRowset.Keyword.ToString().ToUpperInvariant()}) are not modeled.");

            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
    }

    /// <summary>
    /// Parses a FROM source opening with a parenthesis — a derived table or a
    /// <c>(VALUES …)</c> constructor — with the cursor on the parenthesis.
    /// </summary>
    private static FromSource ParseParenthesizedSource(ParserContext context, QueryScope scope)
    {
        var afterOpenParen = context.GetNextRequired();

        // Table-value-constructor derived table: `(VALUES …) alias(cols)`.
        // Rides the same deferred lateral-plan seam as a derived-table
        // SELECT, so a VALUES source correlates to outer scope the same
        // way (needed for a comma-FROM VALUES referencing an outer CTE).
        switch (afterOpenParen)
        {
            case ReservedKeyword { Keyword: Keyword.Values }:
                return ParseValuesDerivedTable(context, context.OuterTypeResolver ?? scope.OuterTypeResolver);
            case ReservedKeyword { Keyword: Keyword.Insert or Keyword.Update or Keyword.Delete or Keyword.Merge }:
                if (context.Batch.CurrentStatement.RemoteWrite is not null)
                    throw SimulatedSqlException.RemoteDmlTargetWithOutput();
                if (NestedDmlRefusal(context, scope) is { } refusal)
                    throw refusal;
                return NestedWriteSource(context);
        }

        if (afterOpenParen is not (ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' }))
        {
            // A CTE prefix inside a derived table is real's Msg 156
            // rather than the generic Msg 102 — a WITH may only
            // precede a statement, never a parenthesized query
            // (probe-confirmed; real follows it with Msg 319 and
            // Msg 102, of which the simulator raises the first).
            throw afterOpenParen is ReservedKeyword { Keyword: Keyword.With } withKeyword
                ? SimulatedSqlException.SyntaxErrorNearKeyword(withKeyword)
                : SimulatedSqlException.SyntaxErrorNear(context);
        }

        // Derived tables can correlate to outer scope (SQL Server
        // allows any FROM derived table to reference outer columns,
        // not just APPLY). Static parse-time correlation detection
        // misses runtime-only references (WHERE / ON predicates use
        // Run, not GetSqlType), so the safe path is to always defer
        // execution into FromSource.LateralPlan and re-run per outer
        // resolver invocation. Non-correlated derived tables pay the
        // same per-Execute cost as before (the inner plan still runs
        // once per outer Execute call, just routed through
        // lateralPlan.Execute).
        //
        // Pass through the chained outer-type-resolver so the inner
        // Parse can statically type-resolve any projection / GROUP
        // BY references that point at outer columns. Both
        // <see cref="ParserContext.OuterTypeResolver"/> (set inside
        // the WHERE / GROUP BY / HAVING parse of the enclosing
        // Selection) and the explicit <paramref name="scope"/> resolver
        // chain (set when this FROM source is itself nested inside
        // a subquery) are honored.
        Selection derivedSelection;
        var derivedFlattens = context.BrowseFlattenFrom;
        using (ParserScope.Enter(ref context.BrowseFlatten, derivedFlattens))
        using (ParserScope.Enter(ref context.ForceSeekDeferrable, true))
        using (ParserScope.Enter(ref context.CarriesDeferredReads, !derivedFlattens && context.MayCarryDeferredReads))
        using (ParserScope.Enter(ref context.InParenthesizedBranch, false))
        {
            derivedSelection = ParseNestedQueryRejectingNextValueFor(context,
                QueryScope.Nested(QueryPosition.Derived, context.OuterTypeResolver ?? scope.OuterTypeResolver));
        }
        return DerivedTableSource(context, derivedSelection, derivedFlattens);
    }

    /// <summary>
    /// Binds a derived table's parsed body, <paramref name="derivedSelection"/>,
    /// as a FROM source, with the cursor on the parenthesis closing it: the
    /// body's columns, then the alias and column list the source takes.
    /// </summary>
    private static FromSource DerivedTableSource(ParserContext context, Selection derivedSelection, bool derivedFlattens)
    {
        var derivedHidden = derivedSelection.TrailingHiddenColumnCount;

        // Inner SELECT result rows are LOB-inline (projections never
        // emit LOB pointers because they have no destination Heap),
        // so build a HeapColumn[] schema from the SqlType[] so the
        // decoder still strips marker bytes for text/ntext/image
        // columns; lobStore is null because no chain to follow.
        var derivedColumns = new HeapColumn[derivedSelection.Schema.Length];
        for (var ci = 0; ci < derivedColumns.Length; ci++)
        {
            derivedColumns[ci] = new HeapColumn(string.Empty, derivedSelection.Schema[ci], maxLength: null, nullable: derivedSelection.ColumnNullability?[ci] ?? true, isHidden: ci >= derivedColumns.Length - derivedHidden, spelledNumeric: derivedSelection.ColumnReportsNumeric is { } derivedNumeric && derivedNumeric[ci])
            {
                IsUntypedNull = derivedSelection.ColumnIsUntypedNull is { } derivedNulls && derivedNulls[ci],
                AliasType = derivedSelection.ColumnAliasTypes?[ci],
                XmlSchemaCollection = derivedSelection.ColumnXmlTypings?[ci].Collection,
                XmlDocument = derivedSelection.ColumnXmlTypings?[ci].Document ?? false,
                IdentitySource = derivedSelection.ColumnIdentitySources?[ci],
                PassesRowGuid = derivedSelection.ColumnsPassingRowGuid?[ci] ?? false,
                DerivedMask = derivedSelection.ColumnMasks?[ci],
            };
        }

        // A body that never closed its paren is Msg 102 naming what the
        // parse stopped on — the last token of the batch when the input
        // simply ended (probed 2026-08-05: `SELECT * FROM (SELECT 1 AS a`
        // reports `near 'a'`). Checked before the alias, whose own
        // diagnostic below assumes a closing paren was there to name.
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // Msg 1033: a derived table is one of the five constructs the
        // message names, and its ORDER BY needs a companion TOP /
        // OFFSET / FETCH — the same test the view and CTE bodies run
        // (probe-confirmed 2026-08-06: `FROM (SELECT v FROM … ORDER BY v) d`
        // raises, and adding TOP or OFFSET clears it).
        if (derivedSelection.HasOrderBy && !derivedSelection.HasTopOrOffsetOrFetch)
            throw SimulatedSqlException.OrderByInvalidInCte();

        // A derived table has no native name, so the alias is
        // mandatory: real reports Msg 102 near the token where it
        // belongs, the closing ')' when the batch ends there (probed
        // 2026-09-26: `FROM (SELECT 1 a);` is near ';'). A FOR PATH
        // sits ahead of it, as after a table's name.
        var derivedForPath = ParseOptionalForPath(context);
        var derivedQualifier = ConsumeOptionalAlias(context)
            ?? throw SimulatedSqlException.SyntaxErrorNear(context);
        // A FOR JSON / FOR XML document's column name belongs to the
        // client result; read as a derived table it is unnamed
        // (Msg 8155, probed 2026-10-02 against SQL Server 2025).
        var derivedNames = ResolveDerivedTableColumnNames(context, derivedSelection.IsForClauseDocument ? [""] : derivedSelection.ColumnNames[..^derivedHidden], derivedQualifier);
        if (derivedHidden > 0)
            derivedNames = [.. derivedNames, .. Enumerable.Range(derivedNames.Length, derivedHidden).Select(derivedSelection.TrailingHiddenName)];
        // A derived table takes no TABLESAMPLE; real stops at the
        // keyword itself (Msg 156, probed 2026-09-24).
        if (context.Token is ReservedKeyword { Keyword: Keyword.TableSample } tableSample)
            throw SimulatedSqlException.SyntaxErrorNearKeyword(tableSample);

        return new FromSource(
            qualifier: derivedQualifier,
            columnNames: derivedNames,
            columns: derivedColumns,
            storedSchema: derivedColumns,
            storageOrdinals: null,
            lobStore: null,
            rows: [],
            lateralPlan: derivedSelection,
            lateralIsQueryBody: true,
            derivedTable: new DerivedTableBinding(derivedSelection, derivedQualifier, derivedNames, context.CurrentDatabase))
        {
            ForPath = derivedForPath,
            BrowseBody = derivedFlattens ? derivedSelection : null,
            GraphIdentityTable = derivedSelection.GraphIdentityColumnCount > 0 ? derivedSelection.GraphIdentityTable : null,
        };
    }

    /// <summary>
    /// Whether a name is one of the <c>sys.</c>-qualified system TVFs the FROM
    /// clause dispatches by name, which an APPLY routes the way it routes a
    /// user TVF — the monitoring shape
    /// <c>CROSS APPLY sys.dm_exec_sql_text(r.sql_handle)</c>.
    /// </summary>
    private static bool IsSysRowsetFunction(MultiPartName name) =>
        ((name.Count == 1 || (name.Count == 2 && BuiltInToken.Equals(name.ImmediateQualifier, "sys")))
            && BuiltInToken.EqualsAny(name.Leaf, "fn_builtin_permissions", "fn_my_permissions", "fn_trace_geteventinfo", "fn_trace_getfilterinfo", "fn_trace_getinfo", "fn_trace_gettable", "fn_validate_plan_guide", "fn_virtualfilestats"))
        || (name.Count is 2 or 3
        && BuiltInToken.Equals(name.ImmediateQualifier, "sys")
        && BuiltInToken.EqualsAny(name.Leaf, "dm_db_database_page_allocations", "dm_db_incremental_stats_properties", "dm_db_index_operational_stats", "dm_db_log_info", "dm_db_log_stats", "dm_db_index_physical_stats", "dm_db_missing_index_columns", "dm_db_stats_histogram", "dm_db_stats_properties", "dm_exec_cursors", "dm_exec_describe_first_result_set", "dm_exec_describe_first_result_set_for_object", "dm_exec_input_buffer", "dm_exec_plan_attributes", "dm_exec_query_plan", "dm_exec_query_statistics_xml", "dm_exec_sql_text", "dm_exec_text_query_plan", "dm_fts_index_keywords", "dm_fts_index_keywords_by_document", "dm_fts_index_keywords_by_property", "dm_fts_index_keywords_position_by_document", "dm_fts_parser", "dm_io_virtual_file_stats", "dm_os_file_exists", "dm_os_volume_stats", "dm_sql_referenced_entities", "dm_sql_referencing_entities", "fn_get_audit_file", "fn_get_audit_file_v2", "fn_listextendedproperty", "fn_virtualfilestats", "fn_xe_file_target_read_file"));

    /// <summary>
    /// A <c>WITH</c> right after a rowset function's call, no alias between,
    /// which real reads as the start of a column schema like OPENJSON's —
    /// <c>WITH (name type, …)</c> — and so refuses a table hint as a schema
    /// that doesn't parse: a reserved hint word (<c>INDEX</c>, <c>HOLDLOCK</c>)
    /// where a column name belongs is Msg 1018, any other hint a column name
    /// missing its type (Msg 102 at what follows it), and a schema that does
    /// parse Msg 319 at state 2, at line 12 wherever the statement sits
    /// (probed 2026-10-08 against SQL Server 2025). Cursor on entry: the token
    /// after the call; anything but <c>WITH</c> there is left alone.
    /// </summary>
    private static void RejectRowsetFunctionWith(ParserContext context)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            return;
        if (context.GetNextOptional() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        do
        {
            switch (context.GetNextOptional())
            {
                case ReservedKeyword { Keyword: Keyword.Index or Keyword.HoldLock } hint:
                    throw SimulatedSqlException.TableHintNeedsWithKeyword(hint.Source);
                case Name:
                    break;
                default:
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            if (context.GetNextOptional() is not Name)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            if (context.Token is Operator { Character: '(' })
            {
                while (context.GetNextOptional() is not (null or Operator { Character: ')' }))
                {
                }
                context.MoveNextOptional();
            }
        }
        while (context.Token is Operator { Character: ',' });
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        throw SimulatedSqlException.CteRequiresPrecedingSemicolon(state: 2).PinLine(12);
    }

    /// <summary>
    /// Refuses a parenthesized list after a built-in rowset function and its
    /// alias, which real reads as neither a column alias list nor the legacy
    /// no-<c>WITH</c> hint form (probed 2026-10-17 against SQL Server 2025):
    /// after a function a name (a hint's included) is Msg 195 at state 15
    /// naming the function as written, unqualified, or Msg 317 qualified, and
    /// <c>INDEX</c> or <c>HOLDLOCK</c> is Msg 1018; after a keyword rowset
    /// (<paramref name="writtenName"/> null) a table hint is Msg 1018, as
    /// after a table variable; anything else is Msg 102 at it. Cursor on
    /// entry: the token after the alias, left alone unless it is <c>(</c>.
    /// </summary>
    private static void RejectRowsetColumnAliasList(ParserContext context, string? writtenName, bool qualified)
    {
        if (context.Token is not Operator { Character: '(' })
            return;
        if (writtenName is null)
        {
            RejectTableVariableHints(context);
            return;
        }
        throw context.GetNextRequired() switch
        {
            ReservedKeyword { Keyword: Keyword.Index or Keyword.HoldLock } hint => SimulatedSqlException.TableHintNeedsWithKeyword(hint.Source),
            Name when qualified => SimulatedSqlException.TableValuedFunctionColumnAlias(writtenName),
            Name => SimulatedSqlException.UnrecognizedSystemFunction(writtenName, state: 15),
            _ => SimulatedSqlException.SyntaxErrorNear(context),
        };
    }

    /// <summary>
    /// The function name after the legacy <c>::</c> prefix, which takes only
    /// the SQL Server 2000 system functions — <c>::fn_virtualfilestats(…)</c>
    /// reads as <c>fn_virtualfilestats(…)</c> — and refuses another name with
    /// Msg 195 at state 15, a qualified one with Msg 102 near its dot (probed
    /// 2026-10-16 against SQL Server 2025). Entered on the first colon; leaves
    /// the cursor on the name.
    /// </summary>
    private static Name ParseLegacyFunctionPrefix(ParserContext context)
    {
        if (context.GetNextRequired() is not Operator { Character: ':' } || context.GetNextRequired() is not Name name)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var afterName = context.SaveCheckpoint();
        if (context.GetNextOptional() is Operator { Character: '.' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.RestoreCheckpoint(afterName);
        return BuiltInToken.EqualsAny(name.Value, "fn_helpcollations", "fn_listextendedproperty", "fn_trace_geteventinfo", "fn_trace_getfilterinfo", "fn_trace_getinfo", "fn_trace_gettable", "fn_virtualfilestats")
            ? name
            : throw SimulatedSqlException.UnrecognizedSystemFunction(name.Value, state: 15);
    }

    /// <summary>
    /// <paramref name="plan"/> run inside <paramref name="database"/>, a
    /// three-part name's, its rows stepping back out to the session's
    /// database as each reaches the referencing query; the plan itself when
    /// <paramref name="database"/> is null.
    /// </summary>
    private static Selection InDatabase(Selection plan, Database? database) =>
        database is null
            ? plan
            : new Selection(plan.Schema, plan.ColumnNames, hasOrderBy: false, hasTopOrOffsetOrFetch: false,
                valueRowSource: (batch, outerResolver) => ModuleDatabaseScope.Enumerate(batch.Connection, database, DeferredRows(plan, batch, outerResolver)))
            {
                ColumnNullability = plan.ColumnNullability,
            };

    /// <summary>The rows of <paramref name="plan"/>, which starts running at the first step.</summary>
    private static IEnumerable<SqlValue[]> DeferredRows(Selection plan, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        foreach (var row in plan.Execute(batch, outerResolver).RowValues)
            yield return row;
    }

    /// <summary>
    /// The columns each of these system functions declares <c>NOT NULL</c>,
    /// none named where all are, for those whose plans don't say (probed
    /// 2026-12-27 against SQL Server 2025, results and <c>sys.all_columns</c>
    /// alike).
    /// </summary>
    private static readonly FrozenDictionary<string, string[]> NotNullFunctionColumns = new Dictionary<string, string[]>
    {
        ["dm_db_database_page_allocations"] = ["allocation_unit_type_desc", "clone_state_desc"],
        ["dm_db_log_info"] = ["vlf_active"],
        ["dm_fts_parser"] = ["group_id", "phrase_id", "occurrence", "special_term", "display_term", "expansion_type"],
        ["dm_io_virtual_file_stats"] = [],
        ["dm_os_volume_stats"] = ["database_id", "file_id", "total_bytes", "available_bytes"],
        ["dm_sql_referenced_entities"] = ["is_caller_dependent", "is_ambiguous", "is_selected", "is_updated", "is_select_all", "is_all_columns_found", "is_insert_all", "is_incomplete"],
        ["dm_sql_referencing_entities"] = ["referencing_id", "is_caller_dependent"],
        ["fn_get_audit_file"] = NotNullAuditColumns,
        ["fn_get_audit_file_v2"] = NotNullAuditColumns,
        ["fn_virtualfilestats"] = [],
        ["fn_xe_file_target_read_file"] = ["module_guid", "package_guid", "object_name", "file_name", "file_offset", "timestamp_utc"],
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static string[] NotNullAuditColumns =>
    [
        "event_time", "sequence_number", "succeeded", "permission_bitmask", "is_column_permission", "session_id", "server_principal_id",
        "database_principal_id", "target_server_principal_id", "target_database_principal_id", "object_id", "file_name", "audit_file_offset",
        "user_defined_event_id", "audit_schema_version", "transaction_id", "duration_milliseconds", "response_rows", "affected_rows",
        "client_tls_version", "database_transaction_id", "ledger_start_sequence_number", "is_local_secondary_replica",
    ];

    /// <summary>
    /// The columns the system function <paramref name="name"/>, of
    /// <paramref name="arity"/> arguments, returns, as the <c>FROM</c> clause
    /// that reads it has them, for the catalog to list.
    /// </summary>
    internal static HeapColumn[] SystemFunctionColumns(BatchContext batch, string name, int arity)
    {
        using var command = new SimulatedDbCommand(batch.Connection.Simulation, batch.Connection);
#pragma warning disable CA2100 // a modeled system function's name and NULLs
        command.CommandText = $"from sys.{name}({string.Join(',', Enumerable.Repeat("null", arity))})";
#pragma warning restore CA2100
        var reading = new BatchContext(command, new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer)) { SkipModeFlag = true, BindsOnly = true };
        reading.Parser.MoveNextRequired();
        return ParseSingleFromSourceCore(reading.Parser, QueryScope.Statement).Columns;
    }

    /// <summary>
    /// Wraps a built-in rowset function's synthesized plan (OPENJSON /
    /// STRING_SPLIT / GENERATE_SERIES / fn_listextendedproperty) as a FROM
    /// source: projects the plan's schema into per-column
    /// <see cref="HeapColumn"/>s (all nullable — these sources have no
    /// storage-backed constraints), consumes the optional alias, and defers
    /// execution to the plan via <see cref="FromSource.LateralPlan"/>. Entered
    /// with the cursor just past the function's closing <c>)</c> (each parser
    /// consumes through its own argument list). <c>writtenName</c> is the
    /// function's name as written — its last part when <c>qualified</c> — or
    /// null for a keyword rowset (<c>OPENJSON</c>, <c>OPENXML</c>,
    /// <c>CONTAINSTABLE</c>, <c>FREETEXTTABLE</c>), which
    /// <see cref="RejectRowsetColumnAliasList"/> reads apart.
    /// </summary>
    private static FromSource BuiltInRowsetSource(ParserContext context, Selection plan, string? writtenName, bool qualified, bool constructsColumns = false)
    {
        if (writtenName is not null && NotNullFunctionColumns.TryGetValue(writtenName, out var notNull))
            plan.ColumnNullability = [.. plan.ColumnNames.Select(name => notNull.Length != 0 && Array.IndexOf(notNull, name) < 0)];
        RejectRowsetFunctionWith(context);
        var columns = new HeapColumn[plan.Schema.Length];
        // A function's database-scoped columns take the session database's
        // collation, as a catalog view's do (CatalogView.ColumnsIn).
        var databaseCollated = constructsColumns || writtenName is null ? null : BuiltInResources.DatabaseCollatedColumns("sys." + writtenName, plan.ColumnNames);
        var databaseCollation = context.Batch.CurrentDatabase.Collation;
        for (var ci = 0; ci < columns.Length; ci++)
        {
            var type = plan.Schema[ci];
            if (databaseCollated is not null && databaseCollated[ci] && type.Collation is not null)
                type = type.WithCollation(databaseCollation, type.Coercibility);
            columns[ci] = new HeapColumn(plan.ColumnNames[ci], type, maxLength: null, nullable: plan.ColumnNullability?[ci] ?? true, spelledNumeric: plan.ColumnReportsNumeric?[ci] ?? false) { DerivedMask = plan.ColumnMasks?[ci] };
        }
        var qualifier = ConsumeOptionalAliasAtCurrent(context);
        RejectRowsetColumnAliasList(context, writtenName, qualified);
        return new FromSource(
            qualifier: qualifier,
            columnNames: plan.ColumnNames,
            columns: columns,
            storedSchema: columns,
            storageOrdinals: null,
            lobStore: null,
            rows: [],
            lateralPlan: plan)
        {
            ConstructsRows = true,
            CatalogColumns = constructsColumns ? null : BuiltInResources.RealComputedColumns("sys." + writtenName, plan.ColumnNames),
            NotAutoTable = constructsColumns,
            IsSystemRowset = !constructsColumns && writtenName is not null,
            RowsetFunctionName = writtenName,
        };
    }

    /// <summary>
    /// What real refuses of a DML statement written as a derived table, with
    /// the cursor on its keyword, where it leaves it: one without an
    /// <c>OUTPUT</c> clause sending its rows on, an <c>OUTPUT … INTO</c>
    /// counting as none (Msg 10716), then one anywhere but the <c>FROM</c> of
    /// an <c>INSERT</c>'s immediate source (Msg 10729) or inside another such
    /// statement (Msg 10731); null for composable DML.
    /// </summary>
    private static SimulatedSqlException? NestedDmlRefusal(ParserContext context, QueryScope scope)
    {
        var start = context.SaveCheckpoint();
        var depth = 1;
        var output = false;
        while (depth > 0 && context.MoveNext())
        {
            switch (context.Token)
            {
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case Operator { Character: ')' }:
                    depth--;
                    break;
                case UnquotedString { ContextualKeyword: ContextualKeyword.Output } when depth == 1:
                    output = true;
                    break;
                case ReservedKeyword { Keyword: Keyword.Into } when depth == 1 && output:
                    output = false;
                    break;
            }
        }
        if (!output)
            return SimulatedSqlException.NestedDmlWithoutOutput();
        if (scope.Position != QueryPosition.InsertSource)
            return SimulatedSqlException.NestedDmlOutsideInsertSource();
        if (context.NestedWrite is not null)
            return SimulatedSqlException.NestedDmlInsideNestedDml();
        context.RestoreCheckpoint(start);
        return null;
    }

    /// <summary>
    /// A DML statement nested as an <c>INSERT … SELECT</c>'s source
    /// (composable DML), with the cursor on its keyword: parsed now, run
    /// when the outer statement reads the rows it sends through its
    /// <c>OUTPUT</c>, which become the derived table's (see
    /// <see cref="Simulation.RunNestedWrite"/>).
    /// </summary>
    private static FromSource NestedWriteSource(ParserContext context)
    {
        var statement = context.Batch.CurrentStatement;
        var (doneKind, doneCount, outputShape) = (statement.DoneKind, statement.DoneCount, statement.ClientOutputShape);
        statement.ClientOutputShape = null;
        var plan = Simulation.ParseNestedWrite(context);
        var (schema, names) = statement.ClientOutputShape ?? throw SimulatedSqlException.NestedDmlWithoutOutput();
        (statement.DoneKind, statement.DoneCount, statement.ClientOutputShape) = (doneKind, doneCount, outputShape);
        statement.ReadsNestedWrite = true;
        statement.NestedWritePlan = plan;
        var rows = new Selection(schema, names, hasOrderBy: false, hasTopOrOffsetOrFetch: false,
            rowSource: (batch, _) => plan is null ? [] : Simulation.RunNestedWrite(batch, plan));
        var source = DerivedTableSource(context, rows, derivedFlattens: false);
        source.ReadsNestedWrite = true;
        return source;
    }

    /// <summary>
    /// The mask of column <paramref name="column"/> of a <c>VALUES</c>
    /// constructor: a cell reading an enclosing query's masked column, or
    /// holding a subquery that reads one of its own, masks the column as a set
    /// operation's branches do (probed 2026-09-29 against SQL Server 2025:
    /// <c>(VALUES (t.s), ('z')) x(v)</c>).
    /// </summary>
    internal static DataMask? ValuesColumnMask(ParserContext context, List<Expression[]> tuples, int column, Func<MultiPartName, SqlType> typeResolver)
    {
        if (!context.Batch.Connection.Simulation.TracksColumnReads)
            return null;
        DataMask? mask = null;
        foreach (var tuple in tuples)
            mask = DataMask.Merge(mask, DataMask.Of(tuple[column], context.OuterMaskResolver ?? (static _ => null), cell => cell.GetSqlType(context.Batch, typeResolver)));
        return mask;
    }

    /// <summary>
    /// The type of each column of a <c>VALUES</c> list, in <c>FROM</c> or a
    /// <c>MERGE</c>'s <c>USING</c>. Real unifies the rows as a UNION ALL would,
    /// so an untyped NULL cell yields to its typed siblings and an integer
    /// literal sizes against a decimal one (probe-confirmed 2026-09-23:
    /// <c>(VALUES ('a'), (NULL))</c> is varchar, <c>(VALUES (1), (2.5))</c>
    /// numeric(2, 1)). <paramref name="untypedNull"/> marks the columns of
    /// nothing else.
    /// </summary>
    internal static SqlType[] UnifyValuesColumns(
        List<Expression[]> tuples, int arity, BatchContext batch, Func<MultiPartName, SqlType> resolveType, out bool[] untypedNull)
    {
        var schema = new SqlType[arity];
        var cells = new (SqlType, int, Expression)[tuples.Count];
        untypedNull = new bool[arity];
        for (var c = 0; c < arity; c++)
        {
            var count = 0;
            foreach (var tuple in tuples)
            {
                var cell = tuple[c];
                if (!Expression.IsUntypedNullLiteral(cell))
                    cells[count++] = (cell.GetSqlType(batch, resolveType), Expression.IntegerLiteralDigits(cell), cell);
            }
            schema[c] = SqlType.PromoteBranches(cells.AsSpan(0, count));
            // The rows settle one collation per column as a UNION ALL's
            // branches do, so two that disagree refuse or leave it unresolved
            // (probed 2026-10-02 against SQL Server 2025: two explicit
            // COLLATE cells are Msg 468 naming UNION ALL).
            if (schema[c].Category == SqlTypeCategory.String)
            {
                SqlType? settled = null;
                for (var i = 0; i < count; i++)
                {
                    var cellType = cells[i].Item1;
                    if (cellType.Category == SqlTypeCategory.String)
                        settled = settled is null ? cellType : UnresolvedCollation.Settle(schema[c], settled, cellType, "UNION ALL");
                }
                if (settled is not null && UnresolvedCollation.On(settled) is { } unresolved)
                    schema[c] = unresolved.Mark(schema[c]);
            }
            untypedNull[c] = count == 0;
        }
        return schema;
    }

    /// <summary>
    /// Parses a table-value-constructor derived table:
    /// <c>(VALUES (row), (row), …) alias(col, col, …)</c>. Entered with the
    /// cursor on the <c>VALUES</c> keyword (the caller has consumed the opening
    /// <c>(</c> and matched the keyword). On return the cursor sits at the
    /// first un-consumed token after the alias's column list (WHERE / JOIN /
    /// comma / <c>)</c> / <c>;</c> / null). The alias and its column-alias list
    /// are both required — real SQL Server raises <strong>Msg 102</strong>
    /// (no alias) or <strong>Msg 8155</strong> (no column list). Per-column
    /// result types promote across rows exactly like set-op / CASE branches
    /// (<see cref="SqlType.Promote"/>); the resulting plan defers to
    /// <see cref="ForValuesConstructor"/> so a VALUES source under APPLY can
    /// correlate to the outer row.
    /// </summary>
    private static FromSource ParseValuesDerivedTable(ParserContext context, Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        // ParseValuesTuples enters on VALUES and leaves the cursor on the token
        // after the last tuple's ')', which must be the (VALUES …) wrapper's
        // closing ')'. A subquery in a cell reads the same scope a bare cell
        // reference does — under APPLY, the left side.
        List<Expression[]> tuples;
        // A VALUES derived table is a nested query to the sequence refusals
        // (Msg 11719, probed 2026-10-04 against SQL Server 2025).
        using (ParserScope.Enter(ref context.OuterTypeResolver, outerTypeResolver ?? context.OuterTypeResolver))
        using (context.EnterNextValueForScope(NextValueForScope.Nested))
        {
            tuples = Simulation.ParseValuesTuples(context);
        }
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // Every row must have the same column count (Msg 10709).
        var arity = tuples[0].Length;
        for (var i = 1; i < tuples.Count; i++)
        {
            if (tuples[i].Length != arity)
                throw SimulatedSqlException.TableValueConstructorRowArityMismatch().PinLine(context.Token!.LineNumber + context.Batch.LineOffset);
        }

        // ConsumeOptionalAlias expects the cursor on the closing ')'; it
        // advances past it and consumes `AS alias` / bare `alias`. A VALUES
        // derived table requires the alias (Msg 102 near ')' otherwise).
        var alias = ConsumeOptionalAlias(context)
            ?? throw SimulatedSqlException.SyntaxErrorNear(context);

        // The column-alias list is mandatory (Msg 8155 when absent).
        if (context.Token is not Operator { Character: '(' })
            throw SimulatedSqlException.NoColumnNameSpecified(1, alias);
        var columnNames = ParseColumnAliasList(context);
        // No TABLESAMPLE here either, as for a query derived table.
        if (context.Token is ReservedKeyword { Keyword: Keyword.TableSample } tableSample)
            throw SimulatedSqlException.SyntaxErrorNearKeyword(tableSample);

        // Msg 8158 (rows wider than the list) / Msg 8159 (rows narrower).
        if (arity > columnNames.Length)
            throw SimulatedSqlException.HasMoreColumnsThanColumnList(alias);
        if (arity < columnNames.Length)
            throw SimulatedSqlException.HasFewerColumnsThanColumnList(alias);

        // Per-column type promotion across every row's cell — mirrors the
        // set-op / CASE joint-envelope rule. Correlated cell references
        // (a VALUES source under APPLY) resolve through the chained outer
        // type resolver.
        SqlType TypeResolver(MultiPartName name) =>
            outerTypeResolver is not null
                ? outerTypeResolver(name)
                : throw SimulatedSqlException.InvalidColumnName(name);
        var schema = UnifyValuesColumns(tuples, arity, context.Batch, TypeResolver, out var untypedNull);

        // Per-column nullability = OR across every row's cell: a VALUES column
        // is NOT NULL only when no row supplies a nullable expression there, so
        // `(VALUES('a'),('b')) v(n)` reports n NOT NULL while `(VALUES(1),(NULL))`
        // stays nullable (probe-confirmed against SQL Server 2025; the outer
        // single-source projection surfaces it as the COLMETADATA fNullable flag
        // go-mssqldb / tedious expose). A correlated cell reference reads as
        // the applied column does.
        var cellNullability = new NullabilityContext(context.Batch, context.AppliedColumnIsNullable ?? (static _ => true), TypeResolver);
        var columns = new HeapColumn[arity];
        for (var c = 0; c < arity; c++)
        {
            var nullable = false;
            for (var i = 0; i < tuples.Count && !nullable; i++)
                nullable = tuples[i][c].ResultIsNullable(cellNullability);
            // The first decimal-family row names the column, as the first such
            // branch of a set operation does (probed 2026-09-24).
            var spelledNumeric = false;
            if (schema[c] is DecimalSqlType)
            {
                foreach (var tuple in tuples)
                {
                    if (tuple[c].GetSqlType(context.Batch, TypeResolver) is DecimalSqlType)
                    {
                        spelledNumeric = tuple[c].ResultReportsNumeric;
                        break;
                    }
                }
            }
            columns[c] = new HeapColumn(columnNames[c], schema[c], maxLength: null, nullable: nullable, spelledNumeric: spelledNumeric)
            {
                IsUntypedNull = untypedNull[c],
                DerivedMask = ValuesColumnMask(context, tuples, c, TypeResolver),
            };
        }

        var constructor = ForValuesConstructor(schema, columnNames, tuples);
        EncryptionDeduction.NoteConstructor(constructor, tuples);
        constructor.OutputKeys = ConstantRowKeys(tuples, arity, context.Batch);
        return new FromSource(
            qualifier: alias,
            columnNames: columnNames,
            columns: columns,
            storedSchema: columns,
            storageOrdinals: null,
            lobStore: null,
            rows: [],
            lateralPlan: constructor)
        {
            ConstructsRows = true,
            ConstructorReadsOuterRow = tuples.Exists(static tuple => Array.Exists(tuple, static cell => cell.ReadsAnyColumn())),
        };
    }


    /// <summary>
    /// The column names of a derived table or common table expression written
    /// without a list of them, where each column has to have a name (Msg 8155
    /// for those without, probed 2026-09-27 and, for a CTE nothing reads as
    /// for any other, 2026-12-27 against SQL Server 2025) and no two the same.
    /// </summary>
    internal static string[] SettleOwnColumnNames(ParserContext context, string[] projectedNames, string qualifier)
    {
        List<int>? unnamed = null;
        for (var i = 0; i < projectedNames.Length; i++)
        {
            if (string.IsNullOrEmpty(projectedNames[i]))
                (unnamed ??= []).Add(i + 1);
        }
        if (unnamed is not null)
        {
            // Real reports it and binds on: the unnamed columns just can't
            // be referenced (probed 2026-09-27: `SELECT x1 FROM (SELECT 1)
            // d` is Msg 8155 then Msg 207).
            if (context.Batch.BindErrors is not { } report || (context.Token is not null && !report.Covers(context.Token)))
                throw SimulatedSqlException.NoColumnNamesSpecified(unnamed, qualifier);
            report.Record(SimulatedSqlException.NoColumnNamesSpecified(unnamed, qualifier), context.Token?.StartIndex ?? (report.Command.Length - 1));
            return projectedNames;
        }
        // The projection's own names must be distinct too (probed
        // 2026-09-24: `(SELECT 1 x, 2 x) d` is Msg 8156).
        return RejectRepeatedColumnName(context, projectedNames, qualifier);
    }

    /// <summary>
    /// Applies a derived table's optional column-alias list —
    /// <c>(SELECT …) s(a, b)</c> — which renames every output column,
    /// overriding whatever the inner projection called them. Entered with the
    /// cursor wherever <see cref="ConsumeOptionalAlias"/> left it; consumes
    /// the list when one is present and returns the effective names.
    /// </summary>
    /// <remarks>
    /// Probe-confirmed against SQL Server 2025: a list shorter than the
    /// projection is <strong>Msg 8158</strong>, longer is <strong>Msg
    /// 8159</strong>, and a repeated name is <strong>Msg 8156</strong>.
    /// With no list, every column must already have a name — an unnamed one is
    /// <strong>Msg 8155</strong>, reported once per unnamed column.
    /// </remarks>
    private static string[] ResolveDerivedTableColumnNames(ParserContext context, string[] projectedNames, string? qualifier)
    {
        if (qualifier is null)
            return projectedNames;

        if (context.Token is not Operator { Character: '(' })
            return SettleOwnColumnNames(context, projectedNames, qualifier);

        var renamed = ParseColumnAliasList(context);
        if (projectedNames.Length > renamed.Length)
            throw SimulatedSqlException.HasMoreColumnsThanColumnList(qualifier);
        if (projectedNames.Length < renamed.Length)
            throw SimulatedSqlException.HasFewerColumnsThanColumnList(qualifier);
        return RejectRepeatedColumnName(context, renamed, qualifier);
    }

    /// <summary>Returns <paramref name="names"/>, raising Msg 8156 for the first one repeated.</summary>
    private static string[] RejectRepeatedColumnName(ParserContext context, string[] names, string qualifier)
    {
        var naming = context.CurrentDatabase.Naming;
        for (var i = 0; i < names.Length; i++)
        {
            for (var j = 0; j < i; j++)
            {
                if (MultiPartName.Same(naming, names[i], names[j]))
                    throw SimulatedSqlException.ColumnSpecifiedMultipleTimes(names[i], qualifier);
            }
        }
        return names;
    }

    /// <summary>
    /// Parses a parenthesized column-alias list <c>(col, col, …)</c> — the
    /// name list a VALUES derived table (or any aliased rowset) attaches to
    /// rename its columns. Entered with the cursor on the opening <c>(</c>;
    /// on return the cursor sits at the first token after the closing
    /// <c>)</c>. Each name is an identifier (bare or bracketed); anything
    /// else raises <strong>Msg 102</strong>.
    /// </summary>
    private static string[] ParseColumnAliasList(ParserContext context)
    {
        var names = new List<string>();
        while (true)
        {
            if (context.GetNextRequired() is not Name columnName)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            names.Add(columnName.Value);
            var separator = context.GetNextRequired();
            if (separator is Operator { Character: ')' })
                break;
            if (separator is not Operator { Character: ',' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.MoveNextOptional();
        return [.. names];
    }

    /// <summary>
    /// Consumes the optional inline join-algorithm hint that may sit between a
    /// join type and <c>JOIN</c> — <c>INNER MERGE JOIN</c>,
    /// <c>LEFT OUTER HASH JOIN</c>, <c>FULL LOOP JOIN</c>. Accept-and-discard:
    /// the hint names the physical operator real should use, and the simulator
    /// picks its own strategy, so it cannot change an answer (probe-confirmed —
    /// hinted and unhinted forms return identical rows).
    /// </summary>
    /// <remarks>
    /// Real accepts all four hints against every join type, including the
    /// combinations that look implausible (<c>FULL LOOP JOIN</c> is legal), and
    /// requires the type keyword: a bare <c>HASH JOIN</c> or <c>MERGE JOIN</c>
    /// is refused, and so is <c>CROSS MERGE JOIN</c>, which is why neither the
    /// CROSS arm nor the bare-<c>JOIN</c> arm calls this. A word here that
    /// isn't a hint is Msg 155 rather than the generic syntax error, and a
    /// second hint is Msg 102 on the second one.
    /// </remarks>
    /// <param name="context">Parser state, after the join type.</param>
    /// <param name="outer">Whether the join is an outer one, which takes no <c>REMOTE</c> (Msg 1072).</param>
    /// <param name="algorithm">The algorithm the hint names; <see cref="JoinAlgorithms.None"/> for none or <c>REMOTE</c>.</param>
    /// <param name="remote">Whether the hint is <c>REMOTE</c>.</param>
    private static void ConsumeOptionalJoinHint(ParserContext context, bool outer, out JoinAlgorithms algorithm, out bool remote)
    {
        algorithm = JoinHintAlgorithm(context.Token, out remote);
        if (algorithm == JoinAlgorithms.None && !remote)
        {
            // Only a bare identifier reaches Msg 155, and only where JOIN or
            // another name follows it; before anything else the syntax error
            // is at that token (probed 2026-10-21 against SQL Server 2025:
            // `LEFT zz OUTER JOIN` is Msg 156 near OUTER). A reserved keyword
            // here is the ordinary "that isn't JOIN" syntax error the caller
            // raises.
            if (context.Token is UnquotedString word)
            {
                context.MoveNextRequired();
                throw context.Token is ReservedKeyword { Keyword: Keyword.Join } or Name
                    ? SimulatedSqlException.NotARecognizedJoinOption(word.Value)
                    : SimulatedSqlException.SyntaxErrorNear(context);
            }
            return;
        }
        if (remote && outer)
            throw SimulatedSqlException.RemoteHintOnOuterJoin();
        var hintText = context.Token!.Source.ToString();
        context.MoveNextRequired();
        if (JoinHintAlgorithm(context.Token, out var again) != JoinAlgorithms.None || again)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        // A hint with a name rather than JOIN after it is itself refused as
        // the word that opens no join (probed 2026-10-21 against SQL Server
        // 2025: `INNER HASH zz JOIN` is Msg 155 on 'hash').
        if (context.Token is Name)
            throw SimulatedSqlException.NotARecognizedJoinOption(hintText);
        // A hint fixes the join order, which real reports with Msg 8625 as
        // the statement compiles (probed 2026-10-01 against SQL Server 2025);
        // the statement's end sends it, an OPTION (FORCE ORDER) withholding it.
        context.JoinOrderEnforced = true;
    }

    private static JoinAlgorithms JoinHintAlgorithm(Token? token, out bool remote)
    {
        remote = false;
        switch (token)
        {
            case ReservedKeyword { Keyword: Keyword.Merge }:
                return JoinAlgorithms.Merge;
            case UnquotedString word when BuiltInToken.Equals(word.Value, "HASH"):
                return JoinAlgorithms.Hash;
            case UnquotedString word when BuiltInToken.Equals(word.Value, "LOOP"):
                return JoinAlgorithms.Loop;
            case UnquotedString word when BuiltInToken.Equals(word.Value, "REMOTE"):
                remote = true;
                return JoinAlgorithms.None;
            default:
                return JoinAlgorithms.None;
        }
    }

    /// <summary>
    /// If <see cref="ParserContext.Token"/> is one of the JOIN-introducing
    /// keywords (<c>INNER</c> / <c>LEFT</c> / <c>RIGHT</c> / <c>FULL</c> /
    /// <c>CROSS</c> / bare <c>JOIN</c>), consumes it (plus an optional
    /// <c>OUTER</c> after LEFT/RIGHT/FULL, an optional join-algorithm hint,
    /// and the required <c>JOIN</c> keyword) and returns the join kind.
    /// Returns false otherwise (no advancement).
    /// </summary>
    private static bool TryParseJoinKeyword(ParserContext context, out JoinKind kind, out JoinAlgorithms algorithm, out bool remote)
    {
        kind = JoinKind.Inner;
        algorithm = JoinAlgorithms.None;
        remote = false;
        if (context.Token is not ReservedKeyword keyword)
            return false;

        switch (keyword.Keyword)
        {
            case Keyword.Inner:
                context.MoveNextRequired();
                ConsumeOptionalJoinHint(context, outer: false, out algorithm, out remote);
                if (context.Token is not ReservedKeyword { Keyword: Keyword.Join })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                kind = JoinKind.Inner;
                return true;

            case Keyword.Join:
                kind = JoinKind.Inner;
                return true;

            case Keyword.Left:
                context.MoveNextRequired();
                if (context.Token is ReservedKeyword { Keyword: Keyword.Outer })
                    context.MoveNextRequired();
                ConsumeOptionalJoinHint(context, outer: true, out algorithm, out remote);
                if (context.Token is not ReservedKeyword { Keyword: Keyword.Join })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.RecursiveBranchConstructs.OuterJoin = true;
                kind = JoinKind.Left;
                return true;

            case Keyword.Right:
                context.MoveNextRequired();
                if (context.Token is ReservedKeyword { Keyword: Keyword.Outer })
                    context.MoveNextRequired();
                ConsumeOptionalJoinHint(context, outer: true, out algorithm, out remote);
                if (context.Token is not ReservedKeyword { Keyword: Keyword.Join })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.RecursiveBranchConstructs.OuterJoin = true;
                kind = JoinKind.Right;
                return true;

            case Keyword.Full:
                context.MoveNextRequired();
                if (context.Token is ReservedKeyword { Keyword: Keyword.Outer })
                    context.MoveNextRequired();
                ConsumeOptionalJoinHint(context, outer: true, out algorithm, out remote);
                if (context.Token is not ReservedKeyword { Keyword: Keyword.Join })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.RecursiveBranchConstructs.OuterJoin = true;
                kind = JoinKind.Full;
                return true;

            case Keyword.Cross:
                context.MoveNextRequired();
                if (context.Token is ReservedKeyword { Keyword: Keyword.Join })
                {
                    kind = JoinKind.Cross;
                    return true;
                }
                if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Apply })
                {
                    kind = JoinKind.CrossApply;
                    return true;
                }
                // CROSS takes no join-algorithm hint (real refuses
                // `CROSS MERGE JOIN`), and names the offending word as a
                // keyword when it is one — MERGE being the case that reaches
                // here in practice.
                throw context.Token is ReservedKeyword crossKeyword
                    ? SimulatedSqlException.SyntaxErrorNearKeyword(crossKeyword)
                    : SimulatedSqlException.SyntaxErrorNear(context);

            // OUTER as a leading keyword introduces OUTER APPLY (the
            // LEFT/RIGHT/FULL OUTER forms consume OUTER inside their own
            // cases above). The cursor is on OUTER; advance and require APPLY.
            case Keyword.Outer:
                context.MoveNextRequired();
                if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Apply })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                kind = JoinKind.OuterApply;
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Consumes an optional <c>AS alias</c> after a FROM source. Returns the
    /// alias text if present, null otherwise. On entry, the FROM source
    /// (table name or derived-table closing <c>)</c>) is the current token;
    /// this advances past it, optionally past <c>AS alias</c> or a bare
    /// <c>alias</c> (the implicit alias form), and leaves the cursor at
    /// the next un-consumed lookahead position (typically WHERE / GROUP /
    /// HAVING / ORDER / JOIN keywords / ; / null).
    /// </summary>
    internal static string? ConsumeOptionalAlias(ParserContext context)
    {
        var nextToken = context.GetNextOptional();
        if (nextToken is ReservedKeyword { Keyword: Keyword.As })
        {
            var alias = context.GetNextRequired<Name>().Value;
            context.MoveNextOptional();
            return alias;
        }
        // Bare-Name alias form (without the AS keyword): "FROM t a JOIN ..."
        // SQL Server accepts this as an alias — except a `WINDOW <name> AS (`
        // clause head, which is not an alias (WINDOW is otherwise a valid alias).
        if (nextToken is Name aliasName && !IsWindowClauseAhead(context) && nextToken is not UnquotedString { IsLabelDeclaration: true })
        {
            context.MoveNextOptional();
            return aliasName.Value;
        }
        return null;
    }

    /// <summary>
    /// Variant of <see cref="ConsumeOptionalAlias"/> for callers whose FROM
    /// source has already advanced the cursor to the post-source lookahead
    /// token (e.g. after a FOR SYSTEM_TIME clause): the current token is the
    /// alias candidate, so this checks it in place rather than advancing first.
    /// Leaves the cursor at the next un-consumed lookahead position, matching
    /// <see cref="ConsumeOptionalAlias"/>'s post-condition.
    /// </summary>
    internal static string? ConsumeOptionalAliasAtCurrent(ParserContext context)
    {
        if (context.Token is ReservedKeyword { Keyword: Keyword.As })
        {
            var alias = context.GetNextRequired<Name>().Value;
            context.MoveNextOptional();
            return alias;
        }
        if (context.Token is Name aliasName && !IsWindowClauseAhead(context) && context.Token is not UnquotedString { IsLabelDeclaration: true })
        {
            context.MoveNextOptional();
            return aliasName.Value;
        }
        return null;
    }

    /// <summary>
    /// Yields the CTE binding's current iteration rowset to a recursive
    /// branch's self-reference FromSource. The runtime
    /// <see cref="CteBinding.CurrentIterationRows"/> slot is rebound by
    /// <see cref="FromRecursiveCte"/> between iterations, so each
    /// enumerator created here pulls the per-iteration rowset captured at
    /// iterator-start time.
    /// </summary>
    private static IEnumerable<byte[]> SelfReferenceRows(CteBinding binding)
    {
        var rows = binding.CurrentIterationRows;
        if (rows is null)
            yield break;
        foreach (var row in rows)
            yield return row;
    }
}
