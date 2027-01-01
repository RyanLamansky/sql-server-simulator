using System.Diagnostics;
using System.Runtime.CompilerServices;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Contains the logic described by a SQL command and computes its results.
/// </summary>
[DebuggerDisplay("{DebugDisplay(),nq}")]
internal abstract class Expression : ExpressionNode
{
    /// <summary>
    /// The type of a metadata-name scalar's result — <c>SCHEMA_NAME</c>,
    /// <c>OBJECT_NAME</c>, <c>DB_NAME</c>, <c>USER_NAME</c>, <c>TYPE_NAME</c>
    /// and the rest: <c>nvarchar(128)</c> in the database's collation at
    /// coercible-default, never <c>sysname</c> (probed 2026-09-25 against
    /// SQL Server 2025 through <c>SELECT … INTO</c>), so it yields to a
    /// catalog column's collation instead of conflicting with it.
    /// </summary>
    internal static NVarcharSqlType MetadataNameType(BatchContext batch) =>
        NVarcharSqlType.Get(128, batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault);

    private protected Expression()
    {
    }

    /// <summary>
    /// A name or alias associated with an expression.
    /// Anonymous expressions return <see cref="string.Empty"/>.
    /// </summary>
    public virtual string Name => string.Empty;

    /// <summary>
    /// Parses a call's whole argument list, entered on the token after its
    /// <c>(</c> and left on the closing <c>)</c>, an empty list giving no
    /// arguments. Every argument parses before the caller checks their count or
    /// their kinds, so a stray token in the list is Msg 102 at it ahead of a
    /// Msg 174 or 8172, as real's grammar reads the list before its actions
    /// judge it (probed 2026-10-21 against SQL Server 2025: <c>PI(1 2)</c> and
    /// <c>x.value('.' 'int')</c> are near the second token).
    /// </summary>
    internal static List<Expression> ParseArgumentList(ParserContext context)
    {
        List<Expression> arguments = [];
        if (context.Token is Operator { Character: ')' })
            return arguments;
        while (true)
        {
            arguments.Add(Parse(context));
            if (context.Token is not Operator { Character: ',' })
                break;
            context.MoveNextRequired();
        }
        return context.Token is Operator { Character: ')' } ? arguments : throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>
    /// Converts the tokens from a command into a single expression. Follows
    /// the lookahead contract documented on <see cref="ParserContext"/>: on
    /// return, <see cref="ParserContext.Token"/> is the first token not
    /// consumed by the parsed expression.
    /// </summary>
    /// <param name="context">Manages the overall parsing state.</param>
    /// <returns>The parsed expression.</returns>
    /// <exception cref="SimulatedSqlException">A variety of messages are possible for various problems with the command.</exception>
    /// <exception cref="NotSupportedException">A condition was encountered that may be valid but can't currently be parsed.</exception>
    public static Expression Parse(ParserContext context)
    {
        // Stack-probe guard: a .NET stack overflow is uncatchable and
        // process-fatal — unacceptable for an in-process library fed a
        // pathological query. Real SQL Server's Msg 8631 is likewise a
        // genuine stack probe (threshold varies with its thread stack), so
        // deferring to the runtime's own remaining-stack check is the
        // faithful shape. Every recursive parse path (nested parens, function
        // arguments, subquery projections, unary-operator stacks) passes
        // through here at least once per nesting level, so this single site
        // bounds them all. Left-associative binary-operator chains, by
        // contrast, parse iteratively (see ParseBinaryContinuation) so a flat
        // `a + b + c + …` chain of arbitrary length no longer recurses per
        // term — matching real SQL Server's tolerance of thousands of terms.
        EnsureParseStack();
        var primary = ParsePrimary(context);
        var parsed = ParseBinaryContinuation(primary, minTightness: 1, context);
        // Argument bookkeeping for the enclosing constant-folded call, if any:
        // every argument of such a call is parsed through this entry point, so
        // one AND per return decides whether the call folds.
        if (context.FoldableArguments && !parsed.IsWrittenConstant)
            context.FoldableArguments = false;
        return parsed;
    }

    /// <summary>
    /// Converts the runtime's remaining-stack check into Msg 8631, isolated in
    /// its own non-inlined frame so the <c>try/catch</c> doesn't inflate the
    /// hot recursive <see cref="Parse"/> frame (deep function / paren nesting
    /// is stack-bound, so every byte on the recursive frame lowers the depth
    /// the simulator tolerates before this guard fires).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void EnsureParseStack()
    {
        try
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
        }
        catch (InsufficientExecutionStackException)
        {
            throw SimulatedSqlException.ServerStackLimitReached();
        }
    }

    /// <summary>
    /// The binding tightness of a left-associative binary operator: <c>* / %</c>
    /// bind tighter (2) than <c>+ - &amp; | ^</c> and the <c>&lt;&lt;</c> /
    /// <c>&gt;&gt;</c> shifts (1); every other token is a non-operator
    /// terminator (0). This is SQL Server's arithmetic/bitwise operator
    /// precedence (multiplicative above additive; shifts share the additive
    /// level, probe-confirmed <c>2 * 3 &lt;&lt; 1</c> = 12, <c>4 | 1 &lt;&lt; 2</c>
    /// = 20 — a flat left-associative <c>+ - &amp; | ^ &lt;&lt; &gt;&gt;</c>
    /// level), the sole distinction the precedence-climbing loop needs. Takes
    /// the context (not the bare token) so <c>&lt;&lt;</c> / <c>&gt;&gt;</c> —
    /// tokenized as two adjacent <c>&lt;</c> / <c>&gt;</c> operators — resolve
    /// via a doubled-adjacent peek, leaving a lone <c>&lt;</c> / <c>&gt;</c>
    /// (comparison) as a terminator for the boolean layer.
    /// </summary>
    private static int BinaryTightness(ParserContext context) => context.Token switch
    {
        Operator { Character: '*' or '/' or '%' } => 2,
        Operator { Character: '+' or '-' or '&' or '|' or '^' } => 1,
        Operator { Character: '<' or '>' } when IsAdjacentDoubledOperator(context) => 1,
        _ => 0,
    };

    /// <summary>
    /// True when the current <c>&lt;</c> / <c>&gt;</c> operator token is
    /// immediately followed by an adjacent identical operator — the
    /// two-character <c>&lt;&lt;</c> / <c>&gt;&gt;</c> shift form. Peeks the
    /// next token and restores, leaving the cursor on the first operator
    /// (mirrors the <c>||</c> concat detection); adjacency (second token's
    /// start == first token's end) keeps a whitespace-separated pair out.
    /// </summary>
    private static bool IsAdjacentDoubledOperator(ParserContext context)
    {
        var first = (Operator)context.Token!;
        var checkpoint = context.SaveCheckpoint();
        var doubled = context.GetNextOptional() is Operator second
            && second.Character == first.Character
            && second.StartIndex == first.EndIndex;
        context.RestoreCheckpoint(checkpoint);
        return doubled;
    }

    /// <summary>
    /// Iterative precedence-climbing over the left-associative binary
    /// operators (<c>+ - * / % &amp; | ^</c>). Consumes operators whose
    /// tightness is at least <paramref name="minTightness"/>, parsing each
    /// right operand as a primary and folding in any strictly-tighter
    /// following operators via a bounded recursion (depth ≤ the number of
    /// precedence levels, i.e. 2). A flat same-precedence chain stays in the
    /// loop, so <c>1 + 1 + … + 1</c> of any length builds a left-leaning tree
    /// with no per-term parse recursion — the structural fix that lets flat
    /// chains reach real SQL Server's thousands-of-terms tolerance instead of
    /// tripping the stack probe. On entry <see cref="ParserContext.Token"/> is
    /// already positioned on the first operator (or terminator); on return it
    /// is on the first token not part of the chain.
    /// </summary>
    private static Expression ParseBinaryContinuation(Expression left, int minTightness, ParserContext context)
    {
        var tightness = BinaryTightness(context);
        while (tightness >= minTightness && tightness > 0)
        {
            var opToken = (Operator)context.Token!;
            var op = opToken.Character;
            var opTightness = tightness;
            // `||` is the ANSI concat operator (two adjacent pipes) — same
            // precedence / associativity as `+`, distinct runtime semantics
            // (Concatenate). Detect it before the single `|` is consumed as
            // bitwise-OR: peek one token and require it be an immediately
            // adjacent second pipe.
            var isConcat = false;
            // `<<` / `>>` shift: a `<` / `>` reaching this loop is a confirmed
            // doubled-adjacent operator (BinaryTightness gates that). Consume
            // the second character (leaving the cursor on it, like the `||`
            // path) so MoveNext below reaches the right operand.
            var shiftLeft = (bool?)null;
            if (op == '|')
            {
                var checkpoint = context.SaveCheckpoint();
                if (context.GetNextOptional() is Operator { Character: '|' } secondPipe && secondPipe.StartIndex == opToken.EndIndex)
                    isConcat = true;
                else
                    context.RestoreCheckpoint(checkpoint);
            }
            else if (op is '<' or '>')
            {
                context.MoveNextRequired();
                shiftLeft = op == '<';
            }
            var right = ParsePrimary(context.MoveNextRequiredReturnSelf());
            var nextTightness = BinaryTightness(context);
            while (nextTightness > opTightness)
            {
                right = ParseBinaryContinuation(right, opTightness + 1, context);
                nextTightness = BinaryTightness(context);
            }
            left = isConcat ? new Concatenate(left, right)
                : shiftLeft is bool isLeftShift ? new BitShift(isLeftShift, left, right)
                : TwoSidedExpression.FromCompoundOp(op, left, right, context);
            RejectChainDepth(left, context.ExpressionDepth);
            if (context.WrapsGroupingKeys)
                left = AsGroupingKey(left);
            tightness = BinaryTightness(context);
        }
        return left;
    }

    /// <summary>
    /// Parses a single operand: a leading atom (literal, reference, grouped
    /// expression, CASE, function name, …) plus every postfix that binds
    /// tighter than a binary operator (member / method access, the <c>::</c>
    /// type-scope, a function-call argument list, <c>OVER</c>,
    /// <c>WITHIN GROUP</c>, <c>AT TIME ZONE</c>, <c>COLLATE</c>), behind any
    /// leading unary operator (<c>+ - ~</c>). Returns with
    /// <see cref="ParserContext.Token"/> on the first token not consumed by
    /// the operand (a binary operator no tighter than the one the unary
    /// prefixes already absorbed, or a surrounding terminator), so the caller's
    /// <see cref="ParseBinaryContinuation"/> reads it without a further
    /// advance. Exposed for the legacy bare <c>SELECT TOP n</c> form, whose
    /// count is a lone operand: parsing it as a full expression would fold
    /// <c>TOP 1 *</c> into a multiplication and swallow the select-list star.
    /// </summary>
    /// <param name="context">The parser, on the operand's first token.</param>
    /// <param name="zoneName">
    /// Whether the operand is an <c>AT TIME ZONE</c>'s zone name, which a
    /// further <c>AT TIME ZONE</c> ends rather than joins.
    /// </param>
    internal static Expression ParsePrimary(ParserContext context, bool zoneName = false)
    {
        // The two signs sit at SQL Server's *additive* precedence level —
        // below `* / %` — so a sign takes the whole following multiplicative
        // chain as its operand (ParseSignedOperand), while `~` binds tighter
        // than `*` and takes a lone operand. Probe-confirmed against SQL Server
        // 2025 (2026-08-03): `100 / -10 / 2` = -20 (`100 / -(10 / 2)`),
        // `8 / - 2 * 4` = -1, `100 / - 20 % 7` = -16, `~ 2 * 3` = -9
        // ((~2) * 3), and `~ - 2 * 3` = 5 (`~(-(2 * 3))` — `~`'s own operand
        // may itself be a sign, which then reaches for the chain).
        // Operators looser than multiplicative stop the sign's reach:
        // `- 6 + 2` = -4, `- 6 & 3` = 2, `- 2 << 3` = -16.
        // Unary minus is a dedicated Negate node (not `0 - x`) so it preserves
        // the operand's numeric precision/scale and keeps a negated integer
        // literal a digit-count literal for decimal-arithmetic sizing.
        var primary = context.Token switch
        {
            Operator { Character: '+' } => ParseSignedOperand(context),
            Operator { Character: '-' } => Negate.Of(ParseSignedOperand(context)),
            Operator { Character: '~' } => new BitwiseNot(ParsePrimary(context.MoveNextRequiredReturnSelf())),
            _ => ParsePostfix(ParseLeadingAtom(context), context, zoneName),
        };
        return context.WrapsGroupingKeys ? AsGroupingKey(primary) : primary;
    }

    // `expression`, a call or an operator over columns, within a node that may
    // read a group's key in its place. A chain of operators is evaluated in a
    // loop as long as it is of theirs alone, so only its first are.
    private static Expression AsGroupingKey(Expression expression)
    {
        if (expression is Value or Reference or VariableReference or Parenthesized or AggregateExpression or WindowExpression or ScalarSubqueryExpression
            or NextValueFor or Grouping or GroupingId || expression.ChainDepth > GroupingKeyChainDepth)
        {
            return expression;
        }
        var readsColumn = false;
        expression.VisitColumnReferences(_ => readsColumn = true);
        return readsColumn ? new Parenthesized(expression, written: false) : expression;
    }

    private const int GroupingKeyChainDepth = 16;

    /// <summary>
    /// Parses the operand of a leading unary <c>+</c> / <c>-</c>: the following
    /// multiplicative chain (<c>* / %</c>), which is everything binding tighter
    /// than the additive level the signs themselves occupy. Called with
    /// <see cref="ParserContext.Token"/> on the sign; returns with it on the
    /// first token the chain didn't consume. Carries its own stack probe
    /// because a stack of signs recurses through here once per sign without
    /// passing through <see cref="Parse"/>.
    /// </summary>
    private static Expression ParseSignedOperand(ParserContext context)
    {
        using var sign = EnterNesting(context, SignNestingCost);
        using var signLevel = EnterExpressionLevels(context, 1);
        var operand = ParsePrimary(context.MoveNextRequiredReturnSelf());
        // The factors a sign's chain reads past its first nest deeper still,
        // which a stack of signs doesn't: real refuses a chain of 340 signed
        // factors (`-1 * -1 * …`) where it takes 1,015 stacked signs.
        using var chain = EnterNesting(context, BinaryTightness(context) == 2 ? SignedChainNestingCost : 0);
        return ParseBinaryContinuation(operand, minTightness: 2, context);
    }

