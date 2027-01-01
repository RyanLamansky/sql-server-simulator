using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses a stored body's query — an optional <c>WITH cte [, …]</c> prefix
    /// followed by the <c>SELECT</c> it scopes to — at statement depth. The
    /// seam every body-parse site shares: <c>CREATE</c> / <c>ALTER VIEW</c> and
    /// each later re-parse of a view's stored text (invocation, indexed-view
    /// materialization, shape analysis, base-table collection), the inline
    /// TVF's <c>RETURN</c> body at both create and invoke, and
    /// <c>DECLARE … CURSOR FOR</c>.
    /// </summary>
    /// <remarks>
    /// A body is its own parse unit — the dispatch loop's WITH handling never
    /// sees it, which is why a leading WITH has to be recognized here. The
    /// bindings register on <paramref name="context"/> exactly as a top-level
    /// prefix would, so the CTE resolves through the same FROM-source lookup;
    /// bodies parsed in a child <see cref="BatchContext"/> get a fresh
    /// <see cref="ParserContext"/> per parse, and the one body parsed on the
    /// caller's own context (CREATE VIEW, which must start its batch) is
    /// followed only by the trailing <c>WITH CHECK OPTION</c> scan before the
    /// statement loop clears the slot.
    /// <para>
    /// Positions where a query may <em>not</em> carry a CTE prefix — a derived
    /// table, a scalar subquery, the <c>RETURN (…)</c> expression of a scalar
    /// UDF — keep calling <see cref="Selection.Parse"/> directly and so keep
    /// rejecting the WITH, matching real.
    /// </para>
    /// </remarks>
    internal static Selection ParseBodyQuery(ParserContext context, bool rejectsNextValueFor = false, QueryPosition position = QueryPosition.Statement)
    {
        // A view or function body is one of the constructs real names in
        // Msg 11719, and it refuses the CREATE rather than the later reference
        // (probe-confirmed, with the error attributed to the module).
        using var rejection = ParserScope.Save(ref context.NextValueForRejection);
        if (rejectsNextValueFor)
            context.RaiseNextValueForFloor(NextValueForScope.Nested);
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
            ParseCteBindings(context);
        // The body is a query: anything else opening it is the syntax
        // error at that token (`AS selec 1`, `AS VALUES (1)`; probed
        // 2026-09-25 against SQL Server 2025).
        if (context.Token is not (ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' }))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        return Selection.Parse(context, new QueryScope(position, null));
    }

    /// <summary>
    /// Parses <c>CHANGE_TRACKING_CONTEXT ( @variable | 0x… )</c> from its keyword,
    /// leaving the cursor past the <c>)</c>, and records the value on the
    /// statement frame. The value may only be a variable or a binary literal —
    /// anything else, <c>NULL</c> included, is a syntax error at it — and a
    /// variable must be <c>varbinary</c> or <c>binary</c> of at most 128 bytes
    /// (Msg 22109; probed 2026-09-27 against SQL Server 2025). The statement
    /// parses and runs in one pass, so a variable is read where it stands.
    /// </summary>
    private static void ParseChangeTrackingContext(ParserContext context)
    {
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        SqlValue value;
        switch (context.GetNextRequired())
        {
            case AtPrefixedString variable:
                var reference = new VariableReference(variable, context);
                if (reference.DeclaredType switch
                {
                    VarbinarySqlType varbinary => varbinary.length is < 1 or > 128,
                    BinarySqlType binary => binary.length > 128,
                    _ => true,
                })
                {
                    throw SimulatedSqlException.ChangeTrackingContextTypeInvalid();
                }
                value = context.Batch.IsSkipping ? SqlValue.Null(reference.DeclaredType) : reference.Run(new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), context.Batch));
                break;
            case Literal { Value.Type: VarbinarySqlType } literal:
                value = literal.Value;
                break;
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        if (context.GetNextRequired() is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (!context.Batch.IsSkipping)
            context.Batch.CurrentStatement.ChangeTrackingContext = value.IsNull ? null : value.AsBytes;
    }

    /// <summary>
    /// Parses a <c>WITH [XMLNAMESPACES (…),] cte_name [(col, …)] AS
    /// (SELECT …) [, …]</c> prefix and registers each binding on
    /// <paramref name="context"/>'s <see cref="ParserContext.CteBindings"/> /
    /// <see cref="ParserContext.XmlNamespaces"/>. The bindings live for the
    /// immediately-following statement only — the statement loop clears
    /// the slots on its next iteration.
    /// </summary>
    /// <remarks>
    /// On entry <see cref="ParserContext.Token"/> is the <c>WITH</c>
    /// keyword. On return it sits on the first token of the dispatched
    /// statement (<c>SELECT</c> / <c>INSERT</c> / <c>UPDATE</c> /
    /// <c>DELETE</c> / <c>MERGE</c>) so the surrounding switch can resume
    /// dispatch.
    /// </remarks>
    private static void ParseCteBindings(ParserContext context)
    {
        ParseCteBindingList(context);
        // Only a SELECT's or INSERT's queries read the bodies, through FROM
        // references that record what they read.
        if (context.CteBindings is { } bindings
            && context.Token is ReservedKeyword { Keyword: Keyword.Select or Keyword.Insert } or Operator { Character: '(' })
        {
            foreach (var (_, binding) in bindings)
                binding.TakesReaderDemand = true;
        }
    }

    // A CTE's name compares as an alias does, in the current database's collation.
    private static IEqualityComparer<string> CteNames(ParserContext context) =>
        (IEqualityComparer<string>?)context.CurrentDatabase.Naming ?? BuiltInToken.Comparer;

    private static void ParseCteBindingList(ParserContext context)
    {
        // A browse statement, or a view body it flattens, flattens its CTEs'
        // bodies too; the arming is the query's after them, not theirs to consume.
        var flattensBodies = context.BrowseFlatten || context.BrowseFlattenCtes;
        using var disarmed = ParserScope.Enter(ref context.BrowseFlatten, false);
        var bindings = new Dictionary<string, CteBinding>(CteNames(context));
        context.CteBindings = bindings;

        context.MoveNextRequired();

        // CHANGE_TRACKING_CONTEXT (…) tags the statement's tracked writes, and
        // may lead a CTE list after a comma (probed 2026-09-27 against SQL
        // Server 2025).
        if (context.Token is UnquotedString contextWord && Collation.Baseline.Equals(contextWord.Value, "CHANGE_TRACKING_CONTEXT"))
        {
            // The value is the statement's, read where it stands as the
            // prefix parses, so the statement keeps no plan.
            DisarmCtePrefixPlan(context, TakeCtePrefixPlan(context));
            ParseChangeTrackingContext(context);
            // Only a DML statement or a SELECT may follow (an EXEC is Msg 156
            // at itself; probed 2026-10-04 against SQL Server 2025).
            if (context.Token is ReservedKeyword { Keyword: not (Keyword.Select or Keyword.Insert or Keyword.Update or Keyword.Delete or Keyword.Merge or Keyword.With) } follower)
                throw SimulatedSqlException.SyntaxErrorNearKeyword(follower);
            if (context.Token is not Operator { Character: ',' })
                return;
            context.MoveNextRequired();
        }

        // XMLNAMESPACES leads the WITH prefix — alone, or ahead of a
        // comma-separated CTE list. Real accepts it only in first position (one
        // written after a CTE is Msg 102 near 'XMLNAMESPACES'), and treats the
        // word as a keyword there: `WITH XMLNAMESPACES AS (…)` is a syntax
        // error while the delimited `WITH [XMLNAMESPACES] AS (…)` is an
        // ordinary CTE, so only the unquoted spelling enters the clause.
        if (context.Token is UnquotedString word && Collation.Baseline.Equals(word.Value, "XMLNAMESPACES"))
        {
            context.XmlNamespaces = ForXmlNamespaces.Parse(context);
            // A name after the clause is the syntax error at it, ahead of the
            // query's own checks (probed 2026-10-21 against SQL Server 2025).
            if (context.Token is Name)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (context.Token is not Operator { Character: ',' })
                return;
            context.MoveNextRequired();
        }

        while (true)
        {
            // Past first position the word is still a keyword, so it can't
            // become a CTE name: real reports Msg 102 on it rather than on
            // whatever follows. CHANGE_TRACKING_CONTEXT behaves the same way
            // (probed 2026-09-27 against SQL Server 2025).
            if (context.Token is not Name cteName
                || (context.Token is UnquotedString late
                    && (Collation.Baseline.Equals(late.Value, "XMLNAMESPACES") || Collation.Baseline.Equals(late.Value, "CHANGE_TRACKING_CONTEXT"))))
            {
                throw SimulatedSqlException.SyntaxErrorNear(context);
            }

            if (bindings.ContainsKey(cteName.Value))
                throw SimulatedSqlException.DuplicateCteName(cteName.Value);

            // Msg 10137 names the first CTE a view body declares, whether or
            // not the body's SELECT reaches it (probe-confirmed: a two-CTE
            // body whose SELECT reads only the second still names the first,
            // and an entirely unreferenced CTE names itself).
            if (context.IndexedViewShapeCollector is { } shapeCollector)
                shapeCollector.CteName ??= cteName.Value;

            string[]? renameList = null;
            context.MoveNextRequired();
            if (context.Token is Operator { Character: '(' })
            {
                renameList = ParseCteColumnRenameList(context);
                context.MoveNextRequired();
            }

            if (context.Token is not ReservedKeyword { Keyword: Keyword.As })
                throw SimulatedSqlException.SyntaxErrorNear(context);

            if (context.GetNextRequired() is not Operator { Character: '(' })
                throw SimulatedSqlException.SyntaxErrorNear(context);

            // A body may open with a parenthesized branch,
            // `AS ((SELECT 1) UNION ALL (SELECT 2))`, which the branch parse reads.
            if (context.GetNextRequired() is not (ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' }))
                throw SimulatedSqlException.SyntaxErrorNear(context);

            // Register the sentinel before parsing the body. A self-
            // reference in the first branch resolves to a null-Plan
            // binding without IsRecursivePartParse set, raising Msg 252
            // (no top-level UNION ALL with a valid anchor).
            var binding = new CteBinding(cteName.Value, [], context.CurrentDatabase) { Recursion = context.RecursionOfStatement() };
            bindings[cteName.Value] = binding;
            binding.Body = (context.SaveCheckpoint(), renameList);
            binding.LockHints = context.Batch.InheritedLockHints;

            Selection body;
            using (ParserScope.Enter(ref context.BrowseFlatten, flattensBodies))
                body = ParseCteBodyRecordingReads(context, binding, renameList);
            var browseHidden = body.TrailingHiddenColumnCount;
            // Due with the statement's own, whether a query reads the body or not.
            (binding.HeldBindError, context.PendingBindError) = (context.PendingBindError, null);

            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);

            if (body.HasOrderBy && !body.HasTopOrOffsetOrFetch)
                throw SimulatedSqlException.OrderByInvalidInCte();

            string[] columnNames;
            if (renameList is not null)
            {
                if (renameList.Length < body.Schema.Length - browseHidden)
                    throw SimulatedSqlException.HasMoreColumnsThanColumnList(cteName.Value);
                if (renameList.Length > body.Schema.Length - browseHidden)
                    throw SimulatedSqlException.HasFewerColumnsThanColumnList(cteName.Value);
                columnNames = renameList;
            }
            else
            {
                // A document's column belongs to the client's result alone.
                columnNames = Selection.SettleOwnColumnNames(context, body.IsForClauseDocument ? [""] : body.ColumnNames[..^browseHidden], cteName.Value);
            }
            if (browseHidden > 0)
                columnNames = [.. columnNames, .. Enumerable.Range(columnNames.Length, browseHidden).Select(body.TrailingHiddenName)];

            // The same binding instance stays in the dictionary so
            // self-reference FromSources built during the recursive parse
            // (which captured the binding by reference) keep reading from
            // the same CurrentIterationRows slot. The
            // rename list updates the column names in-place.
            binding.Plan = body;
            binding.ColumnNames = columnNames;

            context.MoveNextRequired();
            if (context.Token is not Operator { Character: ',' })
                break;
            context.MoveNextRequired();
        }
    }

    /// <summary>
    /// <paramref name="binding"/> as a reference carrying <paramref name="hints"/>
    /// reads it: with its body parsed again under their lock hints, and those
    /// the reference is itself read through, which reach the tables it reads
    /// while the statement's other references read it without them (probed
    /// 2026-12-25 against SQL Server 2025). A recursive one, whose iterations
    /// its own binding carries, and one whose bind has errors to report answer
    /// as they are.
    /// </summary>
    internal static CteBinding CteUnderLockHints(ParserContext context, CteBinding binding, in Selection.TableHintInfo hints)
    {
        var lockHints = hints.LockHints.Beneath(context.Batch.InheritedLockHints);
        if (binding.Plan is null || context.Batch.BindErrors is { Count: > 0 })
            return binding;
        if (ParsedUnderLockHints(binding, lockHints) is { } known)
            return known;
        // The CTEs a body reads are parsed ahead of it, so a long chain of them
        // is parsed one at a time rather than each within the one that reads it.
        var pending = new Stack<(CteBinding Cte, Selection.TableHintInfo LockHints)>([(binding, lockHints)]);
        while (pending.TryPeek(out var next))
        {
            if (ParsedUnderLockHints(next.Cte, next.LockHints) is not null)
            {
                _ = pending.Pop();
                continue;
            }
            var ahead = pending.Count;
            foreach (var (read, readHints) in next.Cte.Reads)
            {
                var beneath = readHints.Beneath(next.LockHints);
                if (ParsedUnderLockHints(read, beneath) is null)
                {
                    pending.Push((read, beneath));
                    break;
                }
            }
            if (pending.Count == ahead)
                ParseAgainUnderLockHints(context, next.Cte, next.LockHints);
        }
        return ParsedUnderLockHints(binding, lockHints)!;
    }

    /// <summary>
    /// <paramref name="binding"/>, or the parse of its body its references
    /// under <paramref name="lockHints"/> share; null where there is none.
    /// </summary>
    private static CteBinding? ParsedUnderLockHints(CteBinding binding, in Selection.TableHintInfo lockHints)
    {
        if (binding.IsRecursive || lockHints.LocksAs(binding.LockHints))
            return binding;
        foreach (var parsed in binding.UnderLockHints)
        {
            if (parsed.LockHints.LocksAs(lockHints))
                return parsed;
        }
        return null;
    }

    private static void ParseAgainUnderLockHints(ParserContext context, CteBinding binding, in Selection.TableHintInfo lockHints)
    {
        // The body sees the CTEs ahead of its own.
        var visible = new Dictionary<string, CteBinding>(CteNames(context));
        foreach (var (name, sibling) in context.CteBindings!)
        {
            if (ReferenceEquals(sibling, binding))
                break;
            visible[name] = sibling;
        }
        var again = new CteBinding(binding.Name, binding.ColumnNames, binding.Database) { Original = binding, Body = binding.Body, LockHints = lockHints, TakesReaderDemand = binding.TakesReaderDemand, Recursion = binding.Recursion };
        var reference = context.SaveCheckpoint();
        using var bindings = ParserScope.Enter(ref context.CteBindings, visible);
        using var beneath = ParserScope.Enter(ref context.Batch.InheritedLockHints, lockHints);
        try
        {
            context.RestoreCheckpoint(binding.Body.Start);
            again.Plan = ParseCteBodyRecordingReads(context, again, binding.Body.RenameList);
            again.ColumnNames = binding.ColumnNames;
        }
        finally
        {
            context.RestoreCheckpoint(reference);
        }
        binding.UnderLockHints.Add(again);
    }

    /// <summary>
    /// Parses a CTE body under a securable sink of its own and attaches the
    /// result to the body plan. A CTE body reaches
    /// <see cref="Selection.ParseIntersectChain"/> directly rather than through
    /// the query-expression entry that creates the sink, so without this its
    /// reads are recorded nowhere; the referencing FROM source folds the
    /// attached list into the statement's, where the ordinary execution-time
    /// SELECT check picks it up.
    /// </summary>
    private static Selection ParseCteBodyRecordingReads(ParserContext context, CteBinding binding, string[]? renameList)
    {
        using var securables = ParserScope.Enter(ref context.SecurableSink, []);
        using var readColumns = ParserScope.Enter(ref context.ReadColumnSink, []);
        using var readCtes = ParserScope.Enter(ref context.CteReadSink, binding.Reads);
        // Real refuses NEXT VALUE FOR inside a common table expression by
        // name (Msg 11719, probe-confirmed) — over the body's whole parse,
        // not merely its clauses.
        Selection body;
        using (context.EnterNextValueForScope(NextValueForScope.Nested))
        {
            body = ParseCteBody(context, binding, renameList);
        }

        if (context.SecurableSink is { Count: > 0 } bodySecurables)
            body.ReferencedSecurables = bodySecurables;
        if (context.ReadColumnSink is { Count: > 0 } bodyReadColumns)
            body.ReadColumnsByObject = bodyReadColumns;
        return body;
    }

    /// <summary>
    /// Parses a CTE body as a sequence of UNION / UNION ALL branches,
    /// detecting recursion via per-branch self-reference tracking. Each
    /// branch parses through <see cref="Selection.ParseIntersectChain"/> so
    /// nested INTERSECT (the higher-precedence set op) composes
    /// transparently inside a single branch.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Anchor branches (no self-reference) precede recursive branches (one
    /// self-reference each); ordering is enforced via Msg 247. The anchors
    /// settle their types among themselves as any <c>UNION ALL</c> does, and
    /// each recursive branch must match them column-for-column (Msg 240).
    /// </para>
    /// <para>
    /// A recursive member sees the CTE's columns under the names the
    /// <c>WITH cte (a, b, …)</c> list declares, not the names the anchor's own
    /// projection carries — which is what lets AdventureWorks'
    /// <c>uspGetBillOfMaterials</c> family write <c>[RecursionLevel] + 1</c>
    /// against an anchor whose matching column is the unaliased literal
    /// <c>0</c>. So the list installs before the recursive branches parse.
    /// Real still reports the arity mismatch (Msg 8158 / 8159) only after the
    /// whole body binds — a recursive member naming a declared column resolves
    /// against the list whatever its length — so a list that disagrees with the
    /// anchor is resized here and left for the caller's check to reject.
    /// </para>
    /// </remarks>
    private static Selection ParseCteBody(ParserContext context, CteBinding binding, string[]? renameList)
    {
        // A FORCESEEK the body can't honor alone is judged where the CTE is read.
        using var seekDeferrable = Parser.ParserScope.Enter(ref context.ForceSeekDeferrable, true);
        var scope = QueryScope.Nested(QueryPosition.Derived, null);
        var firstBranch = Selection.ParseIntersectChain(context, scope, isFirstBranch: true);

        var branches = new List<(Selection plan, bool selfRef, SetOpKind op)>
        {
            (firstBranch, false, SetOpKind.UnionAll),
        };

        binding.Schema = firstBranch.Schema;
        binding.Masks = firstBranch.ColumnMasks;
        binding.ColumnNames = renameList is null
            ? firstBranch.ColumnNames
            : ResizeCteColumnNames(renameList, firstBranch.ColumnNames);
        binding.IsRecursivePartParse = true;
        // The branches ahead of the first recursive one, or the whole body.
        var anchor = firstBranch;
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? unfolded = null;

        try
        {
            var previous = firstBranch;
            var members = new List<(Selection Member, int References)>();
            while (context.Token is ReservedKeyword { Keyword: Keyword.Union or Keyword.Except } op)
            {
                // A branch ahead of a set operator orders itself only beside a
                // TOP or OFFSET, Msg 1033 otherwise, as a derived table's does.
                Selection.SettleBranchOrdering(context, scope, previous, op);
                SetOpKind kind;
                if (op.Keyword == Keyword.Union)
                {
                    context.MoveNextRequired();
                    if (context.Token is ReservedKeyword { Keyword: Keyword.All })
                    {
                        kind = SetOpKind.UnionAll;
                        context.MoveNextRequired();
                    }
                    else
                    {
                        kind = SetOpKind.Union;
                    }
                }
                else
                {
                    kind = SetOpKind.Except;
                    context.MoveNextRequired();
                }

                binding.SelfReferenceCountInCurrentBranch = 0;
                context.RecursiveBranchConstructs = default;
                Selection branch;
                using (ParserScope.Enter(ref context.LaterSetOperationBranch, true))
                    branch = Selection.ParseIntersectChain(context, scope, isFirstBranch: false);
                previous = branch;
                var selfRefCount = binding.SelfReferenceCountInCurrentBranch;
                members.Clear();
                if (kind == SetOpKind.UnionAll && selfRefCount > 0)
                    branch.AddUnionAllMembers(members);
                // What only some other shape of query holds stays one member.
                if (members.Count == 0 || members.Sum(static member => member.References) != selfRefCount)
                {
                    members.Clear();
                    members.Add((branch, selfRefCount));
                }
                if (members.Exists(static member => member.References > 1))
                    throw SimulatedSqlException.RecursiveCteMultipleReferences(binding.Name);
                if (selfRefCount > 0)
                    RejectRecursiveMemberConstructs(context.RecursiveBranchConstructs, binding.Name);

                foreach (var (member, references) in members)
                {
                    branches.Add((member, references > 0, kind));
                    if (references > 0)
                        continue;
                    binding.Masks = Selection.CombinedMasks(binding.Masks, member.ColumnMasks, binding.Schema.Length);
                    try
                    {
                        if (unfolded is null)
                            anchor = Selection.CombineSetOps(anchor, member, kind, namesOwnCollation: false);
                        binding.Schema = anchor.Schema;
                    }
                    catch (SimulatedSqlException error)
                    {
                        // Raised once the rest of the body has parsed.
                        unfolded = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
                    }
                }
            }
            // An ORDER BY after the last branch orders the whole body, which
            // a CTE refuses without a TOP or OFFSET as for a single query.
            if (branches.Count > 1)
                Selection.SettleBranchOrdering(context, scope, previous, setOperator: null);
        }
        finally
        {
            binding.IsRecursivePartParse = false;
            binding.SelfReferenceCountInCurrentBranch = 0;
        }

        var hasRecursive = false;
        for (var i = 0; i < branches.Count; i++)
        {
            if (branches[i].selfRef) { hasRecursive = true; break; }
        }

        if (!hasRecursive)
        {
            unfolded?.Throw();
            return Selection.ParseOptionalForClause(context, Selection.KeyConstantBranches(anchor), scope, branches.Count > 1 || firstBranch.IsSetOperationResult);
        }

        binding.IsRecursive = true;
        _ = Selection.ParseOptionalForClause(context, firstBranch, scope, isSetOperation: true);

        // Recursive CTE — every operator from the first recursive branch on
        // must be UNION ALL (Msg 252), where the anchors may combine by any
        // (probed 2026-12-27 against SQL Server 2025); type equality strict
        // per column (Msg 240); anchor branches must precede recursive
        // branches (Msg 247).
        for (var i = branches.FindIndex(1, static branch => branch.selfRef); i < branches.Count; i++)
        {
            if (branches[i].op != SetOpKind.UnionAll)
                throw SimulatedSqlException.RecursiveCteMissingUnionAll(binding.Name);
        }

        var recursives = new List<Selection>();
        var seenRecursive = false;
        foreach (var (plan, selfRef, _) in branches)
        {
            if (selfRef)
            {
                seenRecursive = true;
                recursives.Add(plan);
            }
            else if (seenRecursive)
            {
                throw SimulatedSqlException.AnchorAfterRecursive(binding.Name);
            }
        }

        // Strict type-equality between the anchor and every recursive branch
        // (Msg 240) — recursive CTEs don't get the Promote-style widening
        // that regular UNION ALL applies.
        unfolded?.Throw();
        foreach (var recursive in recursives)
            ValidateRecursiveBranchTypes(recursive, anchor.Schema, binding.ColumnNames, binding.Name);

        // A recursive-CTE plan mutates its CteBinding at EXECUTION time
        // (CurrentIterationRows rebinds between iterations), so a plan-cached
        // copy replayed by two commands concurrently would cross-feed
        // iteration rowsets. Disqualify the batch from plan-cache promotion —
        // each execution re-parses and owns a fresh binding. (A FROM-less
        // anchor already disqualified via BuildSynthesizedSqlRow; this covers
        // the FROM-ful-anchor shape.)
        context.Batch.HasSessionScopedReference = true;

        return Selection.FromRecursiveCte(anchor, [.. recursives], binding);
    }

    /// <summary>
    /// The declared column names a self-reference exposes, sized to the
    /// anchor's own column count. Returns <paramref name="renameList"/> itself
    /// when the two already agree, which is every well-formed CTE; a list that
    /// disagrees is truncated or padded from <paramref name="anchorNames"/> so
    /// the FromSource's names and columns stay the same length until the
    /// caller's Msg 8158 / 8159 check rejects the statement.
    /// </summary>
    private static string[] ResizeCteColumnNames(string[] renameList, string[] anchorNames)
    {
        if (renameList.Length == anchorNames.Length)
            return renameList;
        var sized = new string[anchorNames.Length];
        for (var i = 0; i < sized.Length; i++)
            sized[i] = i < renameList.Length ? renameList[i] : anchorNames[i];
        return sized;
    }

    private static void ValidateRecursiveBranchTypes(Selection branch, Storage.SqlType[] anchorSchema, string[] anchorColumnNames, string cteName)
    {
        if (branch.Schema.Length != anchorSchema.Length)
            throw SimulatedSqlException.SetOpUnequalColumnCount();
        for (var ci = 0; ci < anchorSchema.Length; ci++)
        {
            // An untyped NULL takes the anchor's type.
            if (branch.ColumnIsUntypedNull is { } untyped && untyped[ci])
                continue;
            if (branch.Schema[ci] != anchorSchema[ci] && Settled(branch.Schema[ci]) != Settled(anchorSchema[ci]))
                throw SimulatedSqlException.RecursiveCteTypeMismatch(anchorColumnNames[ci], cteName);
        }

        // The collation counts and where it comes from doesn't, a column's or
        // a literal's; and sysname is the nvarchar(128) it stands for (probed
        // 2026-12-27 against SQL Server 2025).
        static Storage.SqlType Settled(Storage.SqlType type) =>
            type.Collation is not { } collation ? type
            : type is Storage.SystemNameSqlType ? Storage.NVarcharSqlType.Get(128, collation, Coercibility.Implicit)
            : type.WithCollation(collation, Coercibility.Implicit);
    }

    /// <summary>
    /// Parses the optional <c>(col1, col2, …)</c> column-rename list that
    /// follows a CTE name. Enters with <see cref="ParserContext.Token"/>
    /// on the <c>(</c>; on return <see cref="ParserContext.Token"/> sits
    /// on the closing <c>)</c>.
    /// </summary>
    private static string[] ParseCteColumnRenameList(ParserContext context)
    {
        var names = new List<string>();
        while (true)
        {
            if (context.GetNextRequired() is not Name columnName)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            names.Add(columnName.Value);

            context.MoveNextRequired();
            if (context.Token is Operator { Character: ')' })
                return [.. names];
            if (context.Token is not Operator { Character: ',' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
    }
    /// <summary>
    /// Raises the error SQL Server gives for a construct the recursive member
    /// of a recursive CTE may not contain. Probe-confirmed 2026-07-31,
    /// including that the restriction reaches into the member's nested
    /// subqueries and derived tables rather than stopping at its own SELECT.
    /// </summary>
    private static void RejectRecursiveMemberConstructs(RecursiveMemberConstructs seen, string cteName)
    {
        if (seen.ReferenceUnderExcept)
            throw SimulatedSqlException.RecursiveReferenceUnderExcept();
        if (seen.Union)
            throw SimulatedSqlException.RecursiveCteUnionNotAllowed(cteName);
        if (seen.Distinct)
            throw SimulatedSqlException.RecursiveCteDistinctNotAllowed(cteName);
        if (seen.TopOrOffset)
            throw SimulatedSqlException.RecursiveCteTopNotAllowed(cteName);
        if (seen.OuterJoin)
            throw SimulatedSqlException.RecursiveCteOuterJoinNotAllowed(cteName);
        if (seen.GroupingOrAggregate)
            throw SimulatedSqlException.RecursiveCteGroupingNotAllowed(cteName);
        if (seen.Pivot)
            throw SimulatedSqlException.RecursiveCtePivotNotAllowed(cteName);
    }
}
