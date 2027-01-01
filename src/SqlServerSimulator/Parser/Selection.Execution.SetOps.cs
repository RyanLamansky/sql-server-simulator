using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Set-operator combination (UNION / UNION ALL / INTERSECT / EXCEPT) and the
/// top-level ORDER BY pass that wraps a set-op chain. NULL semantics here are
/// the multiset variant — two NULLs are equal when comparing rows for dedup or
/// matching, the opposite of <c>=</c>'s tri-state behavior.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// True on the plan a set operator produced. A trailing ORDER BY binds
    /// differently there — only a projected column or an in-range ordinal is
    /// legal (Msg 104) — so the flag is what tells
    /// <see cref="ApplyTopLevelOrderBy"/> apart from the FROM-less single
    /// SELECT that reaches the same seam.
    /// </summary>
    internal bool IsSetOperationResult;

    /// <summary>
    /// The branches of a <c>UNION ALL</c> chain this plan tops, nested
    /// <c>UNION ALL</c> chains flattened, in order — the members a write
    /// through a partitioned view routes to; null on every other plan.
    /// Listed as the plan first reads them: the chain's operators share one
    /// list down its left spine, each reading the first
    /// <see cref="unionAllCount"/> of it, since each copying every branch to
    /// its left made a chain of thousands quadratic to parse.
    /// </summary>
    internal Selection[]? UnionAllBranches =>
        this.unionAllMembers is { } members ? field ??= members.First(this.unionAllCount) : null;

    private UnionAllMembers? unionAllMembers;
    private int unionAllCount;

    /// <summary>
    /// A <c>UNION ALL</c> chain's branches as its operators parse: an operator
    /// over a plan whose list nothing has appended to since appends to it in
    /// place (<see cref="CombineUnionAllMembers"/>).
    /// </summary>
    private sealed class UnionAllMembers
    {
        private Selection[] items = new Selection[4];
        public int Count;

        public void Add(Selection branch)
        {
            if (this.Count == this.items.Length)
                Array.Resize(ref this.items, this.items.Length * 2);
            this.items[this.Count++] = branch;
        }

        public Selection[] First(int count) => this.items.AsSpan(0, count).ToArray();
    }

    /// <summary>
    /// The branch list a <c>UNION ALL</c> of <paramref name="left"/> and
    /// <paramref name="right"/> reads: <paramref name="left"/>'s own, appended
    /// to in place when it ends at <paramref name="left"/>'s last branch, which
    /// a chain parsed left to right always does.
    /// </summary>
    private static UnionAllMembers CombineUnionAllMembers(Selection left, Selection right)
    {
        UnionAllMembers members;
        if (left.unionAllMembers is { } leftMembers && leftMembers.Count == left.unionAllCount)
        {
            members = leftMembers;
        }
        else
        {
            members = new UnionAllMembers();
            foreach (var branch in left.UnionAllBranches ?? [left])
                members.Add(branch);
        }
        foreach (var branch in right.UnionAllBranches ?? [right])
            members.Add(branch);
        return members;
    }

    /// <summary>
    /// The set operation that reads this plan as an operand, set as that
    /// operator parses — before any of them runs; null for every other plan.
    /// </summary>
    internal Selection? SetOperationParent;

    /// <summary>A set operation's two operands and its kind; null on every other plan.</summary>
    internal (Selection Left, Selection Right, SetOpKind Kind)? SetOperands;

    /// <summary>How many references this one <c>SELECT</c> of a recursive CTE's member makes to the CTE.</summary>
    internal int RecursiveReferences;

    /// <summary>
    /// The members a parenthesized <c>UNION ALL</c> brings a recursive CTE,
    /// each with the references it makes: real reads <c>… UNION ALL (a UNION
    /// ALL b)</c> as three, so that <c>a</c> may be an anchor and <c>b</c>
    /// recursive, or each refer to the CTE once (probed 2027-01-01 against SQL
    /// Server 2025).
    /// </summary>
    internal void AddUnionAllMembers(List<(Selection Member, int References)> members)
    {
        if (this.SetOperands is (var left, var right, SetOpKind.UnionAll))
        {
            left.AddUnionAllMembers(members);
            right.AddUnionAllMembers(members);
            return;
        }
        members.Add((this, References(this)));

        static int References(Selection query) =>
            query.SetOperands is var (left, right, _) ? References(left) + References(right) : query.RecursiveReferences;
    }

    /// <summary>
    /// Set on a constant branch of a <c>UNION</c> / <c>UNION ALL</c> chain that
    /// an enclosing query's filter rejects outright, which real folds away
    /// before planning the union (see <see cref="FoldOuterFilterIntoConstantUnions"/>).
    /// </summary>
    internal bool PrunedByOuterFilter;

    /// <summary>
    /// Whether an enclosing query has folded its filter into this set
    /// operation's branches — a CTE's body is read by every reference, so a
    /// later reference keeps a branch pruned only where it prunes it too.
    /// </summary>
    internal bool OuterFilterFolded;

    /// <summary>
    /// Whether real reads this plan as one Constant Scan: a row of constants,
    /// or a <c>UNION ALL</c> over nothing else.
    /// </summary>
    private bool IsConstantScan => IsSingleConstantRow || (UnionAllBranches is { } branches && Array.TrueForAll(branches, static branch => branch.IsSingleConstantRow));

    /// <summary>Whether the query aggregates or groups, so its columns name no base row.</summary>
    internal bool IsGrouped;

    /// <summary>
    /// The projection carries a window function — which a write through the
    /// body as a view or CTE target has to read off the body's own rows.
    /// </summary>
    internal bool HasWindows;

    /// <summary>
    /// The output columns that number the rows in the order they leave — each a
    /// projected <c>ROW_NUMBER()</c> the plan computes as it streams (see
    /// <c>NumbersInArrivalOrder</c>) — so an enclosing query reading this plan
    /// as its only source finds an ascending ORDER BY on one already met, as
    /// real's Sequence Project hands its order to the Top above it. Null when
    /// no column does.
    /// </summary>
    internal int[]? ArrivalNumberedColumns;

    /// <summary>
    /// The output columns with one value for every row, each a constant or
    /// such a column of a source — the <c>c</c> the numbers table's stacked
    /// <c>SELECT 1 AS c FROM a CROSS JOIN b</c> hands on — so a window ordering
    /// by one sorts nothing. Null when no column is one, or the plan records none.
    /// </summary>
    internal bool[]? ConstantColumns;

    /// <summary>
    /// Whether the plan is constants over a <c>CROSS JOIN</c> of rows of
    /// constants and nothing else, so that running it again gives the same
    /// rows and it may be read only as far as they are asked for
    /// (<see cref="ReplayedRows"/>).
    /// </summary>
    internal bool IsConstantProduct;

    /// <summary>For a <c>VALUES</c> list, whether each of its values is a constant.</summary>
    internal bool IsConstantValues;

    // Rows of constants: one, a VALUES list of them, a product, or a UNION ALL.
    private bool IsConstantRows =>
        this.IsConstantProduct || this.IsConstantValues || (this.IsSingleConstantRow && this.VolatileColumns is null)
        || (this.UnionAllBranches is { } branches && Array.TrueForAll(branches, static branch => branch.IsConstantRows));

    /// <summary>
    /// Whether the plan reads stored rows — a table, a view, a catalog view, or
    /// a derived source that itself does — rather than only constants. Real
    /// runs a query over constants alone as a constant scan, which evaluates
    /// nothing up front, so the startup constants (see
    /// <see cref="ConstantFolding.CollectStartupConstants"/>) only raise over
    /// a plan this reads true on. False on plan shapes that don't record it.
    /// </summary>
    internal bool ReadsStorage;

    /// <summary>
    /// Whether the plan evaluates its runtime constants as it starts (see
    /// <see cref="ConstantFolding.CollectStartupConstants"/>) — it reads
    /// storage, its WHERE isn't settled never-TRUE, and it isn't a unique-key
    /// singleton lookup. An <c>INSERT … SELECT</c> reads it to convert a
    /// projected literal to its target column at the same point.
    /// </summary>
    internal bool StartsConstants;

    /// <summary>
    /// Whether real's simple parameterization takes this query specification
    /// as a statement of its own: one permanent table, view or catalog view
    /// read whole — no join, derived table, CTE, <c>#temp</c> or table
    /// variable — with no grouping, <c>HAVING</c>, <c>DISTINCT</c>, row limit,
    /// window, <c>INTO</c> or variable assignment (probed 2026-10-04 against
    /// SQL Server 2025). What its expressions hold is judged by
    /// <see cref="ParserContext.SimpleParameterizationBlocked"/>.
    /// </summary>
    internal bool SimplyParameterizable;

    /// <summary>
    /// A FROM-less, subquery-free select list with no row limit and no WHERE
    /// that doesn't fold to TRUE — or a set operation over nothing else. Real
    /// folds a set operation whose every branch is one into a constant scan it
    /// computes whole before sending a row, so <c>SELECT 1 UNION ALL SELECT
    /// 1/0</c> raises with no row sent, where a branch carrying a FROM, a
    /// subquery or any other WHERE — <c>WHERE 1 = 0</c> included — keeps the
    /// chain streaming (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal bool IsBareConstantRow;

    /// <summary>
    /// One row of constants — a FROM-less select list that <see cref="IsBareConstantRow"/>
    /// describes, or a one-row <c>VALUES</c> — whose columns real folds to
    /// constants when this plan is a derived table.
    /// </summary>
    internal bool IsSingleConstantRow;

    /// <summary>
    /// For a catalog view's rows, whether the reference carries <c>NOLOCK</c>
    /// or <c>READUNCOMMITTED</c>, which reads past another transaction's
    /// uncommitted definition change (<see cref="BatchContext.AwaitCatalogDefinitions"/>);
    /// kept for the pushdown that rebuilds the source.
    /// </summary>
    internal bool ReadsCatalogDirty;

    /// <summary>The browse-mode metadata the statement's result carries; see <see cref="SimulatedQueryResult.Browse"/>.</summary>
    internal BrowseInfo? Browse;

    /// <summary>The column list of the ORDER token the statement's result carries; see <see cref="SimulatedQueryResult.OrderColumns"/>.</summary>
    internal ushort[]? OrderColumns;

    /// <summary>
    /// For a cursor's query, what a <c>FETCH</c> result names its columns'
    /// base tables and columns as — the browse tokens real sends with every
    /// fetch, less the key flag (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal BrowseInfo? CursorBrowse;

    /// <summary>How many trailing columns are browse mode's hidden key and rowversion columns.</summary>
    internal int HiddenColumnCount;

    /// <summary>
    /// The FROM sources of the branch whose projections this plan's output
    /// columns come from — the leftmost branch of a set-op chain, since that's
    /// where the combined result takes its column names. A top-level ORDER BY
    /// binds against exactly this scope on real (probe-confirmed: a column of
    /// the *second* branch alone is Msg 207, and a joined table or derived
    /// table in the first branch is in scope), so it's what separates a
    /// present-but-unprojected column from a name that exists nowhere.
    /// Null on plan shapes that don't record their sources — validation is
    /// skipped there rather than guessed at.
    /// </summary>
    internal FromSource[]? BranchFromSources;

    /// <summary>
    /// How a write through a body that is this set operation is refused: a
    /// <c>UNION</c> at its top as <see cref="ViewUpdatabilityRejection.Union"/>
    /// or <see cref="ViewUpdatabilityRejection.UnionAll"/>, an <c>EXCEPT</c>
    /// or <c>INTERSECT</c> over one as
    /// <see cref="ViewUpdatabilityRejection.SetOperationOverUnion"/>, and any
    /// other as the catch-all.
    /// </summary>
    private static ViewUpdatabilityRejection SetOperationRejection(SetOpKind kind, Selection left, Selection right) =>
        kind switch
        {
            SetOpKind.Union => ViewUpdatabilityRejection.Union,
            SetOpKind.UnionAll => ViewUpdatabilityRejection.UnionAll,
            _ when left.UpdatabilityRejection is ViewUpdatabilityRejection.Union or ViewUpdatabilityRejection.UnionAll or ViewUpdatabilityRejection.SetOperationOverUnion
                || right.UpdatabilityRejection is ViewUpdatabilityRejection.Union or ViewUpdatabilityRejection.UnionAll or ViewUpdatabilityRejection.SetOperationOverUnion
                => ViewUpdatabilityRejection.SetOperationOverUnion,
            _ => ViewUpdatabilityRejection.UnsupportedShape,
        };

    /// <summary>
    /// The operator name Msg 468 embeds for a set operation — upper-case,
    /// unlike the lower-cased comparison / <c>like</c> names the same message
    /// uses elsewhere (probe-confirmed: <c>"… in the UNION operation."</c>).
    /// </summary>
    private static string SetOpName(SetOpKind kind) => kind switch
    {
        SetOpKind.Except => "EXCEPT",
        SetOpKind.Intersect => "INTERSECT",
        SetOpKind.Union => "UNION",
        SetOpKind.UnionAll => "UNION ALL",
        _ => throw new InvalidOperationException($"Unknown SetOpKind {kind}."),
    };

    /// <summary>
    /// Combines two SELECT plans via a set operator (UNION / UNION ALL /
    /// INTERSECT / EXCEPT). Validates that the branches have the same
    /// column count (Msg 205) and promotes per-column types via
    /// <see cref="SqlType.Promote"/>. A branch's own ORDER BY was settled as
    /// the branch parsed (<see cref="SettleBranchOrdering"/>).
    /// </summary>
    /// <param name="left">The plan on the left of the set operator.</param>
    /// <param name="right">The plan on the right of the set operator.</param>
    /// <param name="kind">Which set operator joins them.</param>
    /// <param name="namesOwnCollation">
    /// Whether the combined result is an output column that has to settle its
    /// own collation. False where a target supplies one (an INSERT … SELECT
    /// source) or where the projection is discarded (an EXISTS body, a CTE
    /// definition whose consumer names the slot instead).
    /// </param>
    internal static Selection CombineSetOps(Selection left, Selection right, SetOpKind kind, bool namesOwnCollation)
    {
        if (left.Schema.Length != right.Schema.Length)
            throw SimulatedSqlException.SetOpUnequalColumnCount();

        // SELECT INTO on a set-op chain: probe-confirmed against SQL Server
        // 2025 that INTO is only valid on the FIRST branch (parses inside
        // the first SELECT's projection-clause-end). A right branch carrying
        // its own INTO is a syntax error in real SQL Server too — the
        // simulator detects this and rejects. Identity is always dropped on
        // set-op results (probed), so the combined Selection emits a
        // synthesized dest schema with no identity even if the left branch
        // had one.
        if (right.IntoTarget is not null)
            throw SimulatedSqlException.SyntaxErrorNearKeyword("into");

        // Per-column type unification. An integer-literal branch is sized
        // numeric(digit_count, 0) against a decimal partner — the same
        // literal-specific rule arithmetic / CASE apply (SELECT 1 UNION
        // SELECT 2.5 → numeric(2, 1)). A column stays a literal (its wider
        // digit count carried forward) only while BOTH branches are integer
        // literals, so a later decimal branch in a nested set-op still sizes it.
        var combinedSchema = new SqlType[left.Schema.Length];
        var leftDigits = left.ColumnIntegerLiteralDigits;
        var rightDigits = right.ColumnIntegerLiteralDigits;
        var leftReportsNumeric = left.ColumnReportsNumeric;
        var rightReportsNumeric = right.ColumnReportsNumeric;
        int[]? combinedDigits = null;
        bool[]? combinedUntypedNulls = null;
        bool[]? combinedReportsNumeric = null;
        Schemas.AliasType?[]? combinedAliasTypes = null;
        XmlTyping[]? combinedXmlTypings = null;
        for (var i = 0; i < combinedSchema.Length; i++)
        {
            // Branches that agree on an alias keep it; a bare NULL branch
            // column defers to the other (probed 2026-09-26).
            var leftAlias = left.ColumnAliasTypes?[i];
            var rightAlias = right.ColumnAliasTypes?[i];
            var leftIsNull = left.ColumnIsUntypedNull is { } leftNullColumns && leftNullColumns[i];
            var rightIsNull = right.ColumnIsUntypedNull is { } rightNullColumns && rightNullColumns[i];
            var sharedAlias = leftIsNull ? rightAlias
                : rightIsNull ? leftAlias
                : ReferenceEquals(leftAlias, rightAlias) ? leftAlias
                : null;
            if (sharedAlias is not null)
                (combinedAliasTypes ??= new Schemas.AliasType?[combinedSchema.Length])[i] = sharedAlias;

            // xml branches must agree on their typing; a bare NULL branch
            // takes the other's (probed 2026-10-15 against SQL Server 2025).
            if (kind == SetOpKind.UnionAll && left.Schema[i] is XmlSqlType && right.Schema[i] is XmlSqlType && !leftIsNull && !rightIsNull)
            {
                var leftTyping = left.ColumnXmlTypings?[i] ?? default;
                if (leftTyping != (right.ColumnXmlTypings?[i] ?? default))
                    throw SimulatedSqlException.XmlTypingMismatch(SetOpName(kind));
            }
            var sharedTyping = leftIsNull ? right.ColumnXmlTypings?[i] ?? default : left.ColumnXmlTypings?[i] ?? default;
            if (sharedTyping.IsTyped)
                (combinedXmlTypings ??= new XmlTyping[combinedSchema.Length])[i] = sharedTyping;

            var leftDigit = leftDigits is null ? 0 : leftDigits[i];
            var rightDigit = rightDigits is null ? 0 : rightDigits[i];
            var leftType = left.Schema[i];
            var rightType = right.Schema[i];
            // An untyped NULL branch takes its partner's type — and its
            // literal digit count, so a later decimal branch still sizes it —
            // rather than imposing its placeholder int.
            var leftNull = left.ColumnIsUntypedNull is { } leftNulls && leftNulls[i];
            var rightNull = right.ColumnIsUntypedNull is { } rightNulls && rightNulls[i];
            if (leftNull && !rightNull)
            {
                leftType = rightType;
                leftDigit = rightDigit;
            }
            else if (rightNull && !leftNull)
            {
                rightType = leftType;
                rightDigit = leftDigit;
            }
            else if (leftNull)
            {
                (combinedUntypedNulls ??= new bool[combinedSchema.Length])[i] = true;
            }
            var effectiveLeft = leftDigit > 0 && rightType.Category == SqlTypeCategory.Decimal ? SqlType.GetDecimal(leftDigit, 0) : leftType;
            var effectiveRight = rightDigit > 0 && leftType.Category == SqlTypeCategory.Decimal ? SqlType.GetDecimal(rightDigit, 0) : rightType;
            // Cross-collation branches must resolve to one output collation.
            // Real binds this at compile time — probe-confirmed that it fires
            // on empty tables — and this loop runs at parse, so the check lands
            // in the right phase for free. UNION / INTERSECT / EXCEPT compare
            // values, so an unresolved collation is fatal to them: a
            // freshly-conflicting pair raises Msg 468 and a branch that arrived
            // already unresolved raises Msg 5335 (real's not-comparable
            // message). UNION ALL only concatenates, so it settles like the
            // string operators do — UnresolvedCollation.Settle carries the
            // Msg 468 / 457 / 456 split and the marker it propagates otherwise.
            // A branch carrying an explicit COLLATE, or a literal (which is
            // coercible-default), outranks its partner and resolves cleanly.
            combinedSchema[i] = SqlType.PromoteOperands(
                new(effectiveLeft, BranchColumnSource(left, i), reportsNumeric: leftReportsNumeric is not null && leftReportsNumeric[i]),
                new(effectiveRight, BranchColumnSource(right, i), reportsNumeric: rightReportsNumeric is not null && rightReportsNumeric[i]));

            // A MAX column a set operation produces is plain text even where
            // both branches are JSON text; a bounded one keeps the mark
            // (probed 2026-10-02 against SQL Server 2025).
            if (combinedSchema[i] is NVarcharSqlType { jsonText: true, length: SqlType.MaxLengthSentinel } jsonTextMax)
                combinedSchema[i] = NVarcharSqlType.Get(SqlType.MaxLengthSentinel, jsonTextMax.Collation, jsonTextMax.Coercibility);
            // A deduping operator has to compare the values it folds, so a type
            // that can't be compared at all is refused outright — the legacy
            // LOB trio, xml and the spatial pair alike, all naming the type in
            // one message rather than splitting by family the way the sorting
            // and grouping slots do. UNION ALL only concatenates and takes any
            // of them.
            if (kind != SetOpKind.UnionAll && (effectiveLeft.IsIncomparable || effectiveRight.IsIncomparable))
                throw SimulatedSqlException.SetOpOperandNotComparable(combinedSchema[i]);
            if (effectiveLeft.Category == SqlTypeCategory.String && effectiveRight.Category == SqlTypeCategory.String)
            {
                if (kind == SetOpKind.UnionAll)
                {
                    combinedSchema[i] = UnresolvedCollation.Settle(combinedSchema[i], effectiveLeft, effectiveRight, "UNION ALL");
                    // The combined column is an output column of the set-op
                    // result, so a conflict that survived the fold reports here
                    // rather than travelling on — unless the whole result feeds
                    // an assignment target, which supplies the collation.
                    if (namesOwnCollation)
                        RequireSettledOutputCollation(combinedSchema[i], "SELECT", i + 1);
                }
                else if ((UnresolvedCollation.On(effectiveLeft) ?? UnresolvedCollation.On(effectiveRight)) is not null)
                {
                    throw SimulatedSqlException.SetOpOperandNotComparable(combinedSchema[i]);
                }
                else if (effectiveLeft != effectiveRight && Collation.Resolve(effectiveLeft, effectiveRight) is null)
                {
                    throw SimulatedSqlException.CollationConflict(
                        effectiveRight.Collation!.Name, effectiveLeft.Collation!.Name, SetOpName(kind));
                }
            }
            if (leftDigit > 0 && rightDigit > 0)
                (combinedDigits ??= new int[combinedSchema.Length])[i] = Math.Max(leftDigit, rightDigit);
            // A set-op result column takes its name from the first branch that
            // is decimal-family: SELECT 2.0 UNION ALL SELECT CAST(… AS decimal)
            // is numeric and the reverse decimal, while an int first branch
            // leaves the choice to the next (probed 2026-09-24).
            var namingNumeric = left.Schema[i] is DecimalSqlType
                ? leftReportsNumeric is not null && leftReportsNumeric[i]
                : rightReportsNumeric is not null && rightReportsNumeric[i];
            if (combinedSchema[i] is DecimalSqlType && namingNumeric)
                (combinedReportsNumeric ??= new bool[combinedSchema.Length])[i] = true;
        }

        // Result column names come from the first (leftmost) branch.
        var combinedNames = left.ColumnNames;

        // Propagate INTO from the left branch.
        // The destination's columns take the combined nullability (probed
        // 2026-10-01 against SQL Server 2025: a NOT NULL left column unioned
        // with a nullable one creates a nullable column).
        var combinedNullability = CombinedNullability(left.ColumnNullability, right.ColumnNullability, kind, combinedSchema.Length);
        HeapColumn[]? combinedDestSchema = null;
        if (left.IntoTarget is not null && left.DestColumnSchema is { } leftDest)
        {
            combinedDestSchema = new HeapColumn[combinedSchema.Length];
            for (var i = 0; i < combinedDestSchema.Length; i++)
            {
                combinedDestSchema[i] = new HeapColumn(
                    leftDest[i].Name,
                    combinedSchema[i],
                    maxLength: IntoColumnMaxLength(combinedSchema[i]),
                    nullable: leftDest[i].Nullable || combinedNullability is null || combinedNullability[i],
                    // What EXCEPT or INTERSECT leaves of the left's rows has its
                    // identity (probed 2026-12-30 against SQL Server 2025).
                    identity: kind is SetOpKind.Except or SetOpKind.Intersect && combinedSchema[i] == leftDest[i].Type ? leftDest[i].Identity : null,
                    spelledNumeric: combinedReportsNumeric is { } numeric && numeric[i]);
            }
        }

        var isBareConstantRows = left.IsBareConstantRow && right.IsBareConstantRow;
        var readsStorage = left.ReadsStorage || right.ReadsStorage;
        var unionAllMembers = kind == SetOpKind.UnionAll ? CombineUnionAllMembers(left, right) : null;
        Selection combined = null!;
        combined = new Selection(combinedSchema, combinedNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: left.HasTopOrOffsetOrFetch || right.HasTopOrOffsetOrFetch,
            (batch, outerResolver) => SetOpRows(combined, left, right, kind, combinedSchema, batch, outerResolver),
            intoTarget: left.IntoTarget, destColumnSchema: combinedDestSchema, updatabilityRejection: SetOperationRejection(kind, left, right))
        {
            IntoDataSpace = left.IntoDataSpace,
            PassesRowsOn = kind == SetOpKind.UnionAll && left.IsBranchPassingRowsOn && right.IsBranchPassingRowsOn,
            IsBareConstantRow = isBareConstantRows,
            ReadsStorage = readsStorage,
            // A set operation reads its branches' rows as a whole, so a branch
            // that draws per call is drawn once per branch row on real, whatever
            // reads the result (probed 2026-09-28 against SQL Server 2025).
            VolatileColumns = left.VolatileColumns is not null || right.VolatileColumns is not null
                ? VolatileProjection.Fixed
                : null,
            // The combined result takes the first branch's output names, so it
            // takes that branch's projections — and the FROM scope they read —
            // too; a top-level ORDER BY resolves names against both (see
            // ApplyTopLevelOrderBy).
            ProjectionExpressions = left.ProjectionExpressions,
            BranchFromSources = left.BranchFromSources,
            unionAllMembers = unionAllMembers,
            unionAllCount = unionAllMembers?.Count ?? 0,
            IsSetOperationResult = true,
            SetOperands = (left, right, kind),
            // AUTO over a set-op result flattens to a single level named after
            // the first branch's first FROM source — its alias when it has one
            // — whatever either branch's join topology is, and every column
            // becomes a "computed column" of that level (probe-confirmed: the
            // binary dbobject addressing reports Msg 6830 for want of an owning
            // table). A first branch with no FROM leaves the empty array, which
            // is AUTO's Msg 6800 / 13600 case.
            AutoSourceNames = SetOpAutoSourceNames(left),
            AutoColumnSource = left.AutoSourceNames is null ? null : NoSourceColumnBinding(combinedSchema.Length),
            AutoColumnOrdinal = left.AutoSourceNames is null ? null : NoSourceColumnBinding(combinedSchema.Length),
            ColumnIntegerLiteralDigits = combinedDigits,
            ColumnIsUntypedNull = combinedUntypedNulls,
            ColumnReportsNumeric = combinedReportsNumeric,
            ColumnAliasTypes = combinedAliasTypes,
            ColumnXmlTypings = combinedXmlTypings,
            ColumnMasks = CombinedMasks(left.ColumnMasks, right.ColumnMasks, combinedSchema.Length, classifiesByFirst: kind is SetOpKind.Except or SetOpKind.Intersect),
            ColumnNullability = combinedNullability,
            ColumnIdentitySources = kind is SetOpKind.Except or SetOpKind.Intersect ? left.ColumnIdentitySources : null,
            ColumnsPassingRowGuid = kind is SetOpKind.Except or SetOpKind.Intersect ? left.ColumnsPassingRowGuid : null,
            // A set operation's columns read as neither updatable nor computed
            // (captured 2026-09-26), and as updatability-unknown through a view.
            ColumnWireFlags = DerivedColumns(combinedSchema.Length),
            ColumnDerivedWireFlags = DerivedColumns(combinedSchema.Length),
        };
        // A predicate on a set operation's column reaches both branches, and a
        // FORCESEEK carried into one reaches both (probed 2026-10-16 against
        // SQL Server 2025 for INTERSECT and EXCEPT).
        if (left.SeekShape is { } leftShape && right.SeekShape is { } rightShape)
            combined.SeekShape = new SeekBodyShape([leftShape, rightShape]);
        combined.ForceSeekDeferred = left.ForceSeekDeferred || right.ForceSeekDeferred;
        // A filter on a set operation's column filters each branch alike: a
        // row it drops leaves every branch it came from, whichever rows the
        // operator keeps, and the conjunct stays above to decide the rest.
        if (readsStorage && (left.PredicatePushdown is not null || right.PredicatePushdown is not null))
        {
            combined.PredicatePushdown = templates => PushIntoBranches(combined, templates);
            combined.PushdownReadsWholeRows = true;
        }
        left.SetOperationParent = right.SetOperationParent = combined;
        return combined;
    }

    /// <summary>
    /// The rows set operation <paramref name="combined"/> yields over
    /// <paramref name="left"/> and <paramref name="right"/> — its own
    /// branches, or the same branches with an enclosing filter pushed into
    /// them (<see cref="PushIntoBranches"/>).
    /// </summary>
    private static IEnumerable<byte[]> SetOpRows(Selection combined, Selection left, Selection right, SetOpKind kind, SqlType[] combinedSchema, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var rows = kind switch
        {
            SetOpKind.UnionAll => ConcatBranchRows(combined, left, right, combinedSchema, batch, outerResolver),
            SetOpKind.Union => DedupeUnionRows(left, right, combinedSchema, batch, outerResolver),
            SetOpKind.Intersect => IntersectRows(CoerceBranchRows(left, combinedSchema, batch, outerResolver), right, combinedSchema, batch, outerResolver),
            SetOpKind.Except => ExceptRows(CoerceBranchRows(left, combinedSchema, batch, outerResolver), right, combinedSchema, batch, outerResolver),
            _ => throw new InvalidOperationException($"Unknown SetOpKind {kind}."),
        };
        if (kind != SetOpKind.UnionAll && combined.ReadsStorage)
            rows = SortSetOpRows(rows, combinedSchema);
        else if (kind != SetOpKind.UnionAll)
            rows = ConstantSetOpRows(combined, rows, combinedSchema, batch, outerResolver);
        // Computed whole before the first row goes out; see IsBareConstantRow.
        // A constant scan and a deduplication both read every row ahead of
        // the first out, so neither raises past an INSERT's identity draw.
        if (combined.IsBareConstantRow)
        {
            try
            {
                return [.. rows];
            }
            catch (SimulatedSqlException constantError)
            {
                constantError.RaisedInRowProjection = false;
                throw;
            }
        }
        return kind == SetOpKind.UnionAll ? rows : AheadOfRowProjection(rows);
    }

    /// <summary>
    /// <paramref name="combined"/>'s <see cref="PredicatePushdown"/>: the set
    /// operation over each branch that takes <paramref name="templates"/>
    /// rebuilt with them, the others as they are; null when neither takes them.
    /// Their slots name the same ordinals in every branch, whose columns line
    /// up with the combined ones.
    /// </summary>
    private static Selection? PushIntoBranches(Selection combined, List<BooleanExpression> templates)
    {
        var (left, right, kind) = combined.SetOperands!.Value;
        // Whether real filters an INTERSECT's or EXCEPT's branches by an
        // expression of their columns follows its plan, so only plain columns'
        // conjuncts reach them.
        if (kind is SetOpKind.Intersect or SetOpKind.Except)
        {
            templates = templates.FindAll(static template => !ComputesOverSlots(template));
            if (templates.Count == 0)
                return null;
        }
        var pushedLeft = left.PredicatePushdown?.Invoke(templates);
        var pushedRight = right.PredicatePushdown?.Invoke(templates);
        if (pushedLeft is null && pushedRight is null)
            return null;
        var (branchLeft, branchRight) = (pushedLeft ?? left, pushedRight ?? right);
        return new Selection(combined.Schema, combined.ColumnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: combined.HasTopOrOffsetOrFetch,
            (batch, outerResolver) => SetOpRows(combined, branchLeft, branchRight, kind, combined.Schema, batch, outerResolver))
        {
            ReadsStorage = combined.ReadsStorage,
            IsSetOperationResult = true,
        };
    }

    /// <summary>
    /// Settles <paramref name="combined"/>'s <see cref="OutputKeys"/> once
    /// its chain of set operations is whole: a <c>UNION ALL</c> of one-row
    /// constant selects is keyed as the <c>VALUES</c> list it amounts to. Once
    /// per chain rather than per operator, since every operator weighing every
    /// branch to its left again makes a chain of thousands quadratic.
    /// </summary>
    internal static Selection KeyConstantBranches(Selection combined)
    {
        if (combined.UnionAllBranches is { } branches)
            combined.OutputKeys = ConstantBranchKeys(branches, combined.Schema.Length);
        return combined;
    }

    /// <summary>
    /// <see cref="OutputKeys"/> for a <c>UNION ALL</c> of one-row constant
    /// selects, as for the <c>VALUES</c> list it amounts to.
    /// </summary>
    private static int[][]? ConstantBranchKeys(Selection[]? branches, int width)
    {
        if (branches is null)
            return null;
        var tuples = new List<Expression[]>(branches.Length);
        foreach (var branch in branches)
        {
            if (branch is not { IsSingleConstantRow: true, ProjectionExpressions: { } projections } || projections.Length != width)
                return null;
            tuples.Add(Array.ConvertAll(projections, Unwrapped));
        }
        return ConstantRowKeys(tuples, width, batch: null);
    }

    /// <summary>
    /// A set operation's column masks: a column masked in either branch is
    /// masked in the result, every row of it, through the function the masked
    /// branches agree on — <c>SELECT plain … UNION ALL SELECT email_col …</c>
    /// shows the plain rows as masked addresses (probed 2026-09-27 against SQL
    /// Server 2025). Its classifications are both branches' too, or with
    /// <paramref name="classifiesByFirst"/> the first's alone (probed 2026-12-28).
    /// </summary>
    internal static DataMask?[]? CombinedMasks(DataMask?[]? left, DataMask?[]? right, int length, bool classifiesByFirst = false)
    {
        if (left is null && right is null)
            return null;
        var combined = new DataMask?[length];
        for (var i = 0; i < length; i++)
        {
            combined[i] = DataMask.Merge(left?[i], right?[i]);
            if (classifiesByFirst)
                combined[i] = DataMask.WithClassified(combined[i], left?[i]?.Classified ?? []);
        }
        return combined;
    }

    // The expression a branch projects in column `ordinal`, alias peeled, when
    // the branch records its projection.
    private static Expression? BranchColumnSource(Selection branch, int ordinal) =>
        branch.ProjectionExpressions is { } projections && ordinal < projections.Length
            ? projections[ordinal] is Expressions.NamedExpression named ? named.Inner : projections[ordinal]
            : null;

    /// <summary>
    /// A set operation's column nullability, as real infers it (probed
    /// 2026-09-24): UNION's column is nullable when either branch's is,
    /// INTERSECT's only when both are, and EXCEPT's takes the left branch's.
    /// A branch whose nullability isn't known counts as nullable.
    /// </summary>
    private static bool[]? CombinedNullability(bool[]? left, bool[]? right, SetOpKind kind, int width)
    {
        if (left is null && (right is null || kind != SetOpKind.Intersect))
            return null;
        var combined = new bool[width];
        for (var i = 0; i < width; i++)
        {
            var leftNullable = left is null || left[i];
            var rightNullable = right is null || right[i];
            combined[i] = kind switch
            {
                SetOpKind.Intersect => leftNullable && rightNullable,
                SetOpKind.Except => leftNullable,
                _ => leftNullable || rightNullable,
            };
        }
        return combined;
    }

    /// <summary>
    /// The single AUTO level name a set-op result exposes: the first branch's
    /// first source. A left branch that is itself a set-op result already
    /// carries the folded one-element array, so a longer chain keeps naming its
    /// leftmost source.
    /// </summary>
    private static string?[]? SetOpAutoSourceNames(Selection left) => left.AutoSourceNames switch
    {
        null => null,
        [] => [],
        var names => [names[0]],
    };

    /// <summary>
    /// Per-column integer-literal significant-digit counts for a projection
    /// list — the annotation set-op unification reads to size a literal against
    /// a decimal branch. Returns <see langword="null"/> when no column is an
    /// integer literal (the common case), so most plans carry no extra array.
    /// </summary>
    internal static int[]? LiteralDigitsOf(List<Expression> expressions)
    {
        int[]? digits = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            var count = Expression.IntegerLiteralDigits(expressions[i]);
            if (count > 0)
                (digits ??= new int[expressions.Count])[i] = count;
        }
        return digits;
    }

    /// <summary>
    /// Per-column flags marking the projection columns that are the bare
    /// untyped <c>NULL</c>, for <see cref="ColumnIsUntypedNull"/>; null when
    /// none is. Given the <paramref name="sources"/>, a column that passes a
    /// source's untyped column straight through is one too.
    /// </summary>
    internal static bool[]? UntypedNullsOf(List<Expression> expressions, FromSource[]? sources = null)
    {
        bool[]? flags = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (Expression.IsUntypedNullLiteral(expressions[i])
                || (sources is not null && ReadsUntypedNullColumn(sources, expressions[i] is Expressions.NamedExpression named ? named.Inner : expressions[i])))
            {
                (flags ??= new bool[expressions.Count])[i] = true;
            }
        }
        return flags;
    }

    /// <summary>
    /// Materializes a branch's rows and coerces each value to the
    /// combined schema's per-column type. Pass-through fast path when
    /// the branch's schema already matches; otherwise decode, coerce,
    /// re-encode each row.
    /// </summary>
    private static IEnumerable<byte[]> CoerceBranchRows(Selection branch, SqlType[] targetSchema, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var resultSet = branch.Execute(batch, outerResolver);
        var sourceSchema = resultSet.Schema;

        var sameTypes = true;
        for (var i = 0; i < sourceSchema.Length; i++)
        {
            if (sourceSchema[i] != targetSchema[i]) { sameTypes = false; break; }
        }

        if (sameTypes)
        {
            foreach (var rowBytes in resultSet.RowBytes)
                yield return rowBytes;
            yield break;
        }

        foreach (var rowBytes in resultSet.RowBytes)
        {
            var values = new SqlValue[targetSchema.Length];
            for (var i = 0; i < sourceSchema.Length; i++)
            {
                var v = RowDecoder.DecodeColumn(sourceSchema, rowBytes, i);
                values[i] = v.IsNull ? SqlValue.Null(targetSchema[i]) : v.CoerceTo(targetSchema[i]);
            }
            yield return RowEncoder.EncodeRow(targetSchema, values);
        }
    }

    /// <summary>
    /// A <c>UNION ALL</c>'s rows: its branches', in order. A chain of them is a
    /// tree as deep as it is long, so the branches are read off its left spine
    /// in a loop rather than through each node's own concatenation — real runs
    /// a chain of 10,000 (probed 2026-10-24 against SQL Server 2025). A spine
    /// node is read through only where its rows would be this one's: never a
    /// constant one under a node that reads storage, whose own rows are all
    /// computed before the first goes out.
    /// </summary>
    private static IEnumerable<byte[]> ConcatBranchRows(Selection combined, Selection left, Selection right, SqlType[] schema, BatchContext batch, Func<MultiPartName, SqlValue>? outer)
    {
        List<Selection> rights = [right];
        while (left.SetOperands is (var spineLeft, var spineRight, SetOpKind.UnionAll) && (combined.IsBareConstantRow || !left.IsBareConstantRow))
        {
            rights.Add(spineRight);
            left = spineLeft;
        }
        foreach (var r in CoerceBranchRows(left, schema, batch, outer))
            yield return r;
        for (var i = rights.Count - 1; i >= 0; i--)
        {
            foreach (var r in CoerceBranchRows(rights[i], schema, batch, outer))
                yield return r;
        }
    }

    /// <summary>
    /// Decodes a row's bytes into a <see cref="SqlValue"/> array using
    /// the combined schema. Used by the dedup-aware set ops (UNION /
    /// INTERSECT / EXCEPT) for HashSet keying via
    /// <see cref="RowEqualityComparer"/>.
    /// </summary>
    private static SqlValue[] DecodeRowToValues(byte[] bytes, SqlType[] schema)
    {
        var values = new SqlValue[schema.Length];
        for (var i = 0; i < schema.Length; i++)
            values[i] = RowDecoder.DecodeColumn(schema, bytes, i);
        return values;
    }

    private static IEnumerable<byte[]> DedupeUnionRows(Selection left, Selection right, SqlType[] schema, BatchContext batch, Func<MultiPartName, SqlValue>? outer)
    {
        var seen = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
        foreach (var rowBytes in CoerceBranchRows(left, schema, batch, outer).Concat(CoerceBranchRows(right, schema, batch, outer)))
        {
            if (seen.Add(DecodeRowToValues(rowBytes, schema)))
                yield return rowBytes;
        }
        batch.Connection.StatementIo?.UseWorktable();
    }

    /// <summary>
    /// A deduplicating set operation's rows in the order real's sort-based plan
    /// leaves them — every column ascending, in select-list order — when there
    /// are few enough (see <see cref="ImplicitOrderSortCap"/>). Real sorts both
    /// a UNION's concatenation and an INTERSECT / EXCEPT's left input for a
    /// small input and hashes a large one; over constants alone it proves the
    /// rows distinct and concatenates, which is why the caller passes only a
    /// plan that reads storage (probed 2026-09-29 against SQL Server 2025).
    /// Past the cap the buffered rows go out in arrival order and the rest
    /// stream after them.
    /// </summary>
    private static IEnumerable<byte[]> SortSetOpRows(IEnumerable<byte[]> rows, SqlType[] schema)
    {
        var buffered = new List<(byte[] Row, SqlValue[] Values)>();
        using var enumerator = rows.GetEnumerator();
        while (enumerator.MoveNext())
        {
            if (buffered.Count == ImplicitOrderSortCap)
            {
                foreach (var (row, _) in buffered)
                    yield return row;
                yield return enumerator.Current;
                while (enumerator.MoveNext())
                    yield return enumerator.Current;
                yield break;
            }
            buffered.Add((enumerator.Current, DecodeRowToValues(enumerator.Current, schema)));
        }

        var positions = new int[schema.Length];
        for (var i = 0; i < positions.Length; i++)
            positions[i] = i;
        var descending = new bool[schema.Length];
        buffered.Sort((a, b) => CompareGroupKeys(a.Values, b.Values, positions, descending));
        foreach (var (row, _) in buffered)
            yield return row;
    }

    /// <summary>
    /// A deduplicating set operation's rows over constants alone, in the order
    /// real's plan leaves them (probed 2026-10-06 against SQL Server 2025, each
    /// shape's showplan beside its rows); <paramref name="rows"/> is the
    /// operation's own result in arrival order.
    /// <para>
    /// Real plans a chain of <c>UNION</c>s as one union over all their inputs
    /// (<see cref="UnionInputs"/>), so a <c>UNION</c> another <c>UNION</c>
    /// reads leaves the order to it. Over three or more inputs, or two of which
    /// one isn't a single Constant Scan (a <c>UNION ALL</c> holding a
    /// <c>UNION</c>), the union is a merge, which sorts; so is one over two
    /// Constant Scans that a <c>UNION ALL</c> or another set operator combines
    /// with something else. Otherwise two Constant Scans concatenate,
    /// deduplicating one that repeats a row with a sort of its own and sorting
    /// the whole when they share a row, and a lone one sorts only to
    /// deduplicate. So <c>SELECT 3 UNION SELECT 1 UNION SELECT 2</c> is 1, 2,
    /// 3, <c>SELECT 5 UNION SELECT 4 UNION ALL SELECT 3</c> is 4, 5, 3, and
    /// <c>SELECT 2 UNION SELECT 1</c> is 2, 1. A branch an enclosing filter
    /// folds away (<see cref="PrunedByOuterFilter"/>) is no input, and its rows
    /// fail that filter wherever they go.
    /// </para>
    /// <para>
    /// An <c>INTERSECT</c> or <c>EXCEPT</c> whose left Constant Scan repeats a
    /// row sorts it to deduplicate, and otherwise reads it in order.
    /// </para>
    /// </summary>
    private static IEnumerable<byte[]> ConstantSetOpRows(Selection combined, IEnumerable<byte[]> rows, SqlType[] schema, BatchContext batch, Func<MultiPartName, SqlValue>? outer)
    {
        var (left, right, kind) = combined.SetOperands!.Value;

        static bool Repeats(List<byte[]> scan, SqlType[] schema, HashSet<SqlValue[]> seen)
        {
            var repeats = false;
            foreach (var row in scan)
                repeats |= !seen.Add(DecodeRowToValues(row, schema));
            return repeats;
        }

        static IEnumerable<byte[]> Distinct(IEnumerable<byte[]> scan, SqlType[] schema)
        {
            var seen = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
            foreach (var row in scan)
            {
                if (seen.Add(DecodeRowToValues(row, schema)))
                    yield return row;
            }
        }

        if (kind != SetOpKind.Union)
        {
            if (!left.IsConstantScan)
                return rows;
            // The right input is read first, as the streaming path does.
            var leftRows = new List<byte[]>();
            var scan = CoerceBranchRows(left, schema, batch, outer).Select(row =>
            {
                leftRows.Add(row);
                return row;
            });
            var filtered = (kind == SetOpKind.Intersect ? IntersectRows(scan, right, schema, batch, outer) : ExceptRows(scan, right, schema, batch, outer)).ToList();
            return Repeats(leftRows, schema, new(RowEqualityComparer.Instance)) ? SortSetOpRows(filtered, schema) : filtered;
        }

        // A union another union reads is one of that union's inputs.
        if (combined.SetOperationParent is { SetOperands.Kind: SetOpKind.Union })
            return rows;

        var inputs = UnionInputs(combined);
        if (inputs.Count >= 3 || (inputs.Count == 2 && (inputs[0].Leaves is null || inputs[1].Leaves is null || ReadByAnotherSetOperation(combined))))
            return SortSetOpRows(rows, schema);
        if (inputs.Count == 0 || inputs[0].Leaves is null)
            return rows;

        batch.Connection.StatementIo?.UseWorktable();
        var first = Scan(inputs[0].Leaves!, schema, batch, outer);
        var firstSeen = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
        var firstRepeats = Repeats(first, schema, firstSeen);
        if (inputs.Count == 1)
            return firstRepeats ? [.. SortSetOpRows(Distinct(first, schema), schema)] : first;

        var second = Scan(inputs[1].Leaves!, schema, batch, outer);
        var secondSeen = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
        var secondRepeats = Repeats(second, schema, secondSeen);
        if (firstSeen.Overlaps(secondSeen))
            return [.. SortSetOpRows(Distinct(first.Concat(second), schema), schema)];
        return [
            .. firstRepeats ? SortSetOpRows(Distinct(first, schema), schema) : first,
            .. secondRepeats ? SortSetOpRows(Distinct(second, schema), schema) : second,
        ];

        static List<byte[]> Scan(List<Selection> leaves, SqlType[] schema, BatchContext batch, Func<MultiPartName, SqlValue>? outer)
        {
            var scanned = new List<byte[]>();
            foreach (var leaf in leaves)
                scanned.AddRange(CoerceBranchRows(leaf, schema, batch, outer));
            return scanned;
        }
    }

    /// <summary>
    /// One input of a union as real plans it: a Constant Scan — its surviving
    /// constant branches as <see cref="Leaves"/> — or anything else (null).
    /// </summary>
    private readonly struct UnionInput(List<Selection>? leaves)
    {
        public readonly List<Selection>? Leaves = leaves;
    }

    /// <summary>
    /// The inputs of the one union real plans for <paramref name="union"/> and
    /// every <c>UNION</c> it reads, flattened through them, the branches an
    /// enclosing filter folded away left out.
    /// </summary>
    private static List<UnionInput> UnionInputs(Selection union)
    {
        var inputs = new List<UnionInput>();
        var (left, right, _) = union.SetOperands!.Value;
        foreach (var operand in (ReadOnlySpan<Selection>)[left, right])
        {
            if (operand.SetOperands is { Kind: SetOpKind.Union })
                inputs.AddRange(UnionInputs(operand));
            else
                inputs.AddRange(OperandInputs(operand));
        }
        return inputs;
    }

    /// <summary>
    /// What <paramref name="plan"/> amounts to as an operand once the branches
    /// an enclosing filter folded away are gone: nothing, one Constant Scan, or
    /// one other input — a set operation left with a single input collapsing
    /// to it.
    /// </summary>
    private static List<UnionInput> OperandInputs(Selection plan)
    {
        switch (plan.SetOperands)
        {
            case null:
                return plan.PrunedByOuterFilter ? [] : [new UnionInput(plan.IsSingleConstantRow ? [plan] : null)];
            case { Kind: SetOpKind.UnionAll } when plan.IsConstantScan:
                var live = Array.FindAll(plan.UnionAllBranches!, static branch => !branch.PrunedByOuterFilter);
                return live.Length == 0 ? [] : [new UnionInput([.. live])];
            case var (left, right, kind) when kind is SetOpKind.Union or SetOpKind.UnionAll:
                var inputs = kind == SetOpKind.Union ? UnionInputs(plan) : [.. OperandInputs(left), .. OperandInputs(right)];
                return inputs.Count <= 1 ? inputs : [new UnionInput(null)];
            default:
                return [new UnionInput(null)];
        }
    }

    /// <summary>
    /// Whether a <c>UNION ALL</c> or another set operator reading
    /// <paramref name="plan"/> combines it with an operand that survives.
    /// </summary>
    private static bool ReadByAnotherSetOperation(Selection plan)
    {
        for (var node = plan; node.SetOperationParent is { SetOperands: var (left, right, kind) } parent; node = parent)
        {
            if (kind != SetOpKind.UnionAll || OperandInputs(ReferenceEquals(left, node) ? right : left).Count > 0)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Folds an enclosing query's filter into the constant branches of the
    /// <c>UNION</c> / <c>UNION ALL</c> chains its derived tables and CTEs read,
    /// as real does before it plans the union, so a branch the filter rejects
    /// no longer counts toward the union's shape (probed 2026-10-06 against
    /// SQL Server 2025): <c>SELECT x FROM (SELECT 3 x UNION SELECT 1 UNION
    /// SELECT 2) d WHERE x &gt; 1</c> is 3, 2 — the two branches left
    /// concatenate — where the unfiltered three-branch union merges into 1, 2, 3.
    /// <para>
    /// A <c>WHERE</c> conjunct, or an inner join's <c>ON</c> one, folds when it reads the source's columns only
    /// bare, as operands of comparisons, <c>IN</c> lists, <c>BETWEEN</c> and
    /// <c>IS NULL</c> under <c>AND</c>, <c>OR</c> and <c>NOT</c>, beside
    /// written constants; a column inside arithmetic or a function, a
    /// <c>LIKE</c>, or a variable leaves it unfolded, and so does a branch
    /// projecting a variable. A branch is pruned when a folding conjunct isn't
    /// true of its constants.
    /// </para>
    /// </summary>
    private static void FoldOuterFilterIntoConstantUnions(BatchContext batch, FromSource[] sources, List<BooleanExpression> conjuncts)
    {
        if (conjuncts.Count == 0)
            return;
        for (var s = 0; s < sources.Length; s++)
        {
            var source = sources[s];
            if (!source.LateralIsQueryBody || source.LateralPlan is not { SetOperands: not null, ReadsStorage: false } body)
                continue;

            var folding = new List<BooleanExpression>();
            foreach (var conjunct in conjuncts)
                AddFoldingConjuncts(conjunct, sources, s, folding);
            var leaves = new List<Selection>();
            CollectConstantBranches(body, leaves);
            var first = !body.OuterFilterFolded;
            body.OuterFilterFolded = true;
            foreach (var leaf in leaves)
            {
                var pruned = folding.Count > 0 && RejectsBranch(batch, sources, s, leaf, folding);
                leaf.PrunedByOuterFilter = first ? pruned : leaf.PrunedByOuterFilter && pruned;
            }
        }

        static void AddFoldingConjuncts(BooleanExpression conjunct, FromSource[] sources, int sourceIndex, List<BooleanExpression> folding)
        {
            if (conjunct.ConstantFoldRole == BooleanExpression.FoldRole.Conjunction)
            {
                var shape = new NodeShape();
                conjunct.Describe(shape);
                foreach (var child in shape.ChildNodes)
                {
                    if (child is BooleanExpression operand)
                        AddFoldingConjuncts(operand, sources, sourceIndex, folding);
                }
            }
            else if (FoldsIntoBranches(conjunct, sources, sourceIndex))
            {
                folding.Add(conjunct);
            }
        }

        static void CollectConstantBranches(Selection plan, List<Selection> leaves)
        {
            if (plan.SetOperands is var (left, right, kind))
            {
                if (kind is SetOpKind.Union or SetOpKind.UnionAll)
                {
                    CollectConstantBranches(left, leaves);
                    CollectConstantBranches(right, leaves);
                }
            }
            else if (plan is { IsSingleConstantRow: true, ProjectionExpressions: { } projections }
                && Array.TrueForAll(projections, static projection => Unaliased(projection).IsWrittenConstant))
            {
                leaves.Add(plan);
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="conjunct"/>, a <c>WHERE</c> conjunct, is a shape
    /// real folds into the constant branches of source
    /// <paramref name="sourceIndex"/>, reading at least one of its columns.
    /// </summary>
    private static bool FoldsIntoBranches(BooleanExpression conjunct, FromSource[] sources, int sourceIndex)
    {
        var readsSource = false;
        return Folds(conjunct) && readsSource;

        bool Folds(BooleanExpression predicate)
        {
            var shape = new NodeShape();
            predicate.Describe(shape);
            switch (predicate.ConstantFoldRole)
            {
                case BooleanExpression.FoldRole.Conjunction or BooleanExpression.FoldRole.Junction:
                    foreach (var child in shape.ChildNodes)
                    {
                        if (child is BooleanExpression inner ? !Folds(inner) : child is not null)
                            return false;
                    }
                    return true;
                case BooleanExpression.FoldRole.Comparison:
                    foreach (var child in shape.ChildNodes)
                    {
                        switch (child is Expression operand ? Peel(operand) : child)
                        {
                            case null:
                                continue;
                            case Expressions.Reference reference:
                                if (!ReadsSource(reference.ReferencedName))
                                    return false;
                                readsSource = true;
                                continue;
                            case Expression constant when constant.IsWrittenConstant:
                                continue;
                            default:
                                return false;
                        }
                    }
                    return true;
                default:
                    return false;
            }
        }

        bool ReadsSource(MultiPartName name)
        {
            try
            {
                return FindSourceColumn(sources, name).SourceIndex == sourceIndex;
            }
            catch (SimulatedSqlException)
            {
                return false;
            }
        }
    }

    /// <summary>Whether a folding conjunct isn't true of <paramref name="branch"/>'s constants.</summary>
    private static bool RejectsBranch(BatchContext batch, FromSource[] sources, int sourceIndex, Selection branch, List<BooleanExpression> folding)
    {
        try
        {
            var constants = new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch);
            var projections = branch.ProjectionExpressions!;
            var columns = sources[sourceIndex].Columns;
            var values = new SqlValue[projections.Length];
            for (var i = 0; i < values.Length; i++)
            {
                var value = projections[i].Run(constants);
                values[i] = i >= columns.Length || value.IsNull ? SqlValue.Null(i < columns.Length ? columns[i].Type : value.Type) : value.CoerceTo(columns[i].Type);
            }
            var row = new RuntimeContext(name => FindSourceColumn(sources, name) is (var s, var c) && s == sourceIndex && c < values.Length
                ? values[c]
                : throw SimulatedSqlException.InvalidColumnName(name), batch);
            return folding.Exists(conjunct => conjunct.Run(row) != true);
        }
        catch (SimulatedSqlException)
        {
            return false;
        }
    }

    private static IEnumerable<byte[]> IntersectRows(IEnumerable<byte[]> leftRows, Selection right, SqlType[] schema, BatchContext batch, Func<MultiPartName, SqlValue>? outer)
    {
        var rightSet = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
        foreach (var rb in CoerceBranchRows(right, schema, batch, outer))
            _ = rightSet.Add(DecodeRowToValues(rb, schema));

        var emitted = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
        foreach (var rowBytes in leftRows)
        {
            var values = DecodeRowToValues(rowBytes, schema);
            if (rightSet.Contains(values) && emitted.Add(values))
                yield return rowBytes;
        }
        batch.Connection.StatementIo?.UseWorktable();
    }

    private static IEnumerable<byte[]> ExceptRows(IEnumerable<byte[]> leftRows, Selection right, SqlType[] schema, BatchContext batch, Func<MultiPartName, SqlValue>? outer)
    {
        var rightSet = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
        foreach (var rb in CoerceBranchRows(right, schema, batch, outer))
            _ = rightSet.Add(DecodeRowToValues(rb, schema));

        var emitted = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
        foreach (var rowBytes in leftRows)
        {
            var values = DecodeRowToValues(rowBytes, schema);
            if (!rightSet.Contains(values) && emitted.Add(values))
                yield return rowBytes;
        }
        batch.Connection.StatementIo?.UseWorktable();
    }

    /// <summary>
    /// Binds a top-level ORDER BY over a set-op chain the way real does, at
    /// parse time (probe-confirmed: the errors fire on empty tables). Each term
    /// is legal only as an in-range ordinal, a bare reference to a projected
    /// column — by output alias, or by the source column behind one — or an
    /// expression the first branch selects, matched by shape as DISTINCT's is
    /// (<see cref="DistinctOrderTermOrdinal"/>), which then stands for its
    /// position (probed 2027-01-01 against SQL Server 2025). Anything
    /// else is an error, and *which* error is the point of the pass: real binds
    /// every column name the term uses against the first branch's FROM scope
    /// and reports that failure first (Msg 207 for a name no source has, Msg
    /// 4104 when the qualifier itself names no source), falling to Msg 104 only
    /// once every name binds. So <c>ORDER BY name</c> over
    /// <c>SELECT id … UNION …</c> is Msg 104 while <c>ORDER BY nosuch</c> is
    /// Msg 207, and an expression over a bound name (<c>ORDER BY id + 1</c>,
    /// <c>ORDER BY LEN(name)</c>, <c>ORDER BY (SELECT 1)</c>) is Msg 104
    /// because the combined stream carries no such column to sort by.
    /// </summary>
    /// <remarks>
    /// An output alias is in scope for a *bare* term only: real rejects
    /// <c>ORDER BY zz + 1</c> over <c>SELECT id + 1 AS zz … UNION …</c> with
    /// Msg 207 on <c>zz</c>, so the alias never enters the binding walk.
    /// A term's subquery binds in its own scope, which its own parse already
    /// did — <see cref="Expression.VisitColumnReferences(Action{MultiPartName})"/> not descending into
    /// one is what keeps this walk out of it.
    /// A constant term (<c>ORDER BY 'x'</c>) never reaches this walk — the
    /// ORDER BY parser rejects it with Msg 408 for both the set-op and the
    /// single-SELECT path.
    /// Real reports every failure it finds rather than the first: each term's
    /// unbound names in order, then that term's Msg 104, across every term
    /// (probed 2026-09-26: <c>ORDER BY zz + a</c> is 207, 207, 104).
    /// </remarks>
    private static void ValidateSetOpOrderByTerms(
        List<OrderBySpec> orderBy,
        string[] columnNames,
        MultiPartName?[]? projectionSources,
        Expression[]? projections,
        FromSource[] sources)
    {
        List<SimulatedSqlException>? errors = null;
        for (var item = 0; item < orderBy.Count; item++)
        {
            var spec = orderBy[item];
            if (spec.IsOrdinal)
            {
                // Real follows an out-of-range position with the set
                // operation's Msg 104 (probed 2026-10-01 against SQL Server
                // 2025).
                if (spec.Ordinal < 1 || spec.Ordinal > columnNames.Length)
                {
                    (errors ??= []).Add(SimulatedSqlException.OrderByPositionOutOfRange(spec.Ordinal));
                    errors.Add(SimulatedSqlException.OrderByItemNotInSelectListWithSetOperator());
                }
                continue;
            }

            var term = spec.Expr!;
            if (term is Expressions.Parenthesized && UnwrapParentheses(term) is Expressions.Reference bare)
                (term, orderBy[item]) = (bare, OrderBySpec.FromExpression(bare, spec.Descending));
            if (term is Expressions.Reference alias && OutputNameOrdinalOf(alias.ReferencedName, columnNames) is var named and >= 0)
            {
                // A name two output columns share is ambiguous (probed
                // 2026-09-28 against SQL Server 2025).
                for (var k = named + 1; k < columnNames.Length; k++)
                {
                    if (alias.ReferencedName.LeafIs(columnNames[k]))
                    {
                        (errors ??= []).Add(SimulatedSqlException.AmbiguousColumnName(alias.ReferencedName.Leaf));
                        break;
                    }
                }
                continue;
            }

            var bound = true;
            term.VisitColumnReferences(name =>
            {
                if (FindSourceColumn(sources, name, reads: false).SourceIndex >= 0)
                    return;
                (errors ??= []).Add(UnresolvedNameError(sources, name));
                bound = false;
            });

            if (bound && term is Expressions.Reference projected && ProjectionSourceOrdinalOf(projected.ReferencedName, projectionSources) >= 0)
                continue;
            if (bound && term is not Expressions.Reference && projections is not null && DistinctOrderTermOrdinal(sources, [.. projections], columnNames, spec) is var selected and > 0)
            {
                orderBy[item] = OrderBySpec.FromOrdinal(selected, spec.Descending);
                continue;
            }

            (errors ??= []).Add(SimulatedSqlException.OrderByItemNotInSelectListWithSetOperator());
        }
        if (errors is not null)
            throw SimulatedSqlException.Aggregate(errors);
    }

    /// <summary>
    /// Whether any FROM source answers to <paramref name="name"/>'s prefix,
    /// schema and database parts included — the split between real's Msg 4104
    /// (nothing in scope carries the prefix) and Msg 207 (the prefix binds but
    /// the column doesn't).
    /// </summary>
    private static bool QualifiesAnySource(FromSource[] sources, MultiPartName name)
    {
        foreach (var source in sources)
        {
            if (source.IsNamedBy(name) && (name.Count < 3 || source.AnswersPrefix(name, name.Count - 1)))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Wraps a Selection (typically the combined result of a set-op chain) with
    /// a top-level ORDER BY pass. References resolve against the inner plan's
    /// projected columns and ordinals only — there are no source columns in the
    /// combined stream to fall back to, which
    /// <see cref="ValidateSetOpOrderByTerms"/> enforces up front. (Single-SELECT
    /// queries with ORDER BY take a different path: ORDER BY stays inside the
    /// branch's projection so it can reference non-projected source columns,
    /// matching SQL Server's documented behavior. A FROM-less single SELECT
    /// reaches this seam anyway, which is why the validation gates on
    /// <see cref="IsSetOperationResult"/>.)
    /// </summary>
    private static Selection ApplyTopLevelOrderBy(Selection inner, List<OrderBySpec> orderBy, Expression? offsetExpression, Expression? fetchExpression)
    {
        var schema = inner.Schema;
        var columnNames = inner.ColumnNames;

        // Cached HeapColumn[] for the combined schema, so per-column key decodes
        // hit RowLayout's identity-keyed geometry cache (see RowDecoder.ColumnsFor).
        var keyColumns = RowDecoder.ColumnsFor(schema);

        // Per output column, the column reference behind it when the projection
        // is a plain one (`num AS Col2` → `num`), so a top-level ORDER BY can
        // name either form. Null entries are computed projections, which have
        // no source reference to match.
        var projections = inner.ProjectionExpressions is { } projected && projected.Length == columnNames.Length ? projected : null;
        var projectionSources = projections is null ? null : ProjectionSourceReferences(projections);

        // A skip-mode placeholder source stands in for a table real would defer
        // the whole statement's binding on, so no ORDER BY name in scope can be
        // a compile error.
        if (inner.IsSetOperationResult && inner.BranchFromSources is { } branchSources && !AnyPlaceholderSource(branchSources))
            ValidateSetOpOrderByTerms(orderBy, columnNames, projectionSources, projections, branchSources);

        return new Selection(schema, columnNames,
            hasOrderBy: true,
            hasTopOrOffsetOrFetch: inner.HasTopOrOffsetOrFetch || offsetExpression is not null || fetchExpression is not null,
            (batch, outerResolver) =>
        {
            // Per-execution count resolution: the expressions may carry
            // parameters, and this closure replays across executions of a
            // plan-cached SELECT.
            var (offsetCount, fetchCount) = new PageLimit(offsetExpression, fetchExpression).Resolve(batch, outerResolver);
            var allRows = inner.Execute(batch, outerResolver).RowBytes.ToList();

            if (orderBy.Count != 0 && allRows.Count > 1)
            {
                // The inner set-op chain yields byte[] rows natively (branch
                // dedup / coercion re-encode). Keep that form through the sort
                // and let the reader / TDS cursor decode once at drain —
                // eagerly decoding every column into SqlValue[] here only to
                // re-materialize strings for the whole buffer measured slower
                // and heavier than the lazy-from-bytes path. Sort keys decode
                // only the ORDER BY columns off each row, not the full tuple.
                var limits = new TopSpec(null, null, withTies: false, LimitsAreConstant(offsetExpression, fetchExpression) || batch.CurrentStatement.Recompiles);
                var ranked = RankingFor<byte[]>(orderBy, limits, offsetCount, fetchCount);
                ranked.AddAll(allRows.ConvertAll(rowBytes => (rowBytes, ComputeTopLevelOrderKeys(orderBy, columnNames, keyColumns, projectionSources, rowBytes, batch))));
                return ranked.Rank(offsetCount ?? 0, RankWindowEnd(limits, offsetCount, fetchCount, ranked.Count)).Select(static entry => entry.Payload);
            }

            return ApplyOffsetTake(allRows, offsetCount, fetchCount);
        }, intoTarget: inner.IntoTarget, destColumnSchema: inner.DestColumnSchema)
        {
            IntoDataSpace = inner.IntoDataSpace,
            // The sort reorders rows without touching the projection, so the
            // AUTO serializers keep reading the same level binding.
            AutoSourceNames = inner.AutoSourceNames,
            AutoColumnSource = inner.AutoColumnSource,
            AutoColumnOrdinal = inner.AutoColumnOrdinal,
            ColumnMasks = inner.ColumnMasks,
            VolatileColumns = inner.VolatileColumns,
            // Nor the result's metadata: the combined nullability, the numeric
            // spelling and the alias types survive the ORDER BY.
            ColumnNullability = inner.ColumnNullability,
            ColumnReportsNumeric = inner.ColumnReportsNumeric,
            ColumnAliasTypes = inner.ColumnAliasTypes,
            ColumnXmlTypings = inner.ColumnXmlTypings,
            ColumnWireFlags = inner.ColumnWireFlags,
            ColumnDerivedWireFlags = inner.ColumnDerivedWireFlags,
        };
    }
}

/// <summary>
/// Equality comparer for projected rows (<see cref="SqlValue"/> tuples). Used
/// by DISTINCT to dedupe based on the same equality semantics as the
/// <c>=</c> operator: collation-aware string comparison, ANSI trailing-space
/// padding, two NULLs of the same type compare equal, and
/// <c>datetimeoffset</c> compares by UTC instant.
/// </summary>
internal sealed class RowEqualityComparer : IEqualityComparer<SqlValue[]>
{
    public static readonly RowEqualityComparer Instance = new();

    public bool Equals(SqlValue[]? x, SqlValue[]? y)
    {
        if (ReferenceEquals(x, y)) return true;
        if (x is null || y is null || x.Length != y.Length) return false;
        for (var i = 0; i < x.Length; i++)
            if (!x[i].Equals(y[i])) return false;
        return true;
    }

    public int GetHashCode(SqlValue[] obj)
    {
        var hash = new HashCode();
        foreach (var v in obj)
            hash.Add(v);
        return hash.ToHashCode();
    }
}
