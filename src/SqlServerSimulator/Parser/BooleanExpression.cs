using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// The four ordering comparison operators, exposed by
/// <see cref="BooleanExpression.TryGetRangeOperands"/> so the index-seek planner
/// can recognize a range predicate (<c>col &gt; v</c>, <c>col BETWEEN lo AND hi</c>)
/// on a leading key column without reaching into the private comparison hierarchy.
/// </summary>
internal enum RangeComparison
{
    Greater,
    GreaterOrEqual,
    Less,
    LessOrEqual,
}

/// <summary>
/// A specific type of expression used in WHERE clauses and similar branching scenarios.
/// </summary>
[DebuggerDisplay("{DebugDisplay(),nq}")]
internal abstract partial class BooleanExpression : ExpressionNode
{
    private protected BooleanExpression()
    {
    }

    /// <summary>
    /// Whether <paramref name="parsed"/> is built of nodes whose parse does
    /// nothing but build them — literals, variables of a built-in scalar type,
    /// arithmetic, comparisons and the logical connectives — so a later parse
    /// of the same text in the same body can take the tree again rather than
    /// read its tokens (see <c>Simulation.ParseBodyExpression</c>). Anything
    /// else may take a lock, check a permission, bind an object, queue a
    /// message or mark the statement as it parses, and isn't taken again.
    /// </summary>
    internal static bool ParsesWithoutEffects(ExpressionNode parsed)
    {
        var plain = true;
        parsed.Walk(ref plain, static (node, _, ref plain) =>
        {
            plain = node switch
            {
                VariableReference variable => variable.Mask is null
                    && variable.DeclaredType is not (HierarchyIdSqlType or SpatialSqlType or ClrUdtSqlType or XmlSqlType or JsonSqlType or VectorSqlType),
                Value or Parenthesized or Negate or Add or Subtract or Multiply or Divide or Modulus or BitwiseAnd or BitwiseOr or BitwiseExclusiveOr => true,
                AndExpression or OrExpression or NotExpression or IsNullExpression or BetweenExpression => true,
                EqualityExpression or InequalityExpression or GreaterThanExpression or GreaterThanOrEqualExpression or LessThanExpression or LessThanOrEqualExpression => true,
                _ => false,
            };
            return plain;
        });
        return plain;
    }

    /// <summary>
    /// Renders this predicate into the normalized form SQL Server stores in
    /// <c>sys.indexes.filter_definition</c> for a filtered index — columns
    /// bracketed, numeric constants parenthesized, strings quoted, operators
    /// space-free (<c>[status]=(1)</c>), and <c>AND</c> / <c>IS [NOT] NULL</c> /
    /// <c>IN</c> uppercase-spaced — or returns <c>null</c> when the predicate
    /// falls outside the renderable filtered-predicate grammar (an <c>AND</c> of
    /// comparison / <c>IS [NOT] NULL</c> / <c>IN</c> over <c>column &lt;op&gt;
    /// constant</c>). Those excluded shapes — <c>OR</c>, <c>NOT</c>, <c>BETWEEN</c>,
    /// function calls — are exactly the ones real SQL Server rejects in a filtered
    /// index, so reporting <c>null</c> for them never hides a definition a real
    /// server would have stored. The whole predicate is wrapped in one outer pair
    /// of parens.
    /// </summary>
    internal string? RenderFilterDefinition(BatchContext batch)
    {
        var sb = new StringBuilder("(");
        if (!this.TryAppendFilterDefinition(sb, batch))
            return null;
        _ = sb.Append(')');
        return sb.ToString();
    }

    // Appends this predicate's canonical fragment to `sb`, or returns false when
    // the node isn't part of the renderable filtered-predicate grammar. Default:
    // not renderable (OR / NOT / DISTINCT FROM / EXISTS / BETWEEN / quantified).
    private protected virtual bool TryAppendFilterDefinition(StringBuilder sb, BatchContext batch) => false;

    /// <summary>
    /// Whether this predicate is what a filtered index's WHERE accepts: an
    /// AND of <c>column &lt;op&gt; constant</c>, <c>column IN (constants)</c>
    /// and <c>column IS [NOT] NULL</c>, the column on the left and each
    /// constant a literal, a negated one or a CAST of one — real answers
    /// Msg 10735 for <c>a = b</c>, <c>1 = a</c>, <c>a + 1 = 2</c>,
    /// <c>a = ABS(1)</c> and <c>a = @@SPID</c> (probed 2026-09-24).
    /// </summary>
    internal virtual bool IsFilteredIndexShape => false;

    /// <summary>
    /// Whether a conjunct compares a column with a literal <c>NULL</c> —
    /// <c>b = NULL</c>, <c>b &lt;&gt; NULL</c>, <c>b IN (1, NULL)</c> — which a
    /// filtered index or statistic refuses with its own Msg 10620 (the NULL on
    /// the left is Msg 10735, as any other misplaced constant is; probed
    /// 2026-09-30 against SQL Server 2025).
    /// </summary>
    internal virtual bool FilterComparesToNullLiteral => false;

    /// <summary>
    /// Hands <paramref name="visitor"/> each column and the constant it is
    /// compared against in a filtered index's predicate (one call per
    /// <c>IN</c> candidate), for the checks that read their types.
    /// </summary>
    internal virtual void VisitFilterComparisons(Action<MultiPartName, Expression> visitor)
    {
    }

    private static void VisitFilterComparison(Expression column, Expression constant, Action<MultiPartName, Expression> visitor)
    {
        while (column is Parenthesized paren)
            column = paren.Wrapped;
        if (column is Reference reference && IsFilterConstant(constant))
            visitor(reference.ReferencedName, constant);
    }

    private static bool IsNullLiteral(Expression operand)
    {
        while (operand is Parenthesized paren)
            operand = paren.Wrapped;
        return operand is Value { IsUntypedNull: true };
    }

    private static bool IsFilterColumn(Expression operand)
    {
        while (operand is Parenthesized paren)
            operand = paren.Wrapped;
        return operand is Reference;
    }

    private static bool IsFilterConstant(Expression operand) => operand switch
    {
        Parenthesized paren => IsFilterConstant(paren.Wrapped),
        Value { IsLiteral: true } => true,
        Negate negate => IsFilterConstant(negate.Operand),
        _ => operand.PureConversionOperand is { } converted && IsFilterConstant(converted),
    };

    // Renders one comparison / IN operand: a column reference as [name], or
    // [table].[name] where it is written so, or an otherwise constant-foldable side as its literal. Returns
    // false for anything that isn't a bare column or a constant.
    private static bool TryAppendFilterOperand(StringBuilder sb, Expression operand, BatchContext batch)
    {
        while (operand is Parenthesized paren)
            operand = paren.Wrapped;

        if (operand is Reference { ReferencedName: var name })
        {
            if (name.ImmediateQualifier is { } table)
                _ = sb.Append('[').Append(table).Append("].");
            _ = sb.Append('[').Append(name.Leaf).Append(']');
            return true;
        }

        // A conversion of a constant keeps its CONVERT, the target bracketed
        // (probed 2026-10-05 against SQL Server 2025: CAST(1 AS decimal(5,1))
        // is stored CONVERT([decimal](5,1),(1))).
        if (operand.ConversionTarget is { } target && operand.PureConversionOperand is { } converted)
        {
            var targetName = target.ToString() ?? "";
            var paren = targetName.IndexOf('(', StringComparison.Ordinal);
            _ = sb.Append("CONVERT([").Append(paren < 0 ? targetName : targetName[..paren]).Append(']');
            if (paren >= 0)
                _ = sb.Append(targetName[paren..]);
            _ = sb.Append(',');
            if (!TryAppendFilterOperand(sb, converted, batch))
                return false;
            _ = sb.Append(')');
            return true;
        }

        SqlValue value;
        try
        {
            value = operand.Run(new RuntimeContext(static _ => throw new NotSupportedException(), batch));
        }
        catch (Exception ex) when (ex is SimulatedSqlException or NotSupportedException)
        {
            return false;
        }

        if (FormatFilterLiteral(value) is not { } literal)
            return false;
        _ = sb.Append(literal);
        return true;
    }

    // Formats a constant as SQL Server renders it inside filter_definition:
    // strings quoted (N-prefixed when the literal is national / Unicode), numerics
    // parenthesized in invariant culture preserving the literal's scale. Returns
    // null for a NULL literal or a type with no canonical filter rendering
    // (dates / binary / guid — rare in a filtered predicate), bailing the whole
    // render to a null definition.
    private static string? FormatFilterLiteral(SqlValue value)
    {
        if (value.IsNull)
            return null;

        var type = value.Type;
        if (type.Category == SqlTypeCategory.String)
        {
            var prefix = type is NVarcharSqlType or NCharSqlType ? "N" : string.Empty;
            return $"{prefix}'{value.AsString.Replace("'", "''", StringComparison.Ordinal)}'";
        }

        // A binary constant is written as is; money carries its $ and four
        // places (probed 2026-10-05 against SQL Server 2025).
        if (type is VarbinarySqlType or BinarySqlType)
            return "0x" + Convert.ToHexString(value.AsBytes);
        if (type == SqlType.Money || type == SqlType.SmallMoney)
            return "($" + value.AsMoneyDecimal38.ToString() + ")";

        var text = type switch
        {
            _ when type == SqlType.Int32 => value.AsInt32.ToString(CultureInfo.InvariantCulture),
            _ when type == SqlType.BigInt => value.AsInt64.ToString(CultureInfo.InvariantCulture),
            _ when type == SqlType.SmallInt => value.AsInt16.ToString(CultureInfo.InvariantCulture),
            _ when type == SqlType.TinyInt => value.AsByte.ToString(CultureInfo.InvariantCulture),
            _ when type == SqlType.Bit => value.AsBoolean ? "1" : "0",
            _ when type == SqlType.Money || type == SqlType.SmallMoney => value.AsMoneyDecimal38.ToString(),
            _ when type == SqlType.Float || type == SqlType.Real => value.FormatApproximateWithStyle(3),
            // A numeric literal without places keeps its point: 10. and an
            // integer past int, which reads as numeric (probed 2026-10-05).
            DecimalSqlType { scale: 0 } => value.AsDecimal38.ToString() + ".",
            DecimalSqlType => value.AsDecimal38.ToString(),
            _ => null,
        };
        return text is null ? null : $"({text})";
    }

    /// <summary>
    /// Parses a full boolean predicate using SQL Server's standard
    /// precedence: <c>OR</c> binds loosest, then <c>AND</c>, then <c>NOT</c>,
    /// with parens grouping any sub-predicate. The atom level is a single
    /// comparison (the <see cref="CompareExpression"/> shapes). Follows the
    /// lookahead contract on <see cref="ParserContext"/>: on return,
    /// <see cref="ParserContext.Token"/> is the first token not consumed by
    /// the predicate.
    /// </summary>
    public static BooleanExpression Parse(ParserContext context) => ParseOr(context);

