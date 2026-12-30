using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>NULLIF(a, b)</c>: returns NULL when the two arguments are equal,
/// otherwise the first argument. Equivalent to
/// <c>CASE WHEN a = b THEN NULL ELSE a END</c>. Result type is fixed to
/// the first argument's type (probe-confirmed: <c>NULLIF(int, decimal)</c>
/// returns int regardless of which arm wins). Equality uses the same
/// promote-and-compare rule as simple-form CASE / <c>=</c>: NULL on either
/// side yields UNKNOWN, falling through to the ELSE arm and returning the
/// first argument (which is itself NULL when the NULL is on the left).
/// <para>The one place the result is <b>narrower</b> than the first argument's
/// own type is an <c>int</c>-typed integer <b>literal</b> there — see
/// <see cref="NarrowedLiteralType"/>.</para>
/// </summary>
internal sealed class NullIf : Expression
{
    /// <summary>The operand whose value NULLIF returns, which passes a masked column's function through.</summary>
    internal readonly Expression First;
    private readonly Expression b;

    /// <summary>
    /// The narrowed result type when the first argument is an int-typed
    /// integer literal, else <see langword="null"/>. Depends only on the
    /// syntax tree, so it settles at construction and both
    /// <see cref="Run"/> and <see cref="GetSqlType"/> read the same answer.
    /// </summary>
    private readonly SqlType? narrowedLiteralType;

    /// <summary>
    /// Whether the first argument is a written constant real folds to NULL,
    /// which makes the <c>=</c> this desugars to UNKNOWN and so leaves the
    /// second argument unreachable — real answers NULL for
    /// <c>NULLIF(-CAST(NULL AS real), &lt;bad&gt;)</c> where the second argument
    /// alone raises. (A bare <c>NULL</c> literal never gets here: real refuses
    /// that spelling outright with Msg 4151.)
    /// </summary>
    private readonly bool constantNullFirst;

    /// <summary>Whether both arguments are constants that differ, so that the call is its first while compiling.</summary>
    internal readonly bool KeepsFirst;

    private SqlType? cachedResultType;
    private bool? convertsBesideNull;

    public NullIf(ParserContext context)
    {
        var firstArgument = context.Token;
        this.First = Parse(context);
        if (IsUntypedNullLiteral(this.First))
            throw SimulatedSqlException.NullIfFirstArgumentIsNull();
        if (context.Token is not Tokens.Operator { Character: ',' } comma)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.b = Parse(context.MoveNextRequiredReturnSelf());
        // Real binds NULLIF(a, b) as CASE WHEN a = b THEN NULL ELSE a END:
        // the first argument again after the second.
        if (context.Batch.BindErrors is { } report && report.Covers(firstArgument) && report.Covers(context.Token))
            report.Echo(firstArgument!.StartIndex, comma.StartIndex, context.Token!.StartIndex);
        this.narrowedLiteralType = NarrowedLiteralType(this.First);
        this.constantNullFirst = ConstantFolding.FoldsToNull(this.First, context);
        this.KeepsFirst = ConstantFolding.TryFold(this.First, context, out var first) && !first.IsNull
            && ConstantFolding.TryFold(this.b, context, out var second) && this.Differ(first, second, context.Batch);
    }

    // A pair whose comparison raises is left for the run to raise.
    private bool Differ(SqlValue first, SqlValue second, BatchContext batch)
    {
        try
        {
            return BooleanExpression.CompareValuesPromoted(
                first, second, "equal to", static (l, r) => l.Equals(r), convertsBesideNull: BooleanExpression.ConvertsBesideNull(this.First, this.b, batch)) != true;
        }
        catch (SimulatedSqlException)
        {
            return false;
        }
    }

