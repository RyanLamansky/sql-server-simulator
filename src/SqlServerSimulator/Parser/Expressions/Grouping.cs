using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL Server's <c>GROUPING(col)</c> — returns <c>tinyint</c> 1 when
/// <c>col</c> is "grouped away" in the current grouping set (so the
/// projection's NULL for <c>col</c> is a subtotal/total-row marker rather
/// than a data NULL), 0 when <c>col</c> is present in the current set.
/// Probe-confirmed against SQL Server 2025 (2026-05-13).
/// </summary>
/// <remarks>
/// <para>
/// The argument must match an expression in the surrounding query's GROUP
/// BY clause; SQL Server raises Msg 8161 otherwise (and also when GROUPING
/// is used outside a GROUP BY context entirely). <see cref="Reference"/>
/// arguments match a GROUP BY <see cref="Reference"/> by leaf-name equality
/// (qualifier-tolerant, case-insensitive) — the common case. A non-Reference
/// argument (e.g. <c>GROUPING(a+1)</c> paired with <c>GROUP BY a+1</c>)
/// matches by structural equality of the parse tree: redundant parentheses
/// are stripped from both sides, then the rendered parse trees are compared.
/// Probe-confirmed 2026-07-10: the match is order-sensitive and value-exact —
/// <c>GROUPING(1+a)</c> and <c>GROUPING(a+2)</c> against <c>GROUP BY a+1</c>
/// both raise Msg 8161, while <c>GROUPING((a+1))</c> (extra parens) matches.
/// </para>
/// </remarks>
internal sealed class Grouping(ParserContext context) : Expression
{
    private readonly Expression argument = RefuseInWhere(context) ?? Parse(context);

    /// <summary>
    /// <c>GROUPING</c> and <c>GROUPING_ID</c> are aggregate-like to real, so a
    /// call written in a query's own <c>WHERE</c> is the aggregate's Msg 147
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static Expression? RefuseInWhere(ParserContext context)
    {
        // Counted, so a query with no GROUP BY knows to look for one.
        context.GroupingCallsParsed++;
        return context.InWhereClause ? throw SimulatedSqlException.AggregateInWhereClause() : null;
    }

    // A grouped-away marker or a bitmap — never NULL, so real projects both
    // functions NOT NULL (probed 2026-10-01 against SQL Server 2025).
    internal override bool ResultIsNullable(NullabilityContext context) => false;

    public override SqlValue Run(RuntimeContext runtime)
    {
        // Read inside a subquery, the grouping set is the enclosing query's
        // current one, which no memoized execution may stand in for.
        runtime.Batch.Connection.VolatileEvaluations++;
        return runtime.Batch.Grouping?.Keeps(this.argument) is not { } keeps
            ? throw SimulatedSqlException.GroupingArgumentNotInGroupBy(1)
            : SqlValue.FromByte(keeps ? (byte)0 : (byte)1);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => SqlType.TinyInt;

    /// <summary>
    /// Msg 8161 for an argument no grouping expression matches, raised as the
    /// query compiles (probed 2026-10-19 against SQL Server 2025: an empty
    /// rowset raises it too, past a <c>TRY</c>); answers true for the walk.
    /// </summary>
    internal bool RequireGrouped(List<Expression> grouping, FromSource[] sources) =>
        IsGrouped(grouping, this.argument, sources) ? true : throw SimulatedSqlException.GroupingArgumentNotInGroupBy(1);

    // A name two sources have is refused as anywhere else (Msg 209).
    internal static bool IsGrouped(List<Expression> grouping, Expression argument, FromSource[] sources)
    {
        argument.VisitColumnReferences(name => _ = Selection.FindSourceColumn(sources, name, reads: false));
        return GroupingScope.Holds(grouping, argument, sources);
    }

    internal override string DebugDisplay() => $"GROUPING({this.argument.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.argument);
}

/// <summary>
/// SQL Server's <c>GROUPING_ID(col1, col2, ..., colN)</c> — returns a 32-bit
/// bitmap where the leftmost argument's "grouped-away" status occupies the
/// most-significant bit (bit <c>N - 1</c>) and the rightmost occupies bit 0.
/// Probe-confirmed against SQL Server 2025 (2026-05-13): each argument
/// contributes 0 (in current set) or 1 (grouped away) to its bit position.
/// </summary>
internal sealed class GroupingId : Expression
{
    private readonly Expression[] arguments;

    public GroupingId(ParserContext context)
    {
        _ = Grouping.RefuseInWhere(context);
        var list = new List<Expression> { Parse(context) };
        while (context.Token is Tokens.Operator { Character: ',' })
        {
            context.MoveNextRequired();
            list.Add(Parse(context));
        }
        this.arguments = [.. list];
    }

    /// <summary>Msg 8161 naming the first argument no grouping expression matches; see <see cref="Grouping.RequireGrouped"/>.</summary>
    internal bool RequireGrouped(List<Expression> grouping, FromSource[] sources)
    {
        for (var i = 0; i < this.arguments.Length; i++)
        {
            if (!Grouping.IsGrouped(grouping, this.arguments[i], sources))
                throw SimulatedSqlException.GroupingArgumentNotInGroupBy(i + 1, "GROUPING_ID");
        }
        return true;
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        runtime.Batch.Connection.VolatileEvaluations++;
        var group = runtime.Batch.Grouping;

        var bitmap = 0;
        for (var i = 0; i < this.arguments.Length; i++)
        {
            // Leftmost arg (index 0) is the most-significant bit.
            var bitPosition = this.arguments.Length - 1 - i;
            if (!(group?.Keeps(this.arguments[i]) ?? throw SimulatedSqlException.GroupingArgumentNotInGroupBy(i + 1, "GROUPING_ID")))
                bitmap |= 1 << bitPosition;
        }
        return SqlValue.FromInt32(bitmap);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => SqlType.Int32;

    internal override bool ResultIsNullable(NullabilityContext context) => false;

    internal override string DebugDisplay() =>
        $"GROUPING_ID({string.Join(", ", this.arguments.Select(a => a.DebugDisplay()))})";

    internal override void Describe(NodeShape shape) => shape.Children(this.arguments);
}