    /// <summary>
    /// A function's name that is a reserved word, which is nothing without its
    /// parenthesis: <c>SELECT COALESCE FROM t</c> is Msg 156 at <c>FROM</c>
    /// though <c>t</c> is missing (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    private static Reference FunctionKeyword(ParserContext context, ReservedKeyword reserved)
    {
        var checkpoint = context.SaveCheckpoint();
        if (context.GetNextOptional() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.RestoreCheckpoint(checkpoint);
        return Counted(context, new Reference(reserved.ToString()));
    }

    /// <summary>Flags the keyword atom <paramref name="keyword"/> for <c>FIPS_FLAGGER</c> (<see cref="FipsFlagger"/>), passing <paramref name="atom"/> through.</summary>
    private static Expression FlaggedAtom(ParserContext context, ReservedKeyword keyword, string upperName, Expression atom)
    {
        FipsFlagger.FlagFunction(context, upperName, keyword.StartIndex);
        return atom;
    }

    /// <summary>Flags the keyword <paramref name="keyword"/> opening an atom for <c>FIPS_FLAGGER</c> (<see cref="FipsFlagger"/>), passing the parser through.</summary>
    private static ParserContext FlaggedAtomContext(ParserContext context, ReservedKeyword keyword, string upperName)
    {
        if (upperName == "CASE")
            FipsFlagger.FlagCase(context, keyword.StartIndex);
        else
            FipsFlagger.FlagFunction(context, upperName, keyword.StartIndex);
        return context;
    }

    /// <summary>
    /// The value of the <c>@@</c> variable the cursor is on, for a statement
    /// whose grammar takes one there but no expression around it; the cursor
    /// is left past it.
    /// </summary>
    internal static SqlValue ReadSystemVariable(BatchContext batch)
    {
        var context = batch.Parser;
        var variable = ParseLeadingAtom(context);
        context.MoveNextOptional();
        return batch.IsSkipping
            ? SqlValue.Null(variable.GetSqlType(batch, static name => throw SimulatedSqlException.ColumnReferenceNotAllowed(name)))
            : variable.Run(new RuntimeContext(static name => throw SimulatedSqlException.ColumnReferenceNotAllowed(name), batch));
    }

    /// <summary>
    /// Dispatches the leading token of a primary to its atom expression.
    /// Extracted (and kept off the hot postfix / binary path) so its large
    /// switch doesn't inflate the recursive frame that deep function / paren
    /// nesting keeps live.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static Expression ParseLeadingAtom(ParserContext context) => context.Token switch
    {
        Numeric number => NumericLiteral(context, number),
        Literal literal => new Value(literal.Value),
        AtPrefixedString atPrefixed when context.RuleVariables is { } ruleVariables => RuleVariable(ruleVariables, atPrefixed),
        AtPrefixedString atPrefixed when context.Batch.InlinesVariableValues => Value.NonLiteral(context.Batch.GetVariableSlot(atPrefixed.Value).Value),
        AtPrefixedString atPrefixed => new VariableReference(atPrefixed, context),
        DoubleAtPrefixedString doubleAtPrefixedString => MarkOpeningAtAt(context, doubleAtPrefixedString.Parse()) switch
        {
            AtAtKeyword.Connections => new ConnectionsExpression(),
            AtAtKeyword.CpuBusy => new ServerTimeExpression(idle: false),
            AtAtKeyword.Idle => new ServerTimeExpression(idle: true),
            AtAtKeyword.Error => new LastErrorExpression(),
            AtAtKeyword.Identity => new LastIdentityExpression(),
            AtAtKeyword.TranCount => new TranCountExpression(),
            AtAtKeyword.RowCount => new RowCountExpression(),
            AtAtKeyword.LockTimeout => new LockTimeoutExpression(),
            AtAtKeyword.TextSize => new TextSizeExpression(),
            AtAtKeyword.SpId => new SpidExpression(),
            AtAtKeyword.NestLevel => new NestLevelExpression(),
            AtAtKeyword.Dbts => new DbTsExpression(),
            AtAtKeyword.ProcId => new ProcIdExpression(),
            AtAtKeyword.FetchStatus => new FetchStatusExpression(),
            AtAtKeyword.CursorRows => new CursorRowsExpression(),
            AtAtKeyword.Options => new OptionsExpression(context),
            AtAtKeyword.DateFirst => new DateFirstExpression(),
            AtAtKeyword.Language => new LanguageExpression(),
            AtAtKeyword.LangId => new LangIdExpression(),
            _ => new Value(doubleAtPrefixedString),
        },
        ReservedKeyword { Keyword: Keyword.Null } => new Value(),
        ReservedKeyword { Keyword: Keyword.Case } caseKeyword => ParseConditional(FlaggedAtomContext(context, caseKeyword, "CASE"), static c => CaseExpression.ParseCase(c)),
        // CURRENT_TIMESTAMP is a parens-less function in SQL Server's
        // grammar — it sits in the reserved-keyword space but never takes
        // an argument list. CURRENT_TIMESTAMP() with parens raises Msg 102
        // in SQL Server (probe-confirmed 2026-05-09); the simulator
        // inherits the same Msg-102 path from the surrounding parser
        // catching the unexpected `(`.
        ReservedKeyword { Keyword: Keyword.Current_Timestamp } timestamp => FlaggedAtom(context, timestamp, "CURRENT_TIMESTAMP", new CurrentTimeFunction(CurrentTimeKind.CurrentTimestamp)),
        ReservedKeyword { Keyword: Keyword.Current_Date } date => FlaggedAtom(context, date, "CURRENT_DATE", new CurrentTimeFunction(CurrentTimeKind.CurrentDate)),
        ReservedKeyword { Keyword: Keyword.Current_User } => OpensStatementTransaction(context, new CurrentPrincipalKeyword("CURRENT_USER")),
        ReservedKeyword { Keyword: Keyword.Session_User } => OpensStatementTransaction(context, new CurrentPrincipalKeyword("SESSION_USER")),
        ReservedKeyword { Keyword: Keyword.System_user } => OpensStatementTransaction(context, new CurrentPrincipalKeyword("SYSTEM_USER", isLogin: true)),
        ReservedKeyword { Keyword: Keyword.User } => OpensStatementTransaction(context, new CurrentPrincipalKeyword("USER")),
        // LEFT, RIGHT, CONVERT, TRY_CONVERT, COALESCE, and NULLIF are
        // reserved keywords but dispatch as function calls when followed
        // by '(' — the postfix loop hands the call shape off to ResolveBuiltIn.
        ReservedKeyword { Keyword: Keyword.Left or Keyword.Right or Keyword.Convert or Keyword.Try_Convert or Keyword.Coalesce or Keyword.NullIf } reserved => FunctionKeyword(context, reserved),
        UnquotedString { ContextualKeyword: ContextualKeyword.Next } nextToken => (Expression?)TryParseNextValueForOrFallback(context) ?? Counted(context, new Reference(nextToken, context.CurrentDatabase.Naming)),
        UnquotedString { IsDollarPartition: true } => PartitionFunctionCall.Parse(context, databaseName: null),
        UnquotedString { IsDollarWord: true } dollarWord when context.ReadsMergeAction && dollarWord.Value.Equals(MergeActionReference.Column.Leaf, StringComparison.OrdinalIgnoreCase) => new MergeActionReference(),
        Name name => Counted(context, new Reference(name, context.CurrentDatabase.Naming)),
        ReservedKeyword { Keyword: Keyword.IdentityCol or Keyword.RowGuidCol } column => Counted(context, new Reference(UnquotedString.OfColumn(column), context.CurrentDatabase.Naming)),
        Operator { Character: '.' } when LeadingDotReference(context) is { } dotted => dotted,
        Operator { Character: '(' } => ParseGroupedExpression(context),
        // ODBC escape sequence: {d '…'} / {t '…'} / {ts '…'} / {guid '…'} typed
        // literals and {fn NAME(…)} the scalar-function escape.
        Operator { Character: '{' } => ParseOdbcEscape(context),
        // A reserved keyword can't lead an expression (the valid keyword-headed
        // forms — NULL / CASE / LEFT / CONVERT / CURRENT_* / … — are matched
        // above). Real SQL Server reports these as Msg 156 ("near the keyword")
        // rather than the generic Msg 102, e.g. the `(WHERE …)` inside an
        // unsupported `COUNT(*) FILTER (WHERE …)`.
        ReservedKeyword reservedAtom => throw SimulatedSqlException.SyntaxErrorNearKeyword(reservedAtom),
        _ => throw SimulatedSqlException.SyntaxErrorNear(context)
    };

    /// <summary>
    /// A numeric literal's value, warning with Msg 337 when a float literal
    /// underflowed to 0.
    /// </summary>
    private static Value NumericLiteral(ParserContext context, Numeric number)
    {
        if (number.Underflowed && !context.Batch.IsSkipping)
            context.Connection.PendingMessages.Enqueue(SimulatedSqlException.FloatLiteralTooSmallMessage(context.Batch, number.Source.ToString()));
        return new Value(number.Value, number.IntegerLiteralDigitCount);
    }

    /// <summary>
    /// A name with empty leading parts — <c>.e1</c>, <c>..t.a</c> — which
    /// real reads as a multi-part identifier, binding it where the empty parts
    /// fit and reporting Msg 4104 where nothing does (probed 2026-09-24 and
    /// 2026-09-26). Null, with the cursor unmoved, when no name follows.
    /// </summary>
    private static Reference? LeadingDotReference(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var name = new MultiPartName(string.Empty);
        var next = context.GetNextOptional();
        while (next is Operator { Character: '.' } && name.Count < 3)
        {
            name = name.WithAddedPart(string.Empty);
            next = context.GetNextOptional();
        }
        if (next is Name leaf)
            return Counted(context, new Reference(name.WithAddedPart(leaf.Value)));
        context.RestoreCheckpoint(checkpoint);
        return null;
    }

    /// <summary>
    /// Whether <paramref name="method"/>, a type method's name just read after
    /// <paramref name="receiver"/>'s dot, is instead the last part of a user
    /// function's name being called. The argument list and the function are
    /// looked up only for a name some type has a method by, so an ordinary
    /// <c>alias.column</c> pays the name match alone.
    /// </summary>
    private static bool NamesUserFunction(Expression receiver, string method, ParserContext context)
    {
        if (receiver is not Reference { ReferencedName: { Count: 1 or 2 } qualifier }
            || !(HierarchyIdMethodCall.IsKnownMethodName(method) || XmlMethodCall.IsKnownMethodName(method) || SpatialMethodCall.IsKnownMethodName(method)))
        {
            return false;
        }
        var checkpoint = context.SaveCheckpoint();
        var isCall = context.GetNextOptional() is Operator { Character: '(' };
        context.RestoreCheckpoint(checkpoint);
        return isCall && context.Batch.TryResolveFunction(qualifier.WithAddedPart(method), out _);
    }

    /// <summary>
    /// Consumes the postfix operators that bind tighter than any binary
    /// operator onto <paramref name="expression"/>, looping until the next
    /// token is a binary operator or a surrounding terminator (which it leaves
    /// on <see cref="ParserContext.Token"/> for the caller). See
    /// <see cref="ParsePrimary"/> for the full postfix set, and for
    /// <paramref name="zoneName"/>.
    /// </summary>
    private static Expression ParsePostfix(Expression expression, ParserContext context, bool zoneName)
    {
        // A postfix whose own operand ran on to the token past it, which the
        // next pass reads where it stands.
        var onNext = false;
        // Each pass past the first follows a postfix the loop applied, of which
        // real's compile chains PostfixChainLimit, less the levels around.
        for (var applied = 0; ; applied++)
        {
            if (context.ExpressionDepth + applied > PostfixChainLimit)
                throw SimulatedSqlException.ServerStackLimitReached();
            var next = onNext ? context.Token : context.GetNextOptional();
            onNext = false;
            switch (next)
            {
                case Operator { Character: '.' }:
                    {
                        var beforeAfterDot = context.SaveCheckpoint();
                        var afterDot = context.GetNextRequired();
                        // A qualified star is a projection element of its own
                        // (Selection.TryParseQualifiedStar); inside an
                        // expression real reads it as a syntax error.
                        if (afterDot is Operator { Character: '*' })
                        {
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        }
                        else if (afterDot is UnquotedString { IsDollarPartition: true })
                        {
                            // `database.$partition.function(value)`: the one
                            // qualifier a partition-function call takes.
                            if (expression is not Reference { ReferencedName.Count: 1 } databaseQualifier)
                                throw SimulatedSqlException.SyntaxErrorNear(context);
                            context.ColumnReferencesParsed--;
                            if (ReferenceEquals(context.ScalarOnlyColumnReference, databaseQualifier))
                                context.ScalarOnlyColumnReference = null;
                            expression = PartitionFunctionCall.Parse(context, databaseQualifier.ReferencedName.Leaf);
                        }
                        else if (afterDot is ReservedKeyword { Keyword: Keyword.IdentityCol or Keyword.RowGuidCol } column && expression is Reference qualifier)
                        {
                            qualifier.AddMultiPartComponent(UnquotedString.OfColumn(column));
                        }
                        else if (afterDot is Name name)
                        {
                            // A member of a CLR user-defined type binds off the
                            // receiver's type, ahead of the name-driven
                            // dispatches below, whose method names (ToString,
                            // value …) a CLR class may declare too. Such types
                            // exist only where the host enabled CLR.
                            if (context.Simulation.EnableClr && ClrTypeMemberCall.ReceiverType(expression, context) is { } clrType)
                            {
                                NoteClrMember(context);
                                expression = ClrTypeMemberCall.ParseInstance(expression, clrType, name.Value, context);
                                continue;
                            }

                            // A CLR member's value of a system type has no
                            // members (probed 2026-09-28 against SQL Server
                            // 2025).
                            if (expression is ClrTypeMemberCall scalarMember)
                                throw SimulatedSqlException.CannotCallMethodsOn(SimulatedSqlException.FamilyRootName(scalarMember.GetSqlType(context.Batch, static name => throw SimulatedSqlException.InvalidColumnName(name))));

                            // A schema-qualified call of a user function wins
                            // over the type method sharing its name:
                            // `dbo.ToString(1)` is a call (probed 2026-12-24
                            // against SQL Server 2025).
                            if (NamesUserFunction(expression, name.Value, context))
                            {
                                ((Reference)expression).AddMultiPartComponent(name);
                                continue;
                            }

                            // Hierarchyid instance-method shape:
                            // <expr>.MethodName(args). When the method-name
                            // matches the closed accept-list AND the next
                            // token is '(', dispatch as a method call so
                            // expressions like @h.GetLevel() or column.GetAncestor(1)
                            // don't get rewritten as a multipart Reference
                            // that would later fail UDF resolution.
                            if (HierarchyIdMethodCall.IsKnownMethodName(name.Value))
                            {
                                var checkpoint = context.SaveCheckpoint();
                                var probe = context.GetNextOptional();
                                if (probe is Operator { Character: '(' })
                                {
                                    NoteClrMember(context);
                                    expression = HierarchyIdMethodCall.Parse(expression, name.Value, context);
                                    continue;
                                }
                                context.RestoreCheckpoint(checkpoint);
                            }
                            // XML instance-method shape: <expr>.value(...) /
                            // .nodes(...) / .query(...) / .exist(...) /
                            // .modify(...), dispatched on the method's name
                            // (see XmlMethodCall).
                            // The json type has one method, the mutator
                            // `.modify`, which only an UPDATE's or a SET's
                            // assignment reaches. Elsewhere real refuses the
                            // call as it does any member of a type without
                            // them (MemberlessReceiverRefusal): a json
                            // variable's or qualified column's as Msg 258,
                            // an unqualified column's as the missing function
                            // Msg 4121 once the statement runs (probed
                            // 2026-09-27 and 2026-10-26 against SQL Server
                            // 2025).
                            if (XmlMethodCall.IsKnownMethodName(name.Value) && JsonModify.IsJsonReceiver(expression, context))
                            {
                                var checkpoint = context.SaveCheckpoint();
                                if (context.GetNextOptional() is Operator { Character: '(' })
                                {
                                    if (MemberlessReceiverRefusal(expression, name.Value, SqlType.Json, context.Batch) is { } refusal)
                                        throw refusal;
                                    context.MoveNextRequired();
                                    expression = ParseDeferredCallAndDiscard(context);
                                    continue;
                                }
                                context.RestoreCheckpoint(checkpoint);
                            }
                            if (XmlMethodCall.IsKnownMethodName(name.Value))
                            {
                                var checkpoint = context.SaveCheckpoint();
                                var probe = context.GetNextOptional();
                                if (probe is Operator { Character: '(' })
                                {
                                    // A receiver named in three or more parts
                                    // reads as a remote function call (probed
                                    // 2026-10-02 against SQL Server 2025).
                                    if (expression is Reference { ReferencedName.Count: >= 3 } longReceiver)
                                        throw SimulatedSqlException.RemoteFunctionReference($"{longReceiver.ReferencedName}.{name.Value}", longReceiver.ReferencedName[0]);
                                    context.Batch.CurrentStatement.MarkOpensTransaction();
                                    expression = XmlMethodCall.Parse(expression, name.Value, context);
                                    continue;
                                }
                                context.RestoreCheckpoint(checkpoint);
                            }
                            else
                            {
                                // An xml receiver has the five methods,
                                // spelled in lower case, and nothing else
                                // (probed 2026-10-02 against SQL Server 2025).
                                // The argument list is asked first: the
                                // receiver's type is a scope search, which
                                // every `alias.column` would otherwise pay.
                                var checkpoint = context.SaveCheckpoint();
                                var isCall = context.GetNextOptional() is Operator { Character: '(' };
                                context.RestoreCheckpoint(checkpoint);
                                if (isCall && JsonModify.ReceiverType(expression, context) is XmlSqlType)
                                    throw SimulatedSqlException.NotAValidFunctionPropertyOrField(name.Value);
                            }
                            // Spatial instance-method shape: <expr>.STDistance(args) /
                            // .STAsText() / .ToString() / ... — broad accept-list
                            // covering OGC + Microsoft-extension methods on
                            // geography / geometry values. Parses cleanly so
                            // CREATE VIEW / CREATE PROCEDURE bodies that reference
                            // spatial methods store verbatim; the members whose
                            // evaluation isn't built raise at Run (see
                            // SpatialMethodCall).
                            if (SpatialMethodCall.IsKnownMethodName(name.Value))
                            {
                                var checkpoint = context.SaveCheckpoint();
                                var probe = context.GetNextOptional();
                                if (probe is Operator { Character: '(' })
                                {
                                    NoteClrMember(context);
                                    expression = SpatialMethodCall.Parse(expression, name.Value, context);
                                    continue;
                                }
                                context.RestoreCheckpoint(checkpoint);
                            }
                            // Spatial property shape: <expr>.STX / .Lat / .STSrid
                            // — no argument list, so nothing distinguishes it from
                            // a dotted column name by syntax alone. A receiver that
                            // can't be a table qualifier (a constructor call, a
                            // variable, a parenthesized expression) dispatches off
                            // the member catalog; a name-shaped receiver asks the
                            // query scope whether it is a spatial column, which is
                            // what reads `Location.Lat` off a column and leaves
                            // `t.Lat` a two-part column name (Msg 326 where both
                            // bind). A method written without an argument list and
                            // a property written with one both reach here, and
                            // real reports each as a missing member (Msg 6592 /
                            // 6506) rather than as a syntax error.
                            var spatialMember = expression is Reference spatialQualifier
                                ? SpatialMethodCall.BindsAsColumnProperty(spatialQualifier.ReferencedName, name.Value, context)
                                : SpatialMethodCall.IsKnownMemberName(name.Value);
                            if (spatialMember)
                            {
                                var memberCheckpoint = context.SaveCheckpoint();
                                if (context.GetNextOptional() is Operator { Character: '(' })
                                {
                                    NoteClrMember(context);
                                    expression = SpatialMethodCall.Parse(expression, name.Value, context);
                                    continue;
                                }
                                context.RestoreCheckpoint(memberCheckpoint);
                                NoteClrMember(context);
                                expression = SpatialMethodCall.Property(expression, name.Value);
                                continue;
                            }
                            // A spatial receiver whose type the parse already
                            // knows — a constructor, a member, a variable —
                            // has no member by this name: Msg 6506 for a
                            // method, 6592 for a property (probed 2026-10-05
                            // against SQL Server 2025).
                            if (SpatialMethodCall.KnownReceiverType(expression, context) is { } unknownMemberReceiver)
                            {
                                var memberCheckpoint = context.SaveCheckpoint();
                                var isMethod = context.GetNextOptional() is Operator { Character: '(' };
                                context.RestoreCheckpoint(memberCheckpoint);
                                throw isMethod
                                    ? SimulatedSqlException.ClrMethodNotFound(name.Value, unknownMemberReceiver.ClrTypeName, "Microsoft.SqlServer.Types", state: 10)
                                    : SimulatedSqlException.ClrPropertyNotFound(name.Value, unknownMemberReceiver.ClrTypeName);
                            }
                            // A scalar variable of a type without members:
                            // real refuses the dot itself (probed 2026-09-24
                            // against SQL Server 2025).
                            if (expression is VariableReference { DeclaredType: not (XmlSqlType or SpatialSqlType or HierarchyIdSqlType) } memberless)
                                throw SimulatedSqlException.CannotCallMethodsOn(SimulatedSqlException.FamilyRootName(memberless.DeclaredType));
                            if (expression is not Reference reference)
                                throw SimulatedSqlException.SyntaxErrorNear(context);
                            reference.AddMultiPartComponent(name);
                        }
                        else if (afterDot is Operator { Character: '.' } && expression is Reference emptyPart)
                        {
                            // An empty middle part (`dbo..a`) is a part of the
                            // name all the same; the second dot then leads
                            // the next one.
                            emptyPart.ReferencedName = emptyPart.ReferencedName.WithAddedPart(string.Empty);
                            context.RestoreCheckpoint(beforeAfterDot);
                        }
                        else
                        {
                            // A reserved keyword can't be a name segment, and
                            // real names it: `dbo.user('a')` / `t.user` →
                            // Msg 156, not the generic Msg 102. The
                            // compatibility-gated `REGEXP_LIKE` reaches here
                            // the same way at level 170, which is what makes
                            // the unbracketed `dbo.REGEXP_LIKE(...)` CLR-UDF
                            // spelling fail to parse there.
                            throw afterDot is ReservedKeyword afterDotKeyword
                                ? SimulatedSqlException.SyntaxErrorNearKeyword(afterDotKeyword)
                                : SimulatedSqlException.SyntaxErrorNear(context);
                        }
                    }
                    continue;
                case Operator { Character: ':' }:
                    {
                        // Type-scope `::` operator. Modeled type-scopes:
                        // `hierarchyid::` (Parse / GetRoot), `geography::` /
                        // `geometry::` (Parse / STGeomFromText / Point / ...,
                        // see SpatialStaticCall). First ':' already consumed
                        // by GetNextOptional; peek to confirm the `::` shape.
                        // When the surrounding context has set
                        // StopExpressionAtBareColon (currently JSON_OBJECT's
                        // key parse), a single ':' rewinds and returns so
                        // the caller can consume it as a separator.
                        var beforeSecond = context.SaveCheckpoint();
                        var secondColon = context.GetNextOptional();
                        if (secondColon is not Operator { Character: ':' })
                        {
                            if (context.StopExpressionAtBareColon)
                            {
                                context.RestoreCheckpoint(beforeSecond);
                                return expression;
                            }
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        }
                        if (expression is not Reference colonRef || colonRef.ReferencedName.Count is not (1 or 2))
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        var typeName = colonRef.ReferencedName.Leaf;
                        // The type name was counted as a column reference on
                        // the way in; it names a type, so PRINT takes it.
                        context.ColumnReferencesParsed--;
                        if (ReferenceEquals(context.ScalarOnlyColumnReference, colonRef))
                            context.ScalarOnlyColumnReference = null;
                        context.MoveNextRequired();
                        // A CLR type's static member opens the statement's
                        // transaction, as its instance members do.
                        NoteClrMember(context);
                        // A CLR user-defined type's static members, through
                        // its one- or two-part name; any other name is no
                        // type (probed 2026-09-28 against SQL Server 2025).
                        if (context.Batch.TryResolveAliasType(colonRef.ReferencedName, out var clrAlias) && clrAlias.UnderlyingType is ClrUdtSqlType staticType)
                        {
                            expression = ClrTypeMemberCall.ParseStatic(staticType, context);
                            continue;
                        }
                        // The system types' may be written with their schema
                        // (probed 2026-12-27 against SQL Server 2025).
                        if (colonRef.ReferencedName is { Count: not 1, ImmediateQualifier: var typeSchema } && !BuiltInToken.Equals(typeSchema ?? "", "sys"))
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        var typePrefixCollation = context.Batch.CurrentDatabase.Collation;
                        expression = typePrefixCollation.Equals(typeName, "hierarchyid")
                            ? HierarchyIdStaticCall.Parse(context)
                            : typePrefixCollation.Equals(typeName, "geography")
                                ? SpatialStaticCall.Parse(SqlType.Geography, context)
                                : typePrefixCollation.Equals(typeName, "geometry")
                                    ? SpatialStaticCall.Parse(SqlType.Geometry, context)
                                    : throw SimulatedSqlException.CannotFindDataTypeInCast(typeName, state: 4);
                        continue;
                    }
                case Operator { Character: '(' }:
                    {
                        if (expression is not Reference reference)
                            return expression;

                        // A delimited one-part name (`[abs](1)`, `"abs"(1)`)
                        // doesn't name a function to real's grammar: the
                        // expression ends at the name, and the `(` is whatever
                        // the enclosing construct makes of a stray one — see
                        // grammar.md. A scalar-only operand (PRINT's) has
                        // already refused the name by then.
                        if (reference.ReferencedName is { Count: 1, LeafDelimited: true })
                        {
                            return context.ScalarOnlyColumnReference is null
                                ? expression
                                : throw ScalarOnlyOperandError(context);
                        }

                        context.MoveNextRequired(); // Move past (
                        if (IsWindowedUserCall(reference.ReferencedName, context))
                        {
                            expression = ParseWindowedUserCall(reference.ReferencedName, context);
                            continue;
                        }
                        var starArgument = context.Token is Operator { Character: '*' };
                        // 2- and 3-part dotted names route to user-defined
                        // function resolution before falling back to built-ins
                        // (which are 1-part only). Bare `fn(x)` raises Msg 195
                        // through ResolveBuiltIn's default arm — probe-confirmed
                        // that real SQL Server treats unqualified UDF calls as
                        // built-in misses ("'fn' is not a recognized built-in
                        // function name."). Schema-qualified miss → Msg 4121.
                        // An inline TVF resolved here also raises Msg 4121 —
                        // probe-confirmed real SQL Server treats a table-valued
                        // function used in scalar position as "missing scalar
                        // UDF or ambiguous" rather than a distinct error.
                        expression = ParseCallArguments(reference, context);
                        // ResolveBuiltIn / ParseCall leave context.Token at the
                        // closing ). The next loop iteration's GetNextOptional
                        // advances past it; advancing here would skip an extra token.
                        // Anything else means the argument list never closed —
                        // the token would otherwise be swallowed by that advance,
                        // which is how `SELECT abs(-1` and `SELECT abs(-1 x` used
                        // to run. Real answers Msg 102 naming the offending token,
                        // and the last token of the batch when the input simply
                        // ended (probed 2026-08-05). A window function is the one
                        // shape whose last token needn't be a paren: the bare
                        // `OVER w` named-window reference ends on the name.
                        if (context.Token is not Operator { Character: ')' } && expression is not WindowExpression)
                            throw SimulatedSqlException.SyntaxErrorNear(context);

                        // An aggregate leaves its OVER for the next iteration and
                        // a windowed function has taken its own, so one after any
                        // other built-in call is on a function with no windowed form.
                        if (reference.ReferencedName.Count == 1 && expression is not (AggregateExpression or WindowExpression))
                            expression = OverAfterBuiltIn.Read(expression, reference.Name, starArgument, context);
                        continue;
                    }
                // OVER following an aggregate function call promotes the
                // aggregate into a window expression. ROW_NUMBER's OVER is
                // already consumed inside its own parser; reaching this case
                // means the inner parse left the cursor on `)` of an
                // aggregate, the outer GetNextOptional advanced past it, and
                // landed here. STRING_AGG OVER is rejected by WrapAggregate
                // (Msg 4113).
                case ReservedKeyword { Keyword: Keyword.Over }:
                    {
                        if (expression is not AggregateExpression aggregate)
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        expression = WindowExpression.WrapAggregate(aggregate, context);
                        continue;
                    }
                // IGNORE / RESPECT NULLS after an aggregate: Msg 16208, since
                // no aggregate takes either.
                case UnquotedString when expression is AggregateExpression refused
                    && WindowExpression.ReadNullTreatment(context, refused.LowerName, supported: false):
                    continue;
                // WITHIN GROUP (ORDER BY ...) following an aggregate is the
                // ordered-set aggregate postfix. STRING_AGG accepts it; every
                // other aggregate kind raises Msg 10757. WITHIN is contextual
                // (SQL Server doesn't reserve the identifier).
                case UnquotedString { ContextualKeyword: ContextualKeyword.Within }
                    when expression is AggregateExpression aggregateForOrderBy:
                    {
                        // WITHIN GROUP (GRAPH PATH) aggregates a SHORTEST_PATH instead.
                        if (GraphPathAggregate.IsAhead(context))
                        {
                            expression = GraphPathAggregate.FromAggregate(aggregateForOrderBy, context);
                            continue;
                        }
                        ParseWithinGroupOrderBy(aggregateForOrderBy, context);
                        continue;
                    }
                // AT TIME ZONE postfix on a date/time expression. AT, TIME,
                // and ZONE are all contextual identifiers (SQL Server doesn't
                // reserve any of them); the runtime check rejects date/time
                // LHS with Msg 8116. Binds tighter than `+` so the zone-name
                // slot is a primary expression — full expressions need parens —
                // and a run of them applies left to right.
                // An AT not followed by TIME is an alias, as in `SELECT 1 at`
                // (probed 2026-10-15 against SQL Server 2025).
                case UnquotedString { ContextualKeyword: ContextualKeyword.At } when !zoneName && AtTimeZone.IsAhead(context):
                    {
                        expression = AtTimeZone.ParsePostfix(expression, context);
                        onNext = true;
                        continue;
                    }
                // expr COLLATE collation_name postfix. Binds tighter than
                // binary operators (so 'a' + 'b' COLLATE X parses as
                // 'a' + ('b' COLLATE X)); the wrapper passes through Run /
                // GetSqlType and exposes the resolved collation to LIKE for
                // case-sensitivity-aware regex generation. Other consumers
                // (equality, ORDER BY, …) currently ignore the override; see
                // docs/database-options.md.
                case ReservedKeyword { Keyword: Keyword.Collate }:
                    {
                        expression = CollateExpression.ParsePostfix(expression, context);
                        continue;
                    }
                default:
                    return expression;
            }
        }
    }

    /// <summary>
    /// Resolves and parses a function-call argument list once the opening
    /// <c>(</c> of a <c>&lt;reference&gt;(</c> shape has been consumed. Charges
    /// the shared nesting budget (a function-argument level costs the same as a
    /// paren level; probe-confirmed 2026-07-18) so deeply nested calls raise
    /// Msg 191 rather than driving the stack probe. On entry
    /// <see cref="ParserContext.Token"/> is the first argument token; on return
    /// it is the closing <c>)</c>.
    /// </summary>
    private static Expression ParseCallArguments(Reference reference, ParserContext context)
    {
        // The name that got us here was counted as a column reference on the way
        // in (the parser can't know a `(` follows until now); un-count it so
        // ParserContext.ColumnReferencesParsed nets genuine columns only, and
        // withdraw it from the scalar-only record for the same reason —
        // `PRINT DB_NAME()` names a function, not a column.
        context.ColumnReferencesParsed--;
        if (ReferenceEquals(context.ScalarOnlyColumnReference, reference))
            context.ScalarOnlyColumnReference = null;
        // Nor is it a column a FROM source's arguments read: `OBJECT_ID(…)` in
        // a DMV whose own output has an object_id column is no sibling reference.
        if (context.FromSourceColumnSink is { Count: > 0 } sink && ReferenceEquals(sink[^1], reference))
            sink.RemoveAt(sink.Count - 1);

        using var nesting = EnterNesting(context, FunctionCallNestingCost);
        using var callLevel = EnterExpressionLevels(context, 1);
        if (context.Token is ReservedKeyword { Keyword: Keyword.Distinct or Keyword.All }
            && QuantifiedCall.Parse(reference, context) is { } quantified)
        {
            return quantified;
        }
        if (reference.ReferencedName.Count >= 2)
        {
            if (context.RuleVariables is not null)
                throw SimulatedSqlException.UserFunctionNotAllowedInThisContext();
            if (context.DeclaringTable == DeclaringTable.Variable)
                throw RefusedInTableVariable(reference.ReferencedName, context);
            if (VarbinaryToHex.TryResolve(reference.ReferencedName, context) is { } systemFunction)
                return systemFunction;
            if (ChangeDataCaptureFunction.TryResolve(reference.ReferencedName, context) is { } captureFunction)
                return captureFunction;
            if (context.Batch.TryResolveFunction(NameInDeclaringTable(reference.ReferencedName, context), out var function))
            {
                if (context.DeclaringTable == DeclaringTable.Table && reference.ReferencedName.Count > 2 && !context.Batch.IsSkipping)
                    throw SimulatedSqlException.FunctionPrefixedWithDatabase();
                return function switch
                {
                    ScalarFunction scalarFn => UserFunctionCall.ParseCall(scalarFn, context),
                    ClrScalarFunction clrFn => ClrFunctionCall.ParseCall(clrFn, context),
                    ClrAggregateFunction clrAggregate => AggregateExpression.ParseClr(clrAggregate, reference.ReferencedName, context),
                    // A table-valued function in a value's place is a
                    // missing scalar function, ahead of its arguments
                    // (probed 2026-10-04 against SQL Server 2025).
                    _ => throw SimulatedSqlException.CannotFindUserDefinedFunction(reference.ReferencedName),
                };
            }
            if (reference.ReferencedName.Count == 3 && MethodOnSourceColumn(reference.ReferencedName, context) is { } refusal)
                throw refusal;
            // Skip mode: real SQL Server defers user-function binding, so
            // an un-taken branch calling a missing schema-qualified
            // function compiles and is discarded. Parse-and-discard the
            // argument list so the statement (and any trailing ELSE / END)
            // parses to completion instead of throwing Msg 4121 mid-
            // expression. A bare 1-part unrecognized function still raises
            // Msg 195 below — real SQL Server errors on that at compile
            // time even in a dead branch.
            if (context.Batch.IsSkipping)
                return ParseDeferredCallAndDiscard(context);
            throw context.DeclaringTable switch
            {
                DeclaringTable.None => SimulatedSqlException.CannotFindUserDefinedFunction(reference.ReferencedName),
                _ when context.InDefaultClause => SimulatedSqlException.CannotFindFunctionInDefault(reference.ReferencedName),
                _ when reference.ReferencedName.Count > 2 => SimulatedSqlException.InvalidColumnName(reference.ReferencedName[0]),
                _ => SimulatedSqlException.CannotFindUserDefinedFunction(reference.ReferencedName),
            };
        }
        return ResolveBuiltIn(reference.Name, context);
    }

    /// <summary>The refusal of a schema-qualified call in a declaration that takes none: a default's by its shape alone, a check's or computed column's by whether the function exists.</summary>
    private static SimulatedSqlException RefusedInTableVariable(MultiPartName name, ParserContext context) =>
        context.InDefaultClause ? SimulatedSqlException.UserFunctionNotAllowedInThisContext()
        : VarbinaryToHex.TryResolve(name, context) is not null || context.Batch.TryResolveFunction(name, out _) ? SimulatedSqlException.FunctionNotAllowedInTableVariable()
        : SimulatedSqlException.InvalidColumnName(name[0]);

    /// <summary>
    /// The function a table's default, check or computed column names: one of
    /// the table's own database, so a temporary table's is looked for in
    /// tempdb. A default takes no database's name (Msg 128).
    /// </summary>
    private static MultiPartName NameInDeclaringTable(MultiPartName name, ParserContext context)
    {
        if (context.DeclaringTable == DeclaringTable.None)
            return name;
        if (name.Count > 2 && context.InDefaultClause)
            throw SimulatedSqlException.NameNotPermittedInThisContext(name.ToString());
        return name.Count == 2 && context.ColumnsDatabase is { } home && !ReferenceEquals(home, context.CurrentDatabase)
            ? new MultiPartName(home.Name).WithAddedPart(name[0]).WithAddedPart(name[1])
            : name;
    }

    /// <summary>Notes a method of a CLR type, hierarchyid's and the spatial types' included, which opens a transaction and which a table variable's declaration doesn't take.</summary>
    private static void NoteClrMember(ParserContext context)
    {
        context.Batch.CurrentStatement.MarkOpensTransaction();
        if (context.DeclaringTable == DeclaringTable.Variable)
            throw SimulatedSqlException.FunctionNotAllowedInTableVariable(state: 16);
    }

    /// <summary>
    /// The refusal real raises for <c>t.c.m(…)</c>, naming no function, where
    /// <c>t</c> names a source in scope: Msg 258 when <c>c</c> is its column
    /// — a spatial, <c>hierarchyid</c> or <c>xml</c> one never reaches here,
    /// its members dispatching off its type — and the column's own Msg 207
    /// when it isn't (probed 2026-10-26 against SQL Server 2025). Null where
    /// <c>t</c> names no source, which leaves the missing function, and for a
    /// CLR type's column, whose members bind before a name is built.
    /// </summary>
    private static SimulatedSqlException? MethodOnSourceColumn(MultiPartName name, ParserContext context)
    {
        var resolve = context.ScopeSources is { Length: > 0 } sources
            ? Selection.ColumnTypeResolverFor(sources, context.OuterTypeResolver)
            : context.OuterTypeResolver;
        if (resolve is null)
            return null;
        try
        {
            var type = resolve(new MultiPartName(name[0]).WithAddedPart(name[1]));
            return type is ClrUdtSqlType ? null : SimulatedSqlException.CannotCallMethodsOn(SimulatedSqlException.FamilyRootName(type));
        }
        catch (SimulatedSqlException miss)
        {
            return miss.Number == 207 ? miss : null;
        }
    }

    /// <summary>
    /// Whether a schema-qualified call to <paramref name="name"/> is followed
    /// by <c>OVER</c> and names no CLR aggregate, which reads its own window:
    /// real's grammar reads any such call as a user-defined aggregate's
    /// windowed call, whatever the name turns out to be. Cursor on the
    /// argument list's first token, where it stays.
    /// </summary>
    private static bool IsWindowedUserCall(MultiPartName name, ParserContext context)
    {
        if (name.Count is < 2 or > 3)
            return false;
        var start = context.SaveCheckpoint();
        var over = BuiltInArity.CountArguments(context) >= 0 && context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.Over };
        context.RestoreCheckpoint(start);
        return over && !(context.Batch.TryResolveFunction(name, out var function) && function is ClrAggregateFunction);
    }