    /// <summary>
    /// SQL Server sizes an <c>int</c>-typed integer <b>literal</b> in
    /// <c>NULLIF</c>'s first slot down to the narrowest integer type that
    /// holds its value — <c>tinyint</c> for <c>0</c>..<c>255</c>,
    /// <c>smallint</c> for <c>-32768</c>..<c>32767</c>, <c>int</c> otherwise
    /// — so <c>NULLIF(60, 76)</c> is <c>tinyint</c>, <c>NULLIF(-3, 78)</c> and
    /// <c>NULLIF(300, 4)</c> are <c>smallint</c>, and <c>NULLIF(99999999, 4)</c>
    /// stays <c>int</c>. Probe-confirmed against SQL Server 2025, including
    /// through <c>SELECT … INTO</c>, whose destination column is declared at
    /// the narrowed type.
    /// <para>The rule reads the <b>first argument alone</b>: the second
    /// contributes nothing, whether it is a wider literal
    /// (<c>NULLIF(1, 2147483648)</c> → <c>tinyint</c>), a column, a variable
    /// or a type that doesn't even compare. And it is <c>NULLIF</c>'s own —
    /// the <c>CASE</c> it is defined as, and every sibling value-selecting
    /// form (<c>COALESCE</c> / <c>ISNULL</c> / <c>IIF</c> / <c>CHOOSE</c> /
    /// <c>GREATEST</c> / <c>LEAST</c>), all leave <c>60</c> at <c>int</c>.</para>
    /// <para>Only a written literal narrows, so <c>NULLIF(CAST(60 AS int), 76)</c>
    /// and <c>NULLIF(60 + 0, 76)</c> stay <c>int</c>, and a literal that isn't
    /// int-typed keeps its own type: <c>NULLIF(60.0, 76)</c> is
    /// <c>numeric(3, 1)</c> and <c>NULLIF(2147483648, 1)</c> is
    /// <c>numeric(10, 0)</c>. The <c>-2147483648</c> constant fold reaches
    /// here already folded, so it narrows against int's range like any other
    /// int literal.</para>
    /// </summary>
    private static SqlType? NarrowedLiteralType(Expression first) => IntegerLiteralValue(first) switch
    {
        >= 0 and <= byte.MaxValue => SqlType.TinyInt,
        >= short.MinValue and <= short.MaxValue => SqlType.SmallInt,
        >= int.MinValue and <= int.MaxValue => SqlType.Int32,
        _ => null,
    };

    internal override bool ParallelSafe => this.First.ParallelSafe && this.b.ParallelSafe;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var av = this.First.Run(runtime);
        // A compile-time NULL on the left can equal nothing, so the second
        // argument never runs and the first comes back as the ELSE arm's value.
        if (this.constantNullFirst)
            return av;
        var bv = this.b.Run(runtime);
        var equal = BooleanExpression.CompareValuesPromoted(
            av, bv, "equal to", static (l, r) => l.Equals(r),
            convertsBesideNull: this.convertsBesideNull ??= BooleanExpression.ConvertsBesideNull(this.First, this.b, runtime.Batch));
        if (equal == true)
            return SqlValue.Null(this.narrowedLiteralType ?? this.cachedResultType ?? av.Type);
        // The literal narrowing is a type change, so the surviving value has to
        // follow it — the row encoder rejects a value whose type isn't the one
        // the projection schema declared.
        return this.narrowedLiteralType is { } narrowed && !av.IsNull ? av.CoerceTo(narrowed) : av;
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        // NULLIF is an implicit `a = b`, so the pair has to be comparable.
        var aType = this.First.GetSqlType(batch, resolveColumnType);
        BooleanExpression.RequireComparable(this.First, aType, this.b, this.b.GetSqlType(batch, resolveColumnType), batch, "equal to");
        var t = this.narrowedLiteralType ?? aType;
        this.cachedResultType = t;
        return t;
    }

    // NULLIF(a, b) returns a (or NULL), so the result carries a's name.
    internal override bool ResultReportsNumeric => this.First.ResultReportsNumeric;

    // The NULL arm of the CASE this desugars to survives unless real folds the
    // whole call, so `NULLIF(1, 2)` projects NOT NULL (the arms differ, leaving
    // the constant 1) while `NULLIF(1, 1)` and any column-valued spelling stay
    // nullable — probe-confirmed against SQL Server 2025.
    internal override bool ResultIsNullable(NullabilityContext context) =>
        // An argument it is never equal to leaves the first one, which keeps
        // its own nullability (probed 2026-12-29 against SQL Server 2025).
        context.TryFold(this, out var folded) ? folded.IsNull || this.First.ResultIsNullable(context)
        : !IsUntypedNullLiteral(this.b) || this.First.ResultIsNullable(context);

    // A constant NULL first argument folds the desugared CASE to NULL, which
    // leaves the second argument unread.
    internal override void AddFoldedAwayOperands(NullabilityContext context, HashSet<ExpressionNode> foldedAway)
    {
        if (this.constantNullFirst)
            _ = foldedAway.Add(this.b);
    }

    internal override string DebugDisplay() => $"NULLIF({this.First.DebugDisplay()}, {this.b.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.First).Child(this.b);

    /// <summary>
    /// Whether real's GROUP BY containment pass reads this node as the NULL it
    /// folds to, so neither argument's columns are checked. It does when the
    /// first argument is a constant NULL that carries an aggregate —
    /// <c>NULLIF(CASE 23 WHEN -38 THEN COUNT(*) END, a)</c> runs over an
    /// ungrouped <c>a</c> — and not otherwise:
    /// <c>NULLIF(CAST(NULL AS int), a)</c> beside a <c>COUNT(*)</c> is
    /// Msg 8120 (both probed 2026-09-23 against SQL Server 2025).
    /// </summary>
    internal bool FoldedBeforeGroupingCheck
    {
        get
        {
            if (!this.constantNullFirst)
                return false;
            var aggregated = false;
            this.First.Walk((node, _) =>
            {
                aggregated |= node is AggregateExpression;
                return !aggregated;
            });
            return aggregated;
        }
    }
}
