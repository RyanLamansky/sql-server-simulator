using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// Discriminator for the window functions the simulator models.
/// <see cref="RowNumber"/> / <see cref="Rank"/> / <see cref="DenseRank"/> /
/// <see cref="NTile"/> are ranking functions (require ORDER BY inside OVER,
/// emit one value per row based on the sorted partition; reject explicit
/// frames). <see cref="Lag"/> / <see cref="Lead"/> are offset functions
/// (also reject explicit frames). <see cref="FirstValue"/> /
/// <see cref="LastValue"/> read a specific row's value within the current
/// frame; their default-frame semantic (<c>RANGE UNBOUNDED PRECEDING TO
/// CURRENT ROW</c>) means LAST_VALUE returns the current row's value /
/// peer-tie last unless an explicit frame widens the window.
/// <see cref="Aggregate"/> wraps an <see cref="AggregateExpression"/>
/// (<c>SUM/AVG/COUNT/...</c> with <c>OVER</c>) and applies the same per-row
/// frame extent for running totals + sliding aggregations.
/// <see cref="CumeDist"/> / <see cref="PercentRank"/> are distribution
/// ranking functions (require ORDER BY inside OVER like the other ranking
/// functions, reject explicit frames). <see cref="PercentileCont"/> /
/// <see cref="PercentileDisc"/> are ordered-set analytic functions: their
/// ordering comes from a mandatory <c>WITHIN GROUP (ORDER BY ...)</c> clause,
/// their OVER clause carries only PARTITION BY (ORDER BY there is rejected),
/// and the per-partition percentile is broadcast to every row.
/// </summary>
internal enum WindowKind
{
    RowNumber,
    Aggregate,
    Rank,
    DenseRank,
    NTile,
    Lag,
    Lead,
    FirstValue,
    LastValue,
    CumeDist,
    PercentRank,
    PercentileCont,
    PercentileDisc,
}

/// <summary>
/// SQL window function call (<c>ROW_NUMBER() OVER(...)</c> or
/// <c>SUM/AVG/COUNT/MIN/MAX/STDEV/STDEVP/VAR/VARP/COUNT_BIG/CHECKSUM_AGG/APPROX_COUNT_DISTINCT
/// (...) OVER (PARTITION BY ...)</c>). Like <see cref="AggregateExpression"/>,
/// the value can't be computed row-by-row in isolation — the executor
/// buffers the post-WHERE tuple stream, partitions rows by
/// <see cref="PartitionBy"/>, and either sorts each partition by
/// <see cref="OrderBy"/> + assigns ROW_NUMBER ranks, or runs an
/// <see cref="Aggregator"/> through the partition + broadcasts the
/// per-partition result, before binding the per-tuple result via
/// <see cref="BindResult"/>.
/// </summary>
/// <remarks>
/// EF Core 10's emission shape: ROW_NUMBER lives inside an inner SELECT
/// that's wrapped as a derived table; the outer query filters via
/// <c>WHERE row &lt;= N</c> (Take) or <c>WHERE 1 &lt; row AND row &lt;= K</c>
/// (Skip+Take). Aggregate-OVER broadcasts a per-group result; with
/// <c>ORDER BY</c> inside OVER the default frame is
/// <c>RANGE UNBOUNDED PRECEDING TO CURRENT ROW</c> (running total, peer-tie
/// groups share extents). Explicit <c>ROWS BETWEEN</c> / <c>RANGE BETWEEN</c>
/// frames are accepted for the value family (FIRST_VALUE / LAST_VALUE) and
/// for aggregate-OVER; ranking (ROW_NUMBER / RANK / DENSE_RANK / NTILE)
/// and offset (LAG / LEAD) functions reject explicit frames with Msg 10752.
/// <c>RANGE</c> is restricted to <c>UNBOUNDED</c> / <c>CURRENT ROW</c>
/// bounds (Msg 4194 on <c>N PRECEDING</c> / <c>N FOLLOWING</c>) — matches
/// real SQL Server.
/// </remarks>
internal sealed class WindowExpression : Expression
{
    public readonly WindowKind Kind;

    // Settable so a bare `OVER w` reference can be patched with its named-window
    // definition once the trailing WINDOW clause is parsed (see ApplyNamedWindow).
    public Expression[] PartitionBy;

    public OrderBySpec[] OrderBy;

    /// <summary>
    /// Whether every <see cref="OrderBy"/> term has one value for all the rows
    /// the query reads, so the window sorts nothing: a constant, or a column
    /// whose source projects one (<see cref="Selection.ConstantColumns"/>).
    /// Settled once the query's sources are bound.
    /// </summary>
    public bool OrdersByConstants;

    /// <summary>
    /// For <see cref="WindowKind.Aggregate"/>, the wrapped aggregate
    /// expression (kind, operand, etc.). Null for every other kind.
    /// The aggregate's own <see cref="AggregateExpression.BindResult"/> is
    /// never called when wrapped — only the surrounding window's
    /// <see cref="BindResult"/> is, since the aggregate's runtime path goes
    /// through the window's bound value.
    /// </summary>
    public readonly AggregateExpression? AggregateInfo;

    /// <summary>
    /// For <see cref="WindowKind.Lag"/> / <see cref="WindowKind.Lead"/> /
    /// <see cref="WindowKind.FirstValue"/>, the value expression evaluated
    /// against the referenced row (lag-offset row / lead-offset row / first
    /// row in partition). Null for ranking functions and aggregates.
    /// </summary>
    public readonly Expression? Operand;

    /// <summary>
    /// For <see cref="WindowKind.Lag"/> / <see cref="WindowKind.Lead"/>,
    /// the optional offset expression (defaults to 1). Evaluated once per
    /// query with no row context — column references trigger a runtime
    /// resolver error rather than a parser-side restriction. Null otherwise.
    /// </summary>
    public readonly Expression? OffsetArg;

    /// <summary>
    /// For <see cref="WindowKind.Lag"/> / <see cref="WindowKind.Lead"/>,
    /// the optional default expression returned when the offset crosses
    /// the partition boundary (defaults to typed NULL). Evaluated once per
    /// query in the same context as <see cref="OffsetArg"/>. Null otherwise.
    /// </summary>
    public readonly Expression? DefaultArg;

    /// <summary>
    /// For <see cref="WindowKind.NTile"/>, the bucket-count expression.
    /// Evaluated once per query — real SQL Server requires a positive
    /// bigint constant/parameter. Null for every other kind.
    /// </summary>
    public readonly Expression? BucketCount;

    /// <summary>
    /// For <see cref="WindowKind.PercentileCont"/> / <see cref="WindowKind.PercentileDisc"/>,
    /// the percentile fraction argument (a value in <c>[0, 1]</c>). Evaluated
    /// once per query — real SQL Server allows a constant, variable, or
    /// parameter; out-of-range / NULL surfaces Msg 8727 at runtime. The
    /// <c>WITHIN GROUP</c> ordering is stored in <see cref="OrderBy"/> (exactly
    /// one entry). Null for every other kind.
    /// </summary>
    public readonly Expression? PercentileArg;

    /// <summary>
    /// Explicit window frame for the value family
    /// (<see cref="WindowKind.FirstValue"/> / <see cref="WindowKind.LastValue"/>)
    /// and aggregate-OVER (<see cref="WindowKind.Aggregate"/>). Null = use the
    /// default frame: whole partition when no ORDER BY is present;
    /// <c>RANGE UNBOUNDED PRECEDING TO CURRENT ROW</c> when ORDER BY is
    /// present (running-total semantic with peer-tie grouping). Ranking
    /// functions and LAG/LEAD reject explicit frames at parse via Msg 10752,
    /// so this field stays null for those kinds and the executor short-
    /// circuits on Kind alone.
    /// </summary>
    public FrameSpec? Frame;

    /// <summary>
    /// <c>IGNORE NULLS</c>, which only the value pair and <c>LAG</c> /
    /// <c>LEAD</c> take (<see cref="ReadNullTreatment"/>): the value pair then
    /// answers the frame's first or last non-null value, and <c>LAG</c> /
    /// <c>LEAD</c> step on past a null target until they reach a value.
    /// </summary>
    public readonly bool IgnoreNulls;

    private WindowExpression(
        WindowKind kind,
        Expression[] partitionBy,
        OrderBySpec[] orderBy,
        AggregateExpression? aggregateInfo,
        Expression? operand = null,
        Expression? offsetArg = null,
        Expression? defaultArg = null,
        Expression? bucketCount = null,
        Expression? percentileArg = null,
        FrameSpec? frame = null,
        bool ignoreNulls = false)
    {
        this.Kind = kind;
        this.PartitionBy = partitionBy;
        this.OrderBy = orderBy;
        this.AggregateInfo = aggregateInfo;
        this.Operand = operand;
        this.OffsetArg = offsetArg;
        this.DefaultArg = defaultArg;
        this.BucketCount = bucketCount;
        this.PercentileArg = percentileArg;
        this.Frame = frame;
        this.IgnoreNulls = ignoreNulls;
    }