    /// <summary>
    /// Lowest-precedence level: zero or more <c>OR</c>-separated
    /// <see cref="ParseAnd"/> chains.
    /// </summary>
    private static BooleanExpression ParseOr(ParserContext context)
    {
        var first = ParseAnd(context);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Or })
            return first;
        // Collect the whole OR chain into one n-ary node so a flat
        // `p1 OR p2 OR … OR pN` predicate of any length evaluates in a loop
        // rather than recursing per term (the shape that stack-overflowed a
        // long WHERE chain at Run time).
        context.SimpleParameterizationBlocked = true;
        var operands = new List<BooleanExpression> { first };
        while (context.Token is ReservedKeyword { Keyword: Keyword.Or })
        {
            context.MoveNextRequired();
            operands.Add(ParseAnd(context));
        }
        if (context.MatchScope is { HasEdges: true, InMergeOn: false })
            Expressions.MatchPredicate.RejectUnder(operands);
        var chain = new OrExpression([.. operands]);
        return FoldConstantChain(chain, operands, context, absorbing: true);
    }

    /// <summary>
    /// Mid-precedence level: zero or more <c>AND</c>-separated
    /// <see cref="ParseNot"/> chains, collected into one n-ary node.
    /// </summary>
    private static BooleanExpression ParseAnd(ParserContext context)
    {
        var first = ParseNot(context);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.And })
            return first;
        var operands = new List<BooleanExpression> { first };
        while (context.Token is ReservedKeyword { Keyword: Keyword.And })
        {
            context.MoveNextRequired();
            operands.Add(ParseNot(context));
        }
        var chain = new AndExpression([.. operands]);
        return FoldConstantChain(chain, operands, context, absorbing: false);
    }

    /// <summary>
    /// Real SQL Server's compile-time collapse of an <c>AND</c> / <c>OR</c>
    /// chain carrying an <em>absorbing</em> written-constant operand:
    /// <c>x AND FALSE</c> is FALSE and <c>x OR TRUE</c> is TRUE whatever
    /// <c>x</c> is, so real settles the chain while algebrizing and the other
    /// operands leave the tree with it. Probe-confirmed to be
    /// position-independent (<c>1 = 0 AND &lt;overflow&gt;</c> and
    /// <c>&lt;overflow&gt; AND 1 = 0</c> both answer no rows) and
    /// context-free — it holds under <c>NOT</c>, inside a <c>CASE WHEN</c> and
    /// in a CHECK constraint, where <c>CHECK (1 = 0 AND x / 0 = 1)</c> rejects
    /// the row rather than raising Msg 8134.
    /// <para>
    /// The collapse happens ahead of the GROUP BY containment pass, which is
    /// what lets <c>HAVING 1 = 0 AND b &gt; 1</c> answer no rows over an
    /// ungrouped <c>b</c> where <c>HAVING b &gt; 1</c> alone is Msg 8121 — so
    /// the folded chain hides its operands from
    /// <see cref="VisitSurvivingOperandExpressions"/> while still binding them
    /// (an unknown column inside the dropped operand is still Msg 207).
    /// </para>
    /// </summary>
    /// <param name="chain">The assembled n-ary node, kept as the fold's source.</param>
    /// <param name="operands">The chain's operands, scanned for the absorbing constant.</param>
    /// <param name="context">Parse context, supplying the batch a constant folds against.</param>
    /// <param name="absorbing">The value that absorbs the chain: <see langword="true"/> for <c>OR</c>, <see langword="false"/> for <c>AND</c>.</param>
    private static BooleanExpression FoldConstantChain(BooleanExpression chain, List<BooleanExpression> operands, ParserContext context, bool absorbing)
    {
        foreach (var operand in operands)
        {
            if (TryFoldWrittenConstant(operand, context) == absorbing)
                return new ConstantFoldedPredicate(absorbing, chain);
        }
        return chain;
    }

    /// <summary>
    /// Evaluates <paramref name="predicate"/> at compile time when it is a
    /// written constant, mirroring real's own folding: a fold that <em>raises</em>
    /// leaves the predicate standing for runtime (probe-confirmed —
    /// <c>WHERE 1 / 0 = 1</c> reports Msg 8134 per row, while
    /// <c>WHERE 1 / 0 = 1 AND 1 = 0</c> answers no rows because the chain
    /// collapsed first). Returns <see langword="null"/> for UNKNOWN as well as
    /// for "didn't fold" — every caller treats the two alike.
    /// </summary>
    private static bool? TryFoldWrittenConstant(BooleanExpression predicate, ParserContext context)
    {
        if (!predicate.IsWrittenConstant)
            return null;
        try
        {
            // A written constant reaches no column, so the resolver is
            // unreachable rather than merely unused.
            return predicate.Run(new RuntimeContext(static _ => throw new NotSupportedException(), context.Batch));
        }
        catch (Exception ex) when (ex is SimulatedSqlException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Applies the one simplification a <b>filter</b> position licenses that a
    /// value position doesn't: WHERE / HAVING / ON / a positioned DML predicate
    /// keep only the rows a predicate answers TRUE for, so a predicate real can
    /// see is <em>never</em> TRUE while compiling settles the filter without
    /// the rest of it ever running. That is what makes
    /// <c>WHERE NULL &gt; a AND &lt;overflowing expression&gt;</c> and
    /// <c>WHERE &lt;overflowing expression&gt; BETWEEN NULL AND 5</c> answer no
    /// rows on real where the expression alone raises Msg 8115.
    /// <para>
    /// Unlike <see cref="FoldConstantChain"/>'s absorbing collapse this is
    /// <em>not</em> context-free — a constant-UNKNOWN operand is FALSE-or-UNKNOWN
    /// rather than a definite value, which a CHECK constraint (where UNKNOWN
    /// passes and FALSE rejects) and a <c>NOT</c> both distinguish. So it is
    /// applied only at the filter sites, never inside the predicate's own tree,
    /// and the dropped operands stay visible to
    /// <see cref="VisitSurvivingOperandExpressions"/>: real still reports
    /// Msg 8121 for the ungrouped <c>b</c> in
    /// <c>HAVING NULL &lt;&gt; b AND b &gt; 1</c>, while
    /// <c>HAVING NULL &lt;&gt; b</c> alone — folded by the comparison rule, not
    /// this one — reports nothing.
    /// </para>
    /// </summary>
    internal static BooleanExpression SimplifyForFilter(BooleanExpression predicate, ParserContext context)
    {
        if (predicate is ConstantFoldedPredicate)
            return predicate;
        // A filter that is itself a written constant folds here rather than in
        // the tree: `WHERE 1 = 0`, `HAVING NULL IS NOT NULL` and
        // `HAVING NOT NULL = NULL` carry no chain for the absorbing collapse to
        // work on, and the constant they fold to is only actionable because a
        // filter wants TRUE — a CHECK constraint reads the UNKNOWN ones the
        // other way.
        return predicate.IsNeverTrue || (ConstantFolding.TryFoldPredicate(predicate, context, out var folded) && folded != true)
            ? new FilterNeverTruePredicate(predicate)
            : predicate;
    }

    /// <summary>
    /// Highest-precedence boolean combinator: a sequence of <c>NOT</c>
    /// prefixes wrapping a single atom. Stacking is allowed
    /// (<c>NOT NOT predicate</c>) — each layer adds a
    /// <see cref="NotExpression"/>. This is the only per-term-recursive parse
    /// path in the boolean grammar (the AND / OR chains loop), and boolean
    /// parenthesization re-enters it once per level, so the stack probe here
    /// bounds both NOT-stacking and paren-nesting to a graceful Msg 8631
    /// instead of a fatal overflow.
    /// </summary>
    private static BooleanExpression ParseNot(ParserContext context)
    {
        Expression.EnsureParseStack();
        // Collapse a run of NOT prefixes: three-valued NOT is an involution
        // (NOT NOT p ≡ p for true / false / UNKNOWN alike), so an even count
        // is the identity and an odd count is a single negation. Counting in a
        // loop — rather than recursing per NOT — keeps `NOT NOT … p` of any
        // length from building a deep NotExpression spine that would overflow
        // at Run time.
        var negations = 0;
        while (context.Token is ReservedKeyword { Keyword: Keyword.Not })
        {
            negations++;
            context.MoveNextRequired();
        }
        var atom = ParseAtom(context);
        if (negations > 0 && atom is Expressions.MatchPredicate match && context.MatchScope is { InMergeOn: false } matchScope && match.WithdrawPaths(matchScope) is { } pathFilter)
            return pathFilter;
        if (negations > 0 && context.MatchScope is { HasEdges: true, InMergeOn: false })
            Expressions.MatchPredicate.RejectUnder([atom]);
        return negations % 2 == 1 ? new NotExpression(atom) : atom;
    }

    /// <summary>
    /// Either a parenthesized sub-predicate, an <c>EXISTS (SELECT ...)</c>
    /// subquery, or a single comparison. A leading <c>(</c> at the atom
    /// level is ambiguous between two shapes: <c>(boolean_predicate)</c>
    /// (a redundantly-grouped sub-predicate) and <c>(value_expression) cmp
    /// rhs</c> (a parens-wrapped value expression sitting on the LHS of a
    /// comparison). <see cref="LookaheadValueLhs"/> peeks the token
    /// immediately after the matching <c>)</c> and routes via the operator
    /// it finds: a comparison or arithmetic operator (= &lt; &gt; &lt;&gt;
    /// != !&lt; !&gt; LIKE IS IN BETWEEN NOT + - * / % &amp; | ^) — or a
    /// <c>COLLATE</c> postfix, which only a character <em>value</em> takes —
    /// flips into the value-LHS path (<see cref="Expression.Parse"/> handles
    /// <c>Parenthesized</c> via its own grouped-expression dispatch);
    /// anything else stays on the boolean-group path. DACFx emits the
    /// value-LHS shape in CHECK constraints (e.g. WWI's
    /// <c>((case_sum) = (1))</c>); user SQL like <c>WHERE (a + b) = 5</c>
    /// likewise needs it. The boolean-group path remains the default for
    /// <c>WHERE (col = 5) AND ...</c> shapes.
    /// </summary>
    private static BooleanExpression ParseAtom(ParserContext context)
    {
        if (context.Token is Operator { Character: '(' })
        {
            if (LookaheadValueLhs(context))
            {
                var groupStart = context.SaveCheckpoint();
                try
                {
                    return ParseComparison(Expression.Parse(context), context);
                }
                catch (SimulatedSqlException error) when (error.Number == 102)
                {
                    context.RestoreCheckpoint(groupStart);
                    throw TrailingOperatorAfterBooleanGroup(context) ?? error;
                }
            }

            context.MoveNextRequired();
            BooleanExpression inner;
            context.BooleanGroupDepth++;
            try
            {
                inner = ParseOr(context);
            }
            finally
            {
                context.BooleanGroupDepth--;
            }
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional(); // closing `)` is the predicate's last meaningful token; what follows may be end-of-input
            return inner;
        }
        return context.Token switch
        {
            // CONTAINS / FREETEXT are boolean-only (real reserves both names),
            // so they bind here rather than in ResolveBuiltIn. See
            // [docs/full-text.md] for the modeled search grammar.
            ReservedKeyword { Keyword: Keyword.Contains or Keyword.FreeText }
                => Expressions.FullTextPredicate.Parse(context),
            ReservedKeyword { Keyword: Keyword.Exists } => ParseExists(context),
            // MATCH is an unreserved word that means the graph predicate only
            // in a WHERE clause over comma-listed sources (see MatchPredicate).
            UnquotedString { Value: var match } when context.MatchScope is not null
                && match.Equals("MATCH", StringComparison.OrdinalIgnoreCase)
                && Expressions.MatchPredicate.IsAhead(context) => Expressions.MatchPredicate.Parse(context),
            // REGEXP_LIKE is reserved (at compatibility level 170, where it
            // ships) and boolean-only — real raises Msg 156 for
            // `SELECT REGEXP_LIKE(a, b)`, so it binds here rather than in
            // ResolveBuiltIn. Below 170 the tokenizer leaves the name
            // unreserved and the call falls to Msg 195.
            ReservedKeyword { Keyword: Keyword.Regexp_Like } => Expressions.RegexpLikePredicate.Parse(context),
            // `UPDATE(col)` is a trigger-body predicate, not a scalar — real
            // raises Msg 156 for `SELECT UPDATE(col)`, so it binds here rather
            // than in ResolveBuiltIn.
            ReservedKeyword { Keyword: Keyword.Update } => Expressions.UpdatePredicate.Parse(context),
            _ => ParseComparison(Expression.Parse(context), context),
        };
    }

    /// <summary>
    /// The syntax error real reports for a parenthesized *boolean* followed by
    /// a value-only operator — <c>(a = 'a') LIKE 'x'</c> and
    /// <c>(a = 'a') COLLATE X</c> name the keyword (Msg 156), and
    /// <c>(a = 'a') + 1</c> the operator (Msg 102), probed 2026-08-05 against
    /// SQL Server 2025. Entered on the opening <c>(</c> after the value-LHS
    /// parse failed; <c>null</c> when the group isn't a boolean or nothing of
    /// that shape follows it, leaving the value parse's own error to stand.
    /// </summary>
    private static SimulatedSqlException? TrailingOperatorAfterBooleanGroup(ParserContext context)
    {
        context.MoveNextRequired();
        context.BooleanGroupDepth++;
        try
        {
            _ = ParseOr(context);
        }
        catch (SimulatedSqlException)
        {
            return null;
        }
        finally
        {
            context.BooleanGroupDepth--;
        }
        if (context.Token is not Operator { Character: ')' })
            return null;
        context.MoveNextOptional();
        return context.Token switch
        {
            ReservedKeyword { Keyword: Keyword.Like or Keyword.Collate or Keyword.In or Keyword.Between or Keyword.Is or Keyword.Not } keyword => SimulatedSqlException.SyntaxErrorNearKeyword(keyword),
            Operator { Character: '=' or '<' or '>' or '!' or '+' or '-' or '*' or '/' or '%' or '&' or '|' or '^' } => SimulatedSqlException.SyntaxErrorNear(context),
            _ => null,
        };
    }

    /// <summary>
    /// Token-only lookahead that disambiguates <c>(boolean_predicate)</c>
    /// from <c>(value_expression) cmp rhs</c> without parsing either side.
    /// Entered with <see cref="ParserContext.Token"/> on the opening
    /// <c>(</c>. Scans forward tracking paren nesting until the matching
    /// <c>)</c>, peeks the token immediately following it, then restores
    /// the cursor to the opening <c>(</c> before returning. A scan that
    /// reaches end-of-input without balance is treated as boolean-group
    /// (returns <c>false</c>) — the regular parser then surfaces the
    /// underlying syntax error with the normal "near 'X'" wording.
    /// </summary>
    private static bool LookaheadValueLhs(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var depth = 1;
        // In a parenthesized subquery a depth-1 comma belongs to the query
        // (a select list, an ORDER BY), not to a row constructor.
        var subquery = false;
        while (context.MoveNext())
        {
            switch (context.Token)
            {
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case ReservedKeyword { Keyword: Keyword.Select } when depth == 1:
                    subquery = true;
                    break;
                // A top-level ',' inside the outer parens means the shape
                // isn't a single value expression — it's a row-constructor
                // (`(a, b) IN (...)`), a function argument list, or
                // similar. Route to the boolean-group path so the existing
                // grammar surfaces its own "near ','" Msg 4145 rather than
                // partially consuming the first element.
                case Operator { Character: ',' } when depth == 1 && !subquery:
                    context.RestoreCheckpoint(checkpoint);
                    return false;
                case Operator { Character: ')' }:
                    if (--depth == 0)
                    {
                        context.MoveNextOptional();
                        // COLLATE is a postfix only a character *value* takes, so
                        // its presence settles the shape on its own — the predicate
                        // it belongs to (`= 'x'`, `LIKE 'x%'`, `IN (…)`, `IS NULL`,
                        // `BETWEEN`) comes after the collation name, out of this
                        // one-token peek's reach. Real refuses the same postfix on a
                        // parenthesized *boolean* (Msg 156 near 'COLLATE'), so
                        // routing that shape here loses nothing it accepted.
                        var isValueLhs = context.Token is Operator { Character: '=' or '<' or '>' or '!' or '+' or '-' or '*' or '/' or '%' or '&' or '|' or '^' }
                            or ReservedKeyword { Keyword: Keyword.Like or Keyword.Is or Keyword.In or Keyword.Between or Keyword.Not or Keyword.Collate };
                        context.RestoreCheckpoint(checkpoint);
                        return isValueLhs;
                    }
                    break;
            }
        }
        context.RestoreCheckpoint(checkpoint);
        return false;
    }

    /// <summary>
    /// Parses <c>EXISTS (SELECT ...)</c>. Entered with
    /// <see cref="ParserContext.Token"/> on the <c>EXISTS</c> keyword;
    /// consumes through the closing <c>)</c> and leaves the token on the
    /// next un-consumed token. Unlike <c>IN (SELECT ...)</c>, EXISTS doesn't
    /// constrain the inner SELECT's column count — it counts rows only.
    /// </summary>
    private static ExistsExpression ParseExists(ParserContext context)
    {
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        // Redundant parentheses around the subquery are legal at any depth —
        // EXISTS((SELECT ...)), EXISTS(((SELECT ...))), … (probe-confirmed
        // against SQL Server 2025; DacFx emits the doubly-parenthesized form
        // in its extended-properties reverse-engineering query) — and so is a
        // set operation of parenthesized branches, EXISTS((SELECT 1) UNION
        // (SELECT 2)); the query parse reads both.
        context.MoveNextRequired();
        var extraParens = Selection.CountWrappingParentheses(context);
        for (var i = 0; i < extraParens; i++)
            context.MoveNextRequired();
        if (context.Token is not (ReservedKeyword { Keyword: Keyword.Select } or Operator { Character: '(' }))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        Selection inner;
        using (ParserScope.Enter(ref context.LaterSetOperationBranch, false))
            inner = Expression.ParseSubqueryRejectingNextValueFor(context, ComparesItsRows(context) ? QueryPosition.Subquery : QueryPosition.Exists);
        for (var i = 0; i <= extraParens; i++)
        {
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
        }
        context.SubqueriesParsed++;
        return new ExistsExpression(inner);
    }

    /// <summary>
    /// Whether the query starting at the cursor is an <c>INTERSECT</c> or
    /// <c>EXCEPT</c>, or a <c>UNION</c> over one, whose select lists decide
    /// which rows there are: <c>EXISTS (SELECT s.a EXCEPT SELECT t.a)</c>, the
    /// comparison that takes two NULLs for equal.
    /// </summary>
    private static bool ComparesItsRows(ParserContext context)
    {
        var start = context.SaveCheckpoint();
        // The set operators of the query itself stand no deeper than its
        // outermost SELECT; one inside that SELECT belongs to a nested query.
        var (depth, selectDepth) = (0, int.MaxValue);
        try
        {
            do
            {
                switch (context.Token)
                {
                    case Operator { Character: '(' }:
                        depth++;
                        break;
                    case Operator { Character: ')' }:
                        if (--depth < 0)
                            return false;
                        break;
                    case ReservedKeyword { Keyword: Keyword.Select }:
                        selectDepth = Math.Min(selectDepth, depth);
                        break;
                    case ReservedKeyword { Keyword: Keyword.Intersect or Keyword.Except } when depth <= selectDepth:
                        return true;
                }
            }
            while (context.MoveNext());
            return false;
        }
        finally
        {
            context.RestoreCheckpoint(start);
        }
    }

    /// <summary>
    /// Parses a single comparison: equality, inequality, ordered comparison,
    /// LIKE/NOT LIKE, IS [NOT] NULL, [NOT] IN, or a quantified subquery
    /// comparison (<c>op {ANY|SOME|ALL} (SELECT ...)</c>). Caller must have
    /// already parsed the left side; on entry <see cref="ParserContext.Token"/>
    /// is the comparison operator or keyword. On return, the token is the
    /// first token not consumed by the predicate atom.
    /// </summary>
    private static BooleanExpression ParseComparison(Expression left, ParserContext context)
    {
        switch (context.Token)
        {
            case ReservedKeyword { Keyword: Keyword.Like }:
                return ParseLike(left, context, negated: false);
            case ReservedKeyword { Keyword: Keyword.Is }:
                return ParseIsSuffix(left, context);
            case ReservedKeyword { Keyword: Keyword.In }:
                return ParseInList(left, context, negated: false);
            case ReservedKeyword { Keyword: Keyword.Between }:
                return ParseBetween(left, context, negated: false);
            case ReservedKeyword { Keyword: Keyword.Not }:
                return context.GetNextRequired() switch
                {
                    ReservedKeyword { Keyword: Keyword.Like } => ParseLike(left, context, negated: true),
                    ReservedKeyword { Keyword: Keyword.In } => ParseInList(left, context, negated: true),
                    ReservedKeyword { Keyword: Keyword.Between } => ParseBetween(left, context, negated: true),
                    _ => throw SimulatedSqlException.SyntaxErrorNear(context),
                };
        }

        // Identify the binary-comparison operator and advance past its 1- or 2-
        // character form. After the switch, context.Token is positioned on the
        // first token of the RHS (a value expression, or ANY/SOME/ALL keyword
        // introducing a quantified-subquery comparison).
        ComparisonOp op;
        switch (context.Token)
        {
            case Operator { Character: '=' }:
                op = ComparisonOp.Equal;
                context.MoveNextRequired();
                break;
            case Operator { Character: '>' }:
                context.MoveNextRequired();
                if (context.Token is Operator { Character: '=' })
                {
                    op = ComparisonOp.GreaterOrEqual;
                    context.MoveNextRequired();
                }
                else
                {
                    op = ComparisonOp.Greater;
                }
                break;
            case Operator { Character: '<' }:
                context.MoveNextRequired();
                switch (context.Token)
                {
                    case Operator { Character: '=' }:
                        op = ComparisonOp.LessOrEqual;
                        context.MoveNextRequired();
                        break;
                    case Operator { Character: '>' }:
                        op = ComparisonOp.NotEqual;
                        context.MoveNextRequired();
                        break;
                    default:
                        op = ComparisonOp.Less;
                        break;
                }
                break;
            case Operator { Character: '!' }:
                context.MoveNextRequired();
                op = context.Token switch
                {
                    Operator { Character: '=' } => ComparisonOp.NotEqual,
                    Operator { Character: '>' } => ComparisonOp.LessOrEqual,
                    Operator { Character: '<' } => ComparisonOp.GreaterOrEqual,
                    _ => throw SimulatedSqlException.SyntaxErrorNear(context),
                };
                context.MoveNextRequired();
                break;
            // No comparison / LIKE / IS / IN / NOT-IN / NOT-LIKE following the LHS:
            // the user wrote a value-typed expression where a boolean predicate
            // was expected (IF / WHERE / HAVING / ON / CASE-WHEN / CHECK). Probe-
            // confirmed (2026-05-11) that real SQL Server raises Msg 4145 here,
            // not Msg 102 — the wording specifically calls out non-boolean type.
            // The "near 'X'" suffix is the token following the whole non-boolean
            // expression — which the factory reads off the context, since the
            // parens of a paren-wrapped value (`IF (1) PRINT 'x'`) were consumed
            // on the way in and real names what follows them.
            default:
                throw SimulatedSqlException.NonBooleanInConditionContext(context);
        }

        // Quantified comparison: <op> {ANY|SOME|ALL} (SELECT ...). Probe-
        // confirmed (2026-05-13) that real SQL Server only accepts this form
        // in predicate position; using it in a SELECT-list expression slot
        // raises Msg 102 at the operator. The simulator naturally inherits
        // that restriction because the quantified form is reachable only
        // through BooleanExpression's ParseAtom path.
        if (context.Token is ReservedKeyword { Keyword: var quantifier } &&
            quantifier is Keyword.Any or Keyword.Some or Keyword.All)
        {
            var kind = quantifier == Keyword.All ? QuantifiedKind.All : QuantifiedKind.Any;
            if (context.GetNextRequired() is not Operator { Character: '(' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Select }
                && !(context.Token is Operator { Character: '(' } && Selection.LeadsParenthesizedQuery(context, closeCounts: true)))
            {
                throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            var inner = Expression.ParseSubqueryRejectingNextValueFor(context);
            context.SubqueriesParsed++;
            if (inner.Schema.Length != 1)
                throw SimulatedSqlException.SubqueryNotIntroducedWithExists();
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            // `= ANY` is IN and `<> ALL` NOT IN, NULLs and all.
            return (op, kind) switch
            {
                (ComparisonOp.Equal, QuantifiedKind.Any) => new InSubqueryExpression(left, inner, negated: false, nullsCompare: !context.Connection.AnsiNulls),
                (ComparisonOp.NotEqual, QuantifiedKind.All) => new InSubqueryExpression(left, inner, negated: true, nullsCompare: !context.Connection.AnsiNulls, "not equal to"),
                _ => new QuantifiedComparisonExpression(left, op, kind, inner, nullsCompare: !context.Connection.AnsiNulls),
            };
        }

        // Regular comparison: RHS is a value expression. Real counts the
        // comparison as a level above either operand's chain.
        var right = Expression.Parse(context);
        Expression.RejectChainDepth(left, context.ExpressionDepth + 1);
        Expression.RejectChainDepth(right, context.ExpressionDepth + 1);
        if (left.IsWrittenConstant && right.IsWrittenConstant)
            context.SimpleParameterizationBlocked = true;
        if (op is ComparisonOp.Equal or ComparisonOp.NotEqual && ComparesNullTolerantly(context, left, right))
            return new NullTolerantEqualityExpression(left, right, negated: op == ComparisonOp.NotEqual);
        BooleanExpression comparison = op switch
        {
            ComparisonOp.Equal => new EqualityExpression(left, right),
            ComparisonOp.NotEqual => new InequalityExpression(left, right),
            ComparisonOp.Less => new LessThanExpression(left, right),
            ComparisonOp.LessOrEqual => new LessThanOrEqualExpression(left, right),
            ComparisonOp.Greater => new GreaterThanExpression(left, right),
            _ => new GreaterThanOrEqualExpression(left, right),
        };
        // A comparison against the NULL constant is UNKNOWN for every value the
        // other side could take, so real settles it while compiling and never
        // looks at that side again — see FoldToUnknown. LIKE, IS [NOT] NULL,
        // IS [NOT] DISTINCT FROM and the quantified subquery forms are parsed
        // elsewhere and deliberately don't fold: probing shows real evaluates
        // `<expr> LIKE NULL` and answers an empty `NULL <> ALL (…)` subquery
        // exactly (TRUE, not UNKNOWN).
        return Expression.IsNullConstant(left) || Expression.IsNullConstant(right)
            ? FoldToUnknown(comparison)
            : comparison;
    }

    /// <summary>
    /// Wraps a predicate real SQL Server settles as UNKNOWN while compiling —
    /// a comparison against a NULL constant, and the <c>IN</c> / <c>BETWEEN</c>
    /// shapes that reduce to one. The operands stay for binding but never run,
    /// which is the observable behavior: real answers no rows for
    /// <c>WHERE NULL &gt; &lt;overflowing expression&gt;</c> and reports nothing
    /// for the ungrouped <c>b</c> in <c>HAVING NULL &lt;&gt; b</c>, yet still
    /// reports Msg 207 for <c>WHERE NULL &gt; &lt;unknown column&gt;</c>.
    /// </summary>
    private static ConstantFoldedPredicate FoldToUnknown(BooleanExpression comparison) => new(null, comparison);

    /// <summary>
    /// Re-runs the UNKNOWN fold above against the <em>evaluated</em> constant
    /// rather than the written <c>NULL</c> keyword, which is the reading real
    /// gives a <c>HAVING</c> and only a <c>HAVING</c>.
    /// <para>
    /// Probed apart in both directions: <c>HAVING CAST(NULL AS int) / 17 = b</c>
    /// and <c>HAVING b NOT IN (CAST(NULL AS int) / 44 - 73)</c> report nothing
    /// for an ungrouped <c>b</c> and answer no rows over a bad WHERE, while the
    /// same comparison in a <c>WHERE</c> still raises the other side's error
    /// (<c>WHERE CAST(NULL AS int) / 17 &gt; &lt;overflowing expression&gt;</c>
    /// is Msg 8115) — and the WHERE half is a <em>plan</em> reading there, since
    /// adding <c>DISTINCT</c>, a <c>GROUP BY</c>, a <c>TOP</c> or a join to that
    /// statement flips it to no rows. A HAVING carries a grouping by
    /// construction, so its reading is the stable one and it is the only site
    /// this runs at.
    /// </para>
    /// <para>
    /// Applied per comparison rather than to the clause as a whole, matching
    /// real: <c>HAVING &lt;folded&gt; AND b &gt; 1</c> still reports Msg 8121 for
    /// the surviving conjunct.
    /// </para>
    /// </summary>
    internal virtual BooleanExpression SettleFoldedNullComparisons(ParserContext context) => this;

    /// <summary>Applies <see cref="SettleFoldedNullComparisons"/> to every operand of a chain.</summary>
    private static BooleanExpression[] SettleOperands(BooleanExpression[] operands, ParserContext context)
    {
        var settled = new BooleanExpression[operands.Length];
        for (var i = 0; i < operands.Length; i++)
            settled[i] = operands[i].SettleFoldedNullComparisons(context);
        return settled;
    }

    /// <summary>Whether every element of an <c>IN</c> list folds to NULL while compiling.</summary>
    private static bool AllFoldToNull(Expression[] candidates, ParserContext context)
    {
        foreach (var candidate in candidates)
        {
            if (!ConstantFolding.FoldsToNull(candidate, context))
                return false;
        }
        return true;
    }

    /// <summary>
    /// The six binary comparison operators, with the T-SQL synonyms (<c>!=</c>,
    /// <c>!&gt;</c>, <c>!&lt;</c>) folded into their canonical forms at parse
    /// time (so the runtime only sees six shapes regardless of source spelling).
    /// </summary>
    internal enum ComparisonOp
    {
        Equal,
        NotEqual,
        Less,
        LessOrEqual,
        Greater,
        GreaterOrEqual,
    }

    /// <summary>
    /// Direction of a quantified comparison subquery. <c>SOME</c> is a pure
    /// synonym of <c>ANY</c> in SQL Server, collapsed to <see cref="Any"/> at
    /// parse time.
    /// </summary>
    internal enum QuantifiedKind
    {
        Any,
        All,
    }

    private static LikeExpression ParseLike(Expression left, ParserContext context, bool negated)
    {
        context.SimpleParameterizationBlocked = true;
        var pattern = Expression.Parse(context.MoveNextRequiredReturnSelf());
        Expression? escape = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Escape })
            escape = Expression.Parse(context.MoveNextRequiredReturnSelf());
        return new LikeExpression(left, pattern, escape, negated);
    }

    /// <summary>
    /// Parses an <c>IS</c> suffix after an expression — either <c>IS [NOT] NULL</c>
    /// (returns <see cref="IsNullExpression"/>) or <c>IS [NOT] DISTINCT FROM rhs</c>
    /// (returns <see cref="DistinctFromExpression"/>, SQL Server 2022+ NULL-safe
    /// equality). Entered with <see cref="ParserContext.Token"/> on the <c>IS</c>
    /// keyword; consumes <c>IS</c>, optional <c>NOT</c>, then dispatches by the
    /// next token. Leaves the token on the next un-consumed token.
    /// </summary>
    private static BooleanExpression ParseIsSuffix(Expression left, ParserContext context)
    {
        var negated = false;
        var next = context.GetNextRequired();
        if (next is ReservedKeyword { Keyword: Keyword.Not })
        {
            negated = true;
            next = context.GetNextRequired();
        }
        switch (next)
        {
            case ReservedKeyword { Keyword: Keyword.Null }:
                context.MoveNextOptional();
                return new IsNullExpression(left, negated);
            case ReservedKeyword { Keyword: Keyword.Distinct }:
                if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.From })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.MoveNextRequired();
                return new DistinctFromExpression(left, Expression.Parse(context), negated);
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
    }

    /// <summary>
    /// Parses the <c>[NOT] IN (...)</c> suffix after an expression. Entered
    /// with <see cref="ParserContext.Token"/> on the <c>IN</c> keyword;
    /// consumes <c>IN</c>, the opening <c>(</c>, either a comma-separated
    /// expression list or a single nested <c>SELECT</c>, and the closing
    /// <c>)</c>. Leaves the token on the next un-consumed token. The
    /// subquery form requires the inner SELECT to project exactly one column
    /// (Msg 116); SQL Server only relaxes this for EXISTS.
    /// </summary>
    private static BooleanExpression ParseInList(Expression left, ParserContext context, bool negated)
    {
        context.SimpleParameterizationBlocked = true;
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();

        // `IN ((SELECT …))` is the subquery, whatever its parentheses, and not
        // a list of one value (probed 2027-01-01 against SQL Server 2025).
        if (context.Token switch
        {
            ReservedKeyword { Keyword: Keyword.Select } => true,
            Operator { Character: '(' } => Selection.LeadsParenthesizedQuery(context, closeCounts: true),
            _ => false,
        })
        {
            var inner = Expression.ParseSubqueryRejectingNextValueFor(context);
            if (inner.Schema.Length != 1)
                throw SimulatedSqlException.SubqueryNotIntroducedWithExists();
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            context.SubqueriesParsed++;
            return new InSubqueryExpression(left, inner, negated, nullsCompare: !context.Connection.AnsiNulls);
        }

        var report = context.Batch.BindErrors;
        List<(int Start, int End)>? elementSpans = report is null ? null : [];
        var elementStart = context.Token!.StartIndex;
        var candidates = new List<Expression> { Expression.Parse(context) };
        while (context.Token is Operator { Character: ',' })
        {
            elementSpans?.Add((elementStart, context.Token.StartIndex));
            context.MoveNextRequired();
            elementStart = context.Token.StartIndex;
            candidates.Add(Expression.Parse(context));
        }
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        elementSpans?.Add((elementStart, context.Token.StartIndex));
        if (report is not null && report.Covers(context.Token))
            ReportInListOrder(report, report.SpanOf(left), elementSpans!);
        context.MoveNextOptional();
        if (!context.Connection.AnsiNulls)
            return NullTolerantInList(left, candidates, negated);
        var inList = new InExpression(left, [.. candidates], negated, AnySelfReference(left, candidates));
        // `x IN (…)` is a chain of equalities, so it folds on the same rule the
        // comparison shapes do — but only where every equality it stands for is
        // against a NULL constant, negation included (`x NOT IN (NULL)` is
        // UNKNOWN just as `x IN (NULL)` is). One non-NULL element leaves a
        // comparison real evaluates, and it raises that side's error
        // (probe-confirmed: `<overflow> IN (NULL)` answers rows,
        // `<overflow> IN (NULL, 1)` is Msg 8115).
        // A list carrying *one* NULL constant beside other elements folds no
        // further than "never TRUE under NOT" — see InExpression.IsNeverFalse.
        return Expression.IsNullConstant(left) || AllNullConstants(candidates)
            ? FoldToUnknown(inList)
            : inList;
    }

    /// <summary>
    /// Whether <c>SET ANSI_NULLS OFF</c> makes this <c>=</c> / <c>&lt;&gt;</c>
    /// two-valued: it does when either side is a bare <c>NULL</c> or a
    /// variable, and nowhere else — a <c>CAST(NULL AS …)</c>, an expression
    /// that yields NULL, a subquery and a column against a column all compare
    /// as ANSI does (probed 2026-09-24 against SQL Server 2025), where the
    /// equality of an <c>IN</c>, of <c>= ANY</c> and its like and of a simple
    /// <c>CASE</c> is two-valued whatever it compares (probed 2026-12-30).
    /// Decided while parsing, which is when a module's captured setting is in
    /// force.
    /// </summary>
    private static bool ComparesNullTolerantly(ParserContext context, Expression left, Expression right) =>
        !context.Connection.AnsiNulls && (IsNullLiteralOrVariable(left) || IsNullLiteralOrVariable(right));

    /// <summary>Whether two values are equal under <c>ANSI_NULLS OFF</c>, a NULL to a NULL alone.</summary>
    internal static bool EqualTreatingNullAsValue(SqlValue left, SqlValue right, string operatorName) => left.IsNull || right.IsNull
        ? left.IsNull && right.IsNull
        : CompareValuesPromoted(left, right, operatorName, static (l, r) => l.Equals(r)) == true;

    private static bool IsNullLiteralOrVariable(Expression expression) =>
        expression is VariableReference or Value { IsUntypedNull: true };

    /// <summary>
    /// <c>x [NOT] IN (…)</c> under <c>ANSI_NULLS OFF</c>: the chain of
    /// equalities it stands for, each two-valued — so <c>x IN (1, y)</c>
    /// matches where both are NULL, and <c>x NOT IN (1)</c> a NULL <c>x</c>.
    /// </summary>
    private static BooleanExpression NullTolerantInList(Expression left, List<Expression> candidates, bool negated)
    {
        var equalities = new BooleanExpression[candidates.Count];
        for (var i = 0; i < equalities.Length; i++)
            equalities[i] = new NullTolerantEqualityExpression(left, candidates[i], negated: false);
        var chain = equalities.Length == 1 ? equalities[0] : new OrExpression(equalities);
        return negated ? new NotExpression(chain) : chain;
    }

    /// <summary>Whether every element of an <c>IN</c> list is a NULL constant.</summary>
    private static bool AllNullConstants(List<Expression> candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!Expression.IsNullConstant(candidate))
                return false;
        }
        return true;
    }

    /// <summary>Whether any element of an <c>IN</c> list is a NULL constant.</summary>
    private static bool AnyNullConstant(Expression[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (Expression.IsNullConstant(candidate))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Whether an <c>IN</c> list carries the list's own left operand written
    /// again — <c>x IN (…, x, …)</c>, which is exactly <c>x IS NOT NULL</c>:
    /// a non-NULL <c>x</c> matches itself, and a NULL one leaves every
    /// comparison UNKNOWN. So the list is TRUE-or-UNKNOWN, never FALSE, and the
    /// negation is never TRUE — probe-confirmed in both spellings and either
    /// element position (<c>WHERE x NOT IN (x / 0, x)</c> and
    /// <c>WHERE x NOT IN (x, x / 0)</c> both answer no rows on real).
    /// <para>
    /// Matched on a whole column reference read through parentheses, which is
    /// the only spelling that provably names the same column; anything else
    /// leaves the list standing.
    /// </para>
    /// </summary>
    private static bool AnySelfReference(Expression source, List<Expression> candidates)
    {
        if (SelfReferenceName(source) is not { } name)
            return false;
        foreach (var candidate in candidates)
        {
            if (SelfReferenceName(candidate) is { } other && other.Count == name.Count && BuiltInToken.Equals(other.ToString(), name.ToString()))
                return true;
        }
        return false;
    }

    /// <summary>The column a bare (possibly parenthesized) reference names, or null for anything else.</summary>
    private static MultiPartName? SelfReferenceName(Expression expression)
    {
        while (expression is Parenthesized parenthesized)
            expression = parenthesized.Wrapped;
        return expression is Reference reference ? reference.ReferencedName : null;
    }

    /// <summary>
    /// Places an <c>IN</c> list's errors in real's binder order, which reads
    /// the list as the chain of comparisons it stands for built last element
    /// first: the left operand once per element, each copy followed by the
    /// element it is compared with (probed 2026-09-27: <c>x1 IN (x2, x3)</c>
    /// reports x1, x3, x1, x2).
    /// </summary>
    private static void ReportInListOrder(BindErrorReport report, (int Start, int End)? left, List<(int Start, int End)> elements)
    {
        for (var k = 0; k < elements.Count; k++)
        {
            report.Defer(elements[k].Start, elements[k].End, elements[elements.Count - 1 - k].Start, sub: 1);
            if (k > 0 && left is { } echoed)
                report.Echo(echoed.Start, echoed.End, elements[k].Start);
        }
    }

    /// <summary>
    /// Parses the <c>[NOT] BETWEEN lower AND upper</c> suffix after an
    /// expression. Entered with <see cref="ParserContext.Token"/> on the
    /// <c>BETWEEN</c> keyword; consumes <c>BETWEEN</c>, the lower expression,
    /// the required <c>AND</c>, and the upper expression. Both bounds are
    /// plain value expressions (not boolean predicates) — <see cref="Expression.Parse"/>
    /// naturally stops at the trailing <c>AND</c> keyword because <c>AND</c>
    /// is a boolean combinator at higher precedence, so a trailing <c>AND
    /// other-predicate</c> falls back to the surrounding
    /// <see cref="ParseAnd"/> loop.
    /// </summary>
    private static BooleanExpression ParseBetween(Expression left, ParserContext context, bool negated)
    {
        context.MoveNextRequired();
        var lower = Expression.Parse(context);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.And })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        // `v BETWEEN lo AND hi` binds as `v >= lo AND v <= hi`: v again after lo.
        if (context.Batch.BindErrors is { } report && report.Covers(context.Token) && report.SpanOf(left) is { } subject)
            report.Echo(subject.Start, subject.End, context.Token.StartIndex);
        context.MoveNextRequired();
        var upper = Expression.Parse(context);
        var between = new BetweenExpression(left, lower, upper, negated);
        // A NULL-constant *subject* makes both halves of the range UNKNOWN, so
        // the whole thing folds like a comparison — and so do NULL constants in
        // *both* bound slots, which leave `UNKNOWN AND UNKNOWN` however the
        // subject reads. Both are UNKNOWN under NOT as well, so the fold is
        // context-free: probe-confirmed by real answering 'F' for all four
        // negation spellings of `CASE WHEN 5 BETWEEN NULL AND NULL …`, by
        // `CHECK (x BETWEEN NULL AND NULL)` and `CHECK (NOT x BETWEEN NULL AND
        // NULL)` both admitting the row, and by
        // `HAVING NOT c NOT BETWEEN NULL AND NULL` answering no rows over an
        // ungrouped `c` where one NULL bound is Msg 8121.
        if (Expression.IsNullConstant(left) || (Expression.IsNullConstant(lower) && Expression.IsNullConstant(upper)))
            return FoldToUnknown(between);
        // *One* NULL-constant bound doesn't fold: it leaves
        // `UNKNOWN AND (value <= upper)`, which is FALSE when the surviving half
        // is — probe-confirmed by real answering 'T' for
        // `CASE WHEN 2 NOT BETWEEN NULL AND 1 …` and by
        // `CHECK (x BETWEEN NULL AND 5)` rejecting x = 10. Those reach the
        // filter-only simplification through IsNeverTrue instead.
        return FoldConstantRangeHalf(between, left, lower, upper, negated, context);
    }

    /// <summary>
    /// Applies the absorbing collapse <see cref="FoldConstantChain"/> runs over
    /// a written <c>AND</c> to the implicit one a range carries: <c>value
    /// BETWEEN lower AND upper</c> is <c>value &gt;= lower AND value &lt;=
    /// upper</c>, so a half that folds to FALSE settles the range whatever the
    /// other half would have done. Probe-confirmed context-free and
    /// position-independent: <c>84 BETWEEN 27 / 0 AND 61</c> reads FALSE
    /// (Msg 8134 for the same halves in the other order, where the raising half
    /// decides first), the <c>NOT</c> spelling reads TRUE, and
    /// <c>CHECK (84 BETWEEN x / 0 AND 61)</c> rejects the row with Msg 547
    /// rather than raising.
    /// </summary>
    private static BooleanExpression FoldConstantRangeHalf(
        BetweenExpression between, Expression value, Expression lower, Expression upper, bool negated, ParserContext context)
    {
        if (!value.IsWrittenConstant)
            return between;
        var lowerIsFalse = lower.IsWrittenConstant
            && TryFoldWrittenConstant(new GreaterThanOrEqualExpression(value, lower), context) == false;
        var upperIsFalse = upper.IsWrittenConstant
            && TryFoldWrittenConstant(new LessThanOrEqualExpression(value, upper), context) == false;
        return lowerIsFalse || upperIsFalse ? new ConstantFoldedPredicate(negated, between) : between;
    }

    /// <summary>
    /// Evaluates the predicate to SQL Server's three-valued logic:
    /// <c>true</c>, <c>false</c>, or <c>null</c> (UNKNOWN). NULL operands in a
    /// comparison surface as <c>null</c> here; <c>NOT</c>, <c>AND</c>, and
    /// <c>OR</c> propagate UNKNOWN per the standard truth tables. Callers
    /// decide what to do with UNKNOWN: WHERE / MERGE-ON treat it as exclude
    /// (only <c>true</c> rows pass); CHECK constraints treat it as pass
    /// (only an explicit <c>false</c> rejects the row).
    /// </summary>
    /// <param name="runtime">Runtime context: column resolver plus batch state.</param>
    public abstract bool? Run(RuntimeContext runtime);

    /// <summary>
    /// Diagnostic-only string rendering, surfaced via
    /// <see cref="DebuggerDisplayAttribute"/>. Production paths must not call
    /// this — same convention as <see cref="Expression.DebugDisplay"/>.
    /// </summary>
    internal abstract string DebugDisplay();

    /// <summary>
    /// Visits every top-level <see cref="Expression"/> operand carried by
    /// this predicate, recursing into nested <see cref="BooleanExpression"/>
    /// children (e.g. <c>AND</c> / <c>OR</c> / <c>NOT</c>) so the visitor
    /// only ever sees Expression nodes. Used by CREATE TABLE's inline-CHECK
    /// validator to enumerate column references via the standard
    /// <see cref="Expression.GetSqlType"/> resolver — the Expression-side
    /// walk is unchanged because every <c>Reference</c> already feeds the
    /// resolver, so callers only need to drive the BooleanExpression-side
    /// traversal from here.
    /// </summary>
    internal abstract void VisitOperandExpressions(Action<Expression> visitor);

    /// <summary>
    /// The predicate half of <see cref="Expression.ParallelSafe"/> — true when
    /// this predicate may be evaluated on a worker thread while the statement
    /// that owns it executes. Default is <b>deny</b>, so the subquery-bearing
    /// predicates (<c>EXISTS</c>, <c>IN (SELECT …)</c>, <c>ANY</c> / <c>ALL</c>)
    /// and every predicate kind nobody has proved decline without needing to
    /// name themselves.
    /// <para>
    /// The nesting operators (<c>AND</c> / <c>OR</c> / <c>NOT</c>) recurse
    /// through their <see cref="BooleanExpression"/> operands directly rather
    /// than through <see cref="VisitOperandExpressions"/>: that walk flattens
    /// to Expression leaves, so an <c>EXISTS</c> operand — which carries no
    /// Expression leaves at all — would contribute nothing and read as safe.
    /// </para>
    /// </summary>
    internal virtual bool ParallelSafe => false;

    /// <summary>
    /// <see cref="ParallelSafe"/> answered from this predicate's own
    /// Expression operands, for the leaf kinds that carry no nested predicate.
    /// </summary>
    private protected bool OperandExpressionsParallelSafe
    {
        get
        {
            var safe = true;
            this.VisitOperandExpressions(operand => safe = safe && operand.ParallelSafe);
            return safe;
        }
    }

    /// <summary><see cref="ParallelSafe"/> folded over a predicate array.</summary>
    private protected static bool AllParallelSafe(BooleanExpression[] operands)
    {
        foreach (var operand in operands)
        {
            if (!operand.ParallelSafe)
                return false;
        }
        return true;
    }

    /// <summary>
    /// The operands still standing after compile-time folding — the tree real
    /// SQL Server runs its GROUP BY containment pass over, which is why
    /// <c>HAVING NULL &lt;&gt; b</c> and <c>HAVING 1 = 0 AND b &gt; 1</c> report
    /// nothing for an ungrouped <c>b</c> while <c>HAVING b &gt; 1</c> is
    /// Msg 8121. Identical to <see cref="VisitOperandExpressions"/> everywhere
    /// except a folded node, so every other consumer of the operand walk —
    /// inline-CHECK validation, view updatability, read-column recording —
    /// keeps seeing the written predicate.
    /// </summary>
    internal virtual void VisitSurvivingOperandExpressions(Action<Expression> visitor) =>
        this.VisitOperandExpressions(visitor);

    /// <summary>
    /// Whether this predicate is known while compiling to never evaluate TRUE
    /// (it is constant FALSE or constant UNKNOWN, or an <c>AND</c> carrying
    /// such an operand). Read only by <see cref="SimplifyForFilter"/>: a value
    /// position still has to tell FALSE from UNKNOWN, so the knowledge licenses
    /// nothing outside a filter.
    /// </summary>
    internal virtual bool IsNeverTrue => false;

    /// <summary>
    /// The mirror of <see cref="IsNeverTrue"/>: the predicate is known while
    /// compiling to never evaluate FALSE (it is constant TRUE or constant
    /// UNKNOWN). Read only through <c>NOT</c> — <c>NOT p</c> is never TRUE
    /// exactly when <c>p</c> is never FALSE — which is what settles the
    /// double-negated shapes real settles: <c>WHERE NOT x NOT BETWEEN NULL AND
    /// &lt;bad&gt;</c> and <c>WHERE NOT x IN (&lt;bad&gt;, NULL)</c> both answer
    /// no rows there while the operand alone raises.
    /// </summary>
    internal virtual bool IsNeverFalse => false;

    /// <summary>
    /// The predicate-side counterpart of <see cref="Expression.IsWrittenConstant"/>:
    /// true when real folds this condition to a constant while compiling.
    /// Read by <see cref="NullabilityContext.TryFoldCondition"/>, which is what
    /// lets a <c>CASE</c> / <c>IIF</c> arm guarded by a folded condition drop
    /// out of (or take over) the projection's nullability.
    /// </summary>
    /// <remarks>
    /// The default is a conservative <see langword="false"/> and each shape
    /// that answers from its own operands opts in — a blanket
    /// <see cref="VisitOperandExpressions"/> walk would wrongly call
    /// <c>1 = 1 AND EXISTS (…)</c> constant, since the subquery shapes carry
    /// operands the walk never reaches.
    /// </remarks>
    internal virtual bool IsWrittenConstant => false;

    /// <summary>
    /// The part a predicate plays when real folds an enclosing query's filter
    /// into a constant <c>UNION</c>'s branches (see
    /// <c>Selection.FoldOuterFilterIntoConstantUnions</c>): each operand of an
    /// <c>AND</c> folds on its own, another junction folds when its operands
    /// do, a comparison when its operands are bare columns and written
    /// constants, and anything else never.
    /// </summary>
    internal virtual FoldRole ConstantFoldRole => FoldRole.None;

    /// <summary>The kinds of <see cref="ConstantFoldRole"/>.</summary>
    internal enum FoldRole
    {
        None,
        Conjunction,
        Junction,
        Comparison,
    }

    /// <summary>Whether every element opts into <see cref="IsWrittenConstant"/>.</summary>
    private static bool AllWrittenConstant(BooleanExpression[] operands)
    {
        foreach (var operand in operands)
        {
            if (!operand.IsWrittenConstant)
                return false;
        }
        return true;
    }

    /// <summary>Whether every element is an <see cref="Expression.IsWrittenConstant"/>.</summary>
    private static bool AllWrittenConstant(Expression[] operands)
    {
        foreach (var operand in operands)
        {
            if (!operand.IsWrittenConstant)
                return false;
        }
        return true;
    }

    /// <summary>
    /// Compile-time bind of the predicate, the <see cref="BooleanExpression"/>
    /// counterpart to <see cref="Expression.GetSqlType"/>. Resolves every
    /// operand's static type — which surfaces an unknown column's Msg 207 and
    /// each built-in's own argument-type errors without a row in hand — and
    /// applies the rules that need both operands' types, namely the
    /// cross-collation Msg 468 gate. Real SQL Server binds a predicate while
    /// compiling, so an empty rowset reports the same errors a populated one
    /// does; running this at parse is what puts the simulator on that footing.
    /// The default handles a leaf that carries only operands; combinators
    /// (<c>AND</c> / <c>OR</c> / <c>NOT</c>) and the comparison shapes override
    /// so each node's own pairing rule runs.
    /// </summary>
    /// <param name="batch">The active batch context, threaded to <see cref="Expression.GetSqlType"/>.</param>
    /// <param name="resolveColumnType">Callback mapping a column name to its declared type; raises Msg 207 when nothing resolves.</param>
    internal virtual void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
        this.VisitOperandExpressions(operand => _ = operand.GetSqlType(batch, resolveColumnType));

    /// <summary>
    /// <see cref="Bind"/> for a clause's predicate or one operand of a logical
    /// connective: while a statement is read for its whole bind error report, a
    /// type check the predicate fails is recorded rather than thrown (see
    /// <see cref="BindErrorReport.CarriesPastTypeCheck"/>), so the connective's
    /// other operands and the rest of the statement still bind.
    /// </summary>
    internal void BindCarryingTypeChecks(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (batch.BindErrors is not { } report)
        {
            this.Bind(batch, resolveColumnType);
            return;
        }
        var recorded = report.Count;
        try
        {
            this.Bind(batch, resolveColumnType);
        }
        catch (SimulatedSqlException error) when (report.CarriesPastTypeCheck(error, recorded, this))
        {
        }
    }

    /// <summary>
    /// Raises **Msg 468** when two string operands of a comparison carry
    /// collations that can't be resolved to one. Shared by the compile-time
    /// <see cref="Bind"/> path and the per-value
    /// <see cref="CompareValuesPromoted"/> so the two can't drift; real
    /// reports this while compiling, and the wording names the right operand's
    /// collation first (probe-confirmed). Also driven from
    /// <see cref="Expressions.CaseExpression"/>, whose simple form compares its
    /// input against each <c>WHEN</c> value with the same <c>=</c> semantics.
    /// </summary>
    internal static void RequireResolvableCollation(SqlType left, SqlType right, string operatorName)
    {
        if (left.Category != SqlTypeCategory.String || right.Category != SqlTypeCategory.String)
            return;
        // A comparison needs a definite collation to compare under, so an
        // operand that arrived carrying an unresolved one reports Msg 4191
        // naming this comparison — the producing operator that couldn't settle
        // it isn't named at all (probe-confirmed against SQL Server 2025).
        UnresolvedCollation.Require(left, right, operatorName);
        if (left != right && Collation.Resolve(left, right) is null)
            throw SimulatedSqlException.CollationConflict(right.Collation!.Name, left.Collation!.Name, operatorName);
    }

    /// <summary>
    /// <see cref="Bind"/> helper for a comparison shape: types both sides
    /// through <paramref name="resolveColumnType"/> and runs
    /// <see cref="RequireResolvableCollation"/> over the pair.
    /// </summary>
    private static void BindComparison(Expression left, Expression right, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, string operatorName) =>
        RequireComparable(left, left.TypeCarryingTypeChecks(batch, resolveColumnType), right, right.TypeCarryingTypeChecks(batch, resolveColumnType), batch, operatorName);

    /// <summary>
    /// The compile-time half of a comparison: real settles whether the two
    /// operand types may be compared at all from the types alone
    /// (<see cref="SqlType.OperandPairError"/>'s comparison grid), so a typed
    /// NULL or an empty rowset raises it too, and then whether their
    /// collations resolve. A bare <c>NULL</c> has no type to judge.
    /// </summary>
    internal static void RequireComparable(Expression left, SqlType leftType, Expression right, SqlType rightType, BatchContext batch, string operatorName)
    {
        if (!Expression.IsBareNullLiteral(left) && !Expression.IsBareNullLiteral(right))
            ThrowIfIncomparable(Expression.PairOperand(left, leftType, batch), Expression.PairOperand(right, rightType, batch), operatorName);
        // A vector refuses even a bare NULL partner, naming itself (probed
        // 2026-09-26 against SQL Server 2025).
        else if (leftType is VectorSqlType || rightType is VectorSqlType)
            throw SimulatedSqlException.OperandDataTypeInvalid(leftType is VectorSqlType ? leftType : rightType, operatorName);
        // So does json, with its own refusal (probed 2026-09-26).
        else if (leftType is JsonSqlType || rightType is JsonSqlType)
            throw SimulatedSqlException.JsonCannotBeComparedOrSorted(1);
        RequireResolvableCollation(leftType, rightType, operatorName);
    }

    /// <summary>
    /// <see cref="RequireComparable"/> for an <c>IN</c> / quantified subquery,
    /// whose right side is the inner plan's column. A column the inner query
    /// reads directly carries its object and name, which Msg 260 names as it
    /// does an outer one (probed 2026-09-24).
    /// </summary>
    private static void RequireComparableToSubquery(Expression left, SqlType leftType, Selection inner, BatchContext batch, string operatorName)
    {
        var innerType = inner.Schema[0];
        if (UndeclaredParameterDeduction.NoteComparison(left, leftType, inner.ProjectionExpressions?[0], innerType, operatorName))
            return;
        if (EncryptionDeduction.NoteAssigned(inner, 0, leftType))
            return;
        if (!Expression.IsBareNullLiteral(left))
            ThrowIfIncomparable(Expression.PairOperand(left, leftType, batch), InnerColumnOperand(inner, innerType), operatorName);
        RequireResolvableCollation(leftType, innerType, operatorName);
    }

    private static TypePairOperand InnerColumnOperand(Selection inner, SqlType innerType)
    {
        if (inner.AutoColumnSource is { Length: > 0 } source && source[0] >= 0
            && inner.AutoColumnOrdinal is { } ordinal && inner.BranchFromSources is { } sources
            && (sources[source[0]].WrittenObjectName ?? sources[source[0]].Qualifier) is { } table)
        {
            return new TypePairOperand(innerType, null, table, sources[source[0]].ColumnNames[ordinal[0]]);
        }
        return new TypePairOperand(innerType);
    }

    private static void ThrowIfIncomparable(TypePairOperand left, TypePairOperand right, string operatorName)
    {
        if (SqlType.OperandPairError(TypePairOperation.Compare, left, right, operatorName) is { } error)
            throw error;
    }

    /// <summary>
    /// Flattens a top-level <c>AND</c> chain into its individual conjuncts,
    /// appending each to <paramref name="sink"/>. A non-<c>AND</c> predicate
    /// contributes itself. Used by the join planner to pull equi-join key
    /// equalities out of an <c>ON</c> predicate; <c>OR</c> / <c>NOT</c> /
    /// comparison nodes are opaque leaves here (only the outermost <c>AND</c>
    /// spine splits), so <c>a.x = b.y OR …</c> stays a single conjunct.
    /// </summary>
    internal virtual void CollectConjuncts(List<BooleanExpression> sink) => sink.Add(this);

    /// <summary>
    /// Combines two predicates with a three-valued <c>AND</c>. Used to
    /// synthesize an <c>ON</c> predicate from the WHERE conjuncts when a
    /// comma / <c>CROSS JOIN</c> is rewritten into an equi-join — the result
    /// re-splits cleanly through <see cref="CollectConjuncts"/>, so the join
    /// planner recovers the individual key equalities.
    /// </summary>
    internal static BooleanExpression And(BooleanExpression left, BooleanExpression right) => new AndExpression([left, right]);

    /// <summary>An n-ary <c>AND</c> over <paramref name="operands"/>, for a predicate a construct desugars into.</summary>
    internal static BooleanExpression AndAll(BooleanExpression[] operands) => operands.Length == 1 ? operands[0] : new AndExpression(operands);

    /// <summary>An n-ary <c>OR</c> over <paramref name="operands"/>, for what is left of one.</summary>
    internal static BooleanExpression OrAll(BooleanExpression[] operands) => operands.Length == 1 ? operands[0] : new OrExpression(operands);

    /// <summary>A predicate that is false of every row, for a WHERE its variables' values settle so.</summary>
    internal static readonly ConstantFoldedPredicate Never = new(false, new EqualityExpression(Value.NonLiteral(SqlValue.FromInt32(0)), Value.NonLiteral(SqlValue.FromInt32(1))));

    /// <summary>A plain <c>left = right</c>, for a predicate a construct desugars into.</summary>
    internal static BooleanExpression Equality(Expression left, Expression right) => new EqualityExpression(left, right);

    /// <summary>
    /// Rebuilds <paramref name="predicate"/> with each of its operands replaced
    /// by <paramref name="rebind"/>'s result, or returns null when the predicate
    /// isn't one of the rebuildable shapes or any one operand declines. Lets the
    /// WHERE pushdown (<c>Selection.Execution.PredicatePushdown.cs</c>) move a
    /// conjunct into a view / derived-table body, whose columns are the same
    /// values under different names, without reaching into this hierarchy.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The shapes are exactly the ones the pushdown's residual invariant needs:
    /// a comparison (<c>=</c> / <c>&lt;&gt;</c> / <c>&lt;</c> / <c>&lt;=</c> /
    /// <c>&gt;</c> / <c>&gt;=</c>), a non-negated <c>BETWEEN</c>, and the equality family an
    /// <c>IN</c> list or an OR-of-equalities decomposes into. Every one of them
    /// is NULL-rejecting, so the rebuilt predicate reads UNKNOWN — never TRUE —
    /// over a row whose operand columns are all NULL. <c>IS NULL</c>,
    /// <c>IS NOT DISTINCT FROM</c> and a mixed <c>OR</c> chain are absent for
    /// that reason, not for lack of a constructor.
    /// </para>
    /// <para>
    /// A predicate real settled while compiling declines outright: its operands
    /// never run, so rebuilding one would run what real doesn't.
    /// </para>
    /// </remarks>
    internal static BooleanExpression? TryRebindOperands(BooleanExpression predicate, Func<Expression, Expression?> rebind)
    {
        if (predicate.IsWrittenConstant || predicate.IsNeverTrue)
            return null;

        if (predicate.TryGetEqualityOperands(out var equalLeft, out var equalRight))
        {
            return rebind(equalLeft) is { } left && rebind(equalRight) is { } right
                ? new EqualityExpression(left, right)
                : null;
        }

        if (predicate.TryGetRangeOperands(out var rangeLeft, out var op, out var rangeRight))
        {
            return rebind(rangeLeft) is not { } left || rebind(rangeRight) is not { } right
                ? null
                : op switch
                {
                    RangeComparison.Greater => new GreaterThanExpression(left, right),
                    RangeComparison.GreaterOrEqual => new GreaterThanOrEqualExpression(left, right),
                    RangeComparison.Less => new LessThanExpression(left, right),
                    _ => new LessThanOrEqualExpression(left, right),
                };
        }

        if (predicate is InequalityExpression { Operands: var (unequalLeft, unequalRight) })
        {
            return rebind(unequalLeft) is { } left && rebind(unequalRight) is { } right
                ? new InequalityExpression(left, right)
                : null;
        }

        if (predicate.TryGetBetweenOperands(out var value, out var lower, out var upper))
        {
            return rebind(value) is { } subject && rebind(lower) is { } low && rebind(upper) is { } high
                ? new BetweenExpression(subject, low, high, negated: false)
                : null;
        }

        if (predicate.TryGetEqualityFamily(out var pairs))
        {
            var equalities = new BooleanExpression[pairs.Count];
            for (var i = 0; i < pairs.Count; i++)
            {
                if (rebind(pairs[i].Left) is not { } left || rebind(pairs[i].Right) is not { } right)
                    return null;
                equalities[i] = new EqualityExpression(left, right);
            }
            return equalities.Length == 1 ? equalities[0] : new OrExpression(equalities);
        }

        // What follows is UNKNOWN of a NULL as well, IS NULL and its negation's
        // negation apart.
        if (predicate is IsNullExpression)
        {
            return predicate.TryGetNullTest(out var tested, out var isNotNull) && isNotNull && rebind(tested) is { } operand
                ? new IsNullExpression(operand, negated: true)
                : null;
        }

        // A NULL escape character is none, so one a column gives stays out.
        if (predicate is LikeExpression { Escape: var escape } like)
        {
            return escape?.ReadsAnyColumn() != true && rebind(like.Left) is { } matched && rebind(like.Right) is { } pattern
                && (escape is null ? null : rebind(escape)) is var reboundEscape && (escape is null || reboundEscape is Value)
                ? new LikeExpression(matched, pattern, reboundEscape, like.Negated)
                : null;
        }

        return predicate is NotExpression or InExpression or BetweenExpression
            && predicate.TryGetComplement(out var positive) && positive is not IsNullExpression
            && TryRebindOperands(positive, rebind) is { } rebound
            ? new NotExpression(rebound)
            : null;
    }

    /// <summary>Whether this is a LIKE or the negation of one, which reads its operands' text.</summary>
    internal bool MatchesPattern => this is LikeExpression or NotExpression { Inner: LikeExpression };

    /// <summary>
    /// Flattens a top-level <c>OR</c> chain into its individual disjunct terms,
    /// appending each to <paramref name="sink"/>. A non-<c>OR</c> predicate
    /// contributes itself. The mirror of <see cref="CollectConjuncts"/>, used to
    /// recognize the keyset-pagination staircase
    /// (<c>a &gt; @x OR (a = @x AND b &gt; @y)</c>).
    /// </summary>
    internal virtual void CollectDisjuncts(List<BooleanExpression> sink) => sink.Add(this);

    /// <summary>
    /// Exposes the two operands when this predicate is an equality comparison
    /// (<c>=</c>); returns false for every other node. Lets the join planner
    /// recognize <c>left = right</c> conjuncts without reaching into the
    /// private comparison-subclass hierarchy.
    /// </summary>
    internal virtual bool TryGetEqualityOperands([NotNullWhen(true)] out Expression? left, [NotNullWhen(true)] out Expression? right)
    {
        left = null;
        right = null;
        return false;
    }

    /// <summary>
    /// Whether this predicate is a written <c>=</c> itself — not a fold or a
    /// filter wrapping one, which offer its operands but answer for it — so
    /// two operands of one type answer it as <see cref="SqlValue.Equals(SqlValue)"/>
    /// does, UNKNOWN when either is NULL.
    /// </summary>
    internal virtual bool IsPlainEquality => false;

    /// <summary>
    /// Decomposes this predicate into a list of equality operand pairs when it
    /// is logically a chain of equalities OR'd together — i.e. an <c>IN</c>
    /// list (<c>x IN (a, b, c)</c> → three pairs of <c>(x, a)</c> /
    /// <c>(x, b)</c> / <c>(x, c)</c>) or an <c>OR</c>-tree whose leaves are
    /// all equality comparisons (<c>x = a OR x = b</c> → two pairs). The
    /// caller decides whether the pairs share a common operand and whether
    /// the other side is row-invariant — this method only exposes the shape.
    /// Returns false for anything else (including <c>NOT IN</c>, mixed-shape
    /// OR-trees, and ordinary leaves). Equivalent for <c>=</c>-semantics:
    /// every form treats a NULL on either side of a leaf as UNKNOWN, so the
    /// equality-seek path's existing NULL-skip applies identically.
    /// </summary>
    internal virtual bool TryGetEqualityFamily([NotNullWhen(true)] out List<(Expression Left, Expression Right)>? pairs)
    {
        pairs = null;
        return false;
    }

    /// <summary>
    /// The equality family an <b>uncorrelated</b>, non-negated
    /// <c>expr IN (SELECT …)</c> decomposes into once its values are
    /// materialized — one <c>&lt;subject&gt; = &lt;value&gt;</c> pair per
    /// non-NULL value — so a read whose subject is indexed drives from the
    /// values (a seek each) instead of scanning the outer and probing every row
    /// against them. The value set exists only once the subquery has run, so
    /// the subject is handed to <paramref name="subjectType"/> first — the
    /// index-seek planner's check that it is an indexable column of the source
    /// it is narrowing, answering that column's type or null — and a body whose
    /// values could never drive a seek is never executed early for that
    /// purpose. Declines for every other predicate, for <c>NOT IN</c> (whose
    /// matches are the complement), for a correlated body, and past
    /// <paramref name="cap"/> values. The materialization goes through the
    /// statement's own subquery memo, so the per-row path reuses it rather than
    /// running the body twice; NULL values are left out (they equi-match
    /// nothing) and the untouched <c>IN</c> conjunct stays in the residual
    /// WHERE, which is what keeps the three-valued answer exact.
    /// </summary>
    internal virtual bool TryMaterializeProbeFamily(
        BatchContext batch,
        Func<MultiPartName, SqlValue> outerResolver,
        Func<Expression, SqlType?> subjectType,
        int cap,
        [NotNullWhen(true)] out List<(Expression Left, Expression Right)>? pairs)
    {
        pairs = null;
        return false;
    }

    /// <summary>Whether <see cref="TryMaterializeSemiJoinFamily"/> may answer: an <c>EXISTS</c> correlating on one equality no NULL satisfies.</summary>
    internal virtual bool CorrelatesOnOneKey => false;

    /// <summary>Whether this is an <c>IN (SELECT …)</c> that few rows ask sooner than its body is listed (<see cref="Selection.ValueLookup"/>).</summary>
    internal virtual bool LooksUpEachRow => false;

    /// <summary>Whether this is an <c>IN (SELECT …)</c> or an <c>EXISTS</c> that may name the rows it is true of (<see cref="TryMaterializeProbeFamily"/>, <see cref="TryMaterializeSemiJoinFamily"/>).</summary>
    internal virtual bool AsksASubquery => this.CorrelatesOnOneKey;

    /// <summary>
    /// For an <c>EXISTS</c> whose body correlates on one equality with the
    /// statement's own row (<see cref="Selection.SemiJoin"/>), answers the
    /// correlation keys the body produces as an equality family on the outer
    /// side, when <paramref name="subjectType"/> accepts that side as an
    /// indexable column of the table being narrowed and there are at most
    /// <paramref name="cap"/> of them — so a statement seeks the rows the body
    /// names rather than judging each of the table's <paramref name="rows"/>,
    /// where <see cref="SemiJoinProbe.BuildFirst"/> finds that worth it,
    /// <paramref name="alone"/> saying no other predicate judges them. A body
    /// that names none answers a NULL, which no row equals. The keys come from the site's decorrelated key plan, built once
    /// for the statement, which the per-row evaluation then probes in place of
    /// running the body per row, as past its per-row threshold; the build
    /// declines as that switch's does — on an error, a body reading the outer
    /// row or a per-call-varying built-in — leaving the per-row path to decide.
    /// The <c>EXISTS</c> conjunct stays in the residual WHERE, so a row the
    /// seek selects is judged as before, and one it skips has no key the body
    /// produced, which the predicate answers FALSE. Declines for every other
    /// predicate.
    /// </summary>
    internal virtual bool TryMaterializeSemiJoinFamily(
        BatchContext batch,
        Func<Expression, SqlType?> subjectType,
        int cap,
        long rows,
        bool alone,
        [NotNullWhen(true)] out List<(Expression Left, Expression Right)>? pairs)
    {
        pairs = null;
        return false;
    }

    /// <summary>
    /// Exposes the operands and operator when this predicate is an ordering
    /// comparison (<c>&gt;</c> / <c>&gt;=</c> / <c>&lt;</c> / <c>&lt;=</c>);
    /// returns false otherwise. Lets the index-seek planner recognize a range
    /// bound (<c>col &gt; v</c> or <c>v &lt; col</c>) on a key column. The caller
    /// normalizes which side is the column and flips the operator accordingly.
    /// </summary>
    internal virtual bool TryGetRangeOperands([NotNullWhen(true)] out Expression? left, out RangeComparison op, [NotNullWhen(true)] out Expression? right)
    {
        left = null;
        right = null;
        op = RangeComparison.Greater;
        return false;
    }

    /// <summary>
    /// Exposes the subject, pattern and optional escape when this predicate is
    /// a <c>LIKE</c> or <c>NOT LIKE</c>, and which; returns false otherwise.
    /// Lets the join scan prefilter push a pattern match on one source's
    /// column below the join, and an index seek a <c>LIKE</c> on its prefix.
    /// </summary>
    internal virtual bool TryGetLikeOperands([NotNullWhen(true)] out Expression? subject, [NotNullWhen(true)] out Expression? pattern, out Expression? escape, out bool negated)
    {
        subject = null;
        pattern = null;
        escape = null;
        negated = false;
        return false;
    }

    /// <summary>
    /// Exposes the value and the inclusive lower / upper bounds when this
    /// predicate is a non-negated <c>value BETWEEN lower AND upper</c>; returns
    /// false otherwise (<c>NOT BETWEEN</c> is the non-contiguous complement, so
    /// it declines). Lets the index-seek planner treat BETWEEN as a two-sided
    /// inclusive range on a key column.
    /// </summary>
    internal virtual bool TryGetBetweenOperands([NotNullWhen(true)] out Expression? value, [NotNullWhen(true)] out Expression? lower, [NotNullWhen(true)] out Expression? upper)
    {
        value = null;
        lower = null;
        upper = null;
        return false;
    }

    /// <summary>
    /// The predicate this one negates — <c>NOT p</c>'s operand, and the
    /// positive forms of <c>&lt;&gt;</c>, <c>NOT BETWEEN</c> and <c>NOT IN</c>
    /// — or false for every other node. For a non-NULL operand the two always
    /// answer opposite verdicts, which is what lets the partitioned-view
    /// reasoning read a member's CHECK written as a negation.
    /// </summary>
    internal virtual bool TryGetComplement([NotNullWhen(true)] out BooleanExpression? complement)
    {
        complement = null;
        return false;
    }

    /// <summary>
    /// Exposes the tested operand and the <c>NOT</c> when this predicate is
    /// <c>expr IS [NOT] NULL</c>; returns false otherwise. Lets the
    /// <c>ALTER TABLE … SWITCH</c> constraint reasoning read whether a CHECK
    /// admits NULL.
    /// </summary>
    internal virtual bool TryGetNullTest([NotNullWhen(true)] out Expression? subject, out bool negated)
    {
        subject = null;
        negated = false;
        return false;
    }

    /// <summary>
    /// Whether this predicate, or its negation where <paramref name="negate"/>,
    /// can't be TRUE of a row where an operand <paramref name="nullWithColumn"/>
    /// accepts is NULL, which is how real's optimizer proves a filtered index's
    /// <c>IS NOT NULL</c> (probed 2026-12-27 against SQL Server 2025). It is
    /// asked with what the operand is held against: the comparison's other
    /// side, the operand itself where nothing else is, or null for a
    /// subquery's rows.
    /// </summary>
    internal virtual bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) => negate ? this.IsNeverFalse : this.IsNeverTrue;

    /// <summary>
    /// Whether an index seek can answer this predicate on the source
    /// <paramref name="probe"/> tests for — the question real's optimizer asks
    /// before it refuses a <c>FORCESEEK</c> with Msg 8622. A comparison, an
    /// <c>IN</c>, a <c>BETWEEN</c>, an <c>IS [NOT] NULL</c> or a <c>LIKE</c>
    /// whose pattern doesn't lead with a wildcard seeks when one side is a
    /// key-leading column and the other reads nothing of the source; an
    /// <c>AND</c> seeks through any operand, an <c>OR</c> only through every
    /// one, and <paramref name="negated"/> swaps the two as <c>NOT</c> does. A
    /// predicate settled never TRUE while compiling — a written constant
    /// folding to FALSE or UNKNOWN (<c>1 = 0</c>, <c>1 IN (2, 3)</c>,
    /// <c>NULL IS NOT NULL</c>) — needs no seek at all, while one that raises
    /// as it folds (<c>1 / 0 = 1</c>) still does (probed 2026-10-07 against
    /// SQL Server 2025).
    /// </summary>
    internal bool OffersSeek(Selection.ForceSeekProbe probe, bool negated) =>
        this.SeeksOn(probe, negated) || probe.SettlesNeverTrue(this, negated);

    /// <summary>
    /// Whether real's optimizer carries this predicate across a join's
    /// equality to the column it equates, which a negation — a <c>NOT</c>, a
    /// <c>&lt;&gt;</c> — it doesn't, though either seeks on its own column
    /// (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    internal virtual bool ImpliedThroughEquality => true;

    /// <summary>
    /// The shape half of <see cref="OffersSeek"/>: whether this predicate's
    /// own form seeks, before a written constant is folded.
    /// </summary>
    private protected virtual bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) => negated ? this.IsNeverFalse : this.IsNeverTrue;

    /// <summary>
    /// A predicate real SQL Server settled to a constant while compiling: its
    /// <see cref="Run"/> answers that constant and the written operands never
    /// evaluate. Two rules build one — a comparison against a NULL constant
    /// (UNKNOWN) and an <c>AND</c> / <c>OR</c> chain absorbed by a written
    /// constant (FALSE / TRUE).
    /// <para>
    /// The fold lands between name resolution and the GROUP BY containment
    /// pass, which is exactly what real does: <c>WHERE NULL &gt; &lt;unknown
    /// column&gt;</c> is still Msg 207 (so <see cref="Bind"/> forwards), while
    /// the ungrouped column in <c>HAVING NULL &lt;&gt; b</c> reports nothing (so
    /// <see cref="VisitSurvivingOperandExpressions"/> stops here). Every other
    /// operand walk forwards, leaving inline-CHECK validation and read-column
    /// recording reading the predicate as written.
    /// </para>
    /// </summary>
    internal sealed class ConstantFoldedPredicate(bool? value, BooleanExpression folded) : BooleanExpression
    {
        internal override FoldRole ConstantFoldRole => FoldRole.Junction;

        internal override bool IsWrittenConstant => true;

        internal override bool IsNeverTrue => value != true;

        internal override bool IsNeverFalse => value != false;

        public override bool? Run(RuntimeContext runtime) => value;

        internal override string DebugDisplay() =>
            $"{value switch { true => "TRUE", false => "FALSE", _ => "UNKNOWN" }} /* {folded.DebugDisplay()} */";

        internal override void Describe(NodeShape shape) => shape.Local(value).Child(folded);

        internal override bool ParallelSafe => folded.ParallelSafe;

        internal override bool FilterComparesToNullLiteral => folded.FilterComparesToNullLiteral;

        internal override void VisitOperandExpressions(Action<Expression> visitor) => folded.VisitOperandExpressions(visitor);

        // The fold took these out of the tree before the containment pass ran.
        internal override void VisitSurvivingOperandExpressions(Action<Expression> visitor) { }

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
            folded.Bind(batch, resolveColumnType);

        // The equality shape stays readable so `catalog_column = NULL` still
        // seeks empty rather than materializing the view: the seek planners
        // only ever pair a bare column with the *other* side, which for an
        // equality fold is the NULL constant itself, so nothing the fold
        // promised not to evaluate can be reached through here. The range and
        // equality-family shapes stay hidden — their operands are arbitrary
        // expressions a planner would evaluate for a row-independent bound,
        // which is exactly what folding took off the table.
        internal override bool TryGetEqualityOperands([NotNullWhen(true)] out Expression? left, [NotNullWhen(true)] out Expression? right) =>
            folded.TryGetEqualityOperands(out left, out right);
    }

    /// <summary>
    /// A filter predicate <see cref="SimplifyForFilter"/> found can never be
    /// TRUE, so the filter keeps no row and nothing under it has to run. Only
    /// <see cref="Run"/> changes: the wrapped predicate still binds and still
    /// offers its operands to every walk, because real reports the ungrouped
    /// column in <c>HAVING NULL &lt;&gt; b AND b &gt; 1</c> even though it
    /// evaluates neither conjunct.
    /// </summary>
    private sealed class FilterNeverTruePredicate(BooleanExpression inner) : BooleanExpression
    {
        internal override bool IsWrittenConstant => inner.IsWrittenConstant;

        internal override bool IsNeverTrue => true;

        public override bool? Run(RuntimeContext runtime) => false;

        internal override string DebugDisplay() => $"FALSE /* {inner.DebugDisplay()} */";

        internal override void Describe(NodeShape shape) => shape.Child(inner);

        internal override bool ParallelSafe => inner.ParallelSafe;

        internal override void VisitOperandExpressions(Action<Expression> visitor) => inner.VisitOperandExpressions(visitor);

        internal override void VisitSurvivingOperandExpressions(Action<Expression> visitor) =>
            inner.VisitSurvivingOperandExpressions(visitor);

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
            inner.Bind(batch, resolveColumnType);
    }

    /// <summary>
    /// Three-valued <c>AND</c> over an n-ary operand list (a whole flat
    /// <c>p1 AND p2 AND … AND pN</c> chain collapses to one node, so
    /// evaluation loops instead of recursing per term): <c>false AND x =
    /// false</c> regardless of <c>x</c>; <c>true AND x = x</c>; <c>NULL AND
    /// NULL = NULL</c>. Evaluates its operands in their order up to the first
    /// <c>false</c> one, and in a <paramref name="filter"/>, which only asks
    /// for TRUE, up to the first that isn't <c>true</c>: that is real's too
    /// (<see cref="OrderedForFilter"/>).
    /// </summary>
    private sealed class AndExpression(BooleanExpression[] operands, bool filter = false) : BooleanExpression
    {
        public readonly BooleanExpression[] Operands = operands;

        internal override bool SeekReorders { get; } = filter && Array.Exists(operands, static test => ExcludedValues(test) != 0) && Array.Exists(operands, static test => test.MayRaise);

        internal override FoldRole ConstantFoldRole => FoldRole.Conjunction;

        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) => negate
            ? Array.TrueForAll(this.Operands, operand => operand.RejectsNull(nullWithColumn, negate: true))
            : Array.Exists(this.Operands, operand => operand.RejectsNull(nullWithColumn, negate: false));

        internal override bool ParallelSafe => AllParallelSafe(this.Operands);

        internal override bool IsWrittenConstant => AllWrittenConstant(this.Operands);

        // One conjunct that can't be TRUE is enough: AND is TRUE only when
        // every operand is.
        internal override bool IsNeverTrue
        {
            get
            {
                foreach (var operand in this.Operands)
                {
                    if (operand.IsNeverTrue)
                        return true;
                }
                return false;
            }
        }

        // AND is FALSE as soon as any operand is, so it takes *every* operand
        // declining FALSE to keep the chain off it.
        internal override bool IsNeverFalse
        {
            get
            {
                foreach (var operand in this.Operands)
                {
                    if (!operand.IsNeverFalse)
                        return false;
                }
                return true;
            }
        }

        public override bool? Run(RuntimeContext runtime)
        {
            var result = (bool?)true;
            foreach (var operand in this.Operands)
            {
                var value = operand.Run(runtime);
                if (value == false || (filter && value is null))
                    return false;
                result = result == true && value == true ? true : null;
            }
            return result;
        }

        internal override string DebugDisplay() => string.Join(" AND ", this.Operands.Select(o => o.DebugDisplay()));

        internal override void Describe(NodeShape shape) => shape.Children(this.Operands);

        internal override void VisitOperandExpressions(Action<Expression> visitor)
        {
            foreach (var operand in this.Operands)
                operand.VisitOperandExpressions(visitor);
        }

        internal override void VisitSurvivingOperandExpressions(Action<Expression> visitor)
        {
            foreach (var operand in this.Operands)
                operand.VisitSurvivingOperandExpressions(visitor);
        }

        internal override BooleanExpression SettleFoldedNullComparisons(ParserContext context) =>
            new AndExpression(SettleOperands(this.Operands, context));

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        {
            foreach (var operand in this.Operands)
                operand.BindCarryingTypeChecks(batch, resolveColumnType);
        }

        internal override void CollectConjuncts(List<BooleanExpression> sink)
        {
            foreach (var operand in this.Operands)
                operand.CollectConjuncts(sink);
        }

        private protected override void SplitForFilter(List<BooleanExpression> sink, bool negated)
        {
            if (negated)
            {
                base.SplitForFilter(sink, negated);
                return;
            }
            foreach (var operand in this.Operands)
                operand.SplitForFilter(sink, negated: false);
        }

        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) =>
            negated
                ? Array.TrueForAll(this.Operands, operand => operand.OffersSeek(probe, negated))
                : Array.Exists(this.Operands, operand => operand.OffersSeek(probe, negated));

        internal override bool IsFilteredIndexShape => Array.TrueForAll(this.Operands, operand => operand.IsFilteredIndexShape);

        internal override bool FilterComparesToNullLiteral => Array.Exists(this.Operands, operand => operand.FilterComparesToNullLiteral);

        internal override void VisitFilterComparisons(Action<MultiPartName, Expression> visitor)
        {
            foreach (var operand in this.Operands)
                operand.VisitFilterComparisons(visitor);
        }

        private protected override bool TryAppendFilterDefinition(StringBuilder sb, BatchContext batch)
        {
            for (var i = 0; i < this.Operands.Length; i++)
            {
                if (i > 0)
                    _ = sb.Append(" AND ");
                // An IN among other conditions has parentheses of its own
                // (probed 2026-12-27 against SQL Server 2025).
                var isIn = this.Operands[i] is InExpression;
                if (isIn)
                    _ = sb.Append('(');
                if (!this.Operands[i].TryAppendFilterDefinition(sb, batch))
                    return false;
                if (isIn)
                    _ = sb.Append(')');
            }
            return true;
        }
    }

    /// <summary>
    /// Whether <paramref name="predicate"/> is an <c>AND</c> or <c>OR</c> one
    /// constant operand decides — a FALSE one, a TRUE one — which real drops
    /// whole while compiling, so nothing else in it converts or computes. An
    /// UNKNOWN operand decides nothing (probed 2026-12-30 against SQL Server
    /// 2025: <c>1 = 1 OR i = 'abc'</c> answers every row, <c>NULL = 1 OR i =
    /// 'abc'</c> is Msg 245).
    /// </summary>
    internal static bool IsDecidedByConstant(BooleanExpression predicate, ParserContext context) =>
        predicate is AndExpression or OrExpression && DecidedValue(predicate, context) is not null;

    private static bool? DecidedValue(BooleanExpression predicate, ParserContext context)
    {
        return predicate switch
        {
            AndExpression and => DecidedJunction(and.Operands, by: false, context),
            OrExpression or => DecidedJunction(or.Operands, by: true, context),
            NotExpression not => !DecidedValue(not.Inner, context),
            _ => ConstantFolding.TryFoldPredicate(predicate, context, out var value) ? value : null,
        };

        static bool? DecidedJunction(BooleanExpression[] operands, bool by, ParserContext context)
        {
            var everyOtherwise = true;
            foreach (var operand in operands)
            {
                var value = DecidedValue(operand, context);
                if (value == by)
                    return by;
                everyOtherwise &= value is not null;
            }
            return everyOtherwise ? !by : null;
        }
    }

    /// <summary>
    /// Three-valued <c>OR</c> over an n-ary operand list (see
    /// <see cref="AndExpression"/> for why the chain is flattened): <c>true OR
    /// x = true</c> regardless of <c>x</c>; <c>false OR x = x</c>; <c>NULL OR
    /// NULL = NULL</c>. Short-circuits on the first <c>true</c> operand.
    /// </summary>
    private sealed class OrExpression(BooleanExpression[] operands) : BooleanExpression
    {
        public readonly BooleanExpression[] Operands = operands;

        internal override FoldRole ConstantFoldRole => FoldRole.Junction;

        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) => negate
            ? Array.Exists(this.Operands, operand => operand.RejectsNull(nullWithColumn, negate: true))
            : Array.TrueForAll(this.Operands, operand => operand.RejectsNull(nullWithColumn, negate: false));

        internal override bool ParallelSafe => AllParallelSafe(this.Operands);

        internal override bool IsWrittenConstant => AllWrittenConstant(this.Operands);

        // The mirror of AND's pair: OR is TRUE as soon as any operand is (so it
        // takes every operand declining TRUE to keep the chain off it), and
        // FALSE only when every operand is. Probe-confirmed on the first —
        // `WHERE (x BETWEEN NULL AND 5) OR (x BETWEEN NULL AND <bad>)` answers
        // no rows on real where the operand alone raises.
        internal override bool IsNeverTrue
        {
            get
            {
                foreach (var operand in this.Operands)
                {
                    if (!operand.IsNeverTrue)
                        return false;
                }
                return true;
            }
        }

        internal override bool IsNeverFalse
        {
            get
            {
                foreach (var operand in this.Operands)
                {
                    if (operand.IsNeverFalse)
                        return true;
                }
                return false;
            }
        }

        public override bool? Run(RuntimeContext runtime)
        {
            var result = (bool?)false;
            foreach (var operand in this.Operands)
            {
                var value = operand.Run(runtime);
                if (value == true)
                    return true;
                result = result == false && value == false ? false : null;
            }
            return result;
        }

        internal override BooleanExpression SettleFoldedNullComparisons(ParserContext context) =>
            new OrExpression(SettleOperands(this.Operands, context));

        internal override string DebugDisplay() => string.Join(" OR ", this.Operands.Select(o => o.DebugDisplay()));

        internal override void Describe(NodeShape shape) => shape.Children(this.Operands);

        internal override void VisitOperandExpressions(Action<Expression> visitor)
        {
            foreach (var operand in this.Operands)
                operand.VisitOperandExpressions(visitor);
        }

        internal override void VisitSurvivingOperandExpressions(Action<Expression> visitor)
        {
            foreach (var operand in this.Operands)
                operand.VisitSurvivingOperandExpressions(visitor);
        }

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        {
            foreach (var operand in this.Operands)
                operand.BindCarryingTypeChecks(batch, resolveColumnType);
        }

        private protected override void SplitForFilter(List<BooleanExpression> sink, bool negated)
        {
            if (!negated)
            {
                base.SplitForFilter(sink, negated);
                return;
            }
            foreach (var operand in this.Operands)
                operand.SplitForFilter(sink, negated: true);
        }

        internal override void CollectDisjuncts(List<BooleanExpression> sink)
        {
            foreach (var operand in this.Operands)
                operand.CollectDisjuncts(sink);
        }

        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) =>
            negated
                ? Array.Exists(this.Operands, operand => operand.OffersSeek(probe, negated))
                : Array.TrueForAll(this.Operands, operand => operand.OffersSeek(probe, negated));

        // Flatten the OR chain into leaf equality pairs. Succeeds only when
        // EVERY operand is itself an equality family — a single equality
        // compare (one pair), a nested OR node (recursed via the virtual on
        // the child), or an IN list (multiple pairs against a common LHS). One
        // non-equality operand aborts the whole walk so the predicate falls
        // back to scan.
        internal override bool TryGetEqualityFamily([NotNullWhen(true)] out List<(Expression Left, Expression Right)>? pairs)
        {
            var sink = new List<(Expression Left, Expression Right)>();
            foreach (var operand in this.Operands)
            {
                if (operand.TryGetEqualityOperands(out var le, out var re))
                {
                    sink.Add((le, re));
                }
                else if (operand.TryGetEqualityFamily(out var nested))
                {
                    sink.AddRange(nested);
                }
                else
                {
                    pairs = null;
                    return false;
                }
            }
            pairs = sink;
            return true;
        }
    }

    /// <summary>
    /// <c>expr IS [NOT] NULL</c>: definitively resolves UNKNOWN to true /
    /// false. Distinct from <c>expr = NULL</c> (which would be UNKNOWN per
    /// three-valued logic): <c>IS NULL</c> tests the actual nullity of the
    /// value and never returns <c>null</c> itself. The result of
    /// <c>IS NOT NULL</c> is just the negation; standard NOT behavior
    /// doesn't apply because there's no UNKNOWN to propagate.
    /// </summary>
    internal sealed class IsNullExpression(Expression source, bool negated) : BooleanExpression
    {
        internal override FoldRole ConstantFoldRole => FoldRole.Comparison;

        internal override bool ParallelSafe => source.ParallelSafe;

        /// <summary>What an <c>IS NOT NULL</c> tests; null for an <c>IS NULL</c>.</summary>
        internal Expression? TestsNotNull => negated ? source : null;

        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) => negated != negate && nullWithColumn(source, source);

        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) => probe.IsSeekColumn(source);

        internal override bool IsWrittenConstant => source.IsWrittenConstant;

        private protected override void SplitForFilter(List<BooleanExpression> sink, bool negate) =>
            sink.Add(negate ? new IsNullExpression(source, !negated) : this);

        public override bool? Run(RuntimeContext runtime) =>
            source.Run(runtime).IsNull ^ negated;

        internal override string DebugDisplay() => $"{source.DebugDisplay()} IS {(negated ? "NOT NULL" : "NULL")}";

        // sp_describe_undeclared_parameters falls back to int for a parameter
        // only tested for NULL (probed 2026-09-26 against SQL Server 2025).
        // An operand whose collation never resolved is refused as the test's
        // own Msg 4191 (probed 2026-10-02 against SQL Server 2025:
        // `CONCAT(a, b) IS NULL` over two columns of different collations).
        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        {
            if (!UndeclaredParameterDeduction.NoteExact(source, SqlType.Int32))
                UnresolvedCollation.Require(source.GetSqlType(batch, resolveColumnType), negated ? "is not" : "is");
        }

        internal override void Describe(NodeShape shape) => shape.Local(negated).Child(source);

        internal override void VisitOperandExpressions(Action<Expression> visitor) => visitor(source);

        internal override bool TryGetNullTest([NotNullWhen(true)] out Expression? subject, out bool isNotNull)
        {
            subject = source;
            isNotNull = negated;
            return true;
        }

        private protected override bool TryAppendFilterDefinition(StringBuilder sb, BatchContext batch)
        {
            if (!TryAppendFilterOperand(sb, source, batch))
                return false;
            _ = sb.Append(negated ? " IS NOT NULL" : " IS NULL");
            return true;
        }

        internal override bool IsFilteredIndexShape => IsFilterColumn(source);
    }

    /// <summary>
    /// <c>expr IS [NOT] DISTINCT FROM rhs</c> — SQL Server 2022 NULL-safe
    /// comparison. Like <see cref="IsNullExpression"/>, never returns UNKNOWN:
    /// <c>both NULL → not distinct</c>, <c>exactly one NULL → distinct</c>,
    /// <c>both non-null → distinct iff unequal</c>. Type promotion follows the
    /// regular comparison path via <see cref="CompareValuesPromoted"/>; a
    /// genuinely uncoercible operand pair (e.g. <c>'hello' is distinct from 5</c>)
    /// still surfaces the underlying Msg 245 / Msg 402 from the comparator,
    /// matching real SQL Server's behavior.
    /// </summary>
    private sealed class DistinctFromExpression(Expression left, Expression right, bool negated) : BooleanExpression
    {
        internal override bool ParallelSafe => this.OperandExpressionsParallelSafe;

        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) => probe.IsColumnAgainstValue(left, right);

        // Only a value known not to be NULL tells the two apart from NULLs.
        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) =>
            negated != negate && ((right.IsNonNullConstantComputation && nullWithColumn(left, right)) || (left.IsNonNullConstantComputation && nullWithColumn(right, left)));

        internal override bool IsWrittenConstant => left.IsWrittenConstant && right.IsWrittenConstant;

        public override bool? Run(RuntimeContext runtime)
        {
            var l = left.Run(runtime);
            var r = right.Run(runtime);
            var distinct = (l.IsNull, r.IsNull) switch
            {
                (true, true) => false,
                (true, false) or (false, true) => true,
                // Two xml operands compile (see Bind) and only refuse once both
                // carry a value — at state 3, where every other xml comparison
                // refuses at state 1 while compiling (probe-confirmed against
                // SQL Server 2025, 2026-09-23).
                _ when l.Type is XmlSqlType && r.Type is XmlSqlType => throw SimulatedSqlException.XmlCannotBeComparedOrSorted(state: 3),
                _ => CompareValuesPromoted(l, r, "not equal to", static (a, b) => !a.Equals(b)) == true,
            };
            return distinct ^ negated;
        }

        internal override string DebugDisplay() =>
            $"{left.DebugDisplay()} IS {(negated ? "NOT " : "")}DISTINCT FROM {right.DebugDisplay()}";

        internal override void Describe(NodeShape shape) => shape.Local(negated).Child(left).Child(right);

        internal override void VisitOperandExpressions(Action<Expression> visitor)
        {
            visitor(left);
            visitor(right);
        }

        // Real names the operator "is not" here, not the "not equal to" the
        // runtime comparator borrows (probe-confirmed on
        // `x IS DISTINCT FROM y` across two collations), and checks the pair
        // against the comparison grid — except that two xml operands pass.
        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        {
            var leftType = left.GetSqlType(batch, resolveColumnType);
            var rightType = right.GetSqlType(batch, resolveColumnType);
            if (leftType is not XmlSqlType || rightType is not XmlSqlType)
                RequireComparable(left, leftType, right, rightType, batch, "is not");
        }
    }

    /// <summary>
    /// <c>expr [NOT] IN (v1, v2, ...)</c>: equivalent to a chain of
    /// promote-and-equal comparisons OR-combined (or AND-of-not for
    /// <c>NOT IN</c>). NULL semantics follow the desugared form: a NULL
    /// left side returns UNKNOWN; a non-NULL left with no match but a NULL
    /// element in the list returns UNKNOWN (the NULL might have been a
    /// match); a non-NULL left with no match and no NULL element returns
    /// the negated flag. The subquery form <c>IN (SELECT ...)</c> is an
    /// expression of its own.
    /// </summary>
    private sealed class InExpression(Expression source, Expression[] candidates, bool negated, bool selfReferenced) : BooleanExpression
    {
        public readonly Expression Source = source;
        public readonly Expression[] Candidates = candidates;
        public readonly bool Negated = negated;

        internal override FoldRole ConstantFoldRole => FoldRole.Comparison;

        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) =>
            Array.TrueForAll(this.Candidates, candidate => nullWithColumn(this.Source, candidate));

        internal override bool TryGetComplement([NotNullWhen(true)] out BooleanExpression? complement)
        {
            complement = this.Negated ? new InExpression(this.Source, this.Candidates, negated: false, selfReferenced) : null;
            return this.Negated;
        }

        // A NOT IN is a <> for each element, from the last; over constants
        // nothing tells them apart.
        private protected override void SplitForFilter(List<BooleanExpression> sink, bool negated)
        {
            if (this.Negated == negated || Array.TrueForAll(this.Candidates, IsRuntimeConstant) || RunsABody(this.Source))
            {
                sink.Add(negated ? new InExpression(this.Source, this.Candidates, !this.Negated, selfReferenced) : this);
                return;
            }
            for (var i = this.Candidates.Length - 1; i >= 0; i--)
                sink.Add(new InequalityExpression(this.Source, this.Candidates[i]));
        }

        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) =>
            probe.IsSeekColumn(this.Source) && Array.TrueForAll(this.Candidates, probe.IsValueSide);

        // Which operands read no column, settled on first use; see
        // ComparisonType for why a comparison cares.
        private bool? sourceIsConstant;
        private bool[]? candidatesAreConstant;

        // Whether every element is a literal or a variable, which the
        // statement's rows all find the same.
        private bool? fixedValues;

        /// <summary>The list's values hashed for a left side of <paramref name="type"/>, or null where each row compares them itself.</summary>
        private InListProbe? ProbeFor(RuntimeContext runtime, SqlType type)
        {
            if (this.Candidates.Length < InListProbe.LeastElements || runtime.RunningVariables || runtime.Batch.ParsesForRun
                || !(this.fixedValues ??= Array.TrueForAll(this.Candidates, static candidate => candidate is Value or VariableReference)))
            {
                return null;
            }
            var statement = runtime.Batch.CurrentStatement;
            var probes = statement.InListProbes
                ?? Interlocked.CompareExchange(ref statement.InListProbes, new(ReferenceEqualityComparer.Instance), null)
                ?? statement.InListProbes;
            return probes?.GetOrAdd(this, static _ => new InListProbe()) is { } probe && probe.Serves(this.Candidates, runtime, type) ? probe : null;
        }

        // Which elements convert beside a NULL, theirs or the source's, and
        // whether one beside a NULL source may have a conversion to raise, as
        // none in a list of numbers has.
        private bool[]? candidatesConvert;
        private bool? convertsBesideNull;

        internal override void VisitConvertedPairs(Action<Expression, Expression> visitor)
        {
            foreach (var candidate in this.Candidates)
                visitor(this.Source, candidate);
        }

        internal override bool ParallelSafe => this.OperandExpressionsParallelSafe;

        internal override bool IsWrittenConstant => this.Source.IsWrittenConstant && AllWrittenConstant(this.Candidates);

        // A NULL constant among the elements contributes an UNKNOWN equality to
        // the chain the list stands for, so a list that matches nothing reads
        // UNKNOWN rather than FALSE: `x IN (…, NULL, …)` is TRUE or UNKNOWN and
        // `x NOT IN (…, NULL, …)` is FALSE or UNKNOWN. Probe-confirmed on both
        // halves — real answers no rows for `WHERE x NOT IN (<bad>, NULL)` and
        // for the `NOT x IN (…)` spelling, and raises the operand's own error
        // for the un-this.Negated `WHERE x IN (<bad>, NULL)`.
        // The list's own left operand written again reads the same way (see
        // AnySelfReference), so it answers both properties too. Real settles
        // `x NOT IN (x / 0, x)` so in either element order, and the un-this.Negated
        // list by reading it, from its end.
        internal override bool IsNeverTrue => this.Negated && (AnyNullConstant(this.Candidates) || selfReferenced);

        internal override bool IsNeverFalse => !this.Negated && (AnyNullConstant(this.Candidates) || selfReferenced);

        internal override BooleanExpression SettleFoldedNullComparisons(ParserContext context) =>
            ConstantFolding.FoldsToNull(this.Source, context) || AllFoldToNull(this.Candidates, context)
                ? FoldToUnknown(this)
                : this;

        public override bool? Run(RuntimeContext runtime)
        {
            var src = this.Source.Run(runtime);
            this.convertsBesideNull ??= Array.Exists(this.Candidates, static candidate => candidate is not Value { Constant.Type: { } type } || SqlType.IsStringCategory(type));
            if (src.IsNull && !this.convertsBesideNull.Value)
                return null;
            if (!src.IsNull && this.ProbeFor(runtime, src.Type) is { } probe)
                return probe.Holds(src) ? !this.Negated : probe.HoldsNull ? null : this.Negated;
            var sawNull = src.IsNull;
            var sourceIsConstant = this.sourceIsConstant ??= IsRuntimeConstant(this.Source);
            var candidatesAreConstant = this.candidatesAreConstant ??= Array.ConvertAll(this.Candidates, IsRuntimeConstant);
            var candidatesConvert = this.candidatesConvert ??= Array.ConvertAll(this.Candidates, candidate => ConvertsBesideNull(this.Source, candidate, runtime.Batch));
            // Real compares with the last of the list first, which shows where
            // an element raises: '1.5' IN (1, 1.5) is true, and IN (1.5, 1)
            // doesn't convert (probed 2026-12-26 against SQL Server 2025).
            for (var i = this.Candidates.Length - 1; i >= 0; i--)
            {
                var c = this.Candidates[i].Run(runtime);
                sawNull |= c.IsNull;
                if (c.IsNull && !candidatesConvert[i])
                    continue;
                if (CompareValuesPromoted(src, c, "equal to", static (l, r) => l.Equals(r), leftIsConstant: sourceIsConstant, rightIsConstant: candidatesAreConstant[i], convertsBesideNull: candidatesConvert[i]) == true)
                    return !this.Negated;
            }
            return sawNull ? null : this.Negated;
        }

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        {
            var sourceType = this.Source.GetSqlType(batch, resolveColumnType);
            var candidateTypes = new SqlType[this.Candidates.Length];
            for (var i = 0; i < this.Candidates.Length; i++)
                candidateTypes[i] = this.Candidates[i].GetSqlType(batch, resolveColumnType);
            // Real reports the last candidate that can't be compared, so the
            // list is checked from its end (probed 2026-09-25 against SQL
            // Server 2025: `d IN (NEWID(), 1)` names tinyint).
            for (var i = this.Candidates.Length - 1; i >= 0; i--)
                RequireComparable(this.Source, sourceType, this.Candidates[i], candidateTypes[i], batch, "equal to");
        }

        internal override string DebugDisplay()
        {
            var keyword = this.Negated ? "NOT IN" : "IN";
            return $"{this.Source.DebugDisplay()} {keyword} ({string.Join(", ", this.Candidates.Select(c => c.DebugDisplay()))})";
        }

        // A list of one is a comparison.
        internal override ExpressionNode? WrittenFor => this.Candidates is not [var only] ? null
            : this.Negated ? new InequalityExpression(this.Source, only)
            : new EqualityExpression(this.Source, only);

        internal override void Describe(NodeShape shape) => shape.Local(this.Negated).Child(this.Source).Children(this.Candidates);

        internal override void VisitOperandExpressions(Action<Expression> visitor)
        {
            visitor(this.Source);
            foreach (var candidate in this.Candidates)
                visitor(candidate);
        }

        internal override bool IsFilteredIndexShape => !this.Negated && IsFilterColumn(this.Source) && Array.TrueForAll(this.Candidates, IsFilterConstant);

        internal override bool FilterComparesToNullLiteral => !this.Negated && IsFilterColumn(this.Source) && Array.Exists(this.Candidates, IsNullLiteral);

        internal override void VisitFilterComparisons(Action<MultiPartName, Expression> visitor)
        {
            foreach (var candidate in this.Candidates)
                VisitFilterComparison(this.Source, candidate, visitor);
        }

        private protected override bool TryAppendFilterDefinition(StringBuilder sb, BatchContext batch)
        {
            // NOT IN isn't part of the filtered-index grammar (real SQL Server
            // rejects it), so only the positive form renders.
            if (this.Negated || this.Candidates.Length == 0 || !TryAppendFilterOperand(sb, this.Source, batch))
                return false;
            // A one-candidate list is stored as the equality it is.
            if (this.Candidates.Length == 1)
            {
                _ = sb.Append('=');
                return TryAppendFilterOperand(sb, this.Candidates[0], batch);
            }
            _ = sb.Append(" IN (");
            for (var i = 0; i < this.Candidates.Length; i++)
            {
                if (i > 0)
                    _ = sb.Append(", ");
                if (!TryAppendFilterOperand(sb, this.Candidates[i], batch))
                    return false;
            }
            _ = sb.Append(')');
            return true;
        }

        // `this.Source IN (c1, c2, ...)` is logically `this.Source=c1 OR this.Source=c2 OR ...`,
        // so for the equality-seek path it decomposes into one pair per candidate
        // against the shared LHS. NOT IN doesn't decompose into positive
        // equalities (it's an AND-of-inequalities) and falls through to scan.
        internal override bool TryGetEqualityFamily([NotNullWhen(true)] out List<(Expression Left, Expression Right)>? pairs)
        {
            if (this.Negated)
            {
                pairs = null;
                return false;
            }
            pairs = new List<(Expression Left, Expression Right)>(this.Candidates.Length);
            foreach (var candidate in this.Candidates)
                pairs.Add((this.Source, candidate));
            return true;
        }
    }

    /// <summary>
    /// An <c>IN</c> list's values, hashed for the statement's rows to look up
    /// rather than compare with each: 500 strings over 100,000 rows took 6.4
    /// seconds, real 15 ms (measured 2026-12-30).
    /// </summary>
    /// <remarks>
    /// Only where the lookup answers as the comparisons do, none of which may
    /// then raise: every element is of the left side's type, or both are
    /// integers, or strings that compare in one kind and collation whatever
    /// their lengths. A list few rows ask of is compared.
    /// </remarks>
    internal sealed class InListProbe
    {
        public const int LeastElements = 2;

        private const int RowsAhead = 8;

        private readonly Lock building = new();
        private int asked;
        private volatile bool built;
        private SqlType? servedType, common;
        private HashSet<SqlValue>? values;

        /// <summary>Whether an element is NULL, which leaves a miss UNKNOWN.</summary>
        public bool HoldsNull;

        /// <summary>Whether the values are hashed for a left side of <paramref name="type"/>, hashing them once enough rows have asked.</summary>
        public bool Serves(Expression[] candidates, RuntimeContext runtime, SqlType type)
        {
            if (!this.built)
            {
                if (++this.asked <= RowsAhead)
                    return false;
                lock (this.building)
                {
                    if (!this.built)
                    {
                        this.Build(candidates, runtime, type);
                        this.built = true;
                    }
                }
            }
            return this.values is not null && ReferenceEquals(this.servedType, type);
        }

        public bool Holds(SqlValue value) => this.values!.Contains(value.Type == this.common ? value : value.CoerceTo(this.common!));

        private void Build(Expression[] candidates, RuntimeContext runtime, SqlType type)
        {
            var common = type;
            var elements = new List<SqlValue>(candidates.Length);
            foreach (var candidate in candidates)
            {
                var element = candidate.Run(runtime);
                if (!ComparesAlike(type, element.Type) || (common = SqlType.PromoteToCompare(common, element.Type)).PairClass != SqlType.PromoteToCompare(type, element.Type).PairClass
                    || !ReferenceEquals(common.Collation, type.Collation))
                {
                    return;
                }
                if (element.IsNull)
                    this.HoldsNull = true;
                else
                    elements.Add(element);
            }
            if (InnerColumnValues.BuildProbeSet([.. elements], common) is not { } set)
                return;
            (this.servedType, this.common, this.values) = (type, common, set);
        }

        private static bool ComparesAlike(SqlType type, SqlType element) => InnerColumnValues.QualifiesForHashing(type, element)
            && (type == element
                || type.Category == SqlTypeCategory.Integer
                || (type.Category == SqlTypeCategory.String && SqlType.PromoteToCompare(type, element).PairClass == type.PairClass));
    }

    /// <summary>
    /// <c>EXISTS (SELECT ...)</c>: true iff the inner SELECT returns at
    /// least one row. Two-valued (never UNKNOWN — row-count semantics) and
    /// indifferent to the inner row's column values, including NULLs.
    /// Re-executes the inner plan per outer row, threading the caller's
    /// resolver as the inner's outer scope so correlated references resolve
    /// up the chain; an inner plan that never reaches for that resolver runs
    /// once per statement instead (see <see cref="UncorrelatedSubqueryCache"/>).
    /// </summary>
    private sealed class ExistsExpression(Selection inner) : BooleanExpression
    {
        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) =>
            !negate && inner.SemiJoin is { } correlated && Array.Exists(correlated.OuterKeys, key => nullWithColumn(key, null));

        public override bool? Run(RuntimeContext runtime)
        {
            PermissionEnforcement.CheckSubqueryReads(runtime.Batch, inner);

            // Past the per-row threshold an equi-correlated body answers from
            // the key set its decorrelated plan built once; a NULL outer key
            // equi-matches nothing, so the body returns no row for it.
            if (SemiJoinProbe.Open(runtime, inner) is { } index
                && index.TryProbeKey(runtime, inner.SemiJoin!, out var key, out var keyHasNull))
            {
                return !keyHasNull && index.ContainsKey(key);
            }

            var memo = UncorrelatedSubqueryCache.Open(runtime, this, replaysByKey: !SemiJoinProbe.SeeksUntilBuilt(runtime, inner));
            if (memo.Result is { } cached)
                return (bool)cached;

            var any = inner.HasAnyRow(runtime.Batch, memo.ResolverFor(runtime));
            memo.Remember(runtime, this, any);
            return any;
        }

        internal override string DebugDisplay() => "EXISTS (...)";

        internal override bool CorrelatesOnOneKey => inner.SemiJoin is { OuterKeys: [_], NullMatches: [false] };

        internal override void Describe(NodeShape shape) => shape.Local(inner);

        internal override bool TryMaterializeSemiJoinFamily(
            BatchContext batch,
            Func<Expression, SqlType?> subjectType,
            int cap,
            long rows,
            bool alone,
            [NotNullWhen(true)] out List<(Expression Left, Expression Right)>? pairs)
        {
            pairs = null;
            if (inner.SemiJoin is not { OuterKeys: [var outerKey], NullMatches: [false] } || subjectType(outerKey) is not { } type)
                return false;
            var runtime = new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch);
            if (SemiJoinProbe.BuildFirst(runtime, inner, cap, rows, alone) is not { } index || index.KeyCount > cap)
                return false;
            // No key matches no row, as a NULL does.
            if (index.KeyCount == 0)
            {
                pairs = [(outerKey, Value.NonLiteral(SqlValue.Null(type)))];
                return true;
            }
            pairs = new List<(Expression Left, Expression Right)>(index.KeyCount);
            foreach (var key in index.Keys)
                pairs.Add((outerKey, Value.NonLiteral(key.ComponentAt(0))));
            return true;
        }

        // No top-level Expression operands — the subquery's references are
        // unreachable from this validator (and a subquery in inline CHECK
        // raises Msg 1046 in real SQL Server anyway).
        internal override void VisitOperandExpressions(Action<Expression> visitor) { }
    }

    /// <summary>
    /// <c>value [NOT] BETWEEN lower AND upper</c>: equivalent to
    /// <c>value &gt;= lower AND value &lt;= upper</c> (with the result negated
    /// for the NOT form). Both bounds inclusive (probe-confirmed against
    /// SQL Server 2025 — <c>5 between 1 and 5</c> is true at both endpoints).
    /// Reversed bounds (low &gt; high) produce a definite false; NULL in any
    /// operand position propagates per the standard three-valued AND/NOT
    /// truth tables. <c>value</c> is evaluated once per row even though the
    /// desugaring would suggest two evaluations.
    /// </summary>
    private sealed class BetweenExpression(Expression value, Expression lower, Expression upper, bool negated) : BooleanExpression
    {
        internal override void VisitConvertedPairs(Action<Expression, Expression> visitor)
        {
            visitor(this.Subject, this.Lower);
            visitor(this.Subject, this.Upper);
        }

        // A bound known to be NULL leaves the range nothing to be true by, so
        // the other isn't reached.
        private bool? lowerConverts, upperConverts;

        public readonly Expression Subject = value, Lower = lower, Upper = upper;
        public readonly bool Negated = negated;

        internal override FoldRole ConstantFoldRole => FoldRole.Comparison;

        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) =>
            nullWithColumn(this.Subject, this.Lower) && nullWithColumn(this.Subject, this.Upper);

        internal override bool TryGetComplement([NotNullWhen(true)] out BooleanExpression? complement)
        {
            complement = this.Negated ? new BetweenExpression(this.Subject, this.Lower, this.Upper, negated: false) : null;
            return this.Negated;
        }

        internal override bool ParallelSafe => this.OperandExpressionsParallelSafe;

        // The two comparisons it stands for, where one has more to it than a
        // constant to read.
        private protected override void SplitForFilter(List<BooleanExpression> sink, bool negate)
        {
            if (this.Negated != negate || (IsRuntimeConstant(this.Lower) && IsRuntimeConstant(this.Upper)) || RunsABody(this.Subject))
            {
                sink.Add(negate ? new BetweenExpression(this.Subject, this.Lower, this.Upper, !this.Negated) : this);
                return;
            }
            sink.Add(new GreaterThanOrEqualExpression(this.Subject, this.Lower));
            sink.Add(new LessThanOrEqualExpression(this.Subject, this.Upper));
        }

        // `v BETWEEN lo AND hi` is `lo <= v AND v <= hi`, so a column on
        // either bound seeks too (`1 BETWEEN a AND b` seeks on `a`).
        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) =>
            (probe.IsSeekColumn(this.Subject) && probe.IsValueSide(this.Lower) && probe.IsValueSide(this.Upper))
            || (probe.IsValueSide(this.Subject) && (probe.IsColumnAgainstValue(this.Lower, this.Subject) || probe.IsColumnAgainstValue(this.Upper, this.Subject)));

        private readonly StringCoercionMemo subjectPromotion = new(), lowerPromotion = new(), upperPromotion = new();

        internal override bool IsWrittenConstant =>
            this.Subject.IsWrittenConstant && this.Lower.IsWrittenConstant && this.Upper.IsWrittenConstant;

        // A NULL-constant bound makes its half of the range UNKNOWN, so the
        // whole range is UNKNOWN or FALSE — never TRUE. The this.Negated form can be
        // TRUE (real answers 'T' for `2 NOT BETWEEN NULL AND 1`), so it declines.
        internal override bool IsNeverTrue =>
            !this.Negated && (Expression.IsNullConstant(this.Lower) || Expression.IsNullConstant(this.Upper));

        // The same UNKNOWN-or-FALSE range read through the negation: TRUE or
        // UNKNOWN, never FALSE. That is what makes the doubly-this.Negated
        // `NOT x NOT BETWEEN NULL AND <bad>` never TRUE, which real settles
        // without evaluating the bound (probe-confirmed, both bound positions).
        internal override bool IsNeverFalse =>
            this.Negated && (Expression.IsNullConstant(this.Lower) || Expression.IsNullConstant(this.Upper));

        public override bool? Run(RuntimeContext runtime)
        {
            var v = this.Subject.Run(runtime);
            var ge = CompareValuesPromoted(
                v, this.Lower.Run(runtime), "greater than or equal to", static (l, r) => l.CompareTo(r) >= 0,
                this.subjectPromotion, this.lowerPromotion,
                convertsBesideNull: this.lowerConverts ??= ConvertsBesideNull(this.Subject, this.Lower, runtime.Batch));
            // Real evaluates the range as the `this.Subject >= this.Lower AND this.Subject <= this.Upper`
            // it desugars to, left to right, and stops once the this.Lower half
            // answers false — so `b BETWEEN 99999 AND b / 0` answers no rows
            // where `b BETWEEN 0 AND b / 0` is Msg 8134 (probe-confirmed, and
            // the same under NOT). An UNKNOWN this.Lower half still needs the upper:
            // UNKNOWN AND FALSE is FALSE, which is what makes
            // `CHECK (x BETWEEN NULL AND 5)` reject x = 10 rather than pass it.
            var inRange = ge == false
                ? false
                : CompareValuesPromoted(
                    v, this.Upper.Run(runtime), "less than or equal to", static (l, r) => l.CompareTo(r) <= 0,
                    this.subjectPromotion, this.upperPromotion,
                    convertsBesideNull: this.upperConverts ??= this.lowerConverts.Value && ConvertsBesideNull(this.Subject, this.Upper, runtime.Batch)) switch
                {
                    false => false,
                    true => ge,
                    _ => null,
                };
            return this.Negated
                ? inRange switch { true => false, false => true, _ => null }
                : inRange;
        }

        internal override BooleanExpression SettleFoldedNullComparisons(ParserContext context) =>
            ConstantFolding.FoldsToNull(this.Subject, context)
                || (ConstantFolding.FoldsToNull(this.Lower, context) && ConstantFolding.FoldsToNull(this.Upper, context))
                ? FoldToUnknown(this)
                : this;

        internal override string DebugDisplay() =>
            $"{this.Subject.DebugDisplay()} {(this.Negated ? "NOT BETWEEN" : "BETWEEN")} {this.Lower.DebugDisplay()} AND {this.Upper.DebugDisplay()}";

        internal override ExpressionNode? WrittenFor => this.Negated
            ? new OrExpression([new LessThanExpression(this.Subject, this.Lower), new GreaterThanExpression(this.Subject, this.Upper)])
            : new AndExpression([new GreaterThanOrEqualExpression(this.Subject, this.Lower), new LessThanOrEqualExpression(this.Subject, this.Upper)]);

        internal override void Describe(NodeShape shape) => shape.Local(this.Negated).Child(this.Subject).Child(this.Lower).Child(this.Upper);

        internal override void VisitOperandExpressions(Action<Expression> visitor)
        {
            visitor(this.Subject);
            visitor(this.Lower);
            visitor(this.Upper);
        }

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        {
            // Same order Run compares in, so the this.Lower bound's conflict is the
            // one reported (probe-confirmed: real names "greater than or equal
            // to" for a BETWEEN whose every operand conflicts).
            var valueType = this.Subject.GetSqlType(batch, resolveColumnType);
            RequireComparable(this.Subject, valueType, this.Lower, this.Lower.GetSqlType(batch, resolveColumnType), batch, "greater than or equal to");
            RequireComparable(this.Subject, valueType, this.Upper, this.Upper.GetSqlType(batch, resolveColumnType), batch, "less than or equal to");
        }

        internal override bool TryGetBetweenOperands([NotNullWhen(true)] out Expression? v, [NotNullWhen(true)] out Expression? lo, [NotNullWhen(true)] out Expression? hi)
        {
            // NOT BETWEEN is the non-contiguous complement (two open ranges), not
            // a single seekable range, so only the positive form exposes bounds.
            (v, lo, hi) = (this.Subject, this.Lower, this.Upper);
            return !this.Negated;
        }
    }

    /// <summary>
    /// <c>expr [NOT] IN (SELECT ...)</c>: equivalent to a chain of
    /// promote-and-equal comparisons against each row of the single-column
    /// inner SELECT, OR-combined (or AND-of-not for <c>NOT IN</c>). NULL
    /// semantics mirror the literal-list <see cref="InExpression"/> exactly:
    /// NULL LHS → UNKNOWN; non-NULL LHS with a match → true (NULLs in the
    /// list don't change the answer); non-NULL LHS with no match but at
    /// least one NULL row → UNKNOWN; non-NULL LHS, no match, no NULL row →
    /// false. A correlated inner re-executes per outer row, threading the
    /// caller's resolver; one that never reads the outer row runs once per
    /// statement (see <see cref="UncorrelatedSubqueryCache"/>) and every later
    /// row probes the materialized values — through a hash set when the two
    /// sides promote within one type family, which turns the membership test
    /// from a scan of the inner result into a single lookup.
    /// </summary>
    /// <remarks>
    /// <paramref name="nullsCompare"/>: under <c>ANSI_NULLS OFF</c> a NULL left
    /// side is found among the body's NULLs, and one of those leaves nothing
    /// UNKNOWN (probed 2026-12-30 against SQL Server 2025).
    /// </remarks>
    private sealed class InSubqueryExpression(Expression source, Selection inner, bool negated, bool nullsCompare, string operatorName = "equal to") : BooleanExpression
    {
        // What a statement files the failure of listing the body under.
        private readonly object failedListing = new();

        // The body's failure, which reading it for one row at a time may pass
        // by, for as many rows as real would not join.
        private sealed class FailedListing(SimulatedSqlException failure)
        {
            private const int RowsReadApart = 16;

            private int rows;

            public void CountRow()
            {
                if (++this.rows >= RowsReadApart)
                    throw failure;
            }
        }

        // Set where a filter asks for TRUE alone: what a NULL among the rows
        // leaves UNKNOWN rather than FALSE is then the same.
        private bool asksForTrueAlone;

        private protected override void SplitForFilter(List<BooleanExpression> sink, bool negated)
        {
            this.asksForTrueAlone |= !negated;
            base.SplitForFilter(sink, negated);
        }

        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) => probe.IsSeekColumn(source) && !inner.ForceSeekLeansOnIn;

        // NOT IN over no rows is TRUE whatever is tested.
        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) => !nullsCompare && negated == negate && nullWithColumn(source, null);

        public override bool? Run(RuntimeContext runtime)
        {
            var src = source.Run(runtime);

            PermissionEnforcement.CheckSubqueryReads(runtime.Batch, inner);

            // A NULL left side settles on the body's *emptiness* alone, not on
            // its values: `x IN (S)` is an OR of `x = s` over S, and an OR over
            // no elements is FALSE whatever x is, while one over a non-empty S
            // is UNKNOWN because every comparison against NULL is. Probed
            // against SQL Server 2025: `NULL IN (SELECT v FROM t WHERE 1 = 0)`
            // is FALSE (`NOT IN` TRUE) and the same over a non-empty body is
            // UNKNOWN — including per correlation key, so a NULL-keyed outer
            // row whose group is empty answers `NOT IN` TRUE.
            if (src.IsNull)
                return this.NullLeftSide(runtime);

            // Past the per-row threshold an equi-correlated body answers from
            // the per-key value groups its decorrelated plan built once. A NULL
            // outer key — or one no inner row carries — makes the body's result
            // empty for this row, which is a definite miss however many NULLs
            // other keys' groups hold.
            if (inner.SemiJoin is { ProjectsValue: true } shape
                && SemiJoinProbe.Open(runtime, inner) is { } index
                && index.TryProbeKey(runtime, shape, out var key, out var keyHasNull))
            {
                return keyHasNull || !index.TryGetGroup(key, out var group)
                    ? negated
                    : this.TestGroup(group, src);
            }

            if (inner.SemiJoin is null && inner.LookupByValue() is { } lookup && lookup.Contains(runtime, src, this, nullsMatter: negated || !this.asksForTrueAlone) is { } listed)
                return listed != negated;

            var memo = UncorrelatedSubqueryCache.Open(runtime, this, replaysByKey: !SemiJoinProbe.SeeksUntilBuilt(runtime, inner));
            if (memo.Result is { } cached)
                return this.Test((InnerColumnValues)cached, src);
            if (memo.Probe is not { } probe)
            {
                if (runtime.Batch.CurrentStatement.SubqueryResults!.TryGetValue(this.failedListing, out var failed))
                    ((FailedListing)failed).CountRow();
                return this.ScanPerRow(runtime, src);
            }

            InnerColumnValues values;
            try
            {
                values = new InnerColumnValues(inner.Execute(runtime.Batch, probe.Resolver), src.Type);
            }
            catch (SimulatedSqlException failure) when (failure.MayBeAskedAgain && !probe.Unanswered)
            {
                // Real reads the body for a row as far as the first value equal
                // to it, and so fails for one that comes to the row that does,
                // until so many rows ask that it joins the two, making the tests
                // of the body's own rows ahead of that (probed 2026-12-31
                // against SQL Server 2025).
                UncorrelatedSubqueryCache.RunPerRow(runtime.Batch, this);
                if (probe.ConsultedNothing || inner.LookupByValue()?.OwnFilterFails(runtime) != false)
                    runtime.Batch.CurrentStatement.SubqueryResults![this.failedListing] = new FailedListing(failure);
                return this.ScanPerRow(runtime, src);
            }
            memo.Remember(runtime, this, values, values.Values.Length, values.RowCount);
            return this.Test(values, src);
        }

        /// <summary>
        /// The answer for a NULL left side: <c>negated</c> (FALSE for
        /// <c>IN</c>, TRUE for <c>NOT IN</c>) when the body produced no row,
        /// UNKNOWN when it produced any. Routed through the same three sources
        /// of inner rows the value path uses — the decorrelated per-key index,
        /// the statement's materialized memo, and the per-row execution — so
        /// the transform and the memo answer identically here too.
        /// <para>
        /// Real needs the body's <em>shape</em> and not its values, so a
        /// projection that raises (<c>SELECT 1/0</c>) answers UNKNOWN — which
        /// <see cref="Selection.HasAnyRow"/> reproduces — while a raising
        /// <c>WHERE</c> raises, since emptiness can't be known without it.
        /// </para>
        /// </summary>
        private bool? NullLeftSide(RuntimeContext runtime)
        {
            // Decorrelated: a key no inner row carries — a NULL-component key
            // included — selects nothing, which is the empty case. A key that
            // found a group selected at least one row, NULL projection or not.
            if (inner.SemiJoin is { ProjectsValue: true } shape
                && SemiJoinProbe.Open(runtime, inner) is { } index
                && index.TryProbeKey(runtime, shape, out var key, out var keyHasNull))
            {
                return keyHasNull || !index.TryGetGroup(key, out var group) ? negated
                    : !nullsCompare ? null
                    : group.SawNull != negated;
            }

            // An emptiness probe leaves the memo alone: it doesn't read the
            // values a later non-NULL left side needs.
            var memo = UncorrelatedSubqueryCache.Open(runtime, this);
            if (nullsCompare)
                return this.HoldsNull(runtime, memo) != negated;
            if (memo.Result is { } cached)
                return IsEmpty((InnerColumnValues)cached) ? negated : null;
            return inner.HasAnyRow(runtime.Batch, memo.Probe is { } probe ? probe.Resolver : runtime.ResolveColumn) ? null : negated;
        }

        private bool HoldsNull(RuntimeContext runtime, SubqueryMemo memo)
        {
            if (memo.Result is { } cached)
                return ((InnerColumnValues)cached).SawNull;
            var resultSet = inner.Execute(runtime.Batch, memo.Probe is { } probe ? probe.Resolver : runtime.ResolveColumn);
            var columns = RowDecoder.ColumnsFor(resultSet.Schema);
            foreach (var rowBytes in resultSet.RowBytes)
            {
                if (RowDecoder.DecodeColumn(columns, rowBytes, 0).IsNull)
                    return true;
            }
            return false;
        }

        private static bool IsEmpty(InnerColumnValues values) => values.Values.Length == 0 && !values.SawNull;

        /// <summary>
        /// The per-outer-row execution a correlated inner takes: stream the
        /// inner result against this row's outer values, short-circuiting on
        /// the first match.
        /// </summary>
        private bool? ScanPerRow(RuntimeContext runtime, SqlValue src)
        {
            var sawNull = false;
            var resultSet = inner.Execute(runtime.Batch, runtime.ResolveColumn);
            var columns = RowDecoder.ColumnsFor(resultSet.Schema);
            foreach (var rowBytes in resultSet.RowBytes)
            {
                var rowValue = RowDecoder.DecodeColumn(columns, rowBytes, 0);
                if (rowValue.IsNull)
                {
                    sawNull = true;
                    continue;
                }
                if (CompareValuesPromoted(src, rowValue, operatorName, static (l, r) => l.Equals(r)) == true)
                    return !negated;
            }
            return this.Missed(sawNull);
        }

        /// <summary>
        /// Tests one LHS value against an already-materialized inner result:
        /// a hash lookup when the probe set covers this LHS type, otherwise the
        /// same promote-and-compare walk <see cref="ScanPerRow"/> runs.
        /// </summary>
        private bool? Test(InnerColumnValues values, SqlValue src)
        {
            if (values.Hashed is { } hashed && ReferenceEquals(values.HashedFor, src.Type))
            {
                // The scan reaches this through CompareValuesPromoted once per
                // value; the hashed path owes the same Msg 468 / 4191 gate.
                RequireResolvableCollation(src.Type, values.ColumnType, operatorName);
                return hashed.Contains(src.Type == values.Promoted ? src : src.CoerceTo(values.Promoted))
                    ? !negated
                    : this.Missed(values.SawNull);
            }

            foreach (var value in values.Values)
            {
                if (CompareValuesPromoted(src, value, operatorName, static (l, r) => l.Equals(r)) == true)
                    return !negated;
            }
            return this.Missed(values.SawNull);
        }

        // The most values of a key that are compared one by one.
        private const int MostWalked = 8;

        // The answer for a non-NULL left side no value is equal to.
        private bool? Missed(bool sawNull) => sawNull && !nullsCompare ? null : negated;

        /// <summary>
        /// Tests one LHS value against the inner rows the semi-join index holds
        /// under this row's correlation key — the same promote-and-compare walk
        /// <see cref="ScanPerRow"/> runs over the rows that key's correlated
        /// execution would have produced, including the NULL rule
        /// (<see cref="SemiJoinGroup.SawNull"/> is per key, so a NULL under some
        /// other key can't taint this one).
        /// </summary>
        private bool? TestGroup(SemiJoinGroup group, SqlValue src)
        {
            // One long enough, and asked again, is hashed as the values of an
            // uncorrelated body are.
            if (group.Values.Count > MostWalked && !group.Unhashable)
            {
                if (group.Asked && group.Probe is null)
                    group.Unhashable = (group.Probe = InnerColumnValues.ProbeOf(group.Values, src.Type)) is null;
                group.Asked = true;
                if (group.Probe is { } probe && probe.For == src.Type)
                {
                    RequireResolvableCollation(src.Type, group.Values[0].Type, operatorName);
                    return probe.Contains(src) ? !negated : this.Missed(group.SawNull);
                }
            }
            foreach (var value in group.Values)
            {
                if (CompareValuesPromoted(src, value, operatorName, static (l, r) => l.Equals(r)) == true)
                    return !negated;
            }
            return this.Missed(group.SawNull);
        }

        internal override string DebugDisplay() => $"{source.DebugDisplay()} {(negated ? "NOT IN" : "IN")} (...)";

        internal override void Describe(NodeShape shape) => shape.Local(negated).Child(source).Local(inner);

        internal override bool AsksASubquery => !negated;

        internal override bool LooksUpEachRow => inner.SemiJoin is null && inner.LookupByValue() is { IsLarge: true };

        internal override bool TryMaterializeProbeFamily(
            BatchContext batch,
            Func<MultiPartName, SqlValue> outerResolver,
            Func<Expression, SqlType?> subjectType,
            int cap,
            [NotNullWhen(true)] out List<(Expression Left, Expression Right)>? pairs)
        {
            pairs = null;
            if (negated || subjectType(source) is not { } type)
                return false;
            var ran = UncorrelatedSubqueryCache.HasRun(batch, this);
            if (ran == false || (ran is null && inner.SemiJoin is null && inner.LookupByValue()?.ListsMoreThan(cap) == true))
                return false;

            var runtime = new RuntimeContext(outerResolver, batch);
            var memo = UncorrelatedSubqueryCache.Open(runtime, this, replaysByKey: !SemiJoinProbe.SeeksUntilBuilt(runtime, inner));
            InnerColumnValues values;
            if (memo.Result is { } cached)
            {
                values = (InnerColumnValues)cached;
            }
            else if (memo.Probe is { } probe)
            {
                try
                {
                    values = new InnerColumnValues(inner.Execute(runtime.Batch, probe.Resolver), type);
                }
                catch (Exception ex) when (ex is SimulatedSqlException { MayBeAskedAgain: true } or NotSupportedException)
                {
                    // The body raises for this statement either way; let the
                    // per-row evaluation be what surfaces it, in row order.
                    return false;
                }

                memo.Remember(runtime, this, values, values.Values.Length, values.RowCount);
                // A body that read the enclosing row (or drew a per-call-varying
                // built-in) produced values good for one row only.
                if (!probe.CanReplay(runtime))
                    return false;
            }
            else
            {
                // Already known to need per-row execution.
                return false;
            }

            // A NULL here is among what the source may equal, which no key seeks.
            if (values.Values.Length > cap || (nullsCompare && values.SawNull))
                return false;

            // One of nothing matches no row, as a NULL does.
            if (values.Values.Length == 0)
            {
                pairs = [(source, Value.NonLiteral(SqlValue.Null(type)))];
                return true;
            }
            pairs = new List<(Expression Left, Expression Right)>(values.Values.Length);
            foreach (var value in values.Values)
                pairs.Add((source, Value.NonLiteral(value)));
            return true;
        }

        // Only the LHS source is a reachable Expression operand; the subquery
        // side is a Selection (handled by its own machinery).
        internal override void VisitOperandExpressions(Action<Expression> visitor) => visitor(source);

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
            RequireComparableToSubquery(source, source.GetSqlType(batch, resolveColumnType), inner, batch, operatorName);
    }

    /// <summary>
    /// The single-column rows of an <c>IN (SELECT …)</c> inner plan, decoded
    /// once and held for the statement's remaining outer rows. NULL rows fold
    /// into <see cref="SawNull"/> — they never match, and one of them is what
    /// turns a miss into UNKNOWN.
    /// </summary>
    private sealed class InnerColumnValues
    {
        /// <summary>Every non-NULL inner value, in the order the plan produced them, each once where <see cref="Hashed"/> tells them apart.</summary>
        internal readonly SqlValue[] Values;

        /// <summary>Whether any inner row was NULL.</summary>
        internal readonly bool SawNull;

        /// <summary>How many rows the plan gave.</summary>
        internal readonly int RowCount;

        /// <summary>The inner projection's declared type, which every entry in <see cref="Values"/> carries.</summary>
        internal readonly SqlType ColumnType;

        /// <summary>The type both sides compare under once <see cref="Hashed"/> applies.</summary>
        internal readonly SqlType Promoted;

        /// <summary>
        /// <see cref="Values"/> promoted to <see cref="Promoted"/> and hashed
        /// for O(1) membership, or <see langword="null"/> when the pair doesn't
        /// qualify (see <see cref="QualifiesForHashing"/>) — in which case the
        /// caller walks <see cref="Values"/> instead.
        /// </summary>
        internal readonly HashSet<SqlValue>? Hashed;

        /// <summary>The LHS type <see cref="Hashed"/> was built against; an LHS of any other type falls back to the walk.</summary>
        internal readonly SqlType? HashedFor;

        internal InnerColumnValues(SimulatedSqlResultSet resultSet, SqlType sourceType)
        {
            this.ColumnType = resultSet.Schema[0];
            var columns = RowDecoder.ColumnsFor(resultSet.Schema);
            var values = new List<SqlValue>();
            foreach (var rowBytes in resultSet.RowBytes)
            {
                var value = RowDecoder.DecodeColumn(columns, rowBytes, 0);
                if (value.IsNull)
                    this.SawNull = true;
                else
                    values.Add(value);
            }

            this.Values = [.. values];
            this.RowCount = values.Count;
            this.Promoted = this.ColumnType;
            if (this.Values.Length == 0 || !QualifiesForHashing(sourceType, this.ColumnType))
                return;

            this.Promoted = SqlType.PromoteToCompare(sourceType, this.ColumnType);
            var distinct = new List<SqlValue>();
            this.Hashed = BuildProbeSet(this.Values, this.Promoted, distinct);
            if (this.Hashed is null)
                return;
            this.HashedFor = sourceType;
            if (distinct.Count < this.Values.Length)
                this.Values = [.. distinct];
        }

        /// <summary>
        /// Whether the two sides can be hashed against each other: promotion has
        /// to stay inside one type family, so that coercing a value to the
        /// common type is a widening rather than the value-dependent conversion
        /// a cross-family pair (<c>int</c> against <c>varchar</c>) would run —
        /// which the row-order walk has to keep raising where it raises today.
        /// The <see cref="SqlTypeCategory.Other"/> family is excluded outright:
        /// <c>sql_variant</c> carries its own per-value type, and the binary
        /// types compare across declared lengths that their hash doesn't share.
        /// So is a pair no one type stands for (<see cref="ComparesExactly"/>).
        /// </summary>
        internal static bool QualifiesForHashing(SqlType source, SqlType column) =>
            source.Category == column.Category
                && source.Category != SqlTypeCategory.Other
                && !source.IsLob
                && !column.IsLob
                && !ComparesExactly(source, column);

        /// <summary>The non-NULL <paramref name="values"/> of one type hashed for a <paramref name="source"/> to be looked up in, or null where they are to be walked.</summary>
        internal static MembershipProbe? ProbeOf(List<SqlValue> values, SqlType source)
        {
            if (!QualifiesForHashing(source, values[0].Type))
                return null;
            var promoted = SqlType.PromoteToCompare(source, values[0].Type);
            return BuildProbeSet([.. values], promoted) is { } set ? new MembershipProbe(set, promoted, source) : null;
        }

        /// <summary>
        /// Hashes every value at <paramref name="promoted"/>, or gives up
        /// (returning <see langword="null"/>) if any value won't sit there —
        /// a value the promoted type can't hold has to raise where the
        /// row-order walk would raise it, not while a probe set is being built.
        /// <paramref name="distinct"/> takes the first of each value.
        /// </summary>
        internal static HashSet<SqlValue>? BuildProbeSet(SqlValue[] values, SqlType promoted, List<SqlValue>? distinct = null)
        {
            var set = new HashSet<SqlValue>(values.Length);
            foreach (var value in values)
            {
                SqlValue coerced;
                try
                {
                    coerced = value.Type == promoted ? value : value.CoerceTo(promoted);
                }
                catch (SimulatedSqlException)
                {
                    return null;
                }

                // Equality and hash both key on the type instance, so a
                // coercion that landed somewhere other than the promoted type
                // would probe against a set it can't match.
                if (coerced.Type != promoted)
                    return null;
                if (set.Add(coerced))
                    distinct?.Add(value);
            }
            return set;
        }
    }

    /// <summary>
    /// Quantified-subquery comparison: <c>lhs op {ANY|SOME|ALL} (SELECT col FROM ...)</c>.
    /// Probe-confirmed (2026-05-13) semantics:
    /// <list type="bullet">
    /// <item><c>ALL</c> over the empty subquery is vacuously <c>true</c>;
    /// <c>ANY</c> over the empty subquery is vacuously <c>false</c>. Both ignore
    /// LHS NULL when the inner is empty.</item>
    /// <item>Once at least one inner row exists, NULL on either side of any
    /// per-row comparison turns that row's result into UNKNOWN.</item>
    /// <item><c>ALL</c>: if any row's comparison is <c>false</c>, result is
    /// <c>false</c>; otherwise UNKNOWN if any was NULL-tainted, else <c>true</c>.</item>
    /// <item><c>ANY</c> / <c>SOME</c>: if any row's comparison is <c>true</c>,
    /// result is <c>true</c>; otherwise UNKNOWN if any was NULL-tainted, else
    /// <c>false</c>.</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// <paramref name="nullsCompare"/>: under <c>ANSI_NULLS OFF</c> an <c>=</c>
    /// or a <c>&lt;&gt;</c> compares two NULLs as equal and a NULL as unequal
    /// to any value, where an ordering operator doesn't (probed 2026-12-30
    /// against SQL Server 2025).
    /// </remarks>
    private sealed class QuantifiedComparisonExpression(Expression left, ComparisonOp op, QuantifiedKind kind, Selection inner, bool nullsCompare) : BooleanExpression
    {
        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) => probe.IsSeekColumn(left);

        public override bool? Run(RuntimeContext runtime)
        {
            var lhs = left.Run(runtime);
            var (operatorName, compare) = GetComparator(op);

            PermissionEnforcement.CheckSubqueryReads(runtime.Batch, inner);
            var memo = UncorrelatedSubqueryCache.Open(runtime, this, replaysByKey: true);
            if (memo.Result is { } cached)
                return this.Combine((SubqueryValues)cached, lhs, operatorName, compare);

            var resultSet = inner.Execute(runtime.Batch, memo.ResolverFor(runtime));
            var columns = RowDecoder.ColumnsFor(resultSet.Schema);
            var values = new List<SqlValue>();
            foreach (var rowBytes in resultSet.RowBytes)
                values.Add(RowDecoder.DecodeColumn(columns, rowBytes, 0));

            var materialized = new SubqueryValues([.. values]);
            memo.Remember(runtime, this, materialized, values.Count);
            return this.Combine(materialized, lhs, operatorName, compare);
        }

        /// <summary>
        /// Folds the per-row comparisons into the quantifier's answer. NULL
        /// inner values reach <see cref="CompareValuesPromoted"/> like any
        /// other, since it is their UNKNOWN result that taints the fold. An
        /// ordering operator over values of the left operand's own type reads
        /// the answer off their bounds instead (<see cref="CombineBounds"/>),
        /// and an equality operator over a result read again off its distinct
        /// values (<see cref="CombineMembership"/>), which the comparisons
        /// can't contradict.
        /// </summary>
        private bool? Combine(SubqueryValues subquery, SqlValue lhs, string operatorName, Func<SqlValue, SqlValue, bool> compare)
        {
            var values = subquery.Values;
            if (values.Length != 0 && op is not (ComparisonOp.Equal or ComparisonOp.NotEqual) && subquery.Type is { } type && lhs.Type == type)
                return this.CombineBounds(subquery, lhs);
            if (values.Length != 0 && op is ComparisonOp.Equal or ComparisonOp.NotEqual && subquery.ProbeFor(lhs.Type) is { } probe)
                return this.CombineMembership(subquery, probe, lhs, operatorName);

            var sawUnknown = false;
            var sawDefinitiveTrue = false;
            var sawDefinitiveFalse = false;

            foreach (var value in values)
            {
                var perRow = nullsCompare && op is ComparisonOp.Equal or ComparisonOp.NotEqual && (lhs.IsNull || value.IsNull)
                    ? (lhs.IsNull && value.IsNull) == (op == ComparisonOp.Equal)
                    : CompareValuesPromoted(lhs, value, operatorName, compare);
                if (perRow == true)
                    sawDefinitiveTrue = true;
                else if (perRow == false)
                    sawDefinitiveFalse = true;
                else
                    sawUnknown = true;
            }

            return values.Length == 0
                ? kind == QuantifiedKind.All
                : kind == QuantifiedKind.All
                    ? (sawDefinitiveFalse ? false : sawUnknown ? null : true)
                    : (sawDefinitiveTrue ? true : sawUnknown ? null : false);
        }

        /// <summary>
        /// <see cref="Combine"/>'s answer for an ordering operator over a
        /// non-empty set of values of <paramref name="lhs"/>'s own type, which
        /// compares each pair as it is: the operator holds for every non-NULL
        /// value when it holds for the extreme one and for some when it holds
        /// for the other extreme, and a NULL value — or a NULL left operand —
        /// leaves UNKNOWN what the non-NULL values don't settle. A group's rows
        /// each reading the values the keyed memo replays then cost one
        /// comparison or two rather than the group's size.
        /// </summary>
        private bool? CombineBounds(SubqueryValues subquery, SqlValue lhs)
        {
            if (lhs.IsNull || subquery.Least is not { } least || subquery.Greatest is not { } greatest)
                return null;
            var (forEvery, forSome) = op switch
            {
                ComparisonOp.Less => (lhs.CompareTo(least) < 0, lhs.CompareTo(greatest) < 0),
                ComparisonOp.LessOrEqual => (lhs.CompareTo(least) <= 0, lhs.CompareTo(greatest) <= 0),
                ComparisonOp.Greater => (lhs.CompareTo(greatest) > 0, lhs.CompareTo(least) > 0),
                _ => (lhs.CompareTo(greatest) >= 0, lhs.CompareTo(least) >= 0),
            };
            return kind == QuantifiedKind.All
                ? (!forEvery ? false : subquery.HasNull ? null : true)
                : (forSome ? true : subquery.HasNull ? null : false);
        }

        /// <summary>
        /// <see cref="Combine"/>'s answer for <c>=</c> or <c>&lt;&gt;</c> from
        /// the distinct non-NULL values: <c>ANY</c> holds when some value
        /// meets the operator, <c>ALL</c> fails when some value doesn't, and a
        /// NULL value — or a NULL left operand — leaves UNKNOWN what the rest
        /// don't settle. A group's rows each reading the values the keyed memo
        /// replays then cost a lookup rather than the group's size.
        /// </summary>
        private bool? CombineMembership(SubqueryValues subquery, MembershipProbe probe, SqlValue lhs, string operatorName)
        {
            // The comparisons the walk makes owe this gate, a NULL left operand
            // included.
            RequireResolvableCollation(lhs.Type, subquery.Type!, operatorName);
            if (lhs.IsNull && !nullsCompare)
                return null;
            var equalOne = lhs.IsNull ? subquery.HasNull : probe.Contains(lhs);
            var unequalOne = probe.Set.Count > (equalOne && !lhs.IsNull ? 1 : 0) || (nullsCompare && !lhs.IsNull && subquery.HasNull);
            var unknown = subquery.HasNull && !nullsCompare;
            return kind == QuantifiedKind.All
                ? ((op == ComparisonOp.Equal ? unequalOne : equalOne) ? false : unknown ? null : true)
                : ((op == ComparisonOp.Equal ? equalOne : unequalOne) ? true : unknown ? null : false);
        }

        /// <summary>
        /// The values a quantified comparison's subquery returned, with the
        /// bounds an ordering operator reads of them, settled once for each
        /// result: the keyed memo hands the same result back to every row
        /// reading the same values.
        /// </summary>
        private sealed class SubqueryValues
        {
            public readonly SqlValue[] Values;

            /// <summary>Whether a left operand has read these values, which a second read builds <see cref="probe"/> on.</summary>
            private bool read;

            private MembershipProbe? probe;

            /// <summary>Whether no probe serves these values: their type pair declined it, or a value wouldn't sit at the promoted type.</summary>
            private bool probeDeclined;

            /// <summary>
            /// The type every value has, for which <see cref="Least"/> and
            /// <see cref="Greatest"/> are set; null when the values differ, are
            /// <c>sql_variant</c> or large objects, or there are none.
            /// </summary>
            public readonly SqlType? Type;

            /// <summary>The least and greatest non-NULL value under <see cref="Type"/>'s order; null when every value is NULL.</summary>
            public readonly SqlValue? Least, Greatest;

            public readonly bool HasNull;

            public SubqueryValues(SqlValue[] values)
            {
                this.Values = values;
                if (values.Length == 0 || values[0].Type is SqlVariantSqlType || values[0].Type.IsLob)
                    return;
                var type = values[0].Type;
                foreach (var value in values)
                {
                    if (value.Type != type)
                        return;
                    if (value.IsNull)
                    {
                        this.HasNull = true;
                        continue;
                    }
                    if (this.Least is not { } least || value.CompareTo(least) < 0)
                        this.Least = value;
                    if (this.Greatest is not { } greatest || value.CompareTo(greatest) > 0)
                        this.Greatest = value;
                }
                this.Type = type;
            }

            /// <summary>
            /// The distinct non-NULL values hashed at the type they compare with
            /// a left operand of <paramref name="lhsType"/> in, as an <c>IN</c>
            /// subquery's probe set is (<see cref="InnerColumnValues"/>) — or
            /// null where the walk decides: on the first read, since a result
            /// read once is cheaper walked than hashed, for another left
            /// operand type than the one the probe was built for, and wherever
            /// the IN probe set declines.
            /// </summary>
            public MembershipProbe? ProbeFor(SqlType lhsType)
            {
                if (this.probe is { } built)
                    return built.For == lhsType ? built : null;
                if (!this.read)
                {
                    this.read = true;
                    return null;
                }
                if (this.probeDeclined || this.Type is null)
                    return null;
                var nonNull = new List<SqlValue>(this.Values.Length);
                foreach (var value in this.Values)
                {
                    if (!value.IsNull)
                        nonNull.Add(value);
                }
                this.probe = nonNull.Count == 0 ? null : InnerColumnValues.ProbeOf(nonNull, lhsType);
                this.probeDeclined = this.probe is null;
                return this.probe;
            }
        }

        internal override string DebugDisplay()
        {
            var opText = op switch
            {
                ComparisonOp.Equal => "=",
                ComparisonOp.NotEqual => "<>",
                ComparisonOp.Less => "<",
                ComparisonOp.LessOrEqual => "<=",
                ComparisonOp.Greater => ">",
                _ => ">=",
            };
            var kindText = kind == QuantifiedKind.All ? "ALL" : "ANY";
            return $"{left.DebugDisplay()} {opText} {kindText} (...)";
        }

        internal override void Describe(NodeShape shape) => shape.Local(op).Local(kind).Child(left).Local(inner);

        internal override void VisitOperandExpressions(Action<Expression> visitor) => visitor(left);

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
            RequireComparableToSubquery(left, left.GetSqlType(batch, resolveColumnType), inner, batch, GetComparator(op).OperatorName);

        private static (string OperatorName, Func<SqlValue, SqlValue, bool> Compare) GetComparator(ComparisonOp op) => op switch
        {
            ComparisonOp.Equal => ("equal to", static (l, r) => l.Equals(r)),
            ComparisonOp.NotEqual => ("not equal to", static (l, r) => !l.Equals(r)),
            ComparisonOp.Less => ("less than", static (l, r) => l.CompareTo(r) < 0),
            ComparisonOp.LessOrEqual => ("less than or equal to", static (l, r) => l.CompareTo(r) <= 0),
            ComparisonOp.Greater => ("greater than", static (l, r) => l.CompareTo(r) > 0),
            _ => ("greater than or equal to", static (l, r) => l.CompareTo(r) >= 0),
        };
    }

    /// <summary>
    /// What <c>NOT predicate</c> stands for, null where that is all it is:
    /// real's binder carries a NOT through a junction to the comparisons under
    /// it (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    private static BooleanExpression? Opposite(BooleanExpression predicate) => predicate switch
    {
        AndExpression { Operands: var operands } => new OrExpression(Array.ConvertAll(operands, static operand => Opposite(operand) ?? new NotExpression(operand))),
        BetweenExpression { Subject: var subject, Lower: var lower, Upper: var upper, Negated: var negated } => new BetweenExpression(subject, lower, upper, !negated),
        EqualityExpression { Left: var left, Right: var right } => new InequalityExpression(left, right),
        GreaterThanExpression { Left: var left, Right: var right } => new LessThanOrEqualExpression(left, right),
        GreaterThanOrEqualExpression { Left: var left, Right: var right } => new LessThanExpression(left, right),
        InequalityExpression { Left: var left, Right: var right } => new EqualityExpression(left, right),
        InExpression { Source: var source, Candidates: var candidates, Negated: var negated } => new InExpression(source, candidates, !negated, selfReferenced: false),
        LessThanExpression { Left: var left, Right: var right } => new GreaterThanOrEqualExpression(left, right),
        LessThanOrEqualExpression { Left: var left, Right: var right } => new GreaterThanExpression(left, right),
        LikeExpression { Left: var left, Right: var right, Escape: var escape, Negated: var negated } => new LikeExpression(left, right, escape, !negated),
        NotExpression { Inner: var inner } => inner,
        OrExpression { Operands: var operands } => new AndExpression(Array.ConvertAll(operands, static operand => Opposite(operand) ?? new NotExpression(operand))),
        _ => predicate.TryGetNullTest(out var subject, out var negated) ? new IsNullExpression(subject, !negated) : null,
    };

    /// <summary>
    /// Three-valued <c>NOT</c>: <c>NOT true = false</c>, <c>NOT false = true</c>,
    /// <c>NOT NULL = NULL</c>. The NULL pass-through is what makes
    /// <c>WHERE NOT (col = X)</c> exclude NULL rows in SQL Server (NULL
    /// becomes UNKNOWN; UNKNOWN excludes from WHERE).
    /// </summary>
    private sealed class NotExpression(BooleanExpression inner) : BooleanExpression
    {
        public readonly BooleanExpression Inner = inner;

        internal override bool ImpliedThroughEquality => false;

        internal override FoldRole ConstantFoldRole => FoldRole.Junction;

        internal override bool TryGetComplement([NotNullWhen(true)] out BooleanExpression? complement)
        {
            complement = this.Inner;
            return true;
        }

        private protected override void SplitForFilter(List<BooleanExpression> sink, bool negated) => this.Inner.SplitForFilter(sink, !negated);

        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) => this.Inner.OffersSeek(probe, !negated);

        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) => this.Inner.RejectsNull(nullWithColumn, !negate);

        internal override bool IsWrittenConstant => this.Inner.IsWrittenConstant;

        // Three-valued NOT swaps the two verdicts and leaves UNKNOWN alone, so
        // each side reads the other's off the operand.
        internal override bool IsNeverTrue => this.Inner.IsNeverFalse;

        internal override bool IsNeverFalse => this.Inner.IsNeverTrue;

        public override bool? Run(RuntimeContext runtime) => this.Inner.Run(runtime) switch
        {
            true => false,
            false => true,
            null => null,
        };

        internal override BooleanExpression SettleFoldedNullComparisons(ParserContext context) =>
            new NotExpression(this.Inner.SettleFoldedNullComparisons(context));

        internal override string DebugDisplay() => $"NOT {this.Inner.DebugDisplay()}";

        internal override ExpressionNode? WrittenFor => Opposite(this.Inner);

        internal override void Describe(NodeShape shape) => shape.Child(this.Inner);

        internal override bool ParallelSafe => this.Inner.ParallelSafe;

        internal override void VisitOperandExpressions(Action<Expression> visitor) => this.Inner.VisitOperandExpressions(visitor);

        // A fold under a NOT still took its operands out of the tree — real
        // reports nothing for the ungrouped `b` in
        // `HAVING NOT (1 = 0 AND b > 1)`.
        internal override void VisitSurvivingOperandExpressions(Action<Expression> visitor) =>
            this.Inner.VisitSurvivingOperandExpressions(visitor);

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => this.Inner.Bind(batch, resolveColumnType);
    }

    /// <summary>
    /// Common base for the binary-comparison subclasses (=, &lt;&gt;, &lt;,
    /// &gt;, &lt;=, &gt;=, LIKE). Holds the parsed left/right
    /// <see cref="Expression"/>s and the shared promote-and-compare helper;
    /// non-comparison <see cref="BooleanExpression"/>s (currently
    /// <see cref="AndExpression"/> and <see cref="LikeExpression"/>) bring
    /// their own field shapes.
    /// </summary>
    private abstract class CompareExpression : BooleanExpression
    {
        internal override FoldRole ConstantFoldRole => FoldRole.Comparison;

        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) =>
            nullWithColumn(this.Left, this.Right) || nullWithColumn(this.Right, this.Left);

        internal override bool ParallelSafe => this.OperandExpressionsParallelSafe;

        public readonly Expression Left, Right;
        private readonly StringCoercionMemo leftPromotion = new(), rightPromotion = new();
        private readonly TypePairMemo comparisonType = new();

        private protected CompareExpression(Expression left, Expression right)
        {
            this.Left = left;
            this.Right = right;
        }

        // Every comparison operator, `<>` included, seeks — a NOT over one
        // flips the operator and seeks the same.
        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) => probe.IsColumnAgainstValue(this.Left, this.Right);

        internal override void Describe(NodeShape shape) => shape.Child(this.Left).Child(this.Right);

        internal override void VisitConvertedPairs(Action<Expression, Expression> visitor) => visitor(this.Left, this.Right);

        /// <summary>
        /// Evaluates both sides, applies SQL Server type promotion to a common
        /// type, and invokes the comparator. NULL operands return <c>null</c>
        /// (the SQL UNKNOWN result of comparing with NULL) — callers decide
        /// what UNKNOWN means in their context. Cross-category type pairs
        /// surface as <see cref="NotSupportedException"/> via
        /// <see cref="SqlType.Promote"/>. LOB-typed operands (<c>text</c>,
        /// <c>ntext</c>, <c>image</c>) raise Msg 402 rather than being routed
        /// through promotion — SQL Server rejects them in any comparison /
        /// equality slot, and <see cref="OperatorName"/> is woven into the
        /// message.
        /// </summary>
        protected bool? ComparePromoted(RuntimeContext runtime, Func<SqlValue, SqlValue, bool> compare)
        {
            var left = this.Left.Run(runtime);
            var right = this.Right.Run(runtime);
            // Two of one integer type, which nothing below has a say in.
            if (ReferenceEquals(left.Type, right.Type) && left.Type.Category == SqlTypeCategory.Integer && !left.IsNull && !right.IsNull)
                return compare(left, right);
            return CompareValuesPromoted(
                left,
                right,
                this.OperatorName,
                compare,
                this.leftPromotion,
                this.rightPromotion,
                this.leftIsConstant ??= IsRuntimeConstant(this.Left),
                this.rightIsConstant ??= IsRuntimeConstant(this.Right),
                this.comparisonType,
                this.convertsBesideNull ??= ConvertsBesideNull(this.Left, this.Right, runtime.Batch));
        }

        private bool? leftIsConstant, rightIsConstant, convertsBesideNull;

        /// <summary>
        /// The name real SQL Server weaves into a Msg 402 / Msg 468 raised
        /// from this comparison ("equal to", "less than", "like", …). One
        /// declaration per subclass keeps the runtime comparator and the
        /// compile-time <see cref="Bind"/> naming the same operator.
        /// </summary>
        protected abstract string OperatorName { get; }

        internal override bool IsWrittenConstant => this.Left.IsWrittenConstant && this.Right.IsWrittenConstant;

        internal override BooleanExpression SettleFoldedNullComparisons(ParserContext context) =>
            ConstantFolding.FoldsToNull(this.Left, context) || ConstantFolding.FoldsToNull(this.Right, context)
                ? FoldToUnknown(this)
                : this;

        internal override void VisitOperandExpressions(Action<Expression> visitor)
        {
            visitor(this.Left);
            visitor(this.Right);
        }

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
            BindComparison(this.Left, this.Right, batch, resolveColumnType, this.OperatorName);

        // The space-free operator token this comparison renders into a filtered-
        // index definition (=, <>, >, >=, <, <=), or null for shapes with no
        // canonical filter rendering (LIKE) — those bail the whole render.
        protected virtual string? FilterOperator => null;

        internal override bool IsFilteredIndexShape => this.FilterOperator is not null && IsFilterColumn(this.Left) && IsFilterConstant(this.Right);

        internal override bool FilterComparesToNullLiteral => this.FilterOperator is not null && IsFilterColumn(this.Left) && IsNullLiteral(this.Right);

        internal override void VisitFilterComparisons(Action<MultiPartName, Expression> visitor)
        {
            if (this.FilterOperator is not null)
                VisitFilterComparison(this.Left, this.Right, visitor);
        }

        private protected override bool TryAppendFilterDefinition(StringBuilder sb, BatchContext batch)
        {
            if (this.FilterOperator is not { } op || !TryAppendFilterOperand(sb, this.Left, batch))
                return false;
            _ = sb.Append(op);
            return TryAppendFilterOperand(sb, this.Right, batch);
        }
    }

    /// <summary>
    /// Value-level promote-and-compare shared by <see cref="CompareExpression"/>
    /// (post-Run) and <see cref="InExpression"/> (which evaluates each
    /// list-element separately and short-circuits on the first match).
    /// Same NULL / LOB / promotion rules as the
    /// <see cref="CompareExpression.ComparePromoted"/> path. A caller whose
    /// operands may both reach a conversion (<see cref="ConvertsBesideNull"/>)
    /// says so through <paramref name="convertsBesideNull"/>.
    /// </summary>
    internal static bool? CompareValuesPromoted(
        SqlValue l,
        SqlValue r,
        string operatorName,
        Func<SqlValue, SqlValue, bool> compare,
        StringCoercionMemo? leftMemo = null,
        StringCoercionMemo? rightMemo = null,
        bool leftIsConstant = false,
        bool rightIsConstant = false,
        TypePairMemo? typeMemo = null,
        bool convertsBesideNull = false)
    {
        // Either operand sql_variant: real converts a base-typed side UP to
        // sql_variant (probe-confirmed as CONVERT_IMPLICIT(sql_variant, …) in
        // the plan) and compares by datatype-family rank then value within the
        // family — so a string variant is less than any exact-numeric value
        // and never equal to it, cross-family comparison is value-blind, and
        // no comparison error is possible (variant nvarchar 'abc' vs int 5 is
        // simply 'lt', never Msg 245). The SqlValue variant arms implement
        // the family rules; wrap the base side and apply the operator to the
        // pair.
        if (l.Type is SqlVariantSqlType || r.Type is SqlVariantSqlType)
        {
            if (l.IsNull || r.IsNull)
                return null;
            if (l.Type.IsLob || r.Type.IsLob)
                throw SqlType.PairError(TypePairOperation.Compare, l.Type, r.Type, operatorName) ?? SimulatedSqlException.IncompatibleDataTypesInOperator(l.Type, r.Type, operatorName);
            if (l.Type is not SqlVariantSqlType)
                l = SqlValue.FromVariant(l);
            if (r.Type is not SqlVariantSqlType)
                r = SqlValue.FromVariant(r);
            return compare(l, r);
        }

        // The non-comparable types refuse even a NULL operand, as the
        // compile-time check already did for every statically typed one.
        if ((l.Type.IsLob || r.Type.IsLob) && SqlType.PairError(TypePairOperation.Compare, l.Type, r.Type, operatorName) is { } lobError)
            throw lobError;

        // Cross-collation operand pair: pick the higher-coercibility side's
        // collation; same rank but different collation raises Msg 468. The
        // conflict is normally caught at parse by <see cref="Bind"/>; this
        // per-value repeat covers the operand pairs a static type can't
        // predict (a sql_variant, a value whose type the runtime narrowed).
        // It sits ahead of the NULL short-circuit so the two phases agree.
        RequireResolvableCollation(l.Type, r.Type, operatorName);

        if (l.IsNull || r.IsNull)
        {
            if (convertsBesideNull)
                ConvertBesideNull(l, r, leftIsConstant, rightIsConstant);
            return null;
        }

        if (l.Type == r.Type)
            return compare(l, r);

        // A written operand — a literal date, a parameter — is the same string
        // instance on every row, so the promotion coercion its side needs is one
        // call memoized rather than one parse per row; see
        // <see cref="StringCoercionMemo"/> for why identity is the right key and
        // why a missing memo just means the old behavior.
        if (typeMemo?.Find(l.Type, r.Type) is not { } common)
        {
            if (SqlType.PairError(TypePairOperation.Compare, l.Type, r.Type, operatorName) is { } error)
                throw error;
            if (ExactOrder(l, r) is { } order)
                return compare(SqlValue.FromInt32(order), SqlValue.FromInt32(0));
            common = ComparisonType(l.Type, r.Type, leftIsConstant, rightIsConstant);
            typeMemo?.Keep(l.Type, r.Type, common);
        }
        return compare(
            leftMemo is null ? l.CoerceTo(common) : leftMemo.Coerce(l, common),
            rightMemo is null ? r.CoerceTo(common) : rightMemo.Coerce(r, common));
    }

    /// <summary>
    /// Whether a NULL <paramref name="left"/> or <paramref name="right"/> takes
    /// is one the rows or a variable supply. One known as the plan compiles
    /// settles the comparison there, and nothing is converted: the keyword, a
    /// constant that folds to NULL, a derived table's column of nothing else, a
    /// subquery selecting one (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static bool ConvertsBesideNull(Expression left, Expression right, BatchContext batch)
    {
        return !IsKnownNull(left) && !IsKnownNull(right);

        bool IsKnownNull(Expression operand) =>
            Expression.IsUntypedNullLiteral(operand)
            || (operand is ScalarSubqueryExpression { Inner.ColumnIsUntypedNull: [true, ..] })
            || (ConstantFolding.TryFold(operand, batch, out var value) && value.IsNull);
    }

    /// <summary>
    /// Real converts both operands before it looks at either, so a string its
    /// partner's type can't read raises beside a NULL (probed 2026-12-30
    /// against SQL Server 2025: <c>i = s</c> over <c>(NULL, 'abc')</c> is Msg
    /// 245).
    /// </summary>
    private static void ConvertBesideNull(SqlValue l, SqlValue r, bool leftIsConstant, bool rightIsConstant)
    {
        var value = l.IsNull ? r : l;
        if (value.IsNull || SqlType.IsStringCategory(l.Type) == SqlType.IsStringCategory(r.Type)
            || !SqlType.IsStringCategory(value.Type) || SqlType.PairError(TypePairOperation.Compare, l.Type, r.Type, "") is not null)
        {
            return;
        }
        _ = value.CoerceTo(ComparisonType(l.Type, r.Type, leftIsConstant, rightIsConstant));
    }

    /// <summary>
    /// The operands' order where no one type holds both of what they are
    /// compared by (<see cref="ComparesExactly"/>), or null for any other pair.
    /// </summary>
    private static int? ExactOrder(SqlValue l, SqlValue r) =>
        ComparesAtExactDateTime(l.Type, r.Type) ? ThirdTicks(l).CompareTo(ThirdTicks(r))
        : SqlType.OutgrowDecimal(l.Type, r.Type) ? SqlType.ToOwnDecimal(l).CompareTo(SqlType.ToOwnDecimal(r))
        : null;

    /// <summary>
    /// Whether a comparison of the two types reads each operand at its own exact
    /// value, there being no type to convert both to: a <c>datetime</c> beside a
    /// <c>datetime2</c> or <c>datetimeoffset</c>
    /// (<see cref="ComparesAtExactDateTime"/>), and two exact numbers with more
    /// digits between them than a decimal holds, which real compares by value
    /// however many that takes (probed 2026-12-26 against SQL Server 2025). A
    /// key both sides are coerced to can't stand for such a pair.
    /// </summary>
    internal static bool ComparesExactly(SqlType left, SqlType right) => ComparesAtExactDateTime(left, right) || SqlType.OutgrowDecimal(left, right);

    /// <summary>
    /// Whether a comparison of the two types reads the <c>datetime</c> side at
    /// its exact 1/300-second value rather than at the 100-nanosecond one it
    /// converts to, so <c>.003</c> is above
    /// <c>datetime2</c> <c>.0033333</c> and equal to nothing it can name
    /// (probed 2026-10-02 against SQL Server 2025). A key both sides are coerced to can't hold that
    /// value, so a hashed match or a seek bound declines the pair: a hash
    /// would pair <c>.003</c> with <c>.0033333</c>, and a strict bound would
    /// lose the row its value rounds onto.
    /// </summary>
    internal static bool ComparesAtExactDateTime(SqlType left, SqlType right) =>
        (left, right) is (DateTimeSqlType, DateTime2SqlType or DateTimeOffsetSqlType) or (DateTime2SqlType or DateTimeOffsetSqlType, DateTimeSqlType);

    /// <summary>The instant <paramref name="value"/> holds, exactly, in thirds of a tick since 0001-01-01: a <c>datetimeoffset</c>'s at UTC.</summary>
    internal static Int128 ThirdTicks(SqlValue value) => value.Type switch
    {
        DateTimeSqlType => ((Int128)value.AsDateTime.Date.Ticks * 3) + (DateTimeSqlType.UnitsFromTicks(value.AsDateTime.TimeOfDay.Ticks) * 100_000),
        DateTimeOffsetSqlType => (Int128)value.AsDateTimeOffset.UtcTicks * 3,
        _ => (Int128)value.AsDateTime2.Ticks * 3,
    };

    /// <summary>
    /// The type two differently-typed operands compare in:
    /// <see cref="SqlType.PromoteToCompare"/>'s, save that a string or a binary beside a <em>constant</em>
    /// <c>tinyint</c> or <c>smallint</c> — a literal, a variable, anything
    /// reading no column — compares as <c>int</c>: `'300' = CAST(1 AS
    /// tinyint)` is false and `0xFF00 > CAST(-3 AS smallint)` reads the binary
    /// as 65280, while `'300' > ti` over a tinyint column overflows as
    /// unification does (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    internal static SqlType ComparisonType(SqlType left, SqlType right, bool leftIsConstant = false, bool rightIsConstant = false)
    {
        var common = SqlType.PromoteToCompare(left, right);
        return (common == SqlType.TinyInt || common == SqlType.SmallInt)
            && ((WidensSmallInteger(left) && rightIsConstant) || (WidensSmallInteger(right) && leftIsConstant))
            ? SqlType.Int32
            : common;
    }

    /// <summary>
    /// <see cref="ComparisonType"/> of a column of <paramref name="column"/> and
    /// what <paramref name="value"/> evaluated to, for a seek of the column.
    /// </summary>
    internal static SqlType ComparisonTypeOfSeek(SqlType column, SqlType valueType, Expression value) =>
        ComparisonType(column, valueType, rightIsConstant: valueType.Category == SqlTypeCategory.Integer && WidensSmallInteger(column) && IsRuntimeConstant(value));

    /// <summary>
    /// Whether <paramref name="expression"/> reads no column — a literal, a
    /// variable or a function of them — which is what a comparison's
    /// small-integer widening asks of the integer side.
    /// </summary>
    private static bool IsRuntimeConstant(Expression expression)
    {
        // A literal has no children to walk.
        if (expression is Value)
            return true;
        // A column reference reads a row with nothing to walk.
        if (expression is Reference)
            return false;
        var constant = true;
        expression.Walk(ref constant, static (node, _, ref constant) =>
        {
            if (node is Reference or ScalarSubqueryExpression)
                constant = false;
            return constant;
        });
        return constant;
    }

    private static bool WidensSmallInteger(SqlType type) =>
        type.PairClass is TypePairClass.AnsiString or TypePairClass.UnicodeString or TypePairClass.Binary;

    /// <summary><c>left = right</c>, for an expression that stands for it.</summary>
    internal static BooleanExpression Equal(Expression left, Expression right) => new EqualityExpression(left, right);

    private sealed class EqualityExpression(Expression left, Expression right) : CompareExpression(left, right)
    {
        public override bool? Run(RuntimeContext runtime) =>
            ComparePromoted(runtime, static (l, r) => l.Equals(r));

        internal override string DebugDisplay() => $"{this.Left.DebugDisplay()} = {this.Right.DebugDisplay()}";

        protected override string OperatorName => "equal to";

        protected override string? FilterOperator => "=";

        internal override bool IsPlainEquality => true;

        internal override bool TryGetEqualityOperands([NotNullWhen(true)] out Expression? l, [NotNullWhen(true)] out Expression? r)
        {
            l = this.Left;
            r = this.Right;
            return true;
        }
    }

    /// <summary>
    /// <c>=</c> / <c>&lt;&gt;</c> under <c>SET ANSI_NULLS OFF</c>, where it is
    /// two-valued (see <see cref="ComparesNullTolerantly"/>): two NULLs are
    /// equal and a NULL is unequal to any value, so the answer is never
    /// UNKNOWN. It offers equality operands against a constant alone, which
    /// keeps it off the seek and hash paths that would skip the NULL row it can
    /// match.
    /// </summary>
    private sealed class NullTolerantEqualityExpression(Expression left, Expression right, bool negated) : CompareExpression(left, right)
    {
        internal override bool RejectsNull(Func<Expression, Expression?, bool> nullWithColumn, bool negate) => false;

        public override bool? Run(RuntimeContext runtime)
        {
            var l = this.Left.Run(runtime);
            var r = this.Right.Run(runtime);
            return EqualTreatingNullAsValue(l, r, this.OperatorName) != negated;
        }

        internal override bool TryGetEqualityOperands([NotNullWhen(true)] out Expression? l, [NotNullWhen(true)] out Expression? r)
        {
            (l, r) = (this.Left, this.Right);
            return !negated && (l is Value { Constant.IsNull: false } || r is Value { Constant.IsNull: false });
        }

        internal override BooleanExpression SettleFoldedNullComparisons(ParserContext context) => this;

        internal override void Describe(NodeShape shape) => shape.Local(negated).Child(this.Left).Child(this.Right);

        internal override string DebugDisplay() => $"{this.Left.DebugDisplay()} {(negated ? "<>" : "=")} {this.Right.DebugDisplay()}";

        protected override string OperatorName => negated ? "not equal to" : "equal to";
    }

    private sealed class InequalityExpression(Expression left, Expression right) : CompareExpression(left, right)
    {
        internal override bool ImpliedThroughEquality => false;

        /// <summary>The two sides, for <see cref="TryRebindOperands"/>.</summary>
        internal (Expression Left, Expression Right) Operands => (this.Left, this.Right);

        internal override bool TryGetComplement([NotNullWhen(true)] out BooleanExpression? complement)
        {
            complement = new EqualityExpression(this.Left, this.Right);
            return true;
        }

        public override bool? Run(RuntimeContext runtime) =>
            ComparePromoted(runtime, static (l, r) => !l.Equals(r));

        internal override string DebugDisplay() => $"{this.Left.DebugDisplay()} <> {this.Right.DebugDisplay()}";

        protected override string OperatorName => "not equal to";

        protected override string? FilterOperator => "<>";
    }

    private sealed class GreaterThanExpression(Expression left, Expression right) : CompareExpression(left, right)
    {
        public override bool? Run(RuntimeContext runtime) =>
            ComparePromoted(runtime, static (l, r) => l.CompareTo(r) > 0);

        internal override string DebugDisplay() => $"{this.Left.DebugDisplay()} > {this.Right.DebugDisplay()}";

        protected override string OperatorName => "greater than";

        protected override string? FilterOperator => ">";

        internal override bool TryGetRangeOperands([NotNullWhen(true)] out Expression? l, out RangeComparison op, [NotNullWhen(true)] out Expression? r)
        {
            (l, op, r) = (this.Left, RangeComparison.Greater, this.Right);
            return true;
        }
    }

    private sealed class GreaterThanOrEqualExpression(Expression left, Expression right) : CompareExpression(left, right)
    {
        public override bool? Run(RuntimeContext runtime) =>
            ComparePromoted(runtime, static (l, r) => l.CompareTo(r) >= 0);

        internal override string DebugDisplay() => $"{this.Left.DebugDisplay()} >= {this.Right.DebugDisplay()}";

        protected override string OperatorName => "greater than or equal to";

        protected override string? FilterOperator => ">=";

        internal override bool TryGetRangeOperands([NotNullWhen(true)] out Expression? l, out RangeComparison op, [NotNullWhen(true)] out Expression? r)
        {
            (l, op, r) = (this.Left, RangeComparison.GreaterOrEqual, this.Right);
            return true;
        }
    }

    private sealed class LessThanExpression(Expression left, Expression right) : CompareExpression(left, right)
    {
        public override bool? Run(RuntimeContext runtime) =>
            ComparePromoted(runtime, static (l, r) => l.CompareTo(r) < 0);

        internal override string DebugDisplay() => $"{this.Left.DebugDisplay()} < {this.Right.DebugDisplay()}";

        protected override string OperatorName => "less than";

        protected override string? FilterOperator => "<";

        internal override bool TryGetRangeOperands([NotNullWhen(true)] out Expression? l, out RangeComparison op, [NotNullWhen(true)] out Expression? r)
        {
            (l, op, r) = (this.Left, RangeComparison.Less, this.Right);
            return true;
        }
    }

    private sealed class LessThanOrEqualExpression(Expression left, Expression right) : CompareExpression(left, right)
    {
        public override bool? Run(RuntimeContext runtime) =>
            ComparePromoted(runtime, static (l, r) => l.CompareTo(r) <= 0);

        internal override string DebugDisplay() => $"{this.Left.DebugDisplay()} <= {this.Right.DebugDisplay()}";

        protected override string OperatorName => "less than or equal to";

        protected override string? FilterOperator => "<=";

        internal override bool TryGetRangeOperands([NotNullWhen(true)] out Expression? l, out RangeComparison op, [NotNullWhen(true)] out Expression? r)
        {
            (l, op, r) = (this.Left, RangeComparison.LessOrEqual, this.Right);
            return true;
        }
    }

    /// <summary>
    /// SQL Server <c>LIKE</c> / <c>NOT LIKE</c> with optional <c>ESCAPE</c>
    /// clause. Pattern compilation and matching flow through
    /// <see cref="LikeMatcher"/> (shared with <c>PATINDEX</c>), behind this
    /// node's own <see cref="LikeMatcher.Cache"/> so a per-row predicate
    /// compiles its pattern once rather than once per row. The match reads the
    /// resolved collation's full comparison semantics — case, accent, kana and
    /// width — and the trailing-space rule the operand types decide; wildcards
    /// inside <c>[...]</c> classes are taken literally, and <c>[]</c> and an
    /// unterminated <c>[</c> never match, mirroring SQL Server's silent
    /// failure.
    /// </summary>
    private sealed class LikeExpression(Expression left, Expression right, Expression? escape, bool negated) : CompareExpression(left, right)
    {
        // Its operands become strings, which any value does.
        internal override void VisitConvertedPairs(Action<Expression, Expression> visitor)
        {
        }

        internal override FoldRole ConstantFoldRole => FoldRole.None;

        private readonly LikeMatcher.Cache patterns = new(forPatIndex: false);
        public readonly Expression? Escape = escape;
        public readonly bool Negated = negated;

        // A pattern seeks on its literal prefix, so one that leads with `%` or
        // `_` has none to seek on; a pattern read from a variable or column is
        // settled at run time, which real's plan leaves to a dynamic seek.
        private protected override bool SeeksOn(Selection.ForceSeekProbe probe, bool negated) =>
            probe.IsSeekColumn(this.Left) && probe.ReadsAsString(this.Left) && probe.IsValueSide(this.Right) && !probe.ConvertsColumn(this.Left, this.Right)
            && (this.Right is not Value { Constant: { IsNull: false, Type.Category: SqlTypeCategory.String } pattern }
                || pattern.AsString is not ['%' or '_', ..]);

        internal override bool TryGetLikeOperands([NotNullWhen(true)] out Expression? subject, [NotNullWhen(true)] out Expression? pattern, out Expression? escape, out bool negated)
        {
            subject = this.Left;
            pattern = this.Right;
            escape = this.Escape;
            negated = this.Negated;
            return true;
        }

        public override bool? Run(RuntimeContext runtime)
        {
            var l = this.Left.Run(runtime);
            var r = this.Right.Run(runtime);
            if (l.IsNull || r.IsNull)
                return null;

            // An image against a binary value matches its bytes whole, wildcards
            // and all (probed 2026-10-19 against SQL Server 2025: 0x61 matches
            // 0x61 alone, 0x6125 — 'a%' — matches neither 0x61 nor 0x6162).
            if (l.Type is ImageSqlType || r.Type is ImageSqlType)
                return l.AsBytes.AsSpan().SequenceEqual(r.AsBytes) ^ this.Negated;

            // A non-string operand is implicitly converted to varchar, matching
            // real SQL Server (probe-confirmed: int / decimal / float / date /
            // datetime / uniqueidentifier / bit all LIKE-match their default
            // string form — `[pub_date] LIKE '2024%'` is what an ORM emits).
            // CoerceTo raises the appropriate conversion error for a type with
            // no varchar representation.
            if (l.Type.Category != SqlTypeCategory.String)
                l = l.CoerceTo(SqlType.Varchar);
            if (r.Type.Category != SqlTypeCategory.String)
                r = r.CoerceTo(SqlType.Varchar);

            char? escapeChar = null;
            if (this.Escape is not null)
            {
                // A NULL escape escapes nothing, and any other type converts
                // to varchar(1) with that conversion's own overflow errors
                // (probed 2026-09-25 against SQL Server 2025: ESCAPE 1 is '1',
                // ESCAPE 1.5 is Msg 8115).
                var e = this.Escape.Run(runtime);
                if (!e.IsNull)
                {
                    if (e.Type.Category != SqlTypeCategory.String)
                        e = Expressions.Cast.ApplyCoercion(e, VarcharSqlType.Get(1, runtime.Batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault), targetMaxLength: 1);
                    var s = e.AsString;
                    if (s.Length != 1)
                        throw SimulatedSqlException.InvalidEscapeCharacter(s);
                    escapeChar = s[0];
                }
            }

            // Resolve the effective collation from each operand's runtime
            // type (column refs carry Implicit-rank collation; COLLATE
            // postfix yields Explicit). Same-rank conflict raises Msg 468
            // (probe-confirmed verbatim wording, "like" as the operator
            // name); higher rank wins otherwise.
            UnresolvedCollation.Require(l.Type, r.Type, this.OperatorName);
            var resolved = Collation.Resolve(l.Type, r.Type)
                ?? throw SimulatedSqlException.CollationConflict(
                    r.Type.Collation!.Name,
                    l.Type.Collation!.Name,
                    this.OperatorName);

            // Trailing-space slack is the non-Unicode family's alone: real
            // accepts a varchar subject's leftover U+0020 and refuses an
            // nvarchar one's, and a single nvarchar operand decides it for the
            // pair (probe-confirmed both ways, and through a char / nchar
            // column's own ANSI padding).
            var slack = !SqlType.IsNationalStringCategory(l.Type) && !SqlType.IsNationalStringCategory(r.Type);
            // It decides whether the text is compared as Unicode as well.
            var collation = slack ? resolved.Collation : resolved.Collation.ForUnicodeStorage();
            var matched = this.patterns.Get(Expressions.StringScalars.TextUnder(r, collation), escapeChar, collation)
                .IsMatch(Expressions.StringScalars.TextUnder(l, collation), slack);
            return matched ^ this.Negated;
        }

        /// <summary>
        /// <c>LIKE</c> takes the legacy <c>text</c> / <c>ntext</c> / <c>image</c>
        /// trio — that exemption is written into Msg 306's own wording — but
        /// refuses <c>xml</c> and the spatial pair in either slot, reporting the
        /// ordinary argument-type <b>Msg 8116</b> against argument 1 (the
        /// subject), 2 (the pattern) or 3 (the escape). A <c>sql_variant</c> is
        /// refused the same way (probed 2026-09-25 against SQL Server 2025).
        /// Real binds it while compiling, so it runs here rather than per
        /// value, and an <c>ESCAPE</c> clause doesn't change which argument is
        /// named.
        /// </summary>
        private static void RejectUncomparableLikeArgument(SqlType type, int argumentIndex)
        {
            if ((type.IsLob && !type.IsLegacyLob) || type is SqlVariantSqlType)
                throw SimulatedSqlException.InvalidArgumentDataType(type.SqlServerName, argumentIndex, "like");
            // A vector is refused at state 6 (probed 2026-09-26 against SQL
            // Server 2025).
            Expressions.VectorArguments.RejectVector(type, "like", argumentIndex, 6);
        }

        internal override string DebugDisplay() => this.Escape is null
            ? $"{this.Left.DebugDisplay()} {(this.Negated ? "NOT LIKE" : "LIKE")} {this.Right.DebugDisplay()}"
            : $"{this.Left.DebugDisplay()} {(this.Negated ? "NOT LIKE" : "LIKE")} {this.Right.DebugDisplay()} ESCAPE {this.Escape.DebugDisplay()}";

        internal override void Describe(NodeShape shape) => shape.Local(this.Negated).Child(this.Left).Child(this.Right).Child(this.Escape);

        protected override string OperatorName => "like";

        internal override void VisitOperandExpressions(Action<Expression> visitor)
        {
            visitor(this.Left);
            visitor(this.Right);
            if (this.Escape is not null)
                visitor(this.Escape);
        }

        internal override void Bind(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
        {
            // LIKE matches strings rather than comparing the two types, so the
            // comparison grid doesn't apply — `textcol LIKE 'a%'` is legal
            // where `textcol = 'a'` is not; only the collations must resolve.
            var leftType = this.Left.GetSqlType(batch, resolveColumnType);
            var rightType = this.Right.GetSqlType(batch, resolveColumnType);
            if (UndeclaredParameterDeduction.NoteLike(this.Left, leftType, this.Right, rightType))
                return;
            if (leftType is EncryptedSqlType || rightType is EncryptedSqlType)
                throw SimulatedSqlException.IncompatibleDataTypesInOperator(SqlType.OperandName(leftType, this.Left), SqlType.OperandName(rightType, this.Right), "like");
            RejectUncomparableLikeArgument(leftType, 1);
            RejectUncomparableLikeArgument(rightType, 2);
            // An image matched against a string, either way round, refuses the
            // pattern's type (probed 2026-10-19 against SQL Server 2025:
            // `im LIKE 'a%'` names varchar, `'a' LIKE im` image), where a
            // binary pattern or a varbinary subject is matched.
            if ((leftType is ImageSqlType && SqlType.IsStringCategory(rightType)) || (rightType is ImageSqlType && SqlType.IsStringCategory(leftType)))
                throw SimulatedSqlException.InvalidArgumentDataType(rightType.SqlServerName, 2, "like");
            RequireResolvableCollation(leftType, rightType, "like");
            if (this.Escape is not null)
                RejectUncomparableLikeArgument(this.Escape.GetSqlType(batch, resolveColumnType), 3);
        }
    }
}