    /// <summary>
    /// A schema-qualified call <see cref="IsWindowedUserCall"/> answered for,
    /// cursor on its argument list's first token. The list and the window
    /// clause — a window name and a <c>PARTITION BY</c>, nothing more — parse
    /// for their grammar alone, and the name binds ahead of anything in them:
    /// a scalar function is Msg 4113 at severity 16, any other name Msg 4121
    /// at state 2, which a missing function owes to the statement's run as it
    /// always does, answering a placeholder with the cursor on the clause's
    /// last token (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    private static Value ParseWindowedUserCall(MultiPartName name, ParserContext context)
    {
        if (context.RuleVariables is not null)
            throw SimulatedSqlException.UserFunctionNotAllowedInThisContext();
        var placeholder = ParseDeferredCallAndDiscard(context);
        context.MoveNextRequired();
        WindowExpression.ParseClauseSyntax(context, partitionOnly: true);
        if (!context.Batch.TryResolveFunction(name, out var function))
            return context.Batch.IsSkipping ? placeholder : throw SimulatedSqlException.CannotFindUserDefinedFunction(name, state: 2);
        throw function is ScalarFunction or ClrScalarFunction
            ? SimulatedSqlException.UserFunctionNotValidForOver(name)
            : SimulatedSqlException.CannotFindUserDefinedFunction(name, state: 2);
    }