    /// <summary>
    /// Reads an optional <c>IGNORE NULLS</c> / <c>RESPECT NULLS</c> between a
    /// window function's argument list and its <c>OVER</c>, the cursor on the
    /// token after the closing <c>)</c> and left on the one after the clause;
    /// returns whether it was <c>IGNORE NULLS</c>. Only the value pair and
    /// <c>LAG</c> / <c>LEAD</c> take either, and any other function is Msg 16208
    /// naming the one written (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static bool ReadNullTreatment(ParserContext context, string functionLowerName, bool supported)
    {
        if (context.Token is not UnquotedString { Value: var word }
            || !(word.Equals("IGNORE", StringComparison.OrdinalIgnoreCase) || word.Equals("RESPECT", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }
        var checkpoint = context.SaveCheckpoint();
        if (context.GetNextOptional() is not UnquotedString { Value: var nulls } || !nulls.Equals("NULLS", StringComparison.OrdinalIgnoreCase))
        {
            context.RestoreCheckpoint(checkpoint);
            return false;
        }
        var ignore = word.Equals("IGNORE", StringComparison.OrdinalIgnoreCase);
        if (!supported)
            throw SimulatedSqlException.NullTreatmentNotSupported(functionLowerName, ignore ? "IGNORE NULLS" : "RESPECT NULLS");
        context.MoveNextRequired();
        return ignore;
    }

    /// <summary>
    /// A <c>ROW_NUMBER()</c> over <paramref name="orderBy"/>, registered with
    /// the query block in scope, which ranks the rows a
    /// <c>NEXT VALUE FOR … OVER (ORDER BY …)</c> draws for; null where no query
    /// block collects windows — a <c>VALUES</c> row, whose one row needs no
    /// ranking.
    /// </summary>
    internal static WindowExpression? RegisterSequenceRank(ParserContext context, OrderBySpec[] orderBy) =>
        context.AllowsWindowExpressions && context.WindowCollector is not null
            ? Register(context, new WindowExpression(WindowKind.RowNumber, [], orderBy, aggregateInfo: null))
            : null;

    /// <summary>
    /// <see cref="RegisterSequenceRank"/> for a reference written <c>OVER w</c>,
    /// whose ordering the <c>WINDOW</c> clause supplies once it has parsed.
    /// </summary>
    internal static WindowExpression? RegisterNamedSequenceRank(ParserContext context, string windowName) =>
        context.AllowsWindowExpressions && context.WindowCollector is not null
            ? RegisterNamedWindowReference(context, new WindowExpression(WindowKind.RowNumber, [], [], aggregateInfo: null), new WindowBody([], [], null, windowName))
            : null;

    private static WindowExpression Register(ParserContext context, WindowExpression expression)
    {
        // Outside any query block — an UPDATE's SET list, say — no select
        // list or ORDER BY is there to hold one either.
        if (!context.AllowsWindowExpressions || context.WindowCollector is not { } collector)
            throw SimulatedSqlException.WindowedFunctionInWrongClause();
        collector.Add(expression);
        // Real binds the OVER clause before the function's own arguments.
        if (context.Batch.BindErrors is { } report)
        {
            (int Start, int End)? over = null;
            foreach (var partition in expression.PartitionBy)
                over = Widen(over, report.SpanOf(partition));
            foreach (var item in expression.OrderBy)
                over = Widen(over, report.SpanOf(item.Expr));
            if (over is { } overSpan)
            {
                foreach (var argument in (Expression?[])[expression.AggregateInfo?.Operand, expression.Operand, expression.OffsetArg, expression.DefaultArg])
                {
                    if (report.SpanOf(argument) is { } span && span.End <= overSpan.Start)
                        report.Defer(span.Start, span.End, overSpan.End, sub: 1);
                }
            }
        }
        return expression;

        static (int Start, int End)? Widen((int Start, int End)? span, (int Start, int End)? more) =>
            (span, more) switch
            {
                (null, _) => more,
                (_, null) => span,
                ({ } a, { } b) => (Math.Min(a.Start, b.Start), Math.Max(a.End, b.End)),
            };
    }

    /// <summary>
    /// True when this window's frame is <c>RANGE</c> — written that way, or the
    /// default frame an <c>ORDER BY</c> confers on a function that takes one.
    /// Which kinds take a default frame is probe-confirmed against SQL Server
    /// 2025 (2026-08-05) by the Msg 8728 diagnostic below, which fires exactly
    /// where a RANGE frame exists: the aggregate windows, the value pair, and
    /// — the surprise — <c>CUME_DIST</c>, while <c>ROW_NUMBER</c> /
    /// <c>RANK</c> / <c>DENSE_RANK</c> / <c>NTILE</c> / <c>PERCENT_RANK</c> and
    /// the <c>LAG</c> / <c>LEAD</c> pair carry no frame at all. The percentile
    /// pair is excluded because its <see cref="OrderBy"/> holds the mandatory
    /// <c>WITHIN GROUP</c> ordering rather than an <c>OVER</c> one.
    /// </summary>
    private bool HasRangeFrame => this.Frame is { } frame
        ? frame.IsRange
        : this.OrderBy.Length > 0
            && this.Kind is WindowKind.Aggregate or WindowKind.FirstValue or WindowKind.LastValue or WindowKind.CumeDist;

    /// <summary>
    /// Msg 4109 where another window stands in this one's arguments or its
    /// OVER, <c>LAG(ROW_NUMBER() OVER (…)) OVER (…)</c>; one of a subquery
    /// there is that query's own (probed 2026-12-29 against SQL Server 2025).
    /// </summary>
    private void RefuseNestedWindow() => this.Walk((node, _) =>
        node is not WindowExpression || ReferenceEquals(node, this) ? true : throw SimulatedSqlException.WindowedFunctionInAggregate());

    /// <summary>
    /// Applies real's Msg 8728 gate to every window this query block parsed,
    /// and Msg 4109 to one within another:
    /// a RANGE-framed window may not order by a MAX-typed (LOB) expression.
    /// Real settles this while compiling, so it fires over an empty rowset and
    /// inside a branch the statement never takes; the simulator matches by
    /// running here, once the trailing <c>WINDOW</c> clause has patched every
    /// <c>OVER w</c> reference and each window's ORDER BY is final.
    /// </summary>
    /// <remarks>
    /// Real reaches the same message through <c>PARTITION BY</c> only when the
    /// ORDER BY list carries the LOB — a LOB partition key beside an ordinary
    /// ordering key is legal (probe-confirmed). <c>text</c> / <c>ntext</c> /
    /// <c>image</c> take Msg 306 and <c>xml</c> Msg 305 ahead of this check on
    /// real, so only the three MAX forms are matched here.
    /// </remarks>
    internal static void ValidateRangeFrameOrderBy(ParserContext context)
    {
        if (context.WindowCollector is not { Count: > 0 } windows)
            return;
        foreach (var window in windows)
        {
            window.RefuseNestedWindow();
            if (!window.HasRangeFrame)
                continue;
            foreach (var term in window.OrderBy)
            {
                if (term.Expr is { } expression && IsMaxFormType(TermType(context, expression)))
                    throw SimulatedSqlException.RangeFrameOrderByCannotContainLobType();
            }

            // …and the keys' declared widths may not sum past 900 bytes
            // (Msg 8729, probed 2026-09-24: nvarchar(450) passes, nvarchar(451)
            // is 902 bytes, and two keys add up).
            var totalBytes = 0;
            foreach (var term in window.OrderBy)
            {
                if (term.Expr is not { } expression || TermType(context, expression) is not { } type)
                {
                    totalBytes = 0;
                    break;
                }
                try
                {
                    totalBytes += BuiltInResources.GetSysColumnMetadata(new HeapColumn(string.Empty, type, maxLength: null, nullable: true)).MaxLength;
                }
                catch (NotSupportedException)
                {
                    // A type with no catalog width (sql_variant, a CLR type)
                    // leaves the check undecided rather than guessed.
                    totalBytes = 0;
                    break;
                }
            }
            if (totalBytes > 900)
                throw SimulatedSqlException.RangeFrameOrderByTooWide(totalBytes);
        }
    }

    /// <summary>
    /// Static type of one <c>OVER (ORDER BY …)</c> term, or <c>null</c> when
    /// the term names something this parse can't type yet. Declining to answer
    /// declines the Msg 8728 check for that term rather than surfacing a new
    /// error at a position that never reported one.
    /// </summary>
    private static SqlType? TermType(ParserContext context, Expression expression)
    {
        var resolver = context.OuterTypeResolver;
        if (resolver is null)
            return null;
        try
        {
            return expression.GetSqlType(context.Batch, resolver);
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// True for the three MAX forms real classifies as LOB in the Msg 8728
    /// diagnostic — <c>varchar(max)</c>, <c>nvarchar(max)</c>,
    /// <c>varbinary(max)</c>.
    /// </summary>
    internal static bool IsMaxFormType(SqlType? type) => type switch
    {
        VarcharSqlType v => v.length == SqlType.MaxLengthSentinel,
        NVarcharSqlType n => n.length == SqlType.MaxLengthSentinel,
        VarbinarySqlType b => b.length == SqlType.MaxLengthSentinel,
        _ => false,
    };

    /// <summary>
    /// Binds this expression's value for the row currently being projected
    /// into <paramref name="batch"/> (not onto this instance — a plan-cached
    /// <c>Selection</c> shares its tree across concurrent commands). The
    /// Selection executor calls this once per buffered tuple, just before
    /// running the projection expressions, with either the precomputed row
    /// number (ROW_NUMBER) or the per-partition aggregate result (aggregate
    /// windows).
    /// </summary>
    internal void BindResult(BatchContext batch, SqlValue value) => batch.BindProjectionResult(this, value);

    public override SqlValue Run(RuntimeContext runtime) =>
        runtime.Batch.BoundProjectionResults is { } bound && bound.TryGetValue(this, out var result)
            ? result
            : throw new InvalidOperationException("WindowExpression.Run was called before its result was bound; this indicates the Selection executor didn't recognize it as a window function.");

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        this.BindArguments(batch, resolveColumnType);
        return this.ResultType(batch, resolveColumnType);
    }

    /// <summary>
    /// The window's compile-time argument rules, probed 2026-09-25 against SQL
    /// Server 2025: a PARTITION BY / ORDER BY key must be comparable (Msg 306 /
    /// 305 / 249, as a query's own clauses report); NTILE's bucket count is an
    /// integer other than <c>bit</c> (Msg 4116); PERCENTILE_CONT interpolates,
    /// so its ordering key must be a number (Msg 402 naming the fraction's
    /// type and the key's); and a LAG / LEAD default converts to the operand's
    /// type as an assignment does — a literal default immediately, so
    /// <c>LAG(v, 1, 'x')</c> over an int is Msg 245 even over no rows.
    /// </summary>
    private void BindArguments(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        foreach (var key in this.PartitionBy)
        {
            if (key.GetSqlType(batch, resolveColumnType) is { IsIncomparable: true } keyType)
                throw Selection.NotComparableInClause(keyType, "PARTITION BY", key);
        }
        foreach (var item in this.OrderBy)
        {
            if (item.Expr is null)
                continue;
            var keyType = item.Expr.GetSqlType(batch, resolveColumnType);
            if (this.Kind == WindowKind.PercentileCont && this.PercentileArg is { } fraction
                && keyType.Category is not (SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money or SqlTypeCategory.Approximate))
            {
                throw SimulatedSqlException.IncompatibleDataTypesInOperator(
                    SqlType.OperandName(fraction.GetSqlType(batch, resolveColumnType), fraction),
                    SqlType.OperandName(keyType, item.Expr),
                    "percentile_cont");
            }
            if (keyType.IsUnorderable)
                throw Selection.NotComparableInClause(keyType, "ORDER BY", item.Expr);
        }
        // A constant count settles while compiling, so `NTILE(0)` refuses over
        // an empty input too (probed 2026-10-01 against SQL Server 2025).
        if (this.Kind == WindowKind.NTile && this.BucketCount is { } bucketCount
            && (IsUntypedNullLiteral(bucketCount) || bucketCount.GetSqlType(batch, resolveColumnType) is not { Category: SqlTypeCategory.Integer } countType || countType == SqlType.Bit
                || (ConstantFolding.TryFold(bucketCount, batch, out var foldedCount) && !foldedCount.IsNull && foldedCount.CoerceTo(SqlType.BigInt).AsInt64 <= 0)))
        {
            throw SimulatedSqlException.NTileBucketCountMustBePositive();
        }
        if (this.Kind is WindowKind.Lag or WindowKind.Lead && this.DefaultArg is { } defaultArg && !IsUntypedNullLiteral(this.Operand!))
        {
            var operandType = this.Operand!.GetSqlType(batch, resolveColumnType);
            AssignmentRules.RequireAssignable(defaultArg, defaultArg.GetSqlType(batch, resolveColumnType), operandType);
            if (defaultArg is Value { IsLiteral: true, IsUntypedNull: false } literal)
                _ = Cast.CoerceToDeclared(literal.Constant, operandType);
        }
    }

    /// <summary>
    /// <c>PERCENTILE_DISC</c> returns one of its ordering key's own values, and
    /// every partition holds one, so real projects it NOT NULL over a NOT NULL
    /// key (probed 2026-10-01 against SQL Server 2025); every other window
    /// function reads nullable, the ranking family included.
    /// </summary>
    internal override bool ResultIsNullable(NullabilityContext context) =>
        this.Kind != WindowKind.PercentileDisc || this.OrderBy[0].Expr is not { } key || key.ResultIsNullable(context);

    private SqlType ResultType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => this.Kind switch
    {
        WindowKind.RowNumber or WindowKind.Rank or WindowKind.DenseRank or WindowKind.NTile => SqlType.BigInt,
        WindowKind.CumeDist or WindowKind.PercentRank or WindowKind.PercentileCont => SqlType.Float,
        WindowKind.PercentileDisc => this.OrderBy[0].Expr!.GetSqlType(batch, resolveColumnType),
        WindowKind.Aggregate => this.AggregateInfo!.GetSqlType(batch, resolveColumnType),
        // A bare NULL has no type for the offset / value functions to carry
        // (Msg 8117 state 3, probed 2026-09-24 against SQL Server 2025).
        WindowKind.Lag or WindowKind.Lead or WindowKind.FirstValue or WindowKind.LastValue => IsUntypedNullLiteral(this.Operand!)
            ? throw SimulatedSqlException.OperandDataTypeInvalid("NULL", LowerNameFor(this.Kind), 3)
            : this.Operand!.GetSqlType(batch, resolveColumnType),
        _ => throw new InvalidOperationException($"Unknown window kind {this.Kind}."),
    };

    /// <summary>
    /// Parses <c>ROW_NUMBER() OVER(... )</c> — entered with the cursor on
    /// the <c>)</c> closing the empty argument list. Consumes the
    /// <c>OVER ( [PARTITION BY ...] ORDER BY ... )</c> clause and leaves
    /// the cursor on the OVER's closing <c>)</c>, matching the
    /// <see cref="Expression.Parse"/> dispatch's lookahead contract.
    /// </summary>
    public static WindowExpression ParseRowNumber(ParserContext context) =>
        ParseNoArgRankingFunction(context, WindowKind.RowNumber);

    /// <summary>Parses <c>RANK() OVER (... ORDER BY ...)</c>.</summary>
    public static WindowExpression ParseRank(ParserContext context) =>
        ParseNoArgRankingFunction(context, WindowKind.Rank);

    /// <summary>Parses <c>DENSE_RANK() OVER (... ORDER BY ...)</c>.</summary>
    public static WindowExpression ParseDenseRank(ParserContext context) =>
        ParseNoArgRankingFunction(context, WindowKind.DenseRank);

    /// <summary>Parses <c>CUME_DIST() OVER (... ORDER BY ...)</c>.</summary>
    public static WindowExpression ParseCumeDist(ParserContext context) =>
        ParseNoArgRankingFunction(context, WindowKind.CumeDist);

    /// <summary>Parses <c>PERCENT_RANK() OVER (... ORDER BY ...)</c>.</summary>
    public static WindowExpression ParsePercentRank(ParserContext context) =>
        ParseNoArgRankingFunction(context, WindowKind.PercentRank);

    /// <summary>
    /// Shared backbone for the no-operand ranking functions
    /// (<see cref="WindowKind.RowNumber"/> / <see cref="WindowKind.Rank"/> /
    /// <see cref="WindowKind.DenseRank"/>): the call's empty <c>()</c>, then
    /// the standard <c>OVER ( [PARTITION BY ...] ORDER BY ... )</c> tail.
    /// ORDER BY is required.
    /// </summary>
    private static WindowExpression ParseNoArgRankingFunction(ParserContext context, WindowKind kind)
    {
        var functionLowerName = LowerNameFor(kind);
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        _ = ReadNullTreatment(context, functionLowerName, supported: false);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Over })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (TryParseWindowReference(context, functionLowerName) is { } reference)
            return RegisterNamedWindowReference(context, new WindowExpression(kind, [], [], aggregateInfo: null), reference);

        var partitionBy = ParseOptionalPartitionBy(context);

        ExpectOrderBy(context, functionLowerName, partitionBy.Length > 0, rejectsFrame: true);
        var orderBy = ParseOrderByList(context);

        RejectFrameSpec(context, functionLowerName);

        return context.Token is not Operator { Character: ')' }
            ? throw SimulatedSqlException.SyntaxErrorNear(context)
            : Register(context, new WindowExpression(kind, partitionBy, orderBy, aggregateInfo: null));
    }

    /// <summary>
    /// Consumes the <c>ORDER BY</c> keywords an ordering-dependent function's
    /// <c>OVER</c> requires. An <c>OVER</c> that closes without one is Msg
    /// 4112, as is a frame after <c>PARTITION BY</c> for a function that takes
    /// one, where a function refusing frames reports the frame; a frame with
    /// no <c>PARTITION BY</c> ahead of it, and anything else, is a syntax
    /// error (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    private static void ExpectOrderBy(ParserContext context, string functionLowerName, bool hasPartition, bool rejectsFrame)
    {
        if (context.Token is Operator { Character: ')' })
            throw SimulatedSqlException.FunctionMustHaveOverWithOrderBy(functionLowerName);
        if (hasPartition && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Rows or ContextualKeyword.Range })
        {
            if (rejectsFrame)
                RejectFrameSpec(context, functionLowerName);
            throw SimulatedSqlException.FunctionMustHaveOverWithOrderBy(functionLowerName);
        }
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Order })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.By })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>
    /// Parses <c>NTILE(bucket_count) OVER (... ORDER BY ...)</c>. Cursor
    /// enters on the bucket-count argument (first token after the opening
    /// <c>(</c> the dispatcher consumed); leaves on the OVER's closing
    /// <c>)</c>. ORDER BY required.
    /// </summary>
    public static WindowExpression ParseNTile(ParserContext context)
    {
        var bucketCount = Expression.Parse(context);
        // The bucket count may read an outer query's columns but none of its
        // own level's (Msg 4195, probed 2026-09-25 against SQL Server 2025).
        if (context.ScopeSources is { } sources)
        {
            bucketCount.Walk((node, _) =>
            {
                if (node is Reference reference && Selection.FindSourceColumn(sources, reference.ReferencedName).SourceIndex >= 0)
                    throw SimulatedSqlException.NTileColumnReferenceNotAllowed(reference.ReferencedName.Leaf);
                return true;
            });
        }
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        _ = ReadNullTreatment(context, "ntile", supported: false);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Over })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (TryParseWindowReference(context, "ntile") is { } reference)
            return RegisterNamedWindowReference(context, new WindowExpression(WindowKind.NTile, [], [], aggregateInfo: null, bucketCount: bucketCount), reference);

        var partitionBy = ParseOptionalPartitionBy(context);
        ExpectOrderBy(context, "ntile", partitionBy.Length > 0, rejectsFrame: true);
        var orderBy = ParseOrderByList(context);

        RejectFrameSpec(context, "ntile");

        return context.Token is not Operator { Character: ')' }
            ? throw SimulatedSqlException.SyntaxErrorNear(context)
            : Register(context, new WindowExpression(WindowKind.NTile, partitionBy, orderBy, aggregateInfo: null, bucketCount: bucketCount));
    }

    /// <summary>Parses <c>LAG(expr [, offset [, default]]) OVER (... ORDER BY ...)</c>.</summary>
    public static WindowExpression ParseLag(ParserContext context) =>
        ParseLagLead(context, WindowKind.Lag);

    /// <summary>Parses <c>LEAD(expr [, offset [, default]]) OVER (... ORDER BY ...)</c>.</summary>
    public static WindowExpression ParseLead(ParserContext context) =>
        ParseLagLead(context, WindowKind.Lead);

    /// <summary>
    /// Shared backbone for <see cref="WindowKind.Lag"/> / <see cref="WindowKind.Lead"/>:
    /// up to three comma-separated arguments (operand, offset, default), then
    /// the OVER clause with required ORDER BY.
    /// </summary>
    private static WindowExpression ParseLagLead(ParserContext context, WindowKind kind)
    {
        var operand = Expression.Parse(context);
        Expression? offsetArg = null;
        Expression? defaultArg = null;
        if (context.Token is Operator { Character: ',' })
        {
            context.MoveNextRequired();
            offsetArg = Expression.Parse(context);
            if (context.Token is Operator { Character: ',' })
            {
                context.MoveNextRequired();
                defaultArg = Expression.Parse(context);
            }
        }
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var functionLowerName = LowerNameFor(kind);
        context.MoveNextRequired();
        var ignoreNulls = ReadNullTreatment(context, functionLowerName, supported: true);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Over })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (TryParseWindowReference(context, functionLowerName) is { } reference)
        {
            return RegisterNamedWindowReference(
                context,
                new WindowExpression(kind, [], [], aggregateInfo: null, operand: operand, offsetArg: offsetArg, defaultArg: defaultArg, ignoreNulls: ignoreNulls),
                reference);
        }

        var partitionBy = ParseOptionalPartitionBy(context);
        ExpectOrderBy(context, functionLowerName, partitionBy.Length > 0, rejectsFrame: true);
        var orderBy = ParseOrderByList(context);

        RejectFrameSpec(context, functionLowerName);

        return context.Token is not Operator { Character: ')' }
            ? throw SimulatedSqlException.SyntaxErrorNear(context)
            : Register(context, new WindowExpression(kind, partitionBy, orderBy, aggregateInfo: null, operand: operand, offsetArg: offsetArg, defaultArg: defaultArg, ignoreNulls: ignoreNulls));
    }

    /// <summary>
    /// Parses <c>FIRST_VALUE(expr) OVER (... ORDER BY ... [frame])</c>.
    /// Default frame (no explicit ROWS/RANGE) — paired with the required
    /// ORDER BY — is <c>RANGE UNBOUNDED PRECEDING TO CURRENT ROW</c>; under
    /// that frame FIRST_VALUE returns the operand evaluated at the
    /// partition's leading row. Explicit frames shift the "first" reference
    /// to the frame's start.
    /// </summary>
    public static Expression ParseFirstValue(ParserContext context) =>
        ParseFirstOrLastValue(context, WindowKind.FirstValue);

    /// <summary>
    /// Parses <c>LAST_VALUE(expr) OVER (... ORDER BY ... [frame])</c>.
    /// Default frame is <c>RANGE UNBOUNDED PRECEDING TO CURRENT ROW</c>;
    /// under that frame LAST_VALUE returns the current row's value (or
    /// the last of the peer-tie group under RANGE), not the partition's
    /// last value — for partition-last the caller must supply
    /// <c>ROWS BETWEEN UNBOUNDED PRECEDING AND UNBOUNDED FOLLOWING</c>.
    /// Probe-confirmed against SQL Server 2025.
    /// </summary>
    public static Expression ParseLastValue(ParserContext context) =>
        ParseFirstOrLastValue(context, WindowKind.LastValue);

    private static Expression ParseFirstOrLastValue(ParserContext context, WindowKind kind)
    {
        var operand = Expression.Parse(context);
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        // LAST_VALUE(x) WITHIN GROUP (GRAPH PATH) reads a SHORTEST_PATH's last step.
        if (kind == WindowKind.LastValue && GraphPathAggregate.IsAhead(context))
            return GraphPathAggregate.LastValue(operand, context);
        var ignoreNulls = ReadNullTreatment(context, LowerNameFor(kind), supported: true);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Over })
            throw context.Token is ReservedKeyword notOver ? SimulatedSqlException.SyntaxErrorNearKeyword(notOver) : SimulatedSqlException.SyntaxErrorNear(context);
        if (TryParseWindowReference(context, frameRejectingFunction: null) is { } reference)
            return RegisterNamedWindowReference(context, new WindowExpression(kind, [], [], aggregateInfo: null, operand: operand, ignoreNulls: ignoreNulls), reference);

        var partitionBy = ParseOptionalPartitionBy(context);
        ExpectOrderBy(context, LowerNameFor(kind), partitionBy.Length > 0, rejectsFrame: false);
        var orderBy = ParseOrderByList(context);

        var frame = ParseOptionalFrameSpec(context, orderByPresent: true);

        return context.Token is not Operator { Character: ')' }
            ? throw SimulatedSqlException.SyntaxErrorNear(context)
            : Register(context, new WindowExpression(kind, partitionBy, orderBy, aggregateInfo: null, operand: operand, frame: frame, ignoreNulls: ignoreNulls));
    }

    /// <summary>
    /// Parses an ordered-set analytic function
    /// (<c>PERCENTILE_CONT(p) WITHIN GROUP (ORDER BY sort [ASC|DESC]) OVER ([PARTITION BY ...])</c>
    /// or its <c>PERCENTILE_DISC</c> sibling). Entered with the cursor on the
    /// percentile-fraction argument (the first token after the opening <c>(</c>
    /// the dispatcher consumed); leaves the cursor on the OVER's closing
    /// <c>)</c>. The <c>WITHIN GROUP</c> ordering is mandatory and supplies the
    /// single sort key; <c>OVER</c> is mandatory (Msg 10753 when absent) and
    /// may carry only <c>PARTITION BY</c> (an <c>ORDER BY</c> inside OVER is
    /// rejected with Msg 10758).
    /// </summary>
    public static WindowExpression ParsePercentile(ParserContext context, WindowKind kind)
    {
        var functionLowerName = kind == WindowKind.PercentileCont ? "percentile_cont" : "percentile_disc";

        var percentileArg = Expression.Parse(context);
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // WITHIN GROUP ( ORDER BY <sort> [ASC|DESC] ). WITHIN is contextual.
        if (context.GetNextRequired() is not UnquotedString { ContextualKeyword: ContextualKeyword.Within })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Group })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Order })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.By })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        var sortExpr = Expression.Parse(context);
        // The sort key is the aggregated value here, so it keeps its own term.
        _ = ConstantFolding.RejectConstantWindowOrderByTerm(sortExpr, context);
        var descending = false;
        switch (context.Token)
        {
            case ReservedKeyword { Keyword: Keyword.Asc }:
                context.MoveNextRequired();
                break;
            case ReservedKeyword { Keyword: Keyword.Desc }:
                descending = true;
                context.MoveNextRequired();
                break;
        }
        if (context.Token is Operator { Character: ',' })
            throw SimulatedSqlException.WithinGroupNeedsOneExpression(functionLowerName, 1);
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var orderBy = new[] { OrderBySpec.FromExpression(sortExpr, descending) };

        // OVER is mandatory for the ordered-set analytic functions.
        context.MoveNextRequired();
        _ = ReadNullTreatment(context, functionLowerName, supported: false);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Over })
            throw SimulatedSqlException.FunctionMustHaveOverClause(functionLowerName);
        if (TryParseWindowReference(context, functionLowerName) is { } reference)
        {
            return RegisterNamedWindowReference(
                context,
                new WindowExpression(kind, [], orderBy, aggregateInfo: null, percentileArg: percentileArg),
                reference);
        }

        var partitionBy = ParseOptionalPartitionBy(context);

        // ORDER BY inside the OVER clause is rejected — the ordering must come
        // from WITHIN GROUP. A frame would also be invalid, but ORDER BY is the
        // only thing that can legally precede the closing ) at this point, so
        // any non-) token after PARTITION BY falls through to a syntax error.
        return context.Token is ReservedKeyword { Keyword: Keyword.Order }
            ? throw SimulatedSqlException.FunctionMayNotHaveOrderByInOver(functionLowerName)
            : context.Token is not Operator { Character: ')' }
                ? throw SimulatedSqlException.SyntaxErrorNear(context)
                : Register(context, new WindowExpression(kind, partitionBy, orderBy, aggregateInfo: null, percentileArg: percentileArg));
    }

    /// <summary>
    /// The refusal of an operand with no type — the bare <c>NULL</c>, or a
    /// derived column filled only with it: Msg 8117 state 3 for the offset and
    /// value functions, the aggregate's own for an aggregate window, and null
    /// for the kinds that take no operand.
    /// </summary>
    internal SimulatedSqlException? UntypedNullOperand() => this.Kind switch
    {
        WindowKind.Lag or WindowKind.Lead or WindowKind.FirstValue or WindowKind.LastValue => SimulatedSqlException.OperandDataTypeInvalid("NULL", LowerNameFor(this.Kind), 3),
        WindowKind.Aggregate => AggregateExpression.UntypedNullOperand(this.AggregateInfo!.Kind),
        _ => null,
    };

    /// <summary>
    /// Wraps an aggregate function that's followed by <c>OVER (...)</c>.
    /// Entered with cursor on the <c>OVER</c> keyword. Pops the just-parsed
    /// aggregate from the surrounding <see cref="ParserContext.AggregateCollector"/>
    /// (since it's evaluated through the window infrastructure rather than
    /// the GROUP BY pass), parses the OVER clause, and registers the
    /// resulting <see cref="WindowExpression"/> with
    /// <see cref="ParserContext.WindowCollector"/>. Leaves the cursor on
    /// the OVER's closing <c>)</c>.
    /// </summary>
    public static WindowExpression WrapAggregate(AggregateExpression aggregate, ParserContext context)
    {
        var window = WrapAggregateCore(aggregate, context);

        // Refused only once the window clause has parsed, so a syntax error
        // inside the clause wins (probed 2026-09-29 against SQL Server 2025).
        return aggregate.RefusedWindowName is { } refused
            ? throw SimulatedSqlException.FunctionNotValidForOver(refused, state: 5)
            : window;
    }

    private static WindowExpression WrapAggregateCore(AggregateExpression aggregate, ParserContext context)
    {
        // APPROX_COUNT_DISTINCT counts distinct values without a DISTINCT
        // written, so its window is judged by RefusedWindowName instead.
        if (aggregate.Distinct && aggregate.Kind != AggregateKind.ApproxCountDistinct)
            throw SimulatedSqlException.DistinctNotAllowedInOver();
        // Refused once the clause has parsed, so a syntax error inside it wins
        // (probed 2026-10-26 against SQL Server 2025).
        if (aggregate.Kind is AggregateKind.StringAgg or AggregateKind.ApproxPercentileCont or AggregateKind.ApproxPercentileDisc)
        {
            ParseClauseSyntax(context);
            throw SimulatedSqlException.FunctionNotValidForOver(aggregate.LowerName, aggregate.Kind == AggregateKind.StringAgg ? (byte)4 : (byte)8);
        }
        // JSON_ARRAYAGG's in-parens ORDER BY is mutually exclusive with OVER —
        // real SQL Server raises Msg 156 near the OVER keyword (the cursor is
        // on it here). JSON_OBJECTAGG can't carry an in-parens ORDER BY at all.
        if (aggregate.Kind == AggregateKind.JsonArrayAgg && aggregate.OrderBy is not null)
            throw context.Token is ReservedKeyword rk ? SimulatedSqlException.SyntaxErrorNearKeyword(rk) : SimulatedSqlException.SyntaxErrorNear(context);

        // The aggregate auto-registered with AggregateCollector during its
        // own Parse; remove it now that the window wrapper takes over the
        // evaluation. Aggregates inside windows must NOT also count in the
        // outer aggregate set, otherwise the executor's window+aggregate
        // mutual-exclusion check would fire on every aggregate window.
        var aggCollector = context.AggregateCollector;
        if (aggCollector is not null && aggCollector.Count > 0 && ReferenceEquals(aggCollector[^1], aggregate))
            aggCollector.RemoveAt(aggCollector.Count - 1);

        if (TryParseWindowReference(context, frameRejectingFunction: null) is { } reference)
            return RegisterNamedWindowReference(context, new WindowExpression(WindowKind.Aggregate, [], [], aggregate), reference);

        // A CLR aggregate's window takes a partition and nothing more: an
        // ORDER BY is Msg 156 at the keyword (probed 2026-09-28 against SQL
        // Server 2025).
        if (aggregate.Kind == AggregateKind.ClrAggregate)
        {
            var partitionBy = ParseOptionalPartitionBy(context);
            if (context.Token is ReservedKeyword { Keyword: Keyword.Order } orderKeyword)
                throw SimulatedSqlException.SyntaxErrorNearKeyword(orderKeyword);
            return context.Token is not Operator { Character: ')' }
                ? throw SimulatedSqlException.SyntaxErrorNear(context)
                : Register(context, new WindowExpression(WindowKind.Aggregate, partitionBy, [], aggregate));
        }

        // COUNT(*) / COUNT_BIG(*) — the two aggregates that carry no operand —
        // may frame an unordered partition; every other aggregate takes
        // Msg 10756. Probe-confirmed against SQL Server 2025:
        // `COUNT(*) OVER (PARTITION BY g ROWS BETWEEN UNBOUNDED PRECEDING AND
        // CURRENT ROW)` runs and the frame applies, while COUNT(v) / SUM(v) /
        // MIN(v) in that shape raise. COUNT(1) is not the star form and raises
        // with the rest.
        var body = ParseWindowBody(context, frameAllowedWithoutOrderBy: aggregate.Operand is null);

        return context.Token is not Operator { Character: ')' }
            ? throw SimulatedSqlException.SyntaxErrorNear(context)
            : Register(context, new WindowExpression(WindowKind.Aggregate, body.PartitionBy, body.OrderBy, aggregate, frame: body.Frame));
    }

    /// <summary>
    /// A parsed window body — the <c>PARTITION BY</c> / <c>ORDER BY</c> / frame
    /// triple shared by an inline <c>OVER (…)</c> and a named
    /// <c>WINDOW w AS (…)</c> definition, plus the optional name of a window
    /// the body refines.
    /// </summary>
    internal readonly struct WindowBody(Expression[] partitionBy, OrderBySpec[] orderBy, FrameSpec? frame, string? baseWindowName = null)
    {
        public readonly Expression[] PartitionBy = partitionBy;
        public readonly OrderBySpec[] OrderBy = orderBy;
        public readonly FrameSpec? Frame = frame;

        /// <summary>
        /// The named window this body refines — the <c>w</c> of <c>OVER w</c>,
        /// <c>OVER (w ORDER BY …)</c> or <c>WINDOW w2 AS (w …)</c>. Null when
        /// the body stands alone. The remaining fields hold only the elements
        /// written alongside the reference; the referenced window supplies the
        /// rest at resolution.
        /// </summary>
        public readonly string? BaseWindowName = baseWindowName;

        /// <summary>True when no element was written alongside a reference.</summary>
        public bool IsEmpty => this.PartitionBy.Length == 0 && this.OrderBy.Length == 0 && this.Frame is null;
    }

    /// <summary>
    /// Parses the interior of an <c>OVER ( … )</c> / <c>WINDOW w AS ( … )</c>
    /// clause — <c>[&lt;window-name&gt;] [PARTITION BY …] [ORDER BY …] [frame]</c>.
    /// Entered with the cursor on the first body token; leaves it on the
    /// closing <c>)</c>. <paramref name="frameRejectingFunction"/> names the
    /// function when a frame written here is invalid for it (Msg 10752);
    /// <paramref name="deferFrameOrderByCheck"/> suppresses the Msg 10756
    /// frame-needs-ORDER-BY gate because a referenced window may supply the
    /// ordering; <paramref name="allowWindowReference"/> admits the leading
    /// window name a <c>WINDOW</c>-clause definition may refine;
    /// <paramref name="frameAllowedWithoutOrderBy"/> exempts the calling
    /// function from that gate entirely (<c>COUNT(*)</c> / <c>COUNT_BIG(*)</c>).
    /// </summary>
    internal static WindowBody ParseWindowBody(
        ParserContext context,
        string? frameRejectingFunction = null,
        bool deferFrameOrderByCheck = false,
        bool allowWindowReference = false,
        bool frameAllowedWithoutOrderBy = false)
    {
        string? baseWindowName = null;
        if (allowWindowReference && context.Token is Name nameToken && !IsWindowBodyKeyword(nameToken))
        {
            baseWindowName = nameToken.Value;
            context.MoveNextRequired();
        }
        var partitionBy = ParseOptionalPartitionBy(context);
        var orderBy = Array.Empty<OrderBySpec>();
        if (context.Token is ReservedKeyword { Keyword: Keyword.Order })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.By })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            orderBy = ParseOrderByList(context);
        }
        if (frameRejectingFunction is not null)
            RejectFrameSpec(context, frameRejectingFunction);
        var frame = ParseOptionalFrameSpec(
            context,
            orderByPresent: orderBy.Length > 0 || deferFrameOrderByCheck,
            partitionByPresent: partitionBy.Length > 0,
            frameAllowedWithoutOrderBy: frameAllowedWithoutOrderBy);
        return new WindowBody(partitionBy, orderBy, frame, baseWindowName);
    }

    /// <summary>
    /// Reads an <c>OVER</c> clause for its grammar alone, from the <c>OVER</c>
    /// keyword to its closing paren or window name, for a call refused once the
    /// clause has parsed (<see cref="QuantifiedCall"/>): a syntax error inside
    /// the clause outranks the refusal, while what binding would settle — a
    /// constant ordering term, a frame's bounds or its missing ordering beside
    /// a partition, the window a name refers to — doesn't (probed 2026-10-01
    /// against SQL Server 2025). A frame standing alone is the syntax error at
    /// its keyword, and so is a window name refined by nothing.
    /// <paramref name="partitionOnly"/> reads the clause a user-defined
    /// aggregate takes, whose <c>ORDER BY</c> is the syntax error at its
    /// keyword and whose frame at its first word.
    /// </summary>
    internal static void ParseClauseSyntax(ParserContext context, bool partitionOnly = false)
    {
        var afterOver = context.GetNextRequired();
        if (afterOver is Name bareName && !IsWindowBodyKeyword(bareName))
            return;
        if (afterOver is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var opening = context.SaveCheckpoint();
        try
        {
            ParseClauseBodySyntax(context, partitionOnly);
        }
        catch (SimulatedSqlException error) when (error.Class > 15)
        {
            // A term that fails to bind as it parses (a missing sequence's
            // NEXT VALUE FOR) is something real meets only binding, after the
            // refusal; the rest of the clause is read for its parens alone.
            context.RestoreCheckpoint(opening);
            for (var depth = 1; depth > 0;)
            {
                depth += context.GetNextRequired() switch
                {
                    Operator { Character: '(' } => 1,
                    Operator { Character: ')' } => -1,
                    _ => 0,
                };
            }
        }
    }

    /// <summary>The body of <see cref="ParseClauseSyntax"/>, from its <c>(</c> to its <c>)</c>.</summary>
    private static void ParseClauseBodySyntax(ParserContext context, bool partitionOnly)
    {
        context.MoveNextRequired();
        var refines = context.Token is Name referenceName && !IsWindowBodyKeyword(referenceName);
        if (refines)
            context.MoveNextRequired();
        var elements = false;
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Partition })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.By })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            _ = ParseExpressionList(context);
            elements = true;
        }
        if (context.Token is ReservedKeyword { Keyword: Keyword.Order } order)
        {
            if (partitionOnly)
                throw SimulatedSqlException.SyntaxErrorNearKeyword(order);
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.By })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            do
            {
                context.MoveNextRequired();
                _ = Parse(context);
                if (context.Token is ReservedKeyword { Keyword: Keyword.Asc or Keyword.Desc })
                    context.MoveNextRequired();
            }
            while (context.Token is Operator { Character: ',' });
            elements = true;
        }
        if (!partitionOnly && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Rows or ContextualKeyword.Range })
        {
            if (!elements && !refines)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextRequired();
            if (context.Token is ReservedKeyword { Keyword: Keyword.Between })
            {
                context.MoveNextRequired();
                _ = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Following);
                if (context.Token is not ReservedKeyword { Keyword: Keyword.And })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.MoveNextRequired();
                _ = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Preceding);
            }
            else
            {
                _ = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Following);
            }
            elements = true;
        }
        if (context.Token is not Operator { Character: ')' } || (refines && !elements))
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>
    /// Returns true when an identifier-shaped token opens a window-body element
    /// rather than naming a window — <c>PARTITION</c>, <c>ROWS</c> and
    /// <c>RANGE</c> are contextual keywords, so they tokenize as names.
    /// <c>ORDER</c> is reserved and never reaches here.
    /// </summary>
    private static bool IsWindowBodyKeyword(Name token) =>
        token is UnquotedString { ContextualKeyword: ContextualKeyword.Partition or ContextualKeyword.Rows or ContextualKeyword.Range };

    /// <summary>
    /// Recognizes a named-window reference immediately after the <c>OVER</c>
    /// keyword — the bare <c>OVER w</c> form or the refining
    /// <c>OVER (w &lt;element&gt; …)</c> form (SQL Server 2022+). Entered with
    /// the cursor on <c>OVER</c>. Returns the reference and leaves the cursor
    /// on its last token (the name for the bare form, the closing <c>)</c> for
    /// the refining one); returns null for a self-contained <c>OVER (…)</c>,
    /// leaving the cursor on the first body token for the caller to parse.
    /// <paramref name="frameRejectingFunction"/> names the calling function
    /// when a frame written in the refinement is invalid for it (Msg 10752),
    /// and is null for the kinds that accept one.
    /// </summary>
    private static WindowBody? TryParseWindowReference(ParserContext context, string? frameRejectingFunction)
    {
        var afterOver = context.GetNextRequired();
        if (afterOver is Name bareName && !IsWindowBodyKeyword(bareName))
            return new WindowBody([], [], null, bareName.Value);
        if (afterOver is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is not Name referenceName || IsWindowBodyKeyword(referenceName))
            return null;
        context.MoveNextRequired();

        var body = ParseWindowBody(context, frameRejectingFunction, deferFrameOrderByCheck: true);
        // Real requires at least one refining element after the reference:
        // `OVER (w)` is Msg 102 even though `WINDOW w2 AS (w)` is legal.
        return body.IsEmpty || context.Token is not Operator { Character: ')' }
            ? throw SimulatedSqlException.SyntaxErrorNear(context)
            : new WindowBody(body.PartitionBy, body.OrderBy, body.Frame, referenceName.Value);
    }

    /// <summary>
    /// Registers a window function whose <c>OVER</c> clause referenced a named
    /// window. The definition parses later (the <c>WINDOW</c> clause sits after
    /// <c>HAVING</c>), so the expression is registered carrying only whatever
    /// the reference wrote inline and is patched by
    /// <c>Selection.ResolvePendingNamedWindows</c>.
    /// </summary>
    private static WindowExpression RegisterNamedWindowReference(ParserContext context, WindowExpression expression, WindowBody reference)
    {
        context.PendingNamedWindows.Add((expression, reference));
        return Register(context, expression);
    }

    /// <summary>
    /// The lowercase name real SQL Server uses for a kind in its window
    /// diagnostics. <see cref="WindowKind.Aggregate"/> has none: an aggregate
    /// window carries no per-kind restriction, so no diagnostic that names the
    /// function can reach it.
    /// </summary>
    private static string LowerNameFor(WindowKind kind) => kind switch
    {
        WindowKind.RowNumber => "row_number",
        WindowKind.Rank => "rank",
        WindowKind.DenseRank => "dense_rank",
        WindowKind.NTile => "ntile",
        WindowKind.Lag => "lag",
        WindowKind.Lead => "lead",
        WindowKind.FirstValue => "first_value",
        WindowKind.LastValue => "last_value",
        WindowKind.CumeDist => "cume_dist",
        WindowKind.PercentRank => "percent_rank",
        WindowKind.PercentileCont => "percentile_cont",
        WindowKind.PercentileDisc => "percentile_disc",
        _ => throw new InvalidOperationException($"Window kind {kind} has no diagnostic name."),
    };

    private string FunctionLowerName => LowerNameFor(this.Kind);

    /// <summary>
    /// True for the ranking and distribution kinds, which real states
    /// differently from the offset / value / ordered-set kinds in the
    /// named-window diagnostics (Msg 4106 and Msg 5366).
    /// </summary>
    private bool IsRankingFamily => this.Kind
        is WindowKind.RowNumber or WindowKind.Rank or WindowKind.DenseRank
        or WindowKind.NTile or WindowKind.CumeDist or WindowKind.PercentRank;

    /// <summary>
    /// Patches an <c>OVER w</c> / <c>OVER (w …)</c> window with the definition
    /// its reference resolved to, then applies the per-kind rules the inline
    /// <c>OVER (…)</c> parse applies at parse time. Real answers this position
    /// with its own error numbers rather than the inline ones — Msg 4106 for a
    /// frame a ranking / offset / percentile function may not carry, Msg 5366
    /// for a missing ORDER BY, Msg 5363 for an ORDER BY the percentile pair may
    /// not carry, and Msg 5364 for a frame with nothing to order against.
    /// </summary>
    public void ApplyNamedWindow(WindowBody body)
    {
        if (this.Kind is WindowKind.PercentileCont or WindowKind.PercentileDisc)
        {
            // OrderBy already holds the mandatory WITHIN GROUP ordering, so the
            // definition contributes PARTITION BY and nothing else.
            if (body.OrderBy.Length > 0)
                throw SimulatedSqlException.FunctionMayNotHaveOrderByInNamedWindow(this.FunctionLowerName);
            if (body.Frame is not null)
                throw SimulatedSqlException.NamedWindowMayNotHaveWindowFrame(this.FunctionLowerName, this.IsRankingFamily);
            this.PartitionBy = body.PartitionBy;
            return;
        }
        if (this.Kind != WindowKind.Aggregate)
        {
            if (body.Frame is not null && !AllowsFrame(this.Kind))
                throw SimulatedSqlException.NamedWindowMayNotHaveWindowFrame(this.FunctionLowerName, this.IsRankingFamily);
            if (body.OrderBy.Length == 0)
                throw SimulatedSqlException.FunctionMustHaveWindowWithOrderBy(this.FunctionLowerName, this.IsRankingFamily);
        }
        if (body.Frame is not null && body.OrderBy.Length == 0)
            throw SimulatedSqlException.NamedWindowFrameRequiresOrderBy();
        this.PartitionBy = body.PartitionBy;
        this.OrderBy = body.OrderBy;
        this.Frame = body.Frame;
    }

    /// <summary>
    /// True for the kinds that may carry an explicit frame — aggregate windows
    /// and the value pair. Every other kind rejects one.
    /// </summary>
    private static bool AllowsFrame(WindowKind kind) =>
        kind is WindowKind.Aggregate or WindowKind.FirstValue or WindowKind.LastValue;

    /// <summary>
    /// Parses an optional <c>PARTITION BY expr [, expr]*</c> clause inside
    /// an OVER. Entered with cursor on the first token of the OVER body; on
    /// return, cursor is on the next OVER-body lookahead token (typically
    /// <c>ORDER</c>, <c>ROWS</c>, <c>RANGE</c>, or the closing <c>)</c>).
    /// </summary>
    private static Expression[] ParseOptionalPartitionBy(ParserContext context)
    {
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Partition })
            return [];
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.By })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // An OVER body rejects NEXT VALUE FOR (Msg 11720) — real names OVER
        // alongside WHERE / ORDER BY / the rest in that message.
        using var rejection = context.EnterNextValueForScope(NextValueForScope.Clause);
        using var overBody = ParserScope.Enter(ref context.InOverBody, true);
        var keys = ParseExpressionList(context);
        for (var i = 0; i < keys.Length; i++)
            keys[i] = ConstantFolding.SettleWindowPartitionTerm(keys[i], context);
        return keys;
    }

    /// <summary>
    /// Rejects an explicit frame specification for kinds that aren't allowed
    /// to carry one (ranking + offset functions). Real SQL Server raises
    /// Msg 10752 ("The function 'X' may not have a window frame.").
    /// </summary>
    /// <remarks>
    /// The frame's own grammar, through the <c>OVER</c> clause's closing
    /// parenthesis, outranks the refusal (probed 2026-10-21 against SQL Server
    /// 2025: <c>ROW_NUMBER() OVER (ORDER BY id ROWS BETWEEN zz …)</c> is Msg
    /// 102 near 'zz').
    /// </remarks>
    private static void RejectFrameSpec(ParserContext context, string functionLowerName)
    {
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Rows or ContextualKeyword.Range })
            return;
        context.MoveNextRequired();
        if (context.Token is ReservedKeyword { Keyword: Keyword.Between })
        {
            context.MoveNextRequired();
            _ = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Following);
            if (context.Token is not ReservedKeyword { Keyword: Keyword.And })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextRequired();
            _ = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Preceding);
        }
        else
        {
            _ = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Following);
        }
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        throw SimulatedSqlException.FunctionMayNotHaveWindowFrame(functionLowerName, isRankingFamily: functionLowerName is not ("lag" or "lead" or "percentile_cont" or "percentile_disc"));
    }

    /// <summary>
    /// Parses an optional <c>ROWS BETWEEN x AND y</c> / <c>RANGE BETWEEN x AND y</c>
    /// clause, or its single-bound shorthand <c>ROWS x</c> / <c>RANGE x</c>
    /// (equivalent to <c>BETWEEN x AND CURRENT ROW</c>). Entered with cursor
    /// at the lookahead-after-ORDER-BY position; returns null and doesn't
    /// advance if no frame keyword is present.
    /// <para>A frame written as the inline body's only element — no
    /// <c>PARTITION BY</c> and no <c>ORDER BY</c> — is Msg 102 near the frame
    /// keyword, whatever the function (probe-confirmed against SQL Server
    /// 2025; real's grammar refuses the shape before the ordering rule gets a
    /// say). With a partition but no ordering the frame takes Msg 10756,
    /// unless <paramref name="frameAllowedWithoutOrderBy"/> exempts the
    /// function.</para>
    /// </summary>
    private static FrameSpec? ParseOptionalFrameSpec(
        ParserContext context,
        bool orderByPresent,
        bool partitionByPresent = true,
        bool frameAllowedWithoutOrderBy = false)
    {
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Rows or ContextualKeyword.Range } frameKw)
            return null;

        if (!orderByPresent)
        {
            if (!partitionByPresent)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (!frameAllowedWithoutOrderBy)
                throw SimulatedSqlException.WindowFrameRequiresOrderBy();
        }

        var isRange = frameKw.ContextualKeyword == ContextualKeyword.Range;
        context.MoveNextRequired();

        FrameBound start;
        FrameBound end;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Between })
        {
            context.MoveNextRequired();
            // Start side can't be UNBOUNDED FOLLOWING, nor the end side
            // UNBOUNDED PRECEDING — Msg 102 near the direction word.
            start = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Following);
            if (context.Token is not ReservedKeyword { Keyword: Keyword.And })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextRequired();
            end = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Preceding);
        }
        else
        {
            // Single-bound shorthand: ROWS x  ≡  ROWS BETWEEN x AND CURRENT ROW.
            start = ParseFrameBound(context, refusedUnbounded: ContextualKeyword.Following);
            end = FrameBound.CurrentRow;
        }

        ValidateFrameBounds(isRange, start, end);
        return new FrameSpec(isRange, start, end);
    }

    /// <summary>
    /// Parses a single frame bound. Recognized shapes:
    /// <c>UNBOUNDED PRECEDING</c>, <c>UNBOUNDED FOLLOWING</c>, <c>CURRENT ROW</c>,
    /// <c>N PRECEDING</c>, <c>N FOLLOWING</c>. Bound-pair validation
    /// (start can't be <c>UNBOUNDED FOLLOWING</c>; end can't be
    /// <c>UNBOUNDED PRECEDING</c>) happens later in
    /// <see cref="ValidateFrameBounds"/>. Cursor advances past the bound.
    /// <paramref name="refusedUnbounded"/> names the direction an
    /// <c>UNBOUNDED</c> bound can't take on this side, which is the syntax
    /// error at that word (probed 2026-10-01 against SQL Server 2025: near
    /// <c>'following'</c> for a starting <c>UNBOUNDED FOLLOWING</c>), as is
    /// an offset that isn't an <c>int</c> literal (near <c>'1.5'</c>, near
    /// <c>'3000000000'</c>).
    /// </summary>
    private static FrameBound ParseFrameBound(ParserContext context, ContextualKeyword refusedUnbounded)
    {
        switch (context.Token)
        {
            case UnquotedString { ContextualKeyword: ContextualKeyword.Unbounded }:
                {
                    context.MoveNextRequired();
                    if (context.Token is UnquotedString { ContextualKeyword: var direction } && direction == refusedUnbounded)
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    switch (context.Token)
                    {
                        case UnquotedString { ContextualKeyword: ContextualKeyword.Preceding }:
                            context.MoveNextOptional();
                            return FrameBound.UnboundedPreceding;
                        case UnquotedString { ContextualKeyword: ContextualKeyword.Following }:
                            context.MoveNextOptional();
                            return FrameBound.UnboundedFollowing;
                        default:
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                    }
                }
            case ReservedKeyword { Keyword: Keyword.Current }:
                {
                    // CURRENT ROW — ROW here is a contextual keyword (the
                    // identifier "row"). Real SQL Server also accepts the
                    // form via the contextual classifier.
                    if (context.GetNextRequired() is not UnquotedString { ContextualKeyword: ContextualKeyword.Row })
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    context.MoveNextOptional();
                    return FrameBound.CurrentRow;
                }
            case Numeric { Value: { IsNull: false, Type.Category: SqlTypeCategory.Integer } numericValue }:
                {
                    // Frame offset literals are integers per probe (SQL Server
                    // rejects non-integer offsets at parse). CoerceTo handles
                    // the Int32 → BigInt widening for everyday small literals
                    // and surfaces Msg-equivalent overflow on huge values.
                    var offset = numericValue.CoerceTo(SqlType.BigInt).AsInt64;
                    if (offset < 0)
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    context.MoveNextRequired();
                    return context.Token switch
                    {
                        UnquotedString { ContextualKeyword: ContextualKeyword.Preceding } => Advance(context, FrameBound.NPreceding(offset)),
                        UnquotedString { ContextualKeyword: ContextualKeyword.Following } => Advance(context, FrameBound.NFollowing(offset)),
                        _ => throw SimulatedSqlException.SyntaxErrorNear(context),
                    };
                }
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }

        static FrameBound Advance(ParserContext context, FrameBound bound)
        {
            context.MoveNextOptional();
            return bound;
        }
    }

    /// <summary>
    /// Cross-validates start + end bounds after both are parsed:
    /// <c>RANGE</c> rejects <see cref="FrameBoundKind.NPreceding"/> /
    /// <see cref="FrameBoundKind.NFollowing"/> on either side (Msg 4194);
    /// <c>BETWEEN N FOLLOWING AND N PRECEDING | CURRENT ROW</c> is
    /// semantically invalid (Msg 4193); single-side mistakes
    /// (<c>BETWEEN UNBOUNDED FOLLOWING AND ...</c>,
    /// <c>BETWEEN ... AND UNBOUNDED PRECEDING</c>) fall through to a generic
    /// syntax error — real SQL Server's parser rejects those at the
    /// tokenization level (Msg 102), so they shouldn't reach this point
    /// with a successful <see cref="ParseFrameBound"/> result, but the
    /// explicit check guards against asymmetry between the two parsers.
    /// </summary>
    private static void ValidateFrameBounds(bool isRange, FrameBound start, FrameBound end)
    {
        // An end before the start is refused ahead of RANGE's offsets (probed
        // 2026-10-19 against SQL Server 2025).
        switch (start.Kind, end.Kind)
        {
            case (FrameBoundKind.NFollowing, FrameBoundKind.NPreceding):
                throw SimulatedSqlException.FrameEndsBeforeStart("... FOLLOWING", "... PRECEDING", state: 1);
            case (FrameBoundKind.NFollowing, FrameBoundKind.CurrentRow):
                throw SimulatedSqlException.FrameEndsBeforeStart("... FOLLOWING", "CURRENT ROW", state: 4);
            case (FrameBoundKind.CurrentRow, FrameBoundKind.NPreceding):
                throw SimulatedSqlException.FrameEndsBeforeStart("CURRENT ROW", "... PRECEDING", state: 5);
        }

        if (isRange && (start.Kind is FrameBoundKind.NPreceding or FrameBoundKind.NFollowing
                     || end.Kind is FrameBoundKind.NPreceding or FrameBoundKind.NFollowing))
        {
            throw SimulatedSqlException.RangeFrameOnlySupportsUnboundedAndCurrentRow();
        }
    }

    /// <summary>
    /// Parses a comma-separated list of expressions, used by PARTITION BY.
    /// Cursor is on the first token of the first expression on entry; on
    /// return the cursor is at the lookahead-after-list token (typically
    /// <c>ORDER</c> for the OVER's second clause).
    /// </summary>
    private static Expression[] ParseExpressionList(ParserContext context)
    {
        var items = new List<Expression>();
        while (true)
        {
            context.MoveNextRequired();
            items.Add(Expression.Parse(context));
            if (context.Token is not Operator { Character: ',' })
                break;
        }
        return [.. items];
    }

    /// <summary>
    /// Parses a comma-separated list of <c>expr [ASC|DESC]</c> for the
    /// OVER's ORDER BY. Cursor is on the first token of the first
    /// expression on entry; on return the cursor is at the lookahead-
    /// after-list token (typically the OVER's closing <c>)</c>).
    /// </summary>
    private static OrderBySpec[] ParseOrderByList(ParserContext context)
    {
        // Same Msg 11720 rejection as PARTITION BY — this list is only ever an
        // OVER body's ORDER BY, and real names OVER in that message.
        using var rejection = context.EnterNextValueForScope(NextValueForScope.Clause);
        using var overBody = ParserScope.Enter(ref context.InOverBody, true);
        return ParseOrderByListCore(context);
    }

    /// <summary>Body of <see cref="ParseOrderByList"/>.</summary>
    private static OrderBySpec[] ParseOrderByListCore(ParserContext context)
    {
        var items = new List<OrderBySpec>();
        while (true)
        {
            context.MoveNextRequired();
            var expr = ConstantFolding.RejectConstantWindowOrderByTerm(Expression.Parse(context), context);
            var descending = false;
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.Asc }:
                    context.MoveNextOptional();
                    break;
                case ReservedKeyword { Keyword: Keyword.Desc }:
                    descending = true;
                    context.MoveNextOptional();
                    break;
            }
            items.Add(OrderBySpec.FromExpression(expr, descending));
            if (context.Token is not Operator { Character: ',' })
                break;
        }
        return [.. items];
    }

    // A windowed aggregate keeps its operand's name as the plain aggregate
    // does; the offset and value functions keep their operand's.
    internal override bool ResultReportsNumeric => this.Kind switch
    {
        WindowKind.Aggregate => this.AggregateInfo!.ResultReportsNumeric,
        WindowKind.Lag or WindowKind.Lead or WindowKind.FirstValue or WindowKind.LastValue => this.Operand!.ResultReportsNumeric,
        _ => false,
    };

    internal override Schemas.AliasType? ResultAliasType => this.Kind switch
    {
        WindowKind.Aggregate => this.AggregateInfo!.ResultAliasType,
        WindowKind.Lag or WindowKind.Lead or WindowKind.FirstValue or WindowKind.LastValue => this.Operand!.ResultAliasType,
        _ => null,
    };

    internal override string DebugDisplay()
    {
        var name = this.Kind switch
        {
            WindowKind.RowNumber => "ROW_NUMBER()",
            WindowKind.Aggregate => this.AggregateInfo!.DebugDisplay(),
            _ => this.Kind.ToString(),
        };
        var partitionPart = this.PartitionBy.Length == 0
            ? ""
            : "PARTITION BY " + string.Join(", ", this.PartitionBy.Select(p => p.DebugDisplay()));
        // OVER's ORDER BY is always expression-based — ordinals only apply
        // to a SELECT projection's ORDER BY, which is parsed elsewhere.
        var orderPart = this.OrderBy.Length == 0
            ? ""
            : "ORDER BY " + string.Join(", ", this.OrderBy.Select(o => o.Expr!.DebugDisplay() + (o.Descending ? " DESC" : "")));
        var separator = partitionPart.Length > 0 && orderPart.Length > 0 ? " " : "";
        return $"{name} OVER({partitionPart}{separator}{orderPart})";
    }

    /// <summary>
    /// The operands the window's value is computed from; its PARTITION BY and
    /// OVER ordering only arrange rows — and so does a percentile's WITHIN
    /// GROUP ordering, though it is the value the percentile reads, so
    /// <c>PERCENTILE_CONT(0.5) WITHIN GROUP (ORDER BY masked) OVER ()</c>
    /// returns the stored values' percentile unmasked (probed 2026-10-07
    /// against SQL Server 2025).
    /// </summary>
    internal override ExpressionNode?[]? MaskValueChildren => [this.AggregateInfo, this.Operand, this.DefaultArg];

    internal override void Describe(NodeShape shape)
    {
        _ = shape.Local(this.Kind).Child(this.AggregateInfo).Child(this.Operand).Child(this.OffsetArg).Child(this.DefaultArg).Child(this.BucketCount).Child(this.PercentileArg);

        // The percentile pair's ordering is its WITHIN GROUP clause, written ahead of OVER.
        var withinGroup = this.Kind is WindowKind.PercentileCont or WindowKind.PercentileDisc;
        if (withinGroup)
            this.DescribeOrderBy(shape);
        _ = shape.Children(this.PartitionBy);
        if (!withinGroup)
            this.DescribeOrderBy(shape);

        _ = shape.Local(this.Frame is not null);
        if (this.Frame is { } frame)
            _ = shape.Local(frame.IsRange).Local(frame.Start.Kind).Local(frame.Start.Offset).Local(frame.End.Kind).Local(frame.End.Offset);
    }

    private void DescribeOrderBy(NodeShape shape)
    {
        _ = shape.Local(this.OrderBy.Length);
        foreach (var item in this.OrderBy)
            _ = shape.Local(item.Descending).Child(item.Expr);
    }
}