    /// <summary>
    /// Parses and discards a call's comma-separated argument list, for a
    /// schema-qualified call that skip mode defers or a windowed one whose
    /// arguments real never binds, and returns a placeholder NULL
    /// expression. On entry the cursor is on the token after the opening
    /// <c>(</c>; on return it sits on the closing <c>)</c>, matching
    /// <see cref="UserFunctionCall.ParseFunctionArguments"/>'s post-condition so
    /// the outer parse loop resumes cleanly.
    /// </summary>
    private static Value ParseDeferredCallAndDiscard(ParserContext context)
    {
        if (context.Token is not Operator { Character: ')' })
        {
            while (true)
            {
                // A table variable is an argument the function may turn out to
                // take, and DEFAULT one any of them does (probed 2026-12-27 and
                // 2026-12-30 against SQL Server 2025).
                if (context.Token is ReservedKeyword { Keyword: Keyword.Default }
                    || (context.Token is AtPrefixedString variable && context.Batch.TryGetTableVariable(variable.Value, out _)))
                {
                    context.MoveNextRequired();
                }
                else
                {
                    _ = Parse(context);
                }

                if (context.Token is Operator { Character: ')' })
                    break;
                if (context.Token is not Operator { Character: ',' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.MoveNextRequired();
            }
        }
        // Not a written literal: the placeholder stands for a call, so a dead
        // branch's `ORDER BY dbo.missing()` mustn't read as a constant term.
        return Value.UntypedNullPlaceholder();
    }

    /// <summary>
    /// Consumes a <c>WITHIN GROUP (ORDER BY expr [ASC|DESC] [, ...])</c>
    /// postfix and attaches the parsed items to <paramref name="aggregate"/>.
    /// On entry the cursor is at the contextual <c>WITHIN</c> identifier; on
    /// return it sits on the closing <c>)</c> of the WITHIN GROUP, matching
    /// the lookahead contract that <see cref="Parse"/>'s binary loop's next
    /// <see cref="ParserContext.GetNextOptional"/> expects. Raises Msg 10757
    /// if the aggregate isn't <c>STRING_AGG</c>; a constant ORDER BY item
    /// lands on Msg 5308 / 5309 via
    /// <see cref="ConstantFolding.RejectConstantWindowOrderByTerm"/> (this
    /// position carries no ordinal semantics, unlike the projection's
    /// ORDER BY).
    /// </summary>
    private static void ParseWithinGroupOrderBy(AggregateExpression aggregate, ParserContext context)
    {
        // JSON_ARRAYAGG takes the clause and leaves its rows in the order they
        // arrive — `WITHIN GROUP (ORDER BY n DESC)` over 1, 2 is [1,2] — unless
        // its own ORDER BY was written, when the word is a syntax error, as it
        // always is after JSON_OBJECTAGG (probed 2026-10-02 against SQL Server
        // 2025).
        var ignored = aggregate.Kind == AggregateKind.JsonArrayAgg;
        if (aggregate.Kind == AggregateKind.JsonObjectAgg || (ignored && aggregate.OrderBy is not null))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (aggregate.Kind != AggregateKind.StringAgg && !ignored)
            throw SimulatedSqlException.FunctionMayNotHaveWithinGroup(aggregate.LowerName);

        context.MoveNextRequired();
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Group })
            throw context.Token is ReservedKeyword rk ? SimulatedSqlException.SyntaxErrorNearKeyword(rk) : SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is not Operator { Character: '(' })
            throw context.Token is ReservedKeyword rk2 ? SimulatedSqlException.SyntaxErrorNearKeyword(rk2) : SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Order })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is not ReservedKeyword { Keyword: Keyword.By })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var items = new List<OrderBySpec>();
        do
        {
            context.MoveNextRequired();
            var (aggregatesBefore, subqueriesBefore) = (context.AggregatesParsed, context.SubqueriesParsed);
            var expr = Expression.Parse(context);
            // The key orders the aggregated values, so real evaluates it and
            // it keeps its own term.
            if (!ignored)
            {
                AggregateExpression.RefuseAggregateOrSubquery(context, aggregatesBefore, subqueriesBefore);
                _ = ConstantFolding.RejectConstantWindowOrderByTerm(expr, context);
            }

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
        }
        while (context.Token is Operator { Character: ',' });

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        if (!ignored)
            aggregate.OrderBy = items;
    }

    /// <summary>
    /// Wraps the provided <see cref="Expression"/> in a <see cref="NamedExpression"/> with the provided <paramref name="name"/>.
    /// </summary>
    /// <param name="expression">The expression to wrap.</param>
    /// <param name="name">The name to assign.</param>
    /// <returns>The named expression.</returns>
    public static Expression AssignName(Expression expression, Name name) =>
        name is UnquotedString { IsDollarWord: true }
            ? throw SimulatedSqlException.SyntaxErrorNear(name)
            : new NamedExpression(expression, name.Value);

    /// <summary>
    /// Evaluates the expression with explicit access to both per-row column
    /// values (<see cref="RuntimeContext.ResolveColumn"/>) and per-batch /
    /// per-session / per-database state (<see cref="RuntimeContext.Batch"/>).
    /// </summary>
    public abstract SqlValue Run(RuntimeContext runtime);

    /// <summary>
    /// Static type-of resolver for projection planning: returns the
    /// <see cref="SqlType"/> this expression will produce, given the active
    /// batch (for database-affine state — in particular the database
    /// collation that result-type defaults should carry) and a resolver that
    /// maps column-name parts to their declared types. Lets a SELECT plan
    /// its output schema before any rows are read; the batch parameter must
    /// agree with the one passed to <see cref="Run"/> so the
    /// projection-schema type and the produced value's <see cref="SqlValue.Type"/>
    /// stay in parity (drift breaks union / CASE / coalesce schema and the
    /// row-encoder's type validation).
    /// </summary>
    /// <param name="batch">The active batch context, used to resolve database-affine defaults like the active collation.</param>
    /// <param name="resolveColumnType">Callback that, given a multi-part column name, returns its declared type or throws if unresolvable.</param>
    public abstract SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType);

    /// <summary>
    /// The type of the receiver <paramref name="member"/> is called on, or null
    /// where there is none to refuse the member over: a statement read for its
    /// whole binder report recorded the receiver's own name as a miss and
    /// carries it on as <c>int</c>, or a skip-mode parse met a receiver
    /// naming no column. Real reads such a receiver — <c>nosuch.m()</c>, or
    /// <c>x.nosuch.m()</c> where <c>x</c> names no source — as the qualifier
    /// of a missing function's name, Msg 4121, raised once the statement runs
    /// (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    private protected static SqlType? MemberReceiverType(Expression receiver, string member, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var recorded = batch.BindErrors?.Count ?? 0;
        SqlType type;
        try
        {
            type = receiver.GetSqlType(batch, resolveColumnType);
        }
        catch (SimulatedSqlException miss) when (receiver is Reference { ReferencedName: { Count: 1 or 2 } name } && miss.Number == (name.Count == 1 ? 207 : 4104))
        {
            return batch.IsSkipping ? null : throw SimulatedSqlException.CannotFindUserDefinedFunction(name.WithAddedPart(member));
        }
        return (batch.BindErrors?.Count ?? 0) == recorded ? type : null;
    }

    /// <summary>
    /// Real's refusal of <paramref name="member"/> called on
    /// <paramref name="receiver"/>, whose <paramref name="receiverType"/> has no
    /// members at all: Msg 258, or for an unqualified column the missing
    /// function its dotted name reads as (Msg 4121). Real raises that one as
    /// it does a missing function's, only once the statement runs — a
    /// procedure body defers it, a view's binding refuses it — so a parse in
    /// skip mode answers null (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    private protected static SimulatedSqlException? MemberlessReceiverRefusal(Expression receiver, string member, SqlType receiverType, BatchContext batch) =>
        receiver is not Reference { ReferencedName.Count: 1 } column
            ? SimulatedSqlException.CannotCallMethodsOn(SimulatedSqlException.FamilyRootName(receiverType))
            : batch.IsSkipping ? null
            : SimulatedSqlException.CannotFindUserDefinedFunction(column.ReferencedName.WithAddedPart(member));

    /// <summary>
    /// <see cref="GetSqlType"/> for a clause's own term: while a statement is
    /// read for its whole bind error report, a type check the term fails is
    /// recorded rather than thrown (see
    /// <see cref="BindErrorReport.CarriesPastTypeCheck"/>) and the term reads
    /// as <c>int</c>, so the rest of the statement binds.
    /// </summary>
    internal SqlType TypeCarryingTypeChecks(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (batch.BindErrors is not { } report)
            return this.GetSqlType(batch, resolveColumnType);
        var recorded = report.Count;
        try
        {
            return this.GetSqlType(batch, resolveColumnType);
        }
        catch (SimulatedSqlException error) when (report.CarriesPastTypeCheck(error, recorded, this))
        {
            return SqlType.Int32;
        }
    }

    /// <summary>
    /// Diagnostic-only string rendering, surfaced to debuggers via
    /// <see cref="DebuggerDisplayAttribute"/>. Production paths must not call
    /// this — they should produce purpose-built formats (Msg-shaped error
    /// text, CAST-to-varchar, etc.) instead. Kept non-public so accidental
    /// production use fails to compile.
    /// </summary>
    internal abstract string DebugDisplay();

    /// <summary>
    /// Projection nullability: whether this expression's result can be NULL.
    /// Drives the TDS COLMETADATA <c>fNullable</c> flag and the SELECT INTO
    /// destination's column declaration, which real derives identically
    /// (probe-confirmed cell for cell). The default is a conservative
    /// <see langword="true"/>; nothing SQL Server marks NOT NULL is reached by
    /// a rule, so each of the families below is its own override.
    /// </summary>
    /// <remarks>
    /// <para><b>Structural rules.</b> A direct column reference preserves the
    /// source column's declaration; a non-NULL literal is NOT NULL; a
    /// parenthesization, a <c>COLLATE</c> postfix and an <c>AS alias</c> pass
    /// their operand's answer through.</para>
    /// <para><b>Per-built-in dispositions</b>, probed one call per name — there
    /// is no rule behind them, only a table. Three groups:</para>
    /// <list type="bullet">
    /// <item><b>Always NOT NULL</b>: <c>CONCAT</c> / <c>CONCAT_WS</c> (NULL
    /// arguments are skipped, an all-NULL input yields the empty string),
    /// <c>PI</c>, the <c>GETDATE</c> family (<c>GETUTCDATE</c>,
    /// <c>SYSDATETIME</c>, <c>SYSUTCDATETIME</c>, <c>SYSDATETIMEOFFSET</c>,
    /// <c>CURRENT_TIMESTAMP</c>), <c>ROWCOUNT_BIG</c>,
    /// <c>MIN_ACTIVE_ROWVERSION</c>, <c>CURRENT_REQUEST_ID</c>,
    /// <c>CURSOR_STATUS</c>, <c>APPLOCK_TEST</c>, and every <c>@@</c> constant
    /// but <c>@@IDENTITY</c>.</item>
    /// <item><b>NOT NULL when every argument is</b>: <c>CEILING</c>,
    /// <c>FLOOR</c>, <c>ROUND</c> (all three arguments), <c>SIGN</c>,
    /// <c>RADIANS</c>, <c>GREATEST</c> / <c>LEAST</c>, and the six
    /// <c>…FROMPARTS</c> constructors.</item>
    /// <item><b>Always nullable</b>: everything else, including neighbours that
    /// read like the propagating group — <c>ABS</c>, <c>POWER</c>,
    /// <c>SQUARE</c>, <c>SQRT</c>, <c>EXP</c>, <c>LOG</c>, <c>DEGREES</c>, the
    /// trig family, <c>CHECKSUM</c>, <c>RAND</c>, <c>NEWID</c>, every date
    /// function taking a date (<c>DATEADD</c>, <c>DATEDIFF</c>,
    /// <c>DATEPART</c>, <c>YEAR</c>, <c>EOMONTH</c>, …), every string scalar
    /// (<c>LEN</c>, <c>LEFT</c>, <c>UPPER</c>, <c>REPLACE</c>, …),
    /// <c>CAST</c> / <c>CONVERT</c> / <c>PARSE</c> and their <c>TRY_</c>
    /// forms, <c>@@IDENTITY</c> / <c>SCOPE_IDENTITY</c>, and every aggregate
    /// and window function — <c>COUNT</c> included, which real marks nullable
    /// despite never returning NULL.</item>
    /// </list>
    /// <para><b>Operators.</b> Arithmetic <c>+ - * / %</c> is nullable over
    /// exact numerics, even over two NOT NULL <c>int</c>s and even for
    /// <c>1 + 1</c>. An <b>approximate</b> result is the exception: NOT NULL
    /// when both operands are and each reaches the result type losing nothing,
    /// so <c>&lt;float&gt; * &lt;int&gt;</c> is NOT NULL while
    /// <c>&lt;real&gt; * &lt;int&gt;</c> is not (<c>int</c> misses real's 24-bit
    /// mantissa) and <c>&lt;float&gt; * &lt;decimal(9, 2)&gt;</c> is not (a
    /// scaled decimal misses float's grid) — the same value-preservation test
    /// the arm rule below applies. Unary minus is a different node and stays
    /// nullable. Bitwise
    /// <c>~ &amp; | ^</c> and both concatenation operators — string / binary
    /// <c>+</c> and <c>||</c> — are NOT NULL when their operands are, which is
    /// why the inference resolves operand types (see
    /// <see cref="NullabilityContext"/>). Unary minus is arithmetic and so
    /// nullable, except over a constant real folds (<c>-1</c>, <c>-(1)</c>).</para>
    /// <para><b>The CASE family</b> — <c>CASE</c>, <c>IIF</c>, <c>COALESCE</c>,
    /// <c>NULLIF</c>, all of which desugar into one — is NOT NULL iff every
    /// surviving value arm is, with a missing <c>ELSE</c> counting as an
    /// implicit <c>ELSE NULL</c>. <b>Surviving</b> is the constant fold real
    /// applies first: an arm whose condition folds FALSE (or UNKNOWN) drops
    /// out, and an arm whose condition folds TRUE becomes the whole answer.
    /// That is what makes <c>NULLIF(1, 2)</c>, <c>COALESCE(NULL, 5)</c> and
    /// <c>CASE WHEN 1 = 1 THEN 5 END</c> NOT NULL while their unfoldable
    /// spellings stay nullable. <c>ISNULL</c> is not in this family: it is NOT
    /// NULL when <i>either</i> operand is, where <c>COALESCE</c> needs all of
    /// them (the classic ISNULL-vs-COALESCE metadata quirk).</para>
    /// <para><b>Arm conversions.</b> A surviving CASE-family arm — and every
    /// <c>GREATEST</c> / <c>LEAST</c> argument — additionally answers for the
    /// conversion the arm unification puts on it, reading nullable whenever
    /// that conversion could alter the value (see
    /// <see cref="SqlType.ConversionPreservesEveryValue"/>). That is what makes
    /// <c>COALESCE(&lt;decimal(9, 2) col&gt;, 0)</c> nullable while
    /// <c>COALESCE(&lt;decimal(9, 2) col&gt;, 0.0)</c> is NOT NULL. Set
    /// operators and a VALUES constructor unify the same way and do <i>not</i>
    /// carry the rule; <c>ISNULL</c> takes its first argument's type outright,
    /// so nothing converts there either.</para>
    /// <para>A VALUES row-constructor column is non-null iff no row supplies a
    /// nullable cell there.</para>
    /// </remarks>
    internal virtual bool ResultIsNullable(NullabilityContext context) => true;

    /// <summary>
    /// What a result's column metadata describes this expression as: the column
    /// it reads when real's compile reduces it to that read — parentheses, a
    /// <c>CAST</c> / <c>CONVERT</c> without a style / <c>TRY_CAST</c> to a
    /// nullable column's own type, a <c>COLLATE</c> naming the collation the
    /// column already has, a <c>CASE</c> / <c>IIF</c> whose constant fold
    /// leaves one arm of its own result type — and itself otherwise (probed
    /// 2026-10-17 against SQL Server 2025: <c>CAST(b AS varchar(10))</c> over a
    /// nullable <c>varchar(10)</c> column describes the column, where the same
    /// cast over a NOT NULL column, to <c>varchar(11)</c>, or with a style is an
    /// expression).
    /// </summary>
    internal virtual Expression DescribedOperand(NullabilityContext context) => this;

    /// <summary>
    /// <paramref name="operand"/> when it reduced to a column of exactly
    /// <paramref name="resultType"/> (length, collation and type alike) that
    /// the column's own nullability lets a conversion leave alone; null
    /// otherwise.
    /// </summary>
    private protected static Expression? NoOpConversionOperand(Expression operand, SqlType resultType, NullabilityContext context) =>
        operand is Expressions.Reference reference
        && context.ColumnIsNullable(reference.ReferencedName)
        && SameDescribedType(context.TypeOf(operand), resultType)
            ? operand
            : null;

    /// <summary>Whether two static types are one declared type, coercibility aside.</summary>
    private protected static bool SameDescribedType(SqlType a, SqlType b) =>
        ReferenceEquals(a, b)
        || (a.GetType() == b.GetType()
            && string.Equals(a.ToString(), b.ToString(), StringComparison.Ordinal)
            && string.Equals(a.Collation?.Name, b.Collation?.Name, StringComparison.Ordinal));

    /// <summary>
    /// Adds to <paramref name="foldedAway"/> the operands real's compile-time
    /// fold removes from this node: the CASE-family arms a constant condition
    /// decides away, the same surviving-arm rule
    /// <see cref="ResultIsNullable"/> applies. A grouped query's GROUP BY
    /// containment check runs over the folded tree, so no column under one of
    /// these is checked there (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal virtual void AddFoldedAwayOperands(NullabilityContext context, HashSet<ExpressionNode> foldedAway)
    {
    }

    /// <summary>
    /// True when this expression's result — <b>if</b> it is decimal-family —
    /// is one SQL Server reports under the <c>numeric</c> type name rather than
    /// <c>decimal</c> (JDBC <c>getColumnTypeName</c> / the TDS COLMETADATA
    /// DECIMALN-vs-NUMERICN token). The two names store identically
    /// (<c>decimal(5, 2)</c> and <c>numeric(5, 2)</c> are the same
    /// <see cref="SqlType"/>), so this is projection-time metadata only, never
    /// part of type identity — the row encoder's stored-type equality would
    /// reject inserts otherwise. Sources of the numeric name: a
    /// decimal/numeric literal (all are numeric-named), a
    /// <c>CAST</c>/<c>CONVERT … AS numeric</c>, and any arithmetic or
    /// decimal-returning function that carries a numeric-named operand. A
    /// bare <c>decimal</c> keyword, integer operands, and — until declared
    /// per-column reported names are modeled — a decimal-typed column do NOT force it
    /// (probe-confirmed against SQL Server 2025: <c>10.0 + 1</c> → numeric,
    /// <c>d + 1</c> → decimal, <c>SUM(d)</c> → decimal). Callers gate on the
    /// result actually being <see cref="DecimalSqlType"/>; the flag is
    /// meaningless for non-decimal results and defaults to <see langword="false"/>.
    /// </summary>
    internal virtual bool ResultReportsNumeric => false;

    /// <summary>
    /// The levels real's compile counts down this node's chain of operators —
    /// a flat <c>a + b + c …</c> one per term — and 1 for any other node
    /// (<see cref="RejectChainDepth"/>).
    /// </summary>
    internal virtual int ChainDepth => 1;

    /// <summary>
    /// How deep real's compile takes a chain of operators before its stack
    /// gives out with Msg 8631: 3,030 terms of <c>+</c> run and 3,031 fail, one
    /// fewer for each function call, sign, <c>CASE</c>, comparison or derived
    /// table around the chain and two fewer in a scalar subquery, parentheses
    /// counting nothing; a shift chain stops two terms sooner (probed
    /// 2026-10-25 against SQL Server 2025).
    /// </summary>
    internal const int ChainDepthLimit = 3030;

    /// <summary>
    /// How many postfix operations — a call's argument list, <c>AT TIME
    /// ZONE</c>, a method call — real chains onto one operand before Msg 8631,
    /// one fewer in each level around the chain (probed 2026-10-25 against SQL
    /// Server 2025: a <c>CAST</c> followed by 3,027 <c>AT TIME ZONE</c> runs
    /// and by 3,028 fails).
    /// </summary>
    private const int PostfixChainLimit = 3028;

    /// <summary>
    /// Raises Msg 8631 where <paramref name="expression"/>'s chain is deeper,
    /// under the <paramref name="enclosing"/> levels around it, than real's
    /// compile goes (<see cref="ChainDepthLimit"/>), as a statement nesting a
    /// flat chain of thousands of terms gets on real.
    /// </summary>
    internal static void RejectChainDepth(Expression expression, int enclosing)
    {
        if (enclosing + expression.ChainDepth > ChainDepthLimit)
            throw SimulatedSqlException.ServerStackLimitReached();
    }

    /// <summary>
    /// Counts <paramref name="levels"/> more levels around what parses next
    /// (<see cref="ParserContext.ExpressionDepth"/>), until the returned guard
    /// is disposed.
    /// </summary>
    internal static ParserScope<int> EnterExpressionLevels(ParserContext context, int levels) =>
        ParserScope.Enter(ref context.ExpressionDepth, context.ExpressionDepth + levels);

    /// <summary>
    /// The user alias type the result carries, which real reports as the
    /// column's user type (<c>sys.columns.user_type_id</c>, describe's
    /// <c>user_type_name</c>): a reference to an alias-typed column, variable
    /// or function return, and what passes one through unchanged — ISNULL's
    /// checked operand, arms that all agree, MAX / MIN / SUM and the value
    /// window functions, a scalar subquery's column. Computing anything
    /// (arithmetic, CAST, a string function, COLLATE, COALESCE, NULLIF,
    /// CHOOSE) drops it (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal virtual Schemas.AliasType? ResultAliasType => null;

    /// <summary>
    /// The schema collection a typed <c>xml</c> result carries (see
    /// <see cref="XmlTyping"/>); the default for an untyped one or any other
    /// type.
    /// </summary>
    internal virtual XmlTyping ResultXmlTyping => default;

    /// <summary>
    /// The typing the <c>xml</c> arms of a value-selecting form share — a bare
    /// NULL and an arm of another type don't count — which their
    /// unification (<see cref="PromoteValueArms"/>) has already required them
    /// to agree on.
    /// </summary>
    internal static XmlTyping SharedXmlTyping(params ReadOnlySpan<Expression?> arms)
    {
        foreach (var arm in arms)
        {
            if (arm is not null && !IsUntypedNullLiteral(arm) && arm.ResultXmlTyping is { IsTyped: true } typing)
                return typing;
        }
        return default;
    }

    /// <summary>
    /// The alias every typed arm of <paramref name="arms"/> carries, if they
    /// agree; a bare NULL arm doesn't count.
    /// </summary>
    internal static Schemas.AliasType? SharedAliasType(params ReadOnlySpan<Expression?> arms)
    {
        Schemas.AliasType? shared = null;
        var typedArms = 0;
        for (var i = 0; i < arms.Length; i++)
        {
            var arm = arms[i];
            if (arm is null || IsUntypedNullLiteral(arm))
                continue;
            var alias = arm.ResultAliasType;
            if (alias is null || (typedArms++ > 0 && !ReferenceEquals(shared, alias)))
                return null;
            shared = alias;
        }
        return shared;
    }

    /// <summary>
    /// The arm a value-selecting form (<c>CASE</c>, <c>COALESCE</c>, <c>IIF</c>,
    /// <c>ISNULL</c>, <c>CHOOSE</c>, <c>GREATEST</c> / <c>LEAST</c>) takes its
    /// numeric-or-decimal name from: the first one of decimal family, so
    /// <c>COALESCE(CAST(1 AS decimal(5, 1)), 2.0)</c> is decimal and the reverse
    /// numeric (probed 2026-09-24). Arithmetic differs — any numeric operand
    /// names its result. Null when no arm is decimal-family.
    /// </summary>
    /// <remarks>
    /// Takes the arms' types as the form's own typing computed them, since
    /// typing an arm again here would type everything nested in it twice per
    /// level, and a nested chain of these forms in exponential time.
    /// </remarks>
    private protected static Expression? FirstDecimalArm(ReadOnlySpan<Expression> arms, ReadOnlySpan<SqlType?> armTypes)
    {
        for (var i = 0; i < arms.Length; i++)
        {
            if (!IsUntypedNullLiteral(arms[i]) && armTypes[i] is DecimalSqlType)
                return arms[i];
        }
        return null;
    }

    /// <summary>
    /// A <c>CREATE RULE</c> predicate's variable, recorded for the one-variable
    /// check and read as a reference: the enforcing site's resolver answers
    /// every reference with the value being written.
    /// </summary>
    private static Reference RuleVariable(List<string> ruleVariables, AtPrefixedString variable)
    {
        if (!ruleVariables.Exists(seen => string.Equals(seen, variable.Value, StringComparison.OrdinalIgnoreCase)))
            ruleVariables.Add(variable.Value);
        return new Reference(variable.Value);
    }

    /// <summary>
    /// Records a freshly-built <see cref="Reference"/> against
    /// <see cref="ParserContext.ColumnReferencesParsed"/> — and against
    /// <see cref="ParserContext.FromSourceColumnSink"/> when a FROM source's
    /// arguments are being read — and returns it, so both stay a one-token
    /// change at each construction site inside the primary-expression switch.
    /// </summary>
    private static Reference Counted(ParserContext context, Reference reference)
    {
        context.ColumnReferencesParsed++;
        // The reference is recorded rather than its name: the dotted parts are
        // appended to `ReferencedName` after construction, so the whole
        // multi-part name only exists once the postfix loop is done with it.
        context.FromSourceColumnSink?.Add(reference);
        context.PartialScopeReferences?.Add(reference);
        if (context.ScalarOnlyOperand)
            context.ScalarOnlyColumnReference ??= reference;
        return reference;
    }

    /// <summary>
    /// Returns true when <paramref name="expression"/> is a bare <c>NULL</c>
    /// literal at the syntactic level — that is, the keyword <c>NULL</c>
    /// optionally wrapped in any number of parentheses. A typed NULL like
    /// <c>CAST(NULL AS int)</c> is NOT a bare NULL (it's a <see cref="Cast"/>
    /// expression carrying a typed value). Used by <see cref="CaseExpression"/>
    /// and <see cref="Iif"/> to enforce SQL Server's Msg 8133 rule: every
    /// result expression in a CASE specification being a bare NULL is a
    /// compile-time error, but a single explicitly-typed NULL among the
    /// branches satisfies the rule.
    /// </summary>
    internal static bool IsBareNullLiteral(Expression expression) => expression switch
    {
        Parenthesized p => IsBareNullLiteral(p.Wrapped),
        Value v => v.Constant.IsNull,
        _ => false,
    };

    /// <summary>
    /// Whether <paramref name="expression"/> is a <b>NULL constant</b> — the
    /// operand shape real SQL Server settles a comparison against while
    /// compiling, without ever looking at the other side (see
    /// <see cref="BooleanExpression"/>'s comparison folding). That is the
    /// <c>NULL</c> keyword, seen through parentheses, unary minus and a
    /// <c>CAST</c> / <c>CONVERT</c> wrapper — every one of those probe-confirmed
    /// to fold (<c>CAST(NULL AS int) &gt; &lt;overflowing expression&gt;</c>
    /// answers no rows where the expression alone raises Msg 8115).
    /// <para>
    /// A NULL that <em>arithmetic</em> produced is deliberately not one:
    /// real leaves <c>NULL + 1</c> and <c>CAST(NULL AS int) + 1</c> — and
    /// <c>NULLIF(1, 1)</c> — as ordinary operands and raises the other side's
    /// error, so the narrower syntactic reading matches it and never folds a
    /// comparison real evaluates.
    /// </para>
    /// </summary>
    internal static bool IsNullConstant(Expression expression)
    {
        while (true)
        {
            switch (expression)
            {
                case Value value:
                    return value.IsLiteral && value.Constant.IsNull;
                // Unary minus isn't a PureConversionOperand (it computes), but
                // real folds `-CAST(NULL AS int)` all the same.
                case Negate negate:
                    expression = negate.Operand;
                    break;
                default:
                    if (expression.PureConversionOperand is not { } inner)
                        return false;
                    expression = inner;
                    break;
            }
        }
    }

    /// <summary>
    /// <paramref name="operand"/> as a type-pair legality check sees it: its
    /// type, whether it spells a <c>decimal</c> as <c>numeric</c>, and — when
    /// it is a column of the query level being compiled — the object and
    /// column Msg 260 names, read from the scope the parser has installed.
    /// </summary>
    internal static TypePairOperand PairOperand(Expression operand, SqlType type, BatchContext batch)
    {
        while (operand is Parenthesized parenthesized)
            operand = parenthesized.Wrapped;

        if (operand is Reference reference && batch.Parser.ScopeSources is { } sources)
        {
            // The operand is typed already, so an ambiguous name has raised.
            if (Selection.TryResolveSourceColumn(sources, reference.ReferencedName) is var (sourceIndex, columnIndex)
                && (sources[sourceIndex].WrittenObjectName ?? sources[sourceIndex].Qualifier) is { } table)
            {
                return new TypePairOperand(type, operand, table, sources[sourceIndex].ColumnNames[columnIndex]);
            }
        }

        return new TypePairOperand(type, operand);
    }

    /// <summary>
    /// Significant-digit count when <paramref name="expression"/> is (or wraps,
    /// through parentheses or unary minus) a non-negative integer literal —
    /// e.g. <c>3</c>, <c>-3</c>, <c>-(3)</c>, <c>- -3</c> all report <c>1</c>;
    /// <c>0</c> for anything that isn't a literal (a column, <c>CAST(3 AS int)</c>,
    /// <c>3 + 4</c>). A negated integer literal stays a signed integer literal
    /// in SQL Server's decimal-arithmetic sizing (probe-confirmed:
    /// <c>10.0/-3</c> → <c>numeric(8, 6)</c>, same as <c>10.0/3</c>). The
    /// promotion sites size such an operand as <c>numeric(digit_count, 0)</c>
    /// when it meets a decimal partner. A conditional real settles while
    /// compiling is the literal it comes to: <c>NULLIF(4, 0)</c>,
    /// <c>COALESCE(4, col)</c>, <c>IIF(1 = 1, 4, 5)</c>, though not
    /// <c>ISNULL(4, 0)</c> (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static int IntegerLiteralDigits(Expression expression) => expression switch
    {
        Value v => v.IntegerLiteralDigitCount,
        Parenthesized p => IntegerLiteralDigits(p.Wrapped),
        Negate n => IntegerLiteralValue(n.Operand) is null ? 0 : IntegerLiteralDigits(n.Operand),
        NamedExpression named => IntegerLiteralDigits(named.Inner),
        Coalesce { SettledArm: { } arm } => IntegerLiteralDigits(arm),
        Iif { SettledArm: { } arm } => IntegerLiteralDigits(arm),
        CaseExpression { SettledArm: { } arm } => IntegerLiteralDigits(arm),
        NullIf { IsSettled: true } nullIf => IntegerLiteralDigits(nullIf.First),
        _ => 0,
    };

    /// <summary>
    /// The signed value of an <c>int</c>-typed integer literal, seen through
    /// the same wrappers <see cref="IntegerLiteralDigits"/> walks (a leading
    /// unary <c>+</c> never reaches the tree — <c>ParsePrimary</c> drops it),
    /// or <see langword="null"/> when the expression is anything else: a
    /// column, a variable, a <c>CAST</c>, an arithmetic result, or a literal
    /// whose own type isn't <c>int</c> (a decimal literal, or an integer
    /// literal past int's range, which is <c>numeric(digit_count, 0)</c>).
    /// The negation is computed in <c>long</c> so <c>-(-2147483648)</c>
    /// reports a value outside int's range rather than wrapping.
    /// <para><c>NULLIF</c>'s result-narrowing rule is the one reader — see
    /// <see cref="Expressions.NullIf"/>.</para>
    /// </summary>
    internal static long? IntegerLiteralValue(Expression expression) => expression switch
    {
        Value { IsLiteral: true, Constant: { IsNull: false } constant } when constant.Type == SqlType.Int32 => constant.AsInt32,
        Parenthesized p => IntegerLiteralValue(p.Wrapped),
        Negate n => IntegerLiteralValue(n.Operand) is long value ? -value : null,
        NamedExpression named => IntegerLiteralValue(named.Inner),
        _ => null,
    };

    /// <summary>
    /// True when <paramref name="expression"/> is (or wraps, through
    /// parentheses) the bare untyped <c>NULL</c> keyword, or a reference to a
    /// derived source's column that holds nothing else, which real types as
    /// that same NULL wherever it is read (probed 2026-12-17 against SQL Server
    /// 2025: twenty-six string-function slots, <c>CASE</c>, <c>COALESCE</c> and
    /// <c>ISNULL</c> each answer a derived NULL column as they answer the
    /// keyword). Such a reference is known only once its sources are bound
    /// (<see cref="Reference.ReadsUntypedNull"/>), so a check made while
    /// parsing sees the keyword alone and needs its bind-time twin.
    /// Distinct from <see cref="IsBareNullLiteral"/>: this excludes a typed
    /// NULL constant (<c>@@REMSERVER</c>). Used by the common-type promotion
    /// sites so an untyped NULL yields to any typed sibling rather than forcing
    /// its placeholder <see cref="SqlType.Int32"/> onto the result.
    /// </summary>
    internal static bool IsUntypedNullLiteral(Expression expression) => expression switch
    {
        NamedExpression named => IsUntypedNullLiteral(named.Inner),
        Parenthesized p => IsUntypedNullLiteral(p.Wrapped),
        Value v => v.IsUntypedNull,
        Reference r => r.ReadsUntypedNull,
        _ => false,
    };

    /// <summary>
    /// The result type of a <c>CASE</c>, <c>IIF</c> or <c>COALESCE</c> whose
    /// arm real settled while compiling (<paramref name="settledArm"/>, null
    /// when none is): the arm's own type, in the unified collation, when it is
    /// a string or binary of the unified type's kind short of <c>max</c> — so
    /// <c>CASE WHEN 1 = 1 THEN 'ab' ELSE 'abcde' END</c> is <c>varchar(2)</c>
    /// and <c>IIF(1 = 1, CAST('a' AS char(5)), CAST('b' AS varchar(2)))</c>
    /// <c>char(5)</c> — and <paramref name="unified"/> otherwise: a number,
    /// a date, an arm of the other string kind, one meeting a <c>max</c>
    /// sibling, or fixed-length arms alone, which pad to the longest, keeps the
    /// unification (probed 2026-10-06 and 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static SqlType SettledArmType(Expression? settledArm, SqlType unified, ReadOnlySpan<Expression> arms, ReadOnlySpan<SqlType?> armTypes)
    {
        if (settledArm is null || IsUntypedNullLiteral(settledArm) || SqlType.IsMaxLength(unified) || unified is CharSqlType or NCharSqlType or BinarySqlType)
            return unified;
        var at = 0;
        while (!ReferenceEquals(arms[at], settledArm))
            at++;
        var armType = armTypes[at]!;
        return armType.PairClass != unified.PairClass || armType.PairClass is not (TypePairClass.AnsiString or TypePairClass.UnicodeString or TypePairClass.Binary) || SqlType.IsMaxLength(armType)
            ? unified
            : unified.Collation is { } collation ? armType.WithCollation(collation, unified.Coercibility) : armType;
    }

    /// <summary>
    /// Joint-envelope common type across a set of value arms — the shared
    /// promotion seam for <c>CASE</c> / <c>COALESCE</c> / <c>IIF</c>. Untyped
    /// NULL arms yield to their typed siblings (all-NULL → <see cref="SqlType.Int32"/>),
    /// and integer-literal arms are sized by digit count against a decimal
    /// sibling. See <see cref="SqlType.PromoteBranches"/>.
    /// <para>Two string arms whose collations can't resolve raise
    /// <strong>Msg 457</strong> naming the <c>CASE</c> operator — real reports
    /// the unification failure there for <c>COALESCE</c> too (probe-confirmed:
    /// <c>COALESCE</c> desugars to <c>CASE</c>, so its message says
    /// <c>CASE</c>), while <c>ISNULL</c>, which takes the first argument's
    /// collation outright rather than unifying, never conflicts. <c>CHOOSE</c>
    /// names itself (probed 2026-10-02 against SQL Server 2025).</para>
    /// <para>Each arm's type comes back in <paramref name="armTypes"/> (null
    /// for an untyped NULL) for the form's other reads of its arms
    /// (<see cref="FirstDecimalArm"/>, <see cref="SettledArmType"/>), which
    /// type nothing again.</para>
    /// </summary>
    internal static SqlType PromoteValueArms(ReadOnlySpan<Expression> arms, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, out SqlType?[] armTypes, string operatorName = "CASE")
    {
        var branches = new (SqlType, int, Expression)[arms.Length];
        armTypes = new SqlType?[arms.Length];
        var count = 0;
        SqlType? stringSoFar = null;
        for (var i = 0; i < arms.Length; i++)
        {
            var arm = arms[i];
            if (IsUntypedNullLiteral(arm))
                continue;
            var armType = armTypes[i] = arm.GetSqlType(batch, resolveColumnType);
            if (armType.Category == SqlTypeCategory.String)
            {
                if (stringSoFar is { } accumulated && accumulated != armType)
                {
                    // Right-then-left naming, matching every other collation
                    // conflict message: the arm being folded in is named first.
                    stringSoFar = UnresolvedCollation.Settle(SqlType.Promote(accumulated, armType), accumulated, armType, operatorName);
                }
                else
                {
                    stringSoFar = armType;
                }
            }
            branches[count++] = (armType, IntegerLiteralDigits(arm), arm);
        }
        var promoted = SqlType.PromoteBranches(branches.AsSpan(0, count));
        // xml arms must agree on their schema collection and DOCUMENT facet,
        // an untyped arm included (probed 2026-10-15 against SQL Server 2025).
        if (promoted is XmlSqlType)
        {
            XmlTyping? first = null;
            foreach (var (armType, _, arm) in branches.AsSpan(0, count))
            {
                if (armType is not XmlSqlType)
                    continue;
                var typing = arm.ResultXmlTyping;
                if (first is { } settled && settled != typing)
                    throw SimulatedSqlException.XmlTypingMismatch("CASE");
                first = typing;
            }
        }
        // The width / family promotion above resolves collation pairwise on its
        // own and settles on one when it can't; re-stamp the unresolved marker
        // the arm fold produced so the conflict survives into the result type.
        return stringSoFar is not null && UnresolvedCollation.On(stringSoFar) is { } unresolved && promoted.Category == SqlTypeCategory.String
            ? unresolved.Mark(promoted)
            : promoted;
    }

    /// <summary>
    /// Whether unifying <paramref name="arm"/> onto <paramref name="promoted"/>
    /// inserts a conversion real reports as nullable — one that could alter the
    /// value. The CASE family and <c>GREATEST</c> / <c>LEAST</c> apply this to
    /// each surviving value arm on top of the arm's own nullability; an untyped
    /// <c>NULL</c> arm carries no value to convert and is skipped. See
    /// <see cref="SqlType.ConversionPreservesEveryValue"/> for the rule and
    /// <see cref="ResultIsNullable"/> for the family it belongs to.
    /// </summary>
    private protected static bool ArmConversionIsNullable(Expression arm, SqlType promoted, NullabilityContext context) =>
        !IsUntypedNullLiteral(arm) && !SqlType.ConversionPreservesEveryValue(context.TypeOf(arm), promoted);

    /// <summary>
    /// Whether a <c>CASE</c>, <c>IIF</c> or <c>COALESCE</c> over constants
    /// alone, which real folds whole, carries the arm it settled on
    /// (<paramref name="settledArm"/>) into a <c>max</c> type: real types that
    /// folded constant nullable, so <c>CASE WHEN 1 = 1 THEN 'ab' ELSE CAST('x'
    /// AS varchar(max)) END</c> is, where the same arms beside a NOT NULL
    /// <c>varchar(max)</c> column aren't (probed 2026-10-06 against SQL Server
    /// 2025).
    /// </summary>
    private protected static bool FoldsIntoMaxConstant(Expression? settledArm, ReadOnlySpan<Expression?> arms, SqlType promoted, NullabilityContext context)
    {
        if (settledArm is null || !SqlType.IsMaxLength(promoted) || SqlType.IsMaxLength(context.TypeOf(settledArm)))
            return false;
        foreach (var arm in arms)
        {
            if (arm is not null && !context.TryFold(arm, out _))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Calls <paramref name="visit"/> with the name of every column reference in
    /// this expression, in source order, including those inside a predicate it
    /// carries (a <c>CASE</c> condition). The walk stops at an aggregate or a
    /// window function, whose operands are read in another phase than the
    /// expression around them, and never enters a subquery, which binds in its
    /// own scope.
    /// </summary>
    internal void VisitColumnReferences(Action<MultiPartName> visit) =>
        this.VisitColumnReferences(ref visit, static (name, ref visit) => visit(name));

    /// <summary>
    /// <see cref="VisitColumnReferences(Action{MultiPartName})"/> with the
    /// visitor's state passed by reference, so a static visitor allocates
    /// nothing and a struct state carries its results back to the caller.
    /// </summary>
    internal void VisitColumnReferences<TState>(ref TState state, ColumnVisitor<TState> visit)
    {
        var walk = (State: state, Visit: visit);
        this.Walk(ref walk, static (node, shape, ref walk) =>
        {
            if (node is AggregateExpression or WindowExpression)
                return false;
            if (shape.Column is { } name)
                walk.Visit(name, ref walk.State);
            return true;
        });
        state = walk.State;
    }

    /// <summary>Whether <see cref="VisitColumnReferences(Action{MultiPartName})"/> meets any column reference.</summary>
    internal bool ReadsAnyColumn()
    {
        var found = false;
        this.VisitColumnReferences(ref found, static (_, ref found) => found = true);
        return found;
    }

    /// <summary>
    /// <see cref="VisitColumnReferences(Action{MultiPartName})"/> with the
    /// visitor's <see cref="ColumnReferenceVisitor.CoversSubtree"/> asked at
    /// each expression node, this one included, so a subtree it answers for is
    /// never entered.
    /// </summary>
    internal void VisitColumnReferences(ColumnReferenceVisitor visit) =>
        this.Walk(ref visit, static (node, shape, ref visit) =>
        {
            if (node is AggregateExpression or WindowExpression)
                return false;
            if (visit.CoversSubtree?.Invoke(node) == true)
                return false;
            if (visit.OnSubquery is { } onSubquery)
            {
                foreach (var local in shape.Locals)
                {
                    if (local is Selection inner)
                        onSubquery(inner);
                }
            }
            if (shape.Column is { } name)
                visit.OnReference(name);
            return true;
        });

    /// <summary>
    /// True when this expression's tree reads a variable anywhere. Used by
    /// <c>STRING_SPLIT</c>'s <c>enable_ordinal</c> gate, which must reject
    /// every variable-bearing shape (real SQL Server: Msg 8748 —
    /// probe-confirmed the wrapped forms <c>CAST(@v AS int)</c>, <c>@v + 0</c>,
    /// and <c>(@v)</c> all reject, not just a bare <c>@v</c>) while still
    /// accepting constant expressions like <c>CAST(1 AS int)</c> / <c>(1)</c> /
    /// <c>1 + 0</c>. A runtime-eval probe can't see the variable (its slot is
    /// declared in the batch), so the detection is a static parse-tree walk.
    /// </summary>
    internal bool ContainsVariableReference
    {
        get
        {
            var found = false;
            this.Walk((node, _) =>
            {
                found |= node is VariableReference;
                return !found;
            });
            return found;
        }
    }

    /// <summary>
    /// When this expression is a deterministic, side-effect-free pass-through of
    /// a single operand — a <c>CAST</c> / <c>CONVERT</c> (their value operand) or
    /// a parenthesization — returns that operand; <see langword="null"/>
    /// otherwise. Such a node is value-stable exactly when its operand is, so the
    /// index-seek planner (<c>Selection.Execution.IndexSeek.cs</c>) peels these
    /// to decide whether a WHERE value side is row-invariant and safe to evaluate
    /// once for a seek. Matches real SQL Server keeping <c>col = CAST(&lt;const&gt;
    /// AS …)</c> sargable (probe-confirmed: integer / decimal widenings seek).
    /// </summary>
    internal virtual Expression? PureConversionOperand => null;

    /// <summary>
    /// The type a <c>CAST</c> / <c>CONVERT</c> without a style converts its
    /// <see cref="PureConversionOperand"/> to; null for every other node. A
    /// conversion to the operand's own type passes a masked column's function
    /// through where any other takes <c>default()</c> (see <see cref="DataMask"/>).
    /// </summary>
    internal virtual SqlType? ConversionTarget => null;

    /// <summary>
    /// The children whose values this node's value is computed from, when that
    /// is not all of them — a <c>CASE</c>'s arms without its input and compare
    /// values, a window function's operands without its ordering. Null means
    /// every child counts. Read by <see cref="DataMask"/>, since a masked
    /// column read only to compare or order leaves the result unmasked.
    /// </summary>
    internal virtual ExpressionNode?[]? MaskValueChildren => null;

    /// <summary>
    /// True when this expression's value is fixed across a single table scan —
    /// it reads no column, so it evaluates to the same result for every row.
    /// Literals, variables, and parameters qualify; column references and
    /// anything reaching a column (directly or through an operand) don't. The
    /// default is a conservative <see langword="false"/>: an unrecognized node is
    /// assumed row-dependent, so only nodes that explicitly opt in (and prove
    /// their operands do too) are treated as constant. Consumed by the
    /// catalog-view predicate-pushdown detector
    /// (<c>Selection.Execution.cs::DetectCatalogPushdown</c>) to decide whether a
    /// WHERE equality's comparand can be evaluated once and pushed into a catalog
    /// row generator; a false negative only forgoes the optimization, so the safe
    /// direction is to under-claim.
    /// </summary>
    internal virtual bool IsRowIndependent => false;

    /// <summary>
    /// Whether this is NULL of a row whose columns <paramref name="isNull"/>
    /// accepts are: a column, or
    /// arithmetic, a sign or a conversion over one. No function counts, as none
    /// does to real where it makes an outer join an inner one (probed
    /// 2026-12-30 against SQL Server 2025, <c>UPPER</c>).
    /// </summary>
    internal virtual bool IsNullWith(Predicate<Expressions.Reference> isNull) => false;

    /// <summary>
    /// True when this expression may be evaluated on a worker thread while the
    /// statement that owns it is executing — it reads only the row handed to it
    /// plus immutable plan and database state, writes nothing on the
    /// <see cref="BatchContext"/> or the connection, and drives no machinery
    /// (subquery execution, module invocation, sequence bookkeeping) that is
    /// single-writer by construction. Consumed by the parallel grouped
    /// accumulation in <c>Selection.Execution.AggregateParallel.cs</c>, which
    /// declines the whole statement when any consumer-side expression answers
    /// <see langword="false"/>.
    /// <para>
    /// The default is <b>deny</b>, and deliberately so: an unrecognized node
    /// declines rather than being assumed pure, so a built-in added later is
    /// safe until someone proves otherwise. Nodes opt in one at a time and
    /// prove their operands do too. Coverage therefore grows with use — an
    /// absent override costs a serial execution, never a wrong answer.
    /// </para>
    /// </summary>
    internal virtual bool ParallelSafe => false;

    /// <summary>
    /// <see cref="ParallelSafe"/> folded over an operand array — the shape the
    /// variadic nodes (<c>COALESCE</c>, <c>CONCAT</c>, <c>GREATEST</c> /
    /// <c>LEAST</c>, a <c>CASE</c>'s arms) answer with.
    /// </summary>
    private protected static bool AllParallelSafe(Expression[] operands)
    {
        foreach (var operand in operands)
        {
            if (!operand.ParallelSafe)
                return false;
        }
        return true;
    }

    /// <summary>
    /// <see cref="ParallelSafe"/> folded over a predicate array — a searched
    /// <c>CASE</c>'s <c>WHEN</c> conditions.
    /// </summary>
    private protected static bool AllParallelSafe(BooleanExpression[] predicates)
    {
        foreach (var predicate in predicates)
        {
            if (!predicate.ParallelSafe)
                return false;
        }
        return true;
    }

    /// <summary>
    /// True when real SQL Server folds this expression to a constant at
    /// compile time — a literal, a parenthesization or unary minus over one,
    /// arithmetic / concatenation / <c>CAST</c> / <c>CONVERT</c> /
    /// <c>COALESCE</c> / <c>COLLATE</c> over such operands, a <c>CASE</c>
    /// whose conditions and arms are all constant, and a call to one of
    /// <see cref="ConstantFolding.IsFoldedBuiltIn"/>'s built-ins over constant
    /// arguments. Narrower than <see cref="IsRowIndependent"/>, which also
    /// admits variables and parameters. Consumed by the ORDER BY parsers'
    /// Msg 408 (statement) and Msg 5308 / 5309 (<c>OVER</c> /
    /// <c>WITHIN GROUP</c>) gates: real rejects a folded term, while a
    /// variable, a subquery, a UDF call and any function reading server or
    /// session state all sort fine (probe-confirmed — <c>@v + 1</c>,
    /// <c>(SELECT 1)</c>, <c>GETDATE()</c>, <c>@@SPID</c>, <c>ISNULL(NULL, 1)</c>
    /// are all accepted, <c>'x'</c> / <c>1 + 0</c> / <c>CAST(1 AS int)</c> /
    /// <c>COALESCE(NULL, 1)</c> / <c>ABS(-1)</c> / <c>LEN('abc')</c> are not).
    /// </summary>
    internal bool IsWrittenConstant => this.FoldedOverConstantArguments || this.IsStructuralConstant;

    /// <summary>
    /// Set by <see cref="ResolveBuiltIn"/> (and <c>CaseExpression.ParseCase</c>)
    /// when the node is a call real folds and every argument parsed inside it
    /// was itself a written constant. The decision is recorded at parse time
    /// because the operand fields live on ~50 unrelated built-in classes with
    /// no shared shape to walk.
    /// </summary>
    private protected bool FoldedOverConstantArguments;

    /// <summary>
    /// The structural half of <see cref="IsWrittenConstant"/>: node kinds that
    /// answer from their own operands rather than from a parse-time mark.
    /// The default is a conservative <see langword="false"/>, so a node that
    /// doesn't opt in is assumed non-constant and the gates under-reject
    /// rather than refusing a term real accepts.
    /// </summary>
    private protected virtual bool IsStructuralConstant => false;

    /// <summary>
    /// Whether this is a computation over non-NULL literals alone, which real
    /// types NOT NULL however it evaluates — an overflow or a divide by zero
    /// included, since a NULL operand would have propagated NULL rather than
    /// raising. Read by the <c>COUNT(&lt;NOT NULL expression&gt;)</c> reduction
    /// (see <c>Selection.ReduceConstantCounts</c>), which is the one place the
    /// distinction from the projection-metadata nullability
    /// (<see cref="ResultIsNullable"/>, where arithmetic claims nullable even
    /// over two literals) is observable. The default is a conservative
    /// <see langword="false"/>: a shape that doesn't opt in keeps evaluating
    /// its argument, which is what real does for everything nullable.
    /// </summary>
    internal virtual bool IsNonNullConstantComputation => false;

    /// <summary>
    /// The shared nesting budget (see <see cref="ParserContext.NestingDepth"/>)
    /// before Msg 191, in units fine enough that each construct's cost puts
    /// its own limit exactly where real's is: 1,015 nested parentheses or
    /// stacked signs, 1,013 nested function calls, 168 nested scalar
    /// subqueries, 100 nested derived tables and 339 chained signed factors
    /// pass, one more of each fails, and real's mixtures of them — derived
    /// tables or signed factors around parentheses or subqueries — land on
    /// the same side (probed 2026-10-24 against SQL Server 2025). Real weighs
    /// a function call by whether it is the innermost construct, which a sum
    /// can't follow: 1,000 parentheses around 14 calls fail there and pass
    /// here. A thread whose stack runs out first meets
    /// <see cref="EnsureParseStack"/>'s Msg 8631 instead.
    /// </summary>
    private const int MaxNestingDepth = 1_000_000;

    /// <summary>Shared-budget cost of one grouped-expression paren level, or of one stacked sign.</summary>
    private const int ParenNestingCost = 985;

    /// <summary>Shared-budget cost of one function-call argument-list level.</summary>
    private const int FunctionCallNestingCost = 987;

    /// <summary>Shared-budget cost of one scalar-subquery level.</summary>
    private const int SubqueryNestingCost = 5950;

    /// <summary>Shared-budget cost of one derived table's body.</summary>
    internal const int DerivedTableNestingCost = 9950;

    /// <summary>Shared-budget cost of one unary sign, which nests its operand.</summary>
    private const int SignNestingCost = ParenNestingCost;

    /// <summary>
    /// What a sign's operand chain adds to its cost once it reads a factor
    /// past its first (see <see cref="ParseSignedOperand"/>).
    /// </summary>
    private const int SignedChainNestingCost = 1965;

    /// <summary>
    /// Charges <paramref name="cost"/> to the shared nesting budget for the
    /// construct about to parse, refunded as the returned guard is disposed:
    /// Msg 191 past <see cref="MaxNestingDepth"/>, and Msg 8631 where the
    /// thread's stack runs out first.
    /// </summary>
    internal static ParserScope<int> EnterNesting(ParserContext context, int cost)
    {
        EnsureParseStack();
        var depth = context.NestingDepth + cost;
        return depth > MaxNestingDepth
            ? throw SimulatedSqlException.StatementNestedTooDeeply()
            : ParserScope.Enter(ref context.NestingDepth, depth);
    }

    /// <summary>
    /// Parses one of the conditional-family built-ins with
    /// <c>NEXT VALUE FOR</c> refused inside it (real's Msg 11741, which names
    /// <c>CASE</c> / <c>CHOOSE</c> / <c>COALESCE</c> / <c>IIF</c> /
    /// <c>ISNULL</c> / <c>NULLIF</c>). The refusal covers every part of the
    /// construct real does — a simple <c>CASE</c>'s input expression and its
    /// <c>WHEN</c> operands as much as the <c>THEN</c> / <c>ELSE</c> arms
    /// (probe-confirmed). <c>CHOOSE</c> is named in the message text but
    /// <em>accepts</em> a reference on real, so it doesn't route through here.
    /// </summary>
    private static Expression ParseConditional(ParserContext context, Func<ParserContext, Expression> parse)
    {
        using var rejection = context.EnterNextValueForScope(NextValueForScope.Conditional);
        using var lazy = ParserScope.Enter(ref context.LeavesConstantsToRows, true);
        return parse(context);
    }

    /// <summary>
    /// Parses a subquery body with <c>NEXT VALUE FOR</c> refused inside it
    /// (real's Msg 11719 — see <see cref="ParserContext.NextValueForRejection"/>).
    /// A subquery is one of the constructs real's message names, and the
    /// refusal holds for the body's whole parse rather than only its clauses.
    /// </summary>
    /// <param name="context">Manages the overall parsing state.</param>
    /// <param name="position">
    /// <see cref="QueryPosition.Exists"/> for the query an <c>EXISTS</c> tests,
    /// whose select list is never read.
    /// </param>
    internal static Selection ParseSubqueryRejectingNextValueFor(ParserContext context, QueryPosition position = QueryPosition.Subquery)
    {
        // Every subquery shape funnels through here — the scalar form, EXISTS,
        // the quantified comparisons and IN — so this is where an operand that
        // admits only scalar expressions refuses one, ahead of the body's own
        // parse so its columns can't be mistaken for the operand's.
        if (context.ScalarOnlyOperand)
            throw ScalarOnlyOperandError(context);
        if (context.InOutputItem)
            throw SimulatedSqlException.SubqueryInOutputClause();
        if (context.InScalarDefinition)
            throw SimulatedSqlException.SubqueriesNotAllowedInThisContext();
        Selection subquery;
        using (context.EnterNextValueForScope(NextValueForScope.Nested))
        {
            subquery = Selection.Parse(context, QueryScope.Nested(position, context.OuterTypeResolver));
        }

        // Msg 1033: a subquery is one of the five constructs the message names,
        // so its ORDER BY needs a companion TOP / OFFSET / FETCH — the same
        // test the view, CTE and derived-table bodies run. Every subquery shape
        // funnels through here, so the scalar form, EXISTS, the quantified
        // comparisons and IN all take it (probe-confirmed 2026-08-06).
        if (subquery.HasOrderBy && !subquery.HasTopOrOffsetOrFetch)
            throw SimulatedSqlException.OrderByInvalidInCte();

        return subquery;
    }

    /// <summary>
    /// The diagnostic an operand that admits only scalar expressions raises,
    /// picked by what the left-to-right reading met first: a column reference
    /// already recorded outranks the construct now being refused, since real
    /// reports <c>PRINT bbb + (SELECT 1)</c> as Msg 128 and
    /// <c>PRINT (SELECT 1) + bbb</c> as Msg 1046.
    /// </summary>
    internal static SimulatedSqlException ScalarOnlyOperandError(ParserContext context) =>
        context.ScalarOnlyColumnReference is { } reference
            ? SimulatedSqlException.NameNotPermittedInThisContext(reference.ReferencedName.ToString())
            : SimulatedSqlException.SubqueriesNotAllowedInThisContext();

    /// <summary>
    /// Parses a grouped expression starting at the opening <c>(</c>. Two
    /// shapes share the leading paren: a parenthesized expression
    /// (<c>(1 + 2)</c>, parses as <see cref="Parenthesized"/>) or a scalar
    /// subquery (<c>(SELECT col FROM t)</c>, parses as
    /// <see cref="ScalarSubqueryExpression"/>). Dispatch is by peeking the
    /// token immediately after <c>(</c>: a <c>SELECT</c> keyword routes to
    /// the subquery path; anything else falls through to the standard
    /// parenthesized form. Both leave the cursor on the closing <c>)</c>,
    /// matching the lookahead contract <see cref="Parse"/> expects. Each level
    /// charges the shared nesting budget before recursing
    /// (<see cref="EnterNesting"/>).
    /// </summary>
    private static Expression ParseGroupedExpression(ParserContext context)
    {
        context.MoveNextRequired();
        // `((SELECT 1) UNION (SELECT 2))` is a subquery too, over a set
        // operation of parenthesized branches; `((SELECT 1))` stays a
        // parenthesized subquery, each level spending its nesting budget.
        var isSubquery = context.Token switch
        {
            ReservedKeyword { Keyword: Keyword.Select } => true,
            Operator { Character: '(' } => Selection.LeadsParenthesizedQuery(context, closeCounts: false),
            _ => false,
        };
        using var nesting = EnterNesting(context, isSubquery ? SubqueryNestingCost : ParenNestingCost);
        using var subqueryLevels = EnterExpressionLevels(context, isSubquery ? 2 : 0);
        if (isSubquery)
        {
            var inner = ParseSubqueryRejectingNextValueFor(context);
            context.SubqueriesParsed++;
            return inner.Schema.Length != 1
                ? throw SimulatedSqlException.SubqueryNotIntroducedWithExists()
                : context.Token is not Operator { Character: ')' }
                    ? throw SimulatedSqlException.SyntaxErrorNear(context)
                    : (Expression)new ScalarSubqueryExpression(inner);
        }

        var grouped = Expression.Parse(context);
        return context.Token is not Operator { Character: ')' }
            ? throw SimulatedSqlException.SyntaxErrorNear(context)
            : new Parenthesized(grouped);
    }

    /// <summary>
    /// Parses an ODBC escape sequence (cursor on the opening <c>{</c>), leaving
    /// the cursor on the closing <c>}</c>:
    /// <list type="bullet">
    /// <item><c>{d '…'}</c> / <c>{ts '…'}</c> → a <c>datetime</c> literal;
    /// <c>{t '…'}</c> → a <c>datetime</c> on the current date (matching real
    /// SQL Server's time-escape semantics); <c>{guid '…'}</c> →
    /// <c>uniqueidentifier</c>.</item>
    /// <item><c>{fn NAME(args)}</c> → the mapped built-in scalar function
    /// (ODBC-specific names like <c>UCASE</c>/<c>LCASE</c>/<c>LENGTH</c> are
    /// renamed to their T-SQL equivalents; names already matching a T-SQL
    /// built-in pass through).</item>
    /// </list>
    /// </summary>
    internal static Expression ParseOdbcEscape(ParserContext context)
    {
        if (context.GetNextRequired() is not Name escapeToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var escape = escapeToken.Value;

        if (BuiltInToken.Equals(escape, "fn"))
        {
            // The escape names its function by a word T-SQL may reserve too —
            // LEFT, RIGHT, INSERT, USER, TRUNCATE, CURRENT_TIMESTAMP.
            var functionName = context.GetNextRequired() switch
            {
                Name name => name.Value,
                ReservedKeyword keyword => keyword.Source.ToString(),
                _ => throw SimulatedSqlException.SyntaxErrorNear(context),
            };
            if (context.GetNextRequired() is not Operator { Character: '(' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextRequired();
            var call = ParseOdbcOnlyFunction(functionName, context)
                ?? ParseCallArguments(Counted(context, new Reference(MapOdbcFunctionName(functionName))), context);
            return context.Token is not Operator { Character: ')' } || context.GetNextRequired() is not Operator { Character: '}' }
                ? throw SimulatedSqlException.SyntaxErrorNear(context)
                : call;
        }

        // Typed-literal escapes: the payload is a single string literal.
        var targetType =
            BuiltInToken.Equals(escape, "d") || BuiltInToken.Equals(escape, "ts") || BuiltInToken.Equals(escape, "t") ? (SqlType)SqlType.DateTime
            : BuiltInToken.Equals(escape, "guid") ? SqlType.UniqueIdentifier
            : throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Literal literal)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var value = Expressions.Cast.ApplyCoercion(literal.Value, targetType, null);
        // The {t} time escape resolves to the current date plus the given time
        // (probe-confirmed against SQL Server 2025); a plain datetime coercion
        // of a time-only string lands on 1900-01-01, so re-home it onto today.
        if (BuiltInToken.Equals(escape, "t") && !value.IsNull)
            value = Storage.SqlValue.FromDateTime(DateTime.UtcNow.Date + value.AsDateTime.TimeOfDay);
        return context.GetNextRequired() is not Operator { Character: '}' }
            ? throw SimulatedSqlException.SyntaxErrorNear(context)
            : new Value(value);
    }

    /// <summary>
    /// Maps an ODBC <c>{fn NAME}</c> scalar-function name to its T-SQL
    /// equivalent. Only the ODBC-distinct spellings are renamed; a name that is
    /// already a T-SQL built-in (CONCAT, LEFT, CEILING, …) passes through
    /// unchanged and resolves normally. An ODBC function with no same-shaped
    /// T-SQL rename parses through <see cref="ParseOdbcOnlyFunction"/> first,
    /// and one neither handles falls to the normal not-a-built-in path.
    /// </summary>
    private static string MapOdbcFunctionName(string name) =>
        BuiltInToken.Equals(name, "UCASE") ? "UPPER"
        : BuiltInToken.Equals(name, "LCASE") ? "LOWER"
        : BuiltInToken.Equals(name, "LENGTH") ? "LEN"
        : BuiltInToken.Equals(name, "LOCATE") ? "CHARINDEX"
        : BuiltInToken.Equals(name, "REPEAT") ? "REPLICATE"
        : BuiltInToken.Equals(name, "IFNULL") ? "ISNULL"
        : BuiltInToken.Equals(name, "INSERT") ? "STUFF"
        : BuiltInToken.Equals(name, "NOW") ? "GETDATE"
        : BuiltInToken.Equals(name, "ATAN2") ? "ATN2"
        : BuiltInToken.Equals(name, "DAYOFMONTH") ? "DAY"
        : BuiltInToken.Equals(name, "USER") ? "USER_NAME"
        : BuiltInToken.Equals(name, "DATABASE") ? "DB_NAME"
        : name;

    /// <summary>
    /// Parses an ODBC <c>{fn NAME(args)}</c> function no T-SQL built-in takes
    /// the same arguments as, from the token after its <c>(</c>, as the call
    /// real rewrites it to (probed 2026-10-26 against SQL Server 2025): the
    /// date-part shorthands as <c>DATEPART</c> / <c>DATENAME</c> of their
    /// part, <c>DAYOFWEEK</c> and <c>WEEK</c> following <c>DATEFIRST</c> as
    /// those do, <c>MOD</c> as <c>%</c>, <c>TRUNCATE</c> as
    /// <c>ROUND(x, y, 1)</c>, <c>OCTET_LENGTH</c> and <c>BIT_LENGTH</c> as
    /// <c>DATALENGTH</c> in bytes and in bits, <c>TIMESTAMPADD</c> /
    /// <c>TIMESTAMPDIFF</c> as <c>DATEADD</c> / <c>DATEDIFF</c> of an ODBC
    /// interval, <c>CONVERT(value, SQL_type)</c> as a cast to the type the
    /// ODBC name stands for, and the clock as text (<see cref="OdbcClockText"/>).
    /// Null for any other name.
    /// </summary>
    private static Expression? ParseOdbcOnlyFunction(string name, ParserContext context)
    {
        Span<char> uppercaseName = stackalloc char[name.Length];
        _ = name.ToUpperInvariant(uppercaseName);
        switch (uppercaseName)
        {
            case "BIT_LENGTH":
                return new Multiply(new DataLength(context), new Value(SqlValue.FromInt32(8)));
            case "CONVERT":
                return Expressions.Cast.OdbcConvert(context);
            case "CURDATE":
                return context.Token is Operator { Character: ')' } ? new OdbcClockText(context, OdbcClock.Date, takesPrecision: false) : throw SimulatedSqlException.FunctionRequiresNArguments("CURDATE", 0);
            case "CURRENT_DATE":
                return new OdbcClockText(context, OdbcClock.Date, takesPrecision: false);
            case "CURRENT_TIME":
                return new OdbcClockText(context, OdbcClock.Time, takesPrecision: true);
            case "CURRENT_TIMESTAMP":
                return new OdbcClockText(context, OdbcClock.Timestamp, takesPrecision: true);
            case "CURTIME":
                return context.Token is Operator { Character: ')' } ? new OdbcClockText(context, OdbcClock.Time, takesPrecision: false) : throw SimulatedSqlException.FunctionRequiresNArguments("CURTIME", 0);
            case "DAYNAME":
                return new DateName(context, DatePartKind.Weekday, "weekday");
            case "DAYOFWEEK":
                return new DatePart(context, DatePartKind.Weekday, "weekday");
            case "DAYOFYEAR":
                return new DatePart(context, DatePartKind.DayOfYear, "dayofyear");
            case "HOUR":
                return new DatePart(context, DatePartKind.Hour, "hour");
            case "MINUTE":
                return new DatePart(context, DatePartKind.Minute, "minute");
            case "MOD":
                var dividend = Parse(context);
                return context.Token is not Operator { Character: ',' }
                    ? throw SimulatedSqlException.SyntaxErrorNear(context)
                    : new Modulus(dividend, Parse(context.MoveNextRequiredReturnSelf()));
            case "MONTHNAME":
                return new DateName(context, DatePartKind.Month, "month");
            case "OCTET_LENGTH":
                return new DataLength(context);
            case "QUARTER":
                return new DatePart(context, DatePartKind.Quarter, "quarter");
            case "SECOND":
                return new DatePart(context, DatePartKind.Second, "second");
            case "TIMESTAMPADD":
                return new DateAdd(context, odbcInterval: true);
            case "TIMESTAMPDIFF":
                return new DateDiff.Standard(context, odbcInterval: true);
            case "TRUNCATE":
                return new Round(context, truncating: true);
            case "WEEK":
                return new DatePart(context, DatePartKind.Week, "week");
            default:
                return null;
        }
    }

    /// <summary>
    /// Notes a side-effecting built-in inside a function body being bound at
    /// <c>CREATE</c> — real's Msg 443, which embeds the name the way the
    /// catalog spells it (probe-confirmed: lower-case, but
    /// <c>'Crypt_Gen_Random'</c>). The date / time built-ins are allowed here
    /// although the indexed-view battery rejects them as nondeterministic, so
    /// this set is side effects, not nondeterminism.
    /// </summary>
    private static void RecordSideEffectingBuiltIn(string name, ParserContext context)
    {
        if (context.Batch.FunctionBodyShape is null)
            return;

        Span<char> upper = stackalloc char[name.Length];
        var length = name.ToUpperInvariant(upper);
        var operatorName = length switch
        {
            4 => upper[..length] is "RAND" ? "rand" : null,
            5 => upper[..length] is "NEWID" ? "newid" : null,
            15 => upper[..length] is "NEWSEQUENTIALID" ? "newsequentialid" : null,
            16 => upper[..length] is "CRYPT_GEN_RANDOM" ? "Crypt_Gen_Random" : null,
            _ => null,
        };
        if (operatorName is not null)
            FunctionBodyShape.NoteSideEffect(context.Batch, operatorName, FunctionBodyShape.BuiltInOperatorState);
    }

    /// <summary>
    /// Every <c>@@</c> function but the five that report the last statement's
    /// or cursor's outcome and the transaction count opens the statement's
    /// transaction (probed 2026-09-28 against SQL Server 2025); see
    /// <see cref="OpensStatementTransaction(ReadOnlySpan{char})"/>.
    /// </summary>
    private static AtAtKeyword MarkOpeningAtAt(ParserContext context, AtAtKeyword keyword)
    {
        if (BlocksSimpleParameterization(keyword))
            context.SimpleParameterizationBlocked = true;
        if (keyword is not (AtAtKeyword.CursorRows or AtAtKeyword.Error or AtAtKeyword.FetchStatus or AtAtKeyword.RowCount or AtAtKeyword.TranCount))
            context.Batch.CurrentStatement.MarkOpensTransaction();
        return keyword;
    }

    private static Expression OpensStatementTransaction(ParserContext context, Expression expression)
    {
        context.Batch.CurrentStatement.MarkOpensTransaction();
        return expression;
    }

    /// <summary>
    /// The built-ins real opens the statement's transaction for, which
    /// <c>XACT_STATE()</c> reads as 1 (probed 2026-09-28 against SQL Server
    /// 2025): the metadata, security and session families, and a scattering
    /// of others — <c>CONCAT</c>, <c>CHOOSE</c>, <c>DATENAME</c>, the
    /// <c>…FROMPARTS</c> constructors — where their neighbours (<c>IIF</c>,
    /// <c>DATEPART</c>, <c>GETDATE</c>, <c>LEN</c>) open none.
    /// </summary>
    private static bool OpensStatementTransaction(ReadOnlySpan<char> uppercaseName) => uppercaseName switch
    {
        "APP_NAME" or "ASSEMBLYPROPERTY" or "ASYMKEY_ID" or "CERTENCODED" or "CERT_ID"
            or "CHANGE_TRACKING_CURRENT_VERSION" or "CHOOSE" or "COLLATIONPROPERTY" or "COLUMNPROPERTY"
            or "COLUMNS_UPDATED" or "COL_LENGTH" or "COL_NAME" or "CONCAT" or "CONCAT_WS"
            or "CONNECTIONPROPERTY" or "CONTEXT_INFO" or "CRYPT_GEN_RANDOM" or "CURRENT_REQUEST_ID"
            or "CURRENT_TRANSACTION_ID" or "DATABASEPROPERTY" or "DATABASEPROPERTYEX"
            or "DATABASE_PRINCIPAL_ID" or "DATEFROMPARTS" or "DATENAME" or "DATETIME2FROMPARTS"
            or "DATETIMEFROMPARTS" or "DATETIMEOFFSETFROMPARTS" or "DB_ID" or "DB_NAME"
            or "DECRYPTBYPASSPHRASE" or "DIFFERENCE" or "ENCRYPTBYPASSPHRASE" or "FILEGROUP_ID"
            or "FILEGROUP_NAME" or "FILEPROPERTY" or "FILE_ID" or "FILE_NAME"
            or "FULLTEXTCATALOGPROPERTY" or "FULLTEXTSERVICEPROPERTY" or "GETANSINULL" or "GREATEST"
            or "HASHBYTES" or "HAS_DBACCESS" or "HAS_PERMS_BY_NAME" or "HOST_ID" or "HOST_NAME"
            or "IDENT_CURRENT" or "IDENT_INCR" or "IDENT_SEED" or "INDEXKEY_PROPERTY" or "INDEXPROPERTY"
            or "INDEX_COL" or "ISDATE" or "IS_MEMBER" or "IS_ROLEMEMBER" or "IS_SRVROLEMEMBER"
            or "KEY_ID" or "LEAST" or "LOGINPROPERTY" or "OBJECTPROPERTY" or "OBJECTPROPERTYEX"
            or "OBJECT_DEFINITION" or "OBJECT_ID" or "OBJECT_NAME" or "OBJECT_SCHEMA_NAME"
            or "ORIGINAL_DB_NAME" or "ORIGINAL_LOGIN" or "PARSENAME" or "PWDENCRYPT" or "SCHEMA_ID"
            or "SCHEMA_NAME" or "SCOPE_IDENTITY" or "SERVERPROPERTY" or "SESSIONPROPERTY"
            or "SESSION_CONTEXT" or "SMALLDATETIMEFROMPARTS" or "SOUNDEX" or "SQL_VARIANT_PROPERTY"
            or "STATS_DATE" or "SUSER_ID" or "SUSER_NAME" or "SUSER_SID" or "SUSER_SNAME"
            or "SYMKEYPROPERTY" or "TIMEFROMPARTS" or "TRIGGER_NESTLEVEL" or "TYPEPROPERTY" or "TYPE_ID"
            or "TYPE_NAME" or "USER_ID" or "USER_NAME" or "USER_SID" => true,
        _ => false,
    };

    /// <summary>The <c>@@</c> functions real's simple parameterization declines a statement for (probed 2026-10-04 against SQL Server 2025).</summary>
    internal static bool BlocksSimpleParameterization(AtAtKeyword keyword) =>
        keyword is AtAtKeyword.Dbts or AtAtKeyword.Error or AtAtKeyword.FetchStatus or AtAtKeyword.Identity
            or AtAtKeyword.NestLevel or AtAtKeyword.ProcId or AtAtKeyword.RowCount;

    /// <summary>
    /// The built-ins real's simple parameterization declines a statement for,
    /// so a literal elsewhere in it stays a literal and its errors keep lines of
    /// their own (probed 2026-10-04 and 2027-01-01 against SQL Server 2025, by
    /// each one's showplan and by the line of an error beside it): most
    /// string, date-part and JSON functions among them, where the
    /// arithmetic, conversion and metadata built-ins outside this list
    /// parameterize. Read through <see cref="ParserContext.SimpleParameterizationBlocked"/>.
    /// </summary>
    internal static bool BlocksSimpleParameterization(ReadOnlySpan<char> uppercaseName) => uppercaseName switch
    {
        "APPLOCK_MODE" or "ASSEMBLYPROPERTY" or "BASE64_DECODE" or "BASE64_ENCODE" or "BINARY_CHECKSUM" or "BIT_COUNT"
            or "CEILING" or "CHARINDEX" or "CHECKSUM" or "CHOOSE" or "COLLATIONPROPERTY" or "CONCAT" or "CONCAT_WS"
            or "CONNECTIONPROPERTY" or "CONTEXT_INFO" or "CURRENT_TRANSACTION_ID" or "CURSOR_STATUS"
            or "DATABASEPROPERTYEX" or "DATALENGTH" or "DATEADD" or "DATEDIFF" or "DATEDIFF_BIG" or "DATEFROMPARTS"
            or "DATENAME" or "DATEPART" or "DATETIME2FROMPARTS" or "DATETIMEFROMPARTS" or "DATETIMEOFFSETFROMPARTS"
            or "DATETRUNC" or "DATE_BUCKET" or "DAY" or "DIFFERENCE" or "EDGE_ID_FROM_PARTS" or "EDIT_DISTANCE"
            or "EDIT_DISTANCE_SIMILARITY" or "ERROR_LINE" or "ERROR_MESSAGE" or "ERROR_NUMBER" or "ERROR_PROCEDURE"
            or "ERROR_SEVERITY" or "ERROR_STATE" or "FORMATMESSAGE" or "GETANSINULL" or "GET_BIT"
            or "GRAPH_ID_FROM_EDGE_ID" or "GRAPH_ID_FROM_NODE_ID" or "GREATEST" or "HASHBYTES" or "IDENT_CURRENT"
            or "IDENT_INCR" or "IDENT_SEED" or "ISDATE" or "ISJSON" or "ISNULL" or "ISNUMERIC"
            or "JARO_WINKLER_DISTANCE" or "JARO_WINKLER_SIMILARITY" or "JSON_ARRAY" or "JSON_CONTAINS" or "JSON_MODIFY"
            or "JSON_OBJECT" or "JSON_PATH_EXISTS" or "JSON_QUERY" or "JSON_VALUE" or "LEAST" or "LEFT" or "LEFT_SHIFT"
            or "LEN" or "LOWER" or "LTRIM" or "MONTH" or "NODE_ID_FROM_PARTS" or "OBJECTPROPERTYEX"
            or "OBJECT_DEFINITION" or "OBJECT_ID" or "OBJECT_ID_FROM_EDGE_ID" or "OBJECT_ID_FROM_NODE_ID" or "PARSE"
            or "PATINDEX" or "PWDENCRYPT" or "RAND" or "REGEXP_COUNT" or "REGEXP_INSTR" or "REGEXP_LIKE"
            or "REGEXP_REPLACE" or "REGEXP_SUBSTR" or "REPLACE" or "REPLICATE" or "REVERSE" or "RIGHT" or "RIGHT_SHIFT"
            or "ROWCOUNT_BIG" or "RTRIM" or "SCHEMA_ID" or "SCHEMA_NAME" or "SERVERPROPERTY" or "SESSION_CONTEXT"
            or "SET_BIT" or "SMALLDATETIMEFROMPARTS" or "SOUNDEX" or "SPACE" or "SQL_VARIANT_PROPERTY" or "STR"
            or "STRING_ESCAPE" or "STUFF" or "SUBSTRING" or "SWITCHOFFSET" or "TIMEFROMPARTS" or "TODATETIMEOFFSET"
            or "TRANSLATE" or "TRIM" or "TRY_PARSE" or "TYPE_ID" or "UPPER" or "VECTOR_DISTANCE" or "XACT_STATE"
            or "YEAR" => true,
        _ => false,
    };

    private static Expression ResolveBuiltIn(string name, ParserContext context)
    {
        Span<char> uppercaseName = stackalloc char[name.Length];
        RecordSideEffectingBuiltIn(name, context);
        _ = name.ToUpperInvariant(uppercaseName);
        if (OpensStatementTransaction(uppercaseName))
            context.Batch.CurrentStatement.MarkOpensTransaction();
        if (BlocksSimpleParameterization(uppercaseName))
            context.SimpleParameterizationBlocked = true;
        BuiltInArity.Check(uppercaseName, name, context);
        BuiltInArity.CheckWindowClauses(uppercaseName, context);
        if (context.FlagsNonAnsi)
            FipsFlagger.FlagFunction(context, uppercaseName, context.PreviousTokenEnd - name.Length);
        if (!ConstantFolding.IsFoldedBuiltIn(uppercaseName))
            return ResolveBuiltInCore(uppercaseName, name, context);

        // A folded call's arguments parse inside its own frame: the flag comes
        // back false the moment any of them isn't a written constant.
        using var foldable = ParserScope.Enter(ref context.FoldableArguments, true);
        var call = ResolveBuiltInCore(uppercaseName, name, context);
        if (context.FoldableArguments)
            call.FoldedOverConstantArguments = true;
        return call;
    }

    /// <summary>
    /// Dispatches an uppercased built-in name to its expression parser,
    /// raising Msg 195 when no built-in answers to it.
    /// </summary>
    /// <remarks>
    /// A call's arguments parse inside its expression's constructor, below this
    /// frame, so every level of nested calls holds the dispatch on the stack.
    /// Each name length dispatches in a method of its own to keep that frame
    /// one length's: unoptimized code gives every arm's temporaries slots of
    /// their own, and the whole table in one method made each level several
    /// times as deep.
    /// </remarks>
    private static Expression ResolveBuiltInCore(ReadOnlySpan<char> uppercaseName, string name, ParserContext context) =>
        uppercaseName.Length switch
        {
            2 => ResolveBuiltInOfLength2(uppercaseName, context),
            3 => ResolveBuiltInOfLength3(uppercaseName, context),
            4 => ResolveBuiltInOfLength4(uppercaseName, context),
            5 => ResolveBuiltInOfLength5(uppercaseName, context),
            6 => ResolveBuiltInOfLength6(uppercaseName, context),
            7 => ResolveBuiltInOfLength7(uppercaseName, context),
            8 => ResolveBuiltInOfLength8(uppercaseName, context),
            9 => ResolveBuiltInOfLength9(uppercaseName, context),
            10 => ResolveBuiltInOfLength10(uppercaseName, context),
            11 => ResolveBuiltInOfLength11(uppercaseName, context),
            12 => ResolveBuiltInOfLength12(uppercaseName, context),
            13 => ResolveBuiltInOfLength13(uppercaseName, context),
            14 => ResolveBuiltInOfLength14(uppercaseName, context),
            15 => ResolveBuiltInOfLength15(uppercaseName, context),
            16 => ResolveBuiltInOfLength16(uppercaseName, context),
            17 => ResolveBuiltInOfLength17(uppercaseName, context),
            18 => ResolveBuiltInOfLength18(uppercaseName, context),
            19 => ResolveBuiltInOfLength19(uppercaseName, context),
            20 => ResolveBuiltInOfLength20(uppercaseName, context),
            21 => ResolveBuiltInOfLength21(uppercaseName, name, context),
            22 => ResolveBuiltInOfLength22(uppercaseName, context),
            23 => ResolveBuiltInOfLength23(uppercaseName, context),
            24 => ResolveBuiltInOfLength24(uppercaseName, context),
            31 => ResolveBuiltInOfLength31(uppercaseName, context),
            33 => ResolveBuiltInOfLength33(uppercaseName, context),
            34 => ResolveBuiltInOfLength34(uppercaseName, context),
            _ => null
        } ?? throw (BuiltInToken.EqualsAny(name, "fn_builtin_permissions", "fn_helpcollations", "fn_listextendedproperty", "fn_my_permissions", "fn_validate_plan_guide", "fn_virtualfilestats")
            ? SimulatedSqlException.UnrecognizedSystemFunction(name)
            : SimulatedSqlException.UnrecognizedBuiltInFunction(name));

#pragma warning disable CA1859 // A length one built-in answers to keeps the dispatch's signature rather than that built-in's type.
    private static Expression? ResolveBuiltInOfLength2(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "PI" => new Pi(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength3(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "ABS" => new AbsoluteValue(context),
        "AVG" => AggregateExpression.Parse(context, AggregateKind.Avg),
        "COS" => new TrigFunction(context, TrigKind.Cos),
        "COT" => new TrigFunction(context, TrigKind.Cot),
        "DAY" => new DatePart(context, DatePartKind.Day, "day"),
        "EXP" => new Exp(context),
        "IIF" => ParseConditional(context, static c => new Iif(c)),
        "LAG" => WindowExpression.ParseLag(context),
        "LEN" => new Length(context),
        "LOG" => new Log(context),
        "MAX" => AggregateExpression.Parse(context, AggregateKind.Max),
        "MIN" => AggregateExpression.Parse(context, AggregateKind.Min),
        "SIN" => new TrigFunction(context, TrigKind.Sin),
        "STR" => new Str(context),
        "SUM" => AggregateExpression.Parse(context, AggregateKind.Sum),
        "TAN" => new TrigFunction(context, TrigKind.Tan),
        "VAR" => AggregateExpression.Parse(context, AggregateKind.Var),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength4(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "ACOS" => new TrigFunction(context, TrigKind.Acos),
        "ASIN" => new TrigFunction(context, TrigKind.Asin),
        "ATAN" => new TrigFunction(context, TrigKind.Atan),
        "ATN2" => new Atn2(context),
        "CAST" => new Cast(context),
        "CHAR" => new CharFromCode(context),
        "LEAD" => WindowExpression.ParseLead(context),
        "LEFT" => new Left(context),
        "RAND" => new Rand(context),
        "RANK" => WindowExpression.ParseRank(context),
        "SIGN" => new Sign(context),
        "SQRT" => new Sqrt(context),
        "TRIM" => new Trim(context),
        "VARP" => AggregateExpression.Parse(context, AggregateKind.VarP),
        "YEAR" => new DatePart(context, DatePartKind.Year, "year"),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength5(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "ASCII" => new Ascii(context),
        "COUNT" => AggregateExpression.Parse(context, AggregateKind.Count),
        "DB_ID" => new DbId(context),
        "FLOOR" => new Floor(context),
        "LEAST" => new GreatestLeast(context, isLeast: true),
        "LOG10" => new Log10(context),
        "LOWER" => new Lower(context),
        "LTRIM" => new LeftTrim(context),
        "MATCH" => MatchPredicate.RejectMisplaced(context),
        "MONTH" => new DatePart(context, DatePartKind.Month, "month"),
        "NCHAR" => new NCharFromCode(context),
        "NEWID" => new NewId(context),
        "NTILE" => WindowExpression.ParseNTile(context),
        "PARSE" => new ParseFunction(context, tryMode: false),
        "POWER" => new Power(context),
        "RIGHT" => new Right(context),
        "ROUND" => new Round(context),
        "RTRIM" => new RightTrim(context),
        "SPACE" => new Space(context),
        "STDEV" => AggregateExpression.Parse(context, AggregateKind.Stdev),
        "STUFF" => new Stuff(context),
        "UPPER" => new Upper(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength6(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "CHOOSE" => new Choose(context),
        "CONCAT" => new StringConcat(context, StringConcatKind.Concat),
        "FORMAT" => new Format(context),
        "ISDATE" => new IsDate(context),
        "ISJSON" => new IsJson(context),
        "ISNULL" => ParseConditional(context, static c => new IsNullExpression(c)),
        "KEY_ID" => new CryptographicFunction(context, CryptographicFunctionKind.KeyId),
        "NULLIF" => ParseConditional(context, static c => new NullIf(c)),
        "SQUARE" => new TrigFunction(context, TrigKind.Square),
        "STDEVP" => AggregateExpression.Parse(context, AggregateKind.StdevP),
        "UNISTR" => new Unistr(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength7(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "CEILING" => new Ceiling(context),
        "CERT_ID" => new CryptographicFunction(context, CryptographicFunctionKind.CertId),
        "CONVERT" => new ConvertExpression(context, tryMode: false),
        "DATEADD" => new DateAdd(context),
        "DB_NAME" => new DbName(context),
        "DEGREES" => new Degrees(context),
        "EOMONTH" => new EOMonth(context),
        "FILE_ID" => new FileId(context, extended: false),
        "GETDATE" => new CurrentTimeFunction(context, CurrentTimeKind.GetDate),
        "GET_BIT" => new GetBit(context),
        "HOST_ID" => new HostId(context),
        "PRODUCT" => AggregateExpression.Parse(context, AggregateKind.Product),
        "RADIANS" => new Radians(context),
        "REPLACE" => new Replace(context),
        "REVERSE" => new Reverse(context),
        "SET_BIT" => new SetBit(context),
        "SOUNDEX" => new Soundex(context),
        "TEXTPTR" => new TextPointer(context),
        "TYPE_ID" => new TypeId(context),
        "UNICODE" => new UnicodeCodepoint(context),
        "USER_ID" => new PrincipalIdLookup(context, PrincipalIdKind.UserId),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength8(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "APP_NAME" => new AppName(context),
        "CHECKSUM" => new Checksum(context, isBinary: false),
        "COALESCE" => ParseConditional(context, static c => new Coalesce(c)),
        "COL_NAME" => new ColName(context),
        "COMPRESS" => new Compress(context),
        "DATEDIFF" => new DateDiff.Standard(context),
        "DATENAME" => new DateName(context),
        "DATEPART" => new DatePart(context),
        "GREATEST" => new GreatestLeast(context, isLeast: false),
        "GROUPING" => new Grouping(context),
        "KEY_GUID" => new CryptographicFunction(context, CryptographicFunctionKind.KeyGuid),
        "KEY_NAME" => new CryptographicFunction(context, CryptographicFunctionKind.KeyName),
        "PATINDEX" => new PatIndex(context),
        "SUSER_ID" => new PrincipalIdLookup(context, PrincipalIdKind.SUserId),
        "TRY_CAST" => new Cast(context, tryMode: true),
        "USER_SID" => new UserSid(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength9(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "BIT_COUNT" => new BitCount(context),
        "CHARINDEX" => new CharIndex(context),
        "CONCAT_WS" => new StringConcat(context, StringConcatKind.ConcatWs),
        "COUNT_BIG" => AggregateExpression.Parse(context, AggregateKind.CountBig),
        "CUME_DIST" => WindowExpression.ParseCumeDist(context),
        "DATETRUNC" => new DateTrunc(context),
        "EVENTDATA" => new EventDataFunction(context),
        "FILE_IDEX" => new FileId(context, extended: true),
        "FILE_NAME" => new FileNameLookup(context),
        "HASHBYTES" => new HashBytes(context),
        "HOST_NAME" => new HostName(context),
        "INDEX_COL" => new IndexCol(context),
        "ISNUMERIC" => new IsNumeric(context),
        "IS_MEMBER" => new RoleMemberCheck(context, serverScope: false),
        "OBJECT_ID" => new ObjectId(context),
        "ODBCSCALE" => new OdbcScale(context),
        "PARSENAME" => new ParseName(context),
        "QUOTENAME" => new QuoteName(context),
        "REPLICATE" => new Replicate(context),
        "SCHEMA_ID" => new SchemaId(context),
        "SUBSTRING" => new Substring(context),
        "SUSER_SID" => new SUserSid(context),
        "TEXTVALID" => new TextValid(context),
        "TRANSLATE" => new Translate(context),
        "TRY_PARSE" => new ParseFunction(context, tryMode: true),
        "TYPE_NAME" => new TypeName(context),
        "USER_NAME" => new UserName(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength10(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "ASYMKEY_ID" => new CryptographicFunction(context, CryptographicFunctionKind.AsymKeyId),
        "COL_LENGTH" => new ColLength(context),
        "DATALENGTH" => new DataLength(context),
        "DECOMPRESS" => new Decompress(context),
        "DENSE_RANK" => WindowExpression.ParseDenseRank(context),
        "DIFFERENCE" => new Difference(context),
        "ERROR_LINE" => new ErrorLineFunction(context),
        "GETUTCDATE" => new CurrentTimeFunction(context, CurrentTimeKind.GetUtcDate),
        "IDENT_INCR" => new IdentSeedIncrement(context, isSeed: false),
        "IDENT_SEED" => new IdentSeedIncrement(context, isSeed: true),
        "JSON_ARRAY" => new JsonArray(context),
        "JSON_QUERY" => new JsonQuery(context),
        "JSON_VALUE" => new JsonValue(context),
        "LAST_VALUE" => WindowExpression.ParseLastValue(context),
        "LEFT_SHIFT" => new BitShift(context, isLeftShift: true),
        "PWDCOMPARE" => new PwdCompare(context),
        "PWDENCRYPT" => new PwdEncrypt(context),
        "ROW_NUMBER" => WindowExpression.ParseRowNumber(context),
        "SID_BINARY" => new SidBinary(context),
        "SIGNBYCERT" => new CryptographicFunction(context, CryptographicFunctionKind.SignByCert),
        "STATS_DATE" => new StatsDate(context),
        "STRING_AGG" => AggregateExpression.Parse(context, AggregateKind.StringAgg),
        "SUSER_NAME" => new SUserName(context, isSidVariant: false),
        "XACT_STATE" => new XactState(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength11(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "CERTENCODED" => new CertificateFunction(context, isPrivateKey: false),
        "DATE_BUCKET" => new DateBucket(context),
        "ERROR_STATE" => new ErrorStateFunction(context),
        "FIRST_VALUE" => WindowExpression.ParseFirstValue(context),
        "GETANSINULL" => new GetAnsiNull(context),
        // Real folds an argument-less GROUPING_ID() to the literal 0,
        // anywhere — WHERE and a query with no GROUP BY included — so
        // ORDER BY GROUPING_ID() is Msg 108's position 0 (probed
        // 2026-10-15 against SQL Server 2025).
        "GROUPING_ID" => context.Token is Operator { Character: ')' }
            ? new Value(SqlValue.FromInt32(0), integerLiteralDigitCount: 1)
            : new GroupingId(context),
        "JSON_MODIFY" => new JsonModify(context),
        "JSON_OBJECT" => new JsonObject(context),
        "OBJECT_NAME" => new ObjectName(context),
        "PERMISSIONS" => new Permissions(context),
        "RIGHT_SHIFT" => new BitShift(context, isLeftShift: false),
        "SCHEMA_NAME" => new SchemaName(context),
        "SUSER_SNAME" => new SUserName(context, isSidVariant: true),
        "SYSDATETIME" => new CurrentTimeFunction(context, CurrentTimeKind.SysDateTime),
        "TRY_CONVERT" => new ConvertExpression(context, tryMode: true),
        "VECTOR_NORM" => new VectorNorm(context, normalize: false),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength12(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "APPLOCK_MODE" => new AppLockMode(context),
        "APPLOCK_TEST" => new AppLockTest(context),
        "CERTPROPERTY" => new CryptographicFunction(context, CryptographicFunctionKind.CertProperty),
        "CHECKSUM_AGG" => AggregateExpression.Parse(context, AggregateKind.ChecksumAgg),
        "CONTEXT_INFO" => new ContextInfoFunction(context),
        "DATEDIFF_BIG" => new DateDiff.Big(context),
        "DECRYPTBYKEY" => new CryptographicFunction(context, CryptographicFunctionKind.DecryptByKey),
        "ENCRYPTBYKEY" => new CryptographicFunction(context, CryptographicFunctionKind.EncryptByKey),
        "ERROR_NUMBER" => new ErrorNumberFunction(context),
        "FILEGROUP_ID" => new FilegroupId(context),
        "FILEPROPERTY" => new FileProperty(context),
        "HAS_DBACCESS" => new HasDbAccess(context),
        "PERCENT_RANK" => WindowExpression.ParsePercentRank(context),
        "REGEXP_COUNT" => RegexpScalar.ParseCall(context, RegexpScalarKind.Count),
        "REGEXP_INSTR" => RegexpScalar.ParseCall(context, RegexpScalarKind.Instr),
        "ROWCOUNT_BIG" => new RowCountBig(context),
        "SWITCHOFFSET" => new SwitchOffset(context),
        "TYPEPROPERTY" => new TypeProperty(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength13(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "BASE64_DECODE" => new Base64Decode(context),
        "BASE64_ENCODE" => new Base64Encode(context),
        "COLLATIONNAME" => new CollationName(context),
        "CURSOR_STATUS" => new CursorStatusFunction(context),
        "DATEFROMPARTS" => new DatePartsBuilder(context, DatePartsBuilderKind.DateFromParts),
        "DECRYPTBYCERT" => new CryptographicFunction(context, CryptographicFunctionKind.DecryptByCert),
        "EDIT_DISTANCE" => new FuzzyStringMatch(context, FuzzyStringMatchKind.EditDistance),
        "ENCRYPTBYCERT" => new CryptographicFunction(context, CryptographicFunctionKind.EncryptByCert),
        "ERROR_MESSAGE" => new ErrorMessageFunction(context),
        "FORMATMESSAGE" => new FormatMessage(context),
        "IDENT_CURRENT" => new IdentCurrent(context),
        "INDEXPROPERTY" => new IndexProperty(context),
        "IS_ROLEMEMBER" => new RoleMemberCheck(context, serverScope: false),
        "JSON_ARRAYAGG" => AggregateExpression.Parse(context, AggregateKind.JsonArrayAgg),
        "JSON_CONTAINS" => new JsonContains(context),
        "LOGINPROPERTY" => new LoginProperty(context),
        "REGEXP_SUBSTR" => RegexpScalar.ParseCall(context, RegexpScalarKind.Substr),
        "SIGNBYASYMKEY" => new CryptographicFunction(context, CryptographicFunctionKind.SignByAsymKey),
        "STRING_ESCAPE" => new StringEscape(context),
        "TIMEFROMPARTS" => new DatePartsBuilder(context, DatePartsBuilderKind.TimeFromParts),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength14(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "CERTPRIVATEKEY" => new CertificateFunction(context, isPrivateKey: true),
        "COLUMNPROPERTY" => new ColumnProperty(context),
        "ERROR_SEVERITY" => new ErrorSeverityFunction(context),
        "FILEGROUP_NAME" => new FilegroupName(context),
        "FILEPROPERTYEX" => new FilePropertyEx(context),
        "JSON_OBJECTAGG" => AggregateExpression.Parse(context, AggregateKind.JsonObjectAgg),
        "OBJECTPROPERTY" => new ObjectProperty(context),
        "ORIGINAL_LOGIN" => new OriginalLogin(context),
        "REGEXP_REPLACE" => RegexpScalar.ParseCall(context, RegexpScalarKind.Replace),
        "SCOPE_IDENTITY" => new LastIdentityExpression(context),
        "SERVERPROPERTY" => new ServerProperty(context),
        "SYMKEYPROPERTY" => new CryptographicFunction(context, CryptographicFunctionKind.SymKeyProperty),
        "SYSUTCDATETIME" => new CurrentTimeFunction(context, CurrentTimeKind.SysUtcDateTime),
        "VECTORPROPERTY" => new VectorProperty(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength15(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "ASYMKEYPROPERTY" => new CryptographicFunction(context, CryptographicFunctionKind.AsymKeyProperty),
        "BINARY_CHECKSUM" => new Checksum(context, isBinary: true),
        "COLUMNS_UPDATED" => new ColumnsUpdatedFunction(context),
        "ERROR_PROCEDURE" => new ErrorProcedureFunction(context),
        "IS_OBJECTSIGNED" => new CryptographicFunction(context, CryptographicFunctionKind.IsObjectSigned),
        "NEWSEQUENTIALID" => new NewSequentialId(context),
        "PERCENTILE_CONT" => WindowExpression.ParsePercentile(context, WindowKind.PercentileCont),
        "PERCENTILE_DISC" => WindowExpression.ParsePercentile(context, WindowKind.PercentileDisc),
        "SESSIONPROPERTY" => new SessionProperty(context),
        "SESSION_CONTEXT" => new SessionContext(context),
        "VECTOR_DISTANCE" => new VectorDistance(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength16(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "ASSEMBLYPROPERTY" => new AssemblyProperty(context),
        "CRYPT_GEN_RANDOM" => new CryptGenRandom(context),
        "CURRENT_TIMEZONE" => new CurrentTimeZone(context, id: false),
        "DATABASEPROPERTY" => new DatabasePropertyEx(context, old: true),
        "DECRYPTBYASYMKEY" => new CryptographicFunction(context, CryptographicFunctionKind.DecryptByAsymKey),
        "ENCRYPTBYASYMKEY" => new CryptographicFunction(context, CryptographicFunctionKind.EncryptByAsymKey),
        "IS_SRVROLEMEMBER" => new RoleMemberCheck(context, serverScope: true),
        "JSON_PATH_EXISTS" => new JsonPathExists(context),
        "OBJECTPROPERTYEX" => new ObjectPropertyEx(context),
        "ORIGINAL_DB_NAME" => new OriginalDbName(context),
        "TERTIARY_WEIGHTS" => new TertiaryWeights(context),
        "TODATETIMEOFFSET" => new ToDateTimeOffset(context),
        "VECTOR_NORMALIZE" => new VectorNorm(context, normalize: true),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength17(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "COLLATIONPROPERTY" => new CollationProperty(context),
        "DATETIMEFROMPARTS" => new DatePartsBuilder(context, DatePartsBuilderKind.DateTimeFromParts),
        "FILEGROUPPROPERTY" => new FilegroupProperty(context),
        "HAS_PERMS_BY_NAME" => new HasPermsByName(context),
        "INDEXKEY_PROPERTY" => new IndexKeyProperty(context),
        "OBJECT_DEFINITION" => new ObjectDefinition(context),
        "SYSDATETIMEOFFSET" => new CurrentTimeFunction(context, CurrentTimeKind.SysDateTimeOffset),
        "TRIGGER_NESTLEVEL" => new TriggerNestLevelFunction(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength18(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "CONNECTIONPROPERTY" => new ConnectionProperty(context),
        "CURRENT_REQUEST_ID" => new CurrentRequestId(context),
        "DATABASEPROPERTYEX" => new DatabasePropertyEx(context),
        "DATETIME2FROMPARTS" => new DatePartsBuilder(context, DatePartsBuilderKind.DateTime2FromParts),
        "EDGE_ID_FROM_PARTS" => new GraphIdFromParts(context, edge: true),
        "NODE_ID_FROM_PARTS" => new GraphIdFromParts(context, edge: false),
        "OBJECT_SCHEMA_NAME" => new ObjectSchemaName(context),
        "VERIFYSIGNEDBYCERT" => new CryptographicFunction(context, CryptographicFunctionKind.VerifySignedByCert),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength19(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "CURRENT_TIMEZONE_ID" => new CurrentTimeZone(context, id: true),
        "DECRYPTBYPASSPHRASE" => new CryptographicFunction(context, CryptographicFunctionKind.DecryptByPassPhrase),
        "ENCRYPTBYPASSPHRASE" => new CryptographicFunction(context, CryptographicFunctionKind.EncryptByPassPhrase),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength20(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "DECRYPTBYKEYAUTOCERT" => new CryptographicFunction(context, CryptographicFunctionKind.DecryptByKeyAutoCert),
        "PUBLISHINGSERVERNAME" => new PublishingServerName(context),
        "SQL_VARIANT_PROPERTY" => new SqlVariantProperty(context),
        "XML_SCHEMA_NAMESPACE" => new XmlSchemaNamespaceFunction(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength21(ReadOnlySpan<char> uppercaseName, string name, ParserContext context) => uppercaseName switch
    {
        "APPROX_COUNT_DISTINCT" => AggregateExpression.Parse(context, AggregateKind.ApproxCountDistinct, name),
        "DATABASE_PRINCIPAL_ID" => new PrincipalIdLookup(context, PrincipalIdKind.DatabasePrincipalId),
        "GRAPH_ID_FROM_EDGE_ID" => new GraphIdPart(context, GraphIdPartKind.GraphIdFromEdge),
        "GRAPH_ID_FROM_NODE_ID" => new GraphIdPart(context, GraphIdPartKind.GraphIdFromNode),
        "JARO_WINKLER_DISTANCE" => new FuzzyStringMatch(context, FuzzyStringMatchKind.JaroWinklerDistance),
        "MIN_ACTIVE_ROWVERSION" => new MinActiveRowVersion(context),
        "VERIFYSIGNEDBYASYMKEY" => new CryptographicFunction(context, CryptographicFunctionKind.VerifySignedByAsymKey),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength22(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "APPROX_PERCENTILE_CONT" => AggregateExpression.ParseApproxPercentile(context, AggregateKind.ApproxPercentileCont),
        "APPROX_PERCENTILE_DISC" => AggregateExpression.ParseApproxPercentile(context, AggregateKind.ApproxPercentileDisc),
        "CURRENT_TRANSACTION_ID" => new CurrentTransactionId(context),
        "OBJECT_ID_FROM_EDGE_ID" => new GraphIdPart(context, GraphIdPartKind.ObjectIdFromEdge),
        "OBJECT_ID_FROM_NODE_ID" => new GraphIdPart(context, GraphIdPartKind.ObjectIdFromNode),
        "SMALLDATETIMEFROMPARTS" => new DatePartsBuilder(context, DatePartsBuilderKind.SmallDateTimeFromParts),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength23(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "DATETIMEOFFSETFROMPARTS" => new DatePartsBuilder(context, DatePartsBuilderKind.DateTimeOffsetFromParts),
        "DECRYPTBYKEYAUTOASYMKEY" => new CryptographicFunction(context, CryptographicFunctionKind.DecryptByKeyAutoAsymKey),
        "FULLTEXTCATALOGPROPERTY" => new FullTextCatalogProperty(context),
        "FULLTEXTSERVICEPROPERTY" => new FullTextServiceProperty(context),
        "JARO_WINKLER_SIMILARITY" => new FuzzyStringMatch(context, FuzzyStringMatchKind.JaroWinklerSimilarity),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength24(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "EDIT_DISTANCE_SIMILARITY" => new FuzzyStringMatch(context, FuzzyStringMatchKind.EditDistanceSimilarity),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength31(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "CHANGE_TRACKING_CURRENT_VERSION" => new ChangeTrackingCurrentVersion(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength33(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "CHANGE_TRACKING_IS_COLUMN_IN_MASK" => new ChangeTrackingIsColumnInMask(context),
        "CHANGE_TRACKING_MIN_VALID_VERSION" => new ChangeTrackingMinValidVersion(context),
        _ => null
    };

    private static Expression? ResolveBuiltInOfLength34(ReadOnlySpan<char> uppercaseName, ParserContext context) => uppercaseName switch
    {
        "GET_FILESTREAM_TRANSACTION_CONTEXT" => new GetFilestreamTransactionContext(context),
        _ => null
    };
#pragma warning restore CA1859

    /// <summary>
    /// Handles the <c>NEXT VALUE FOR [schema.]sequence [OVER (ORDER BY ...)]</c>
    /// shape when the current token is the contextual keyword <c>NEXT</c>.
    /// Returns the constructed <see cref="NextValueFor"/> when the full
    /// <c>NEXT VALUE FOR &lt;name&gt;</c> shape is present, or <c>null</c> when
    /// the <c>NEXT</c> is just a column / identifier (e.g. a user column
    /// named <c>next</c>) — caller falls back to <see cref="Reference"/>.
    /// Uses <see cref="ParserContext.SaveCheckpoint"/> / restore to roll back
    /// the lookahead on the non-match path so the column-reference fallback
    /// resumes at the original <c>NEXT</c> token.
    /// </summary>
    private static NextValueFor? TryParseNextValueForOrFallback(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var valueToken = context.GetNextOptional();
        var forToken = context.GetNextOptional();
        var nameToken = context.GetNextOptional();
        if (valueToken is not UnquotedString { ContextualKeyword: ContextualKeyword.Value }
            || forToken is not ReservedKeyword { Keyword: Keyword.For })
        {
            context.RestoreCheckpoint(checkpoint);
            return null;
        }
        // Past NEXT VALUE FOR only a sequence name parses (a variable is a
        // syntax error at itself; probed 2026-10-04 against SQL Server 2025).
        if (nameToken is not Tokens.Name)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var sequenceName = BatchContext.ParseObjectName(context);
        var nvf = new NextValueFor(context, sequenceName);
        context.Batch.CurrentStatement.MarkOpensTransaction();

        // Optional OVER (ORDER BY ...), whose ordering the draws follow. The
        // body goes through the window parser so its ORDER BY reaches the Msg
        // 5308 / 5309 constant gate — the message real reports here names
        // NEXT VALUE FOR by name. Peek for OVER via a save/restore so the
        // outer loop's GetNextOptional resumes at the correct token whether
        // OVER is present or not.
        // Count the draw for the two refusals a finished statement settles
        // (Msg 11721 / 11723); only the ORDER BY one exempts an OVER, so the
        // two counters part company here.
        context.SequenceDrawsParsed++;
        var overCheckpoint = context.SaveCheckpoint();
        if (context.GetNextOptional() is not ReservedKeyword { Keyword: Keyword.Over })
        {
            context.RestoreCheckpoint(overCheckpoint);
            context.UnwindowedSequenceDrawsParsed++;
            RequireSameOverDefinition(context, nvf, string.Empty);
            return nvf;
        }
        if (nvf.Deferred is { } deferred)
            deferred.Windowed = true;
        // A named window (`OVER w`) orders the draws as its definition does
        // (probed 2026-10-06 against SQL Server 2025).
        if (context.GetNextRequired() is Name windowName)
        {
            RequireSameOverDefinition(context, nvf, "@" + windowName.Value.ToUpperInvariant());
            if (!context.InDefaultClause && !context.InUpdateOrMerge)
                nvf.OverRank = WindowExpression.RegisterNamedSequenceRank(context, windowName.Value);
            return nvf;
        }
        if (context.Token is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var bodyStart = context.SaveCheckpoint();
        var signature = new System.Text.StringBuilder();
        var depth = 1;
        var parts = new List<string>();
        while (depth > 0 && context.GetNextOptional() is { } bodyToken)
        {
            switch (bodyToken)
            {
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case Operator { Character: ')' }:
                    depth--;
                    break;
                // The default direction spelled out is the same definition, and
                // a qualifier only names the source the column already reads.
                case ReservedKeyword { Keyword: Keyword.Asc }:
                    continue;
                case Operator { Character: '.' } when parts.Count > 0:
                    parts.RemoveAt(parts.Count - 1);
                    _ = context.GetNextOptional();
                    parts.Add(context.Token.ToString().ToUpperInvariant());
                    continue;
            }
            parts.Add(bodyToken.ToString().ToUpperInvariant());
        }
        context.RestoreCheckpoint(bodyStart);
        RequireSameOverDefinition(context, nvf, signature.AppendJoin(' ', parts).ToString());
        context.MoveNextRequired();
        var body = WindowExpression.ParseWindowBody(context);
        // Only an ordering may follow the reference, and only where a query
        // block ranks rows (probed 2026-10-04 against SQL Server 2025).
        if (body.IsEmpty)
            throw SimulatedSqlException.NextValueForEmptyOver();
        if (body.PartitionBy.Length > 0)
            throw SimulatedSqlException.NextValueForPartitionBy();
        if (context.InDefaultClause || context.InUpdateOrMerge)
            throw SimulatedSqlException.NextValueForOverNotAllowed();
        nvf.OverRank = WindowExpression.RegisterSequenceRank(context, body.OrderBy);
        return nvf;
    }

    /// <summary>
    /// Msg 11727, raised by the query spec once its other refusals are settled: within one statement every reference to a sequence must
    /// write the same <c>OVER</c> definition — none counts as a definition, an
    /// explicit ascending direction and a source qualifier don't change one
    /// (probed 2026-09-29 against SQL Server 2025). The comparison is over
    /// normalized tokens, so two qualifiers naming different sources' columns
    /// of one name compare equal.
    /// </summary>
    private static void RequireSameOverDefinition(ParserContext context, NextValueFor reference, string signature)
    {
        var statement = context.Batch.CurrentStatement.StartIndex;
        if (context.SequenceOverStatementStart != statement)
        {
            context.SequenceOverStatementStart = statement;
            context.SequenceOverSignatures = null;
            context.SequenceOverMismatch = false;
        }
        var seen = context.SequenceOverSignatures ??= [];
        if (!seen.TryAdd(reference.Sequence, signature) && seen[reference.Sequence] != signature)
            context.SequenceOverMismatch = true;
    }
}
