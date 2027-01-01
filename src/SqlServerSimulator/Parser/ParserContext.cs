using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;
using System.Diagnostics.CodeAnalysis;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Organizes relevant information for parsing of SQL commands.
/// </summary>
/// <remarks>
/// <para>
/// <b>Lookahead contract.</b> Every <c>Parse</c>-style helper in this
/// namespace (e.g. <see cref="Expression.Parse(ParserContext)"/>,
/// <see cref="Selection.Parse"/>,
/// <see cref="BooleanExpression.Parse"/>) leaves <see cref="Token"/> at the
/// first token it did <i>not</i> consume — its caller's lookahead position.
/// A helper that reads up to and including a closing delimiter (e.g. a
/// function call's <c>)</c>) leaves <see cref="Token"/> on that delimiter;
/// the surrounding loop's next <see cref="GetNextOptional"/> /
/// <see cref="MoveNext"/> advances past it. Callers must not "step back" or
/// "step forward" to re-align after a Parse returns.
/// </para>
/// <para>
/// This contract is what makes recursive descent compose. Violations show up
/// as silently dropped tokens. When in doubt, read a token at the call site,
/// decide whether to consume it, and never assume a previous Parse left the
/// cursor "before" or "after" something the contract didn't promise.
/// </para>
/// </remarks>
internal sealed class ParserContext(SimulatedDbCommand command, BatchContext batch)
{
#pragma warning disable CA2213 // Disposable fields should be disposed
    public readonly SimulatedDbCommand Command = command;
#pragma warning restore CA2213 // Suppressed because ParserContext doesn't own the command object.

    /// <summary>
    /// The owning batch's runtime state (variable slots, undo log). Parsers
    /// route runtime concerns through this backreference; the parser context
    /// itself holds only parse-time scratch (tokenizer cursor, collectors,
    /// outer-type resolver).
    /// </summary>
    public readonly BatchContext Batch = batch;

    private readonly string commandText = string.IsNullOrEmpty(command.SentText) ?
        throw new InvalidOperationException("ExecuteReader: CommandText property has not been initialized") :
        command.SentText;

    /// <summary>
    /// The tokenizer position within <see cref="commandText"/>: the next
    /// un-read character. <see cref="MoveNext"/> advances this past the
    /// returned token (see <see cref="Tokenizer"/>'s index contract). Kept
    /// accurate while a token memo is being replayed too, so abandoning the
    /// memo mid-parse resumes live tokenization at the right character.
    /// </summary>
    private int index;

    /// <summary>
    /// The <see cref="TokenMemo"/> entry being replayed, or
    /// <see langword="null"/> when this parse is tokenizing live. Its tokens
    /// are shared with every other execution of the same text and are read,
    /// never written.
    /// </summary>
    private Token[]? memoTokens;

    /// <summary>Read position within <see cref="memoTokens"/>.</summary>
    private int memoPosition;

    /// <summary>
    /// Tokens gathered for publication when this parse is the one that
    /// populates the memo. Null when a memo is already being replayed, when
    /// the memo is full, or once the collection has been abandoned.
    /// </summary>
    private List<Token>? memoCollector;

    /// <summary>
    /// The sequence this parse collected and published on reaching the end of
    /// its text, kept so <see cref="StatementTokens"/> can still read the last
    /// statement's tokens once the collector is released.
    /// </summary>
    private List<Token>? publishedTokens;

    /// <summary>
    /// The sequence the batch compile walk collected over this parse's text,
    /// handed over as the walk reached the text's end, under the inputs it
    /// read them with: the run that follows the walk reads it whether or not
    /// the memo kept it, rather than tokenizing the same text a second time.
    /// </summary>
    private (TokenMemoKey Key, Token[] Tokens)? walkedTokens;

    /// <summary>
    /// The tokenization inputs this context bound to. Re-checked on every
    /// <see cref="MoveNext"/>: a mid-batch <c>SET QUOTED_IDENTIFIER</c> or
    /// <c>USE</c> changes what the remaining characters tokenize to, and both
    /// abandon the memo rather than serve tokens from the wrong inputs.
    /// </summary>
    private TokenMemoKey memoKey;

    /// <summary>Whether <see cref="BindTokenMemo"/> has run for this context.</summary>
    private bool memoBound;

    /// <summary>
    /// The effective <c>QUOTED_IDENTIFIER</c> setting at the current parse
    /// position: <see langword="true"/> tokenizes <c>"…"</c> as a delimited
    /// identifier, <see langword="false"/> as a varchar string literal.
    /// Seeded from the session (<c>SET QUOTED_IDENTIFIER</c> persists across
    /// batches); flipped mid-batch by the SET parser at the statement's
    /// textual position regardless of control flow — SQL Server applies this
    /// option at parse time, so a SET inside a never-taken IF branch still
    /// affects everything after it in the batch (probe-confirmed).
    /// </summary>
    public bool QuotedIdentifiers = command.Connection!.QuotedIdentifiers;

    /// <summary>
    /// <c>QUOTED_IDENTIFIER</c> as the batch began, before any <c>SET</c> it
    /// holds took effect while it parsed — what <c>sys.dm_exec_sessions</c>
    /// reports for the session running it (probed 2026-10-06 against SQL
    /// Server 2025).
    /// </summary>
    public readonly bool QuotedIdentifiersAtBatchStart = command.Connection.QuotedIdentifiers;

    /// <summary>
    /// Live weighted nesting budget shared by grouped-expression parens,
    /// scalar subqueries, function-call argument lists, unary signs and
    /// derived tables — the constructs SQL Server pools into one "nested too
    /// deeply" limit. Each construct's parser charges its cost through
    /// <see cref="Expression.EnterNesting"/>, which raises Msg 191 past the
    /// budget and Msg 8631 where the thread's stack runs low first.
    /// </summary>
    public int NestingDepth;

    /// <summary>
    /// Live lexical nesting depth of <c>CASE</c> / <c>IIF</c> expressions,
    /// incremented on entry and decremented in a <c>finally</c> by their
    /// parsers. SQL Server caps this at <see cref="MaxCaseNestingDepth"/>
    /// (Msg 125) and counts nesting in any child position — <c>WHEN</c>
    /// condition, <c>THEN</c> / <c>ELSE</c> result — and does not reset the
    /// count across a scalar-subquery boundary (probe-confirmed 2026-07-18),
    /// so the counter lives on the shared context rather than resetting per
    /// nested SELECT.
    /// </summary>
    public int CaseDepth;

    /// <summary>
    /// Whether every expression parsed so far inside the innermost
    /// constant-foldable construct — a call to one of
    /// <see cref="ConstantFolding.IsFoldedBuiltIn"/>'s built-ins, or a
    /// <c>CASE</c> — has been a written constant. The construct's parser sets
    /// it on entry, reads it to decide whether the node folds, and restores
    /// the enclosing construct's value on exit;
    /// <see cref="Expression.Parse"/> clears it for a non-constant return.
    /// False outside any such construct.
    /// </summary>
    public bool FoldableArguments;

    /// <summary>
    /// True while the query being parsed is a branch of a set operation after
    /// its first, whose select list the operation reads even under
    /// <c>EXISTS</c>; an <c>EXISTS</c> body's parse clears it for its own
    /// query, and a set operation's later branches set it.
    /// </summary>
    public bool LaterSetOperationBranch;

    /// <summary>
    /// Whether the query parsing is in parentheses of its own within the body
    /// of its derived table, view or <c>APPLY</c>, past which a set operation
    /// may join it to queries of as many columns: it carries no hidden ones.
    /// </summary>
    public bool InParenthesizedBranch;

    /// <summary>The <c>ALTER TABLE</c> statement being parsed's record of what it does, for its event; null outside one or while skipping.</summary>
    public AlterTableActions? AlterTableActions;

    /// <summary>
    /// The statement a variable reference is refused in with Msg 112 while
    /// its column definitions parse — <c>CREATE TABLE</c> or <c>ALTER
    /// TABLE</c> — and null everywhere a variable reads.
    /// </summary>
    public string? VariablesRefusedIn;

    /// <summary>
    /// The database of the table whose columns are parsing, tempdb for a
    /// temporary table, whose collation a string column defined without
    /// <c>COLLATE</c> takes and which numbers their constraints; null where it is
    /// the session's, as in a table variable or a table type.
    /// </summary>
    public Database? ColumnsDatabase;

    /// <summary>
    /// The levels real's compile counts for the expressions around the one
    /// parsing — a function call, sign, <c>CASE</c> or derived table one, a
    /// scalar subquery two, a parenthesis none — which a chain's own depth
    /// adds to (<see cref="Expression.RejectChainDepth"/>).
    /// </summary>
    public int ExpressionDepth;

    /// <summary>
    /// The statement whose option names a key's or inline index's
    /// <c>WITH (…)</c> list is checked against while column and constraint
    /// definitions parse — <c>CREATE TABLE</c> (a table variable's and a
    /// function's return table too), <c>CREATE TYPE</c>, <c>ALTER TABLE …
    /// ADD</c> — and unchecked elsewhere.
    /// </summary>
    public Simulation.IndexOptionStatement ColumnIndexOptions;

    /// <summary>
    /// Monotonic count of index option lists that turned <c>ONLINE</c> on, read
    /// as a difference across one parse like <see cref="AggregatesParsed"/>:
    /// an <c>ALTER TABLE … ADD</c> adding anything beside an online constraint
    /// is Msg 1758.
    /// </summary>
    public int OnlineIndexBuildsParsed;

    /// <summary>
    /// How many <c>GROUPING</c> / <c>GROUPING_ID</c> calls the batch has parsed,
    /// which tells a query with no <c>GROUP BY</c> whether to look for one to
    /// refuse (Msg 8161).
    /// </summary>
    public int GroupingCallsParsed;

    /// <summary>
    /// Set while a multi-statement function's return table parses, whose
    /// grammar, like a table type's, has no <c>SPARSE</c> (Msg 102 at it,
    /// probed 2026-10-06 against SQL Server 2025) where a table variable's
    /// accepts it.
    /// </summary>
    public bool RefusesSparseColumns;

    /// <summary>
    /// Set by the SELECT statement's dispatch while <c>SET NO_BROWSETABLE</c>
    /// is on, and consumed by the statement's own query specification, which
    /// then takes on its browse-mode hidden columns and metadata.
    /// </summary>
    public bool BrowseStatement;

    /// <summary>
    /// Whether the FROM clause parsing now belongs to a browse statement's own
    /// query or to a body it flattens: real describes a column read through a
    /// derived table, a view or a CTE by the base table under it, and carries
    /// that table's key and rowversion columns as hidden ones (probed
    /// 2026-10-06 against SQL Server 2025). Each query block parses its own
    /// FROM under its own value and everything else under false.
    /// </summary>
    public bool BrowseFlattenFrom;

    /// <summary>
    /// Whether a derived table, view or CTE body reading one node or edge
    /// table carries that table's identity columns behind its own, hidden, so
    /// a <c>MATCH</c> reads through a body that doesn't project the
    /// pseudo-column, as real's does (<c>Selection.AppendGraphIdentityColumns</c>).
    /// Armed for a batch whose text names <c>MATCH</c> at all, and for a view
    /// body a reference in such a batch parses, so no other batch's bodies
    /// carry the columns.
    /// </summary>
    public bool GraphIdentityPassthrough = command.SentText?.Contains("MATCH", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Whether the derived table or view body parsing carries, behind its own
    /// columns and hidden, the columns its computed columns read but don't
    /// project (<c>Selection.AppendCarrierColumns</c>), so its reader may
    /// evaluate those columns where it reads them. Armed by a derived table
    /// or view reference wherever <see cref="MayCarryDeferredReads"/> allows.
    /// </summary>
    public bool CarriesDeferredReads;

    /// <summary>
    /// Whether this view body is parsed for a reference carrying the columns
    /// its computed columns read (see <see cref="CarriesDeferredReads"/>),
    /// which the derived tables and view references inside it follow, so
    /// every parse of one body lays its sources out alike.
    /// </summary>
    public bool InCarryingBody;

    /// <summary>
    /// Whether a derived table or view reference parsed here carries the
    /// columns its body's computed columns read (see <see cref="CarriesDeferredReads"/>):
    /// in a view's or function's body, as the reference parsing it asked; in
    /// a <c>SELECT</c> or <c>INSERT</c> statement, whose sources only their
    /// reader reads, by name, outside a module's definition and a cursor's
    /// query, which re-reads its sources itself; never elsewhere.
    /// </summary>
    public bool MayCarryDeferredReads => this.Batch.UdfFrame is not null
        ? this.InCarryingBody
        : this.Batch.CurrentStatement.StatementVerb is "SELECT" or "INSERT" && this.DefiningModuleQuery == DefiningModuleQuery.None && !this.Batch.CreateTimeBinding && !this.CursorStatement;

    /// <summary>
    /// Armed by a FROM source of a <see cref="BrowseFlattenFrom"/> clause just
    /// before it parses its body, and consumed by the first query block that
    /// body begins — which then flattens (<see cref="BrowseFlattenBody"/>)
    /// unless a set operator follows it.
    /// </summary>
    public bool BrowseFlatten;

    /// <summary>
    /// Set by a derived table's and a CTE's body parse: the query blocks that
    /// body begins leave a <c>FORCESEEK</c> they can't honor alone to the
    /// query reading the body, whose predicates reach into it
    /// (<see cref="ForceSeekDefersBlock"/>). Anything nested in such a block
    /// starts without it.
    /// </summary>
    public bool ForceSeekDeferrable;

    /// <summary>
    /// Whether the query block parsing defers its <c>FORCESEEK</c> refusal, taken
    /// from <see cref="ForceSeekDeferrable"/> as the block began, or set by a
    /// view's or inline function's body, which its caller's predicates reach
    /// likewise (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    public bool ForceSeekDefersBlock;

    /// <summary>
    /// Set while a browse statement's <c>WITH</c> prefix parses, whose CTE
    /// bodies the statement then reads flattened.
    /// </summary>
    public bool BrowseFlattenCtes;

    /// <summary>
    /// Whether the query block parsing now is a body a browse statement
    /// flattens, which then appends its own base tables' hidden browse columns
    /// for the statement to read through it.
    /// </summary>
    public bool BrowseFlattenBody;

    /// <summary>
    /// Set while a cursor declaration parses its query, whose statement-level
    /// query specification then records the base-column metadata a
    /// <c>FETCH</c> sends (<see cref="Selection.CursorBrowse"/>).
    /// </summary>
    public bool CursorStatement;

    /// <summary>
    /// The query specifications of the statement's own query as it parses,
    /// which a set operation some branch of which assigns variables is refused
    /// from (<c>Selection.RefuseAssignmentInSetOperation</c>); null in a query
    /// nested in it, whose select list can't assign (Msg 102 at the <c>=</c>).
    /// </summary>
    public StatementBranches? StatementBranches;

    /// <summary>
    /// Set while a SELECT statement parses when it meets something real's
    /// simple parameterization declines the statement for — a local variable,
    /// an <c>IN</c> list, an <c>OR</c>, a <c>LIKE</c>, a comparison of two
    /// constants, a subquery, an <c>OPTION</c> clause, a <c>TABLESAMPLE</c>,
    /// an index hint or one of the built-ins
    /// <see cref="Expression.BlocksSimpleParameterization(ReadOnlySpan{char})"/> names (probed
    /// 2026-10-04 against SQL Server 2025). The statement's own structure is
    /// judged by <see cref="Selection.SimplyParameterizable"/>.
    /// </summary>
    public bool SimpleParameterizationBlocked;

    /// <summary>
    /// The query specifications the statement has parsed so far, which its
    /// <c>OPTION</c> clause's join and table hints are checked against once
    /// it has parsed (see <see cref="Selection.SettleStatementHints"/>); reset
    /// as each statement begins.
    /// </summary>
    public List<Selection.JoinHintSite>? JoinHintSites;

    /// <summary>
    /// Set once the statement parses a query whose <c>GROUP BY</c> computes a
    /// CLR aggregate, which its <c>OPTION (HASH GROUP)</c> can't plan; read
    /// and cleared as the statement settles its hints.
    /// </summary>
    public bool GroupsClrAggregate;

    /// <summary>
    /// The view references this statement parsed whose
    /// <see cref="FromSource.BodySeekShape"/> is set. A view's body is bound
    /// in a batch of its own, which the shape reaches, so the statement's
    /// settling clears them before a plan the cache keeps can carry it.
    /// </summary>
    public List<FromSource>? BodySeekShapeHolders;

    /// <summary>Clears what <see cref="BodySeekShapeHolders"/> lists, a statement's parse being over or its plan about to be kept.</summary>
    public void ReleaseViewBodies()
    {
        // A view body binding inside the statement settles its own query
        // first; what its holders keep is the enclosing statement's to judge.
        if (this.BodySeekShapeHolders is not { } holders || this.Batch.BindsModuleDefinition)
            return;
        foreach (var holder in holders)
            holder.BodySeekShape = null;
        this.BodySeekShapeHolders = null;
    }

    /// <summary>
    /// An inline join hint was written in the statement, which fixes the join
    /// order and earns Msg 8625 unless the <c>OPTION</c> clause forces the
    /// order itself; reset as each statement begins.
    /// </summary>
    public bool JoinOrderEnforced;

    /// <summary>
    /// Whether the command text spells <c>OPTION</c> anywhere, which a
    /// statement's <c>OPTION</c> clause needs; read once per command, so the
    /// hint checks can skip recording <see cref="JoinHintSites"/> for the
    /// common text that has none.
    /// </summary>
    public bool CommandMentionsOption => this.commandMentionsOption ??= this.Command.SentText.Contains("option", StringComparison.OrdinalIgnoreCase);

    private bool? commandMentionsOption;

    /// <summary>Whether an <c>OPTION (RECOMPILE)</c> may follow what has parsed: the command text spells both words.</summary>
    public bool CommandMentionsRecompile => this.CommandMentionsOption && this.Command.SentText.Contains("recompile", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A <c>STRING_AGG</c> separator's Msg 8733 held until its SELECT
    /// statement has parsed: one that is a constant only through a
    /// <c>CAST</c> / <c>CONVERT</c> of a literal, which simple
    /// parameterization turns into a parameter (see
    /// <see cref="SimpleParameterizationBlocked"/>).
    /// </summary>
    public SimulatedSqlException? ParameterizedSeparatorRefusal;

    /// <summary>
    /// Set when a statement's query ends in <c>FOR BROWSE</c>, so the SELECT
    /// dispatch can read the statement again as a browse statement — the
    /// clause arrives after the projection it decides.
    /// </summary>
    public bool ForBrowseSeen;

    /// <summary>
    /// SQL Server's fixed <c>CASE</c> / <c>IIF</c> lexical-nesting cap: ten
    /// levels succeed, an eleventh raises Msg 125 ("Case expressions may only
    /// be nested to level 10.").
    /// </summary>
    public const int MaxCaseNestingDepth = 10;

    /// <summary>
    /// The most recently identified token in the command string.
    /// </summary>
    public Token? Token;

    /// <summary>
    /// The last token <see cref="MoveNext"/> produced before it ran out of
    /// input, which is what an end-of-batch syntax error names. Real reports
    /// the last token it consumed rather than an empty slot — probed against
    /// SQL Server 2025 (2026-08-05) across the whole family:
    /// <c>SELECT abs(-1</c> → <c>near '1'</c>, <c>SELECT 1 FROM</c> →
    /// <c>near 'FROM'</c>, <c>IF 'abc'</c> → Msg 4145 <c>near 'abc'</c>. Only
    /// read once <see cref="Token"/> is null; a checkpoint restore leaves it
    /// pointing past the restore, which no live parse can observe. A further
    /// read past the end keeps it, so a look-ahead that probes the exhausted
    /// input before the error is raised doesn't blank the name (probed
    /// 2026-10-16 against SQL Server 2025: <c>CREATE TABLE #t (a int, b int</c>
    /// is near <c>'int'</c>).
    /// </summary>
    public Token? LastToken;

    /// <summary>
    /// Where the token before <see cref="Token"/> ended — once a statement
    /// has parsed, the end of its own text, which Query Store stores without
    /// the separator or comment that follows it.
    /// </summary>
    public int PreviousTokenEnd;

    /// <summary>
    /// How many parenthesized <em>boolean</em> groups the predicate parser is
    /// currently inside. Read only by the Msg 4145 factory: real settles the
    /// non-boolean diagnostic against the token following the whole
    /// parenthesized expression, so <c>IF ((1)) PRINT 'x'</c> names
    /// <c>'PRINT'</c> where the simulator's grammar (which consumes the parens
    /// on the way in) is sitting on the innermost <c>)</c>. Probed 2026-08-05
    /// across the family — <c>SELECT 1 WHERE (1)</c> still names <c>')'</c>,
    /// because nothing follows it.
    /// </summary>
    public int BooleanGroupDepth;

    /// <summary>
    /// Whether the query specification that parsed most recently was a bare
    /// <c>SELECT &lt;expression list&gt;</c> — no FROM, WHERE, ORDER BY, TOP,
    /// DISTINCT, INTO or subquery. Read once the outermost query expression is
    /// complete, to settle Msg 422: real refuses a <c>WITH</c> prefix on
    /// exactly that shape and accepts every other one, a trailing
    /// <c>WHERE 1 = 1</c> / <c>ORDER BY 1</c> / <c>UNION</c> / <c>FOR JSON</c>
    /// / <c>OPTION (…)</c> included (probed 2026-08-05).
    /// </summary>
    public bool LastQuerySpecIsBareProjection;

    /// <summary>
    /// Whether the <c>WITH</c> prefix the dispatch loop just parsed leads a
    /// <c>SELECT</c> statement rather than an <c>INSERT</c> / <c>UPDATE</c> /
    /// <c>DELETE</c> / <c>MERGE</c>. Msg 422 asks only about a SELECT: real
    /// accepts an unused prefix on every DML form, including the one whose
    /// source is the bare projection it refuses on its own
    /// (<c>WITH c AS (…) INSERT INTO t SELECT 1</c>, probed 2026-08-05). A
    /// stored body that parses outside the dispatch loop — a view, an inline
    /// TVF, a cursor declaration — never sets it, which is what keeps those
    /// accepting the shape as real does.
    /// </summary>
    public bool CtePrefixLeadsSelectStatement;

    /// <summary>
    /// The plan cache's hold on the <c>WITH</c> prefix the dispatch loop just
    /// met, for the <c>SELECT</c> or DML arm it leads to take: the cached plan
    /// the statement replays, its prefix left unparsed, or the recording armed
    /// ahead of the prefix's parse. Null when the statement has no prefix or
    /// the cache keeps nothing of it; lives one statement, as
    /// <see cref="CteBindings"/> does.
    /// </summary>
    public CtePrefixPlan? CtePrefixPlan;

    /// <summary>
    /// True while an <c>Expression.Parse</c> call is running for a
    /// <c>CREATE TABLE</c> column's <c>DEFAULT</c> clause. Held by the
    /// CREATE-TABLE parser around the call to
    /// <see cref="Expression.Parse(ParserContext)"/>. Built-in functions whose
    /// grammar restricts them to DEFAULT clauses (currently
    /// <c>NEWSEQUENTIALID</c>) inspect this flag and raise Msg 302 when it
    /// isn't set.
    /// </summary>
    public bool InDefaultClause;

    /// <summary>
    /// True while a <c>#temp</c> table's <c>DEFAULT</c> clause parses: a
    /// sequence it names resolves in tempdb, where real stores the default,
    /// rather than in the current database (probed 2026-10-06 against SQL
    /// Server 2025).
    /// </summary>
    public bool DefaultResolvesInTempdb;

    /// <summary>
    /// True while a table variable's <c>DEFAULT</c> clause parses: a sequence
    /// it names that doesn't exist ends the batch's compile without a message,
    /// or, met as the declaration runs, is looked for again only as the default
    /// draws (see <see cref="Expressions.NextValueFor"/>).
    /// </summary>
    public bool DefaultOfTableVariable;

    /// <summary>Whose default, check or computed column is being parsed.</summary>
    public DeclaringTable DeclaringTable;

    /// <summary>
    /// True while a filtered index's or statistic's <c>WHERE</c> predicate
    /// parses. Its grammar takes only comparisons, so a value standing where a
    /// condition belongs (<c>WHERE (a)</c>) is the plain syntax error at the
    /// token after it rather than Msg 4145 (probed 2026-10-06 against SQL
    /// Server 2025).
    /// </summary>
    public bool InFilterPredicate;

    /// <summary>
    /// Set while <c>CREATE VIEW</c> / <c>ALTER VIEW</c> parses its body on the
    /// statement's own batch — a module definition binding outside a
    /// <see cref="BatchContext.CreateTimeBinding"/> batch, which the line a
    /// missing object reports at depends on (see
    /// <see cref="BatchContext.UnresolvableObjectName"/>).
    /// </summary>
    public bool BindingViewDefinition;

    /// <summary>
    /// The module whose defining query is parsing at <c>CREATE</c> — a view's
    /// or an inline function's — whose own query takes no <c>INTO</c> or
    /// <c>OPTION</c> clause, a syntax error at the keyword, and no
    /// <c>TABLESAMPLE</c> anywhere (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    public DefiningModuleQuery DefiningModuleQuery;

    /// <summary>Whether what is parsed is the body of a module being created, which isn't about to run.</summary>
    public bool DefinesModule => (this.Batch.CreateTimeBinding && !this.Batch.CompilingForRun) || this.DefiningModuleQuery != DefiningModuleQuery.None;

    /// <summary>
    /// Set by a schema-bound view's or function's option clause for the body
    /// that follows, whose refusals are raised as the parser meets them. A
    /// refusal leaves it set, since recovery past one reads the rest of the
    /// batch — which such a body runs to, a <c>CREATE SCHEMA</c> element view
    /// aside — under the same rule; a view body that parses clears it.
    /// </summary>
    public SchemaBoundBody SchemaBoundBody;

    /// <summary>
    /// Depth of <c>IF</c> / <c>WHILE</c> conditions being parsed, which open no
    /// implicit transaction whatever they read (see
    /// <see cref="BatchContext.BeginImplicitTransaction"/>) and inline no
    /// scalar function (see <see cref="InlinedScalarCalls"/>).
    /// </summary>
    public int ConditionDepth;

    /// <summary>
    /// The number <see cref="InlinedScalarCalls.OpenBlock"/> gave the query
    /// block being parsed, which a scalar function call it holds carries; 0
    /// outside any, or when nothing gathers calls.
    /// </summary>
    public int InliningBlock;

    // Whether the batch's text may spell a ROLLUP, CUBE or GROUPING SETS; null until asked.
    private bool? mentionsGroupingSets;

    /// <summary>Whether a <c>HAVING</c> is being parsed, and no query nested in it.</summary>
    public bool InHavingClause;

    /// <summary>
    /// Whether a call parsed here is wrapped as if in parentheses, so that a
    /// query found to group by it under grouping sets reads the group's key
    /// there (<see cref="Expressions.Parenthesized.GroupingKey"/>): in the
    /// clauses that may, of a batch whose text spells such sets.
    /// </summary>
    public bool WrapsGroupingKeys
    {
        get
        {
            return (this.InHavingClause || this.InliningClause is InliningClause.SelectList or InliningClause.OrderBy)
                && (this.mentionsGroupingSets ??= this.Command.SentText is { } text && (Mentions(text, "ROLLUP") || Mentions(text, "CUBE") || Mentions(text, "GROUPING")));

            static bool Mentions(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// The clause of <see cref="InliningBlock"/> being parsed, as far as real's
    /// scalar UDF inlining tells clauses apart.
    /// </summary>
    public InliningClause InliningClause;

    /// <summary>
    /// When non-null, every <see cref="Expressions.AggregateExpression"/>
    /// constructor registers itself here, letting the surrounding
    /// <see cref="Selection"/> parser learn which aggregates appear in the
    /// projection / HAVING clauses without re-walking the expression trees.
    /// Scoped by Selection.Parse: the outer caller sets the list before
    /// parsing projection / HAVING, then snapshots the collected aggregates
    /// and clears it. Nested SELECT scopes each get their own list.
    /// </summary>
    public List<Expressions.AggregateExpression>? AggregateCollector;

    /// <summary>
    /// The <see cref="AggregateCollector"/> of the query one level out, kept
    /// so an aggregate written inside a nested scope but reading only the
    /// enclosing query's columns can be re-homed to the query that owns those
    /// columns. Null at the outermost SELECT.
    /// </summary>
    public List<Expressions.AggregateExpression>? EnclosingAggregateCollector;

    /// <summary>
    /// Opens the frame one query specification parses in, collecting its
    /// aggregates into <paramref name="aggregates"/> and its windowed functions
    /// into <paramref name="windows"/> until the returned guard is disposed.
    /// </summary>
    public QueryBlockScope EnterQueryBlock(List<Expressions.AggregateExpression> aggregates, List<Expressions.WindowExpression> windows) => new(this, aggregates, windows);

    /// <summary>
    /// Monotonic parse-time occurrence counters, bumped once per node of the
    /// named kind as the parser builds expressions. Bracketing a sub-parse
    /// (snapshot before, compare after) answers "did this expression contain an
    /// aggregate / subquery / column reference?" without walking the finished
    /// tree, and counts a subquery's own aggregates and columns too, which a
    /// walk (stopping at the subquery's scope) would not.
    /// <para>Consumed by the aggregate-binding rules: Msg 130 (aggregate over an
    /// aggregate or subquery), Msg 144 (aggregate / subquery in a GROUP BY
    /// item) and Msg 164 (GROUP BY item with no column of its own). Deltas are
    /// only meaningful across a single sub-parse on one context — never read the
    /// absolute values.</para>
    /// <para>These deliberately do <b>not</b> reset per statement: every consumer
    /// compares two snapshots taken around the same parse, so only the
    /// difference is load-bearing, and a shared monotonic counter avoids any
    /// save/restore discipline at nested-SELECT boundaries.</para>
    /// </summary>
    public int AggregatesParsed;

    /// <inheritdoc cref="AggregatesParsed"/>
    public int SubqueriesParsed;

    /// <summary>
    /// Set while a <c>CASE</c>, <c>IIF</c> or <c>COALESCE</c> parses, whose
    /// subqueries real reads only as it needs them: one never starts its
    /// runtime constants ahead of its rows, as an <c>IF</c> or <c>WHILE</c>
    /// condition's doesn't (<see cref="ConditionDepth"/>; probed 2026-12-30
    /// against SQL Server 2025).
    /// </summary>
    public bool LeavesConstantsToRows;

    /// <summary>
    /// Monotonic count of FROM sources that read a linked server — a four-part
    /// name or an <c>OPENQUERY</c> rowset — for <c>GROUP BY ALL</c>'s Msg 7417,
    /// which asks whether a query's own <c>FROM</c> clause, derived tables
    /// included, holds one. Read as a difference across one parse, like
    /// <see cref="AggregatesParsed"/>.
    /// </summary>
    public int RemoteSourcesParsed;

    /// <summary>
    /// Column references parsed, net of function names. A bare name is built as
    /// a <see cref="Expressions.Reference"/> before the parser knows whether a
    /// <c>(</c> follows, so <c>GETDATE()</c> starts life looking exactly like a
    /// column; <c>Expression.ParseCallArguments</c> — the single funnel for
    /// every <c>&lt;reference&gt;(</c> shape — decrements on entry to cancel
    /// that. The delta across a sub-parse is therefore the count of *genuine*
    /// column references, which is what Msg 164 needs.
    /// </summary>
    /// <remarks>
    /// An <em>outer</em> column reference counts the same as a local one; a
    /// GROUP BY item that names only outer columns is told apart by resolving
    /// the finished item's references (<c>Selection.NamesOnlyOuterColumns</c>).
    /// </remarks>
    public int ColumnReferencesParsed;

    /// <summary>
    /// Armed while an operand that admits only scalar expressions is parsed —
    /// <c>PRINT</c>'s is the one such site. It has no column scope and no
    /// rowset scope, so a name reports <b>Msg 128</b> and a subquery reports
    /// <b>Msg 1046</b>, whichever the reading meets first.
    /// </summary>
    public bool ScalarOnlyOperand;

    /// <summary>
    /// Armed while a DML statement's <c>OUTPUT</c> item parses: a subquery
    /// there is Msg 10705, refused before its body binds.
    /// </summary>
    public bool InOutputItem;

    /// <summary>
    /// Set while a <c>MERGE</c>'s <c>OUTPUT</c> list parses, the one place
    /// <c>$action</c> is more than a column's name (<see cref="Expressions.MergeActionReference"/>).
    /// </summary>
    public bool ReadsMergeAction;

    /// <summary>
    /// True while a CHECK constraint's predicate or a computed column's
    /// expression parses, where a subquery is Msg 1046 (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    public bool InScalarDefinition;

    /// <summary>
    /// The first column reference met while <see cref="ScalarOnlyOperand"/> is
    /// armed. The reference is recorded rather than its name, since the dotted
    /// parts are appended after construction — the whole multi-part name only
    /// exists once the postfix loop is done with it, and Msg 128 names it as
    /// written. Left-to-right precedence falls out of the recording order: a
    /// subquery met later reports this name instead of its own error.
    /// </summary>
    public Expressions.Reference? ScalarOnlyColumnReference;

    /// <summary>
    /// Arms <see cref="ScalarOnlyOperand"/> with no column reference recorded
    /// yet, until the returned guard is disposed.
    /// </summary>
    public ScalarOnlyOperandScope EnterScalarOnlyOperand() => new(this);

    /// <summary>
    /// Non-null while a <c>CREATE RULE</c> predicate is parsed: each variable
    /// the predicate names is recorded here and parsed as a reference the
    /// enforcing site answers with the bound column's value, and a
    /// schema-qualified function call is refused (Msg 4105).
    /// </summary>
    public List<string>? RuleVariables;

    /// <summary>
    /// When non-null, the parse records the structural facts an indexed view
    /// is judged on into it. Installed only by the validation parse
    /// <c>CREATE INDEX</c> runs over a view's stored body, so every recording
    /// site is a null check on the normal path.
    /// </summary>
    public IndexedViewShape? IndexedViewShapeCollector;

    /// <summary>
    /// When non-null, every <c>NEXT VALUE FOR</c> parsed records its sequence
    /// here. Mirrors <see cref="AggregateCollector"/> / <see cref="WindowCollector"/>:
    /// collecting at construction catches a reference at any nesting depth
    /// without a tree walk. INSERT installs one around its <c>VALUES</c> tuple
    /// parse to enforce Msg 11731, and an assignment to a variable one to
    /// enforce Msg 11736 (<see cref="RejectSequenceDrawnTwice"/>).
    /// </summary>
    public List<Schemas.Sequence>? SequenceCollector;

    /// <summary>Raises Msg 11736 where the assignments of one statement, whose sequences <paramref name="assigned"/> holds, draw one of them twice.</summary>
    public static void RejectSequenceDrawnTwice(List<Schemas.Sequence> assigned)
    {
        if (assigned.Count > 1 && assigned.Count != assigned.Distinct().Count())
            throw SimulatedSqlException.NextValueForTwiceInAssignment();
    }

    /// <summary>
    /// Set while a <c>DECLARE</c>'s initializer is parsed without being run,
    /// where a sequence that doesn't exist yet leaves the rest of the
    /// statement to read (<see cref="Expressions.NextValueFor"/>).
    /// </summary>
    public bool InSkippedInitializer;

    /// <summary>
    /// When non-null, every <see cref="Expressions.WindowExpression"/>
    /// constructor registers itself here. Scoped by Selection.Parse around
    /// projection parsing — the executor needs the list to detect the
    /// windowed-projection branch (buffer + partition + sort + bind) and
    /// to know which expressions to bind row-number values into per row.
    /// </summary>
    public List<Expressions.WindowExpression>? WindowCollector;

    /// <summary>
    /// Named-window definitions from a trailing <c>WINDOW w AS (…)</c> clause,
    /// in written order. Populated when the clause is parsed (after HAVING);
    /// consumed to resolve <c>OVER w</c> references. A list rather than a
    /// dictionary because window names compare under the database collation,
    /// which isn't reachable from a field initializer, and a clause never holds
    /// more than a handful of entries. A nested query block owns the entries
    /// past <see cref="NamedWindowScope"/>, so a subquery's clause neither sees
    /// nor answers its enclosing block's.
    /// </summary>
    public readonly List<(string Name, Expressions.WindowExpression.WindowBody Body)> NamedWindowDefinitions = [];

    /// <summary>Set while the columns of a temporary table, a table variable or a table type are declared, whose names are tempdb's to compare.</summary>
    public bool DeclaresInTempdb;

    /// <summary>The collation the columns being declared compare under, their table's database's (see <see cref="Storage.HeapTable.Names"/>).</summary>
    public Collation DeclaredNames => this.DeclaresInTempdb ? Collation.Baseline : (this.ColumnsDatabase ?? this.CurrentDatabase).Collation;

    /// <summary>
    /// <c>OVER w</c> / <c>OVER (w …)</c> references awaiting resolution against
    /// <see cref="NamedWindowDefinitions"/> — the definition parses after the
    /// projection that references it, so the window is registered carrying only
    /// the reference's own refining elements and patched once the WINDOW clause
    /// is read.
    /// </summary>
    public readonly List<(Expressions.WindowExpression Window, Expressions.WindowExpression.WindowBody Reference)> PendingNamedWindows = [];

    /// <summary>
    /// Where the query block being parsed starts in
    /// <see cref="PendingNamedWindows"/> and <see cref="NamedWindowDefinitions"/>:
    /// its references resolve only against its own definitions, and its
    /// resolution removes only its own entries.
    /// </summary>
    public (int Pending, int Definitions) NamedWindowScope;

    /// <summary>
    /// Set while a DML statement nested as an <c>INSERT … SELECT</c>'s source
    /// parses (composable DML): its split point takes the statement's plan
    /// here and the statement returns unrun, for its source to run as the
    /// outer statement reads it (see <c>Simulation.ParseNestedWrite</c>).
    /// </summary>
    public NestedWriteCapture? NestedWrite;

    /// <summary>
    /// When false, registering a <see cref="Expressions.WindowExpression"/>
    /// raises Msg 4108 (`"Windowed functions can only appear in the SELECT
    /// or ORDER BY clauses."`). Default true; the Selection parser flips it
    /// false around the WHERE / GROUP BY / HAVING / ON / JOIN-predicate
    /// parses where SQL Server rejects windowed functions.
    /// </summary>
    public bool AllowsWindowExpressions = true;

    /// <summary>
    /// True while an <c>UPDATE</c> or <c>MERGE</c> statement parses, where a
    /// <c>NEXT VALUE FOR</c> may not carry an <c>OVER</c> (Msg 11717).
    /// </summary>
    public bool InUpdateOrMerge;

    /// <summary>
    /// True while a query block's own <c>WHERE</c> parses, where an
    /// aggregate-like <c>GROUPING</c> / <c>GROUPING_ID</c> call is Msg 147.
    /// A nested query block clears it.
    /// </summary>
    public bool InWhereClause;

    /// <summary>
    /// Which of SQL Server's <c>NEXT VALUE FOR</c> refusals the expression
    /// currently being parsed sits under, or <see cref="NextValueForScope.Allowed"/>
    /// in the positions that stay legal (a bare projection, a <c>VALUES</c>
    /// tuple, a column <c>DEFAULT</c>, a stored procedure's own statements).
    /// Each rejecting construct's parse sets it for its own duration and the
    /// <c>NEXT VALUE FOR</c> constructor consumes it, so the whole batch is
    /// refused at parse — which is what keeps the sequence from advancing.
    /// </summary>
    public NextValueForScope NextValueForRejection;

    /// <summary>
    /// Applies <paramref name="scope"/> to <see cref="NextValueForRejection"/>
    /// as a <em>floor</em> — it takes effect only when nothing stricter is
    /// already in force, since <see cref="NextValueForScope"/> declares its
    /// arms in real's own precedence order — until the returned guard is
    /// disposed.
    /// </summary>
    public ParserScope<NextValueForScope> EnterNextValueForScope(NextValueForScope scope) =>
        ParserScope.Enter(ref this.NextValueForRejection, this.NextValueForFloor(scope));

    /// <summary>
    /// Applies <paramref name="scope"/> as <see cref="EnterNextValueForScope"/>
    /// does, for the rest of a frame an enclosing guard already restores
    /// (<see cref="ParserScope.Save"/> on <see cref="NextValueForRejection"/>,
    /// or <see cref="EnterQueryBlock"/>).
    /// </summary>
    public void RaiseNextValueForFloor(NextValueForScope scope) => this.NextValueForRejection = this.NextValueForFloor(scope);

    private NextValueForScope NextValueForFloor(NextValueForScope scope) =>
        this.NextValueForRejection == NextValueForScope.Allowed || scope < this.NextValueForRejection ? scope : this.NextValueForRejection;

    /// <summary>
    /// How many <c>NEXT VALUE FOR</c> references have been parsed in a
    /// position real accepts. Two of real's refusals are properties of the
    /// whole statement rather than of the reference's own position — Msg
    /// 11721 for a set operator and Msg 11723 for an <c>ORDER BY</c> — and
    /// neither is known until after the select list has been read, so each is
    /// settled by comparing a counter against a snapshot taken where the
    /// statement began.
    /// </summary>
    public int SequenceDrawsParsed;

    /// <summary>
    /// The subset of <see cref="SequenceDrawsParsed"/> whose reference named
    /// no <c>OVER</c> clause of its own. An <c>OVER</c> exempts a reference
    /// from the <c>ORDER BY</c> refusal (Msg 11723) and from that one alone —
    /// probe-confirmed that it exempts from none of the others, the set
    /// operator's included — so the two checks read different counters.
    /// </summary>
    public int UnwindowedSequenceDrawsParsed;

    /// <summary>
    /// True while a query spec is read whose <c>ORDER BY</c>, <c>OFFSET</c> and
    /// set operators come after the reference: a <c>NEXT VALUE FOR</c> under a
    /// restriction that real's statement-level refusals outrank (a clause, a
    /// row limit, a conditional arm) is then recorded in
    /// <see cref="DeferredNextValueRefs"/> rather than refused where it parses,
    /// and the spec settles the whole list once it has read them.
    /// </summary>
    public bool DeferNextValueRefusals;

    /// <summary>
    /// Set when an expression in the query block being parsed reads a
    /// <see cref="RowLocator"/> (a <c>TEXTPTR</c>), so the plan the block builds
    /// installs the statement's <see cref="RowAddressMap"/> as it runs. Each
    /// block starts clear and hands its answer on to the enclosing block, whose
    /// sources a correlated locator may read.
    /// </summary>
    public bool ReadsRowLocators;

    /// <summary>
    /// The <c>OVER</c> definition each sequence's first reference in the
    /// statement starting at <see cref="SequenceOverStatementStart"/> wrote,
    /// as a normalized token string (empty for none); a later reference must
    /// write the same one.
    /// </summary>
    public Dictionary<Schemas.Sequence, string>? SequenceOverSignatures;

    /// <summary>The statement <see cref="SequenceOverSignatures"/> belongs to.</summary>
    public int SequenceOverStatementStart = -1;

    /// <summary>
    /// The variables the statement starting at <see cref="StatementVariablesStart"/>
    /// reads, against which its <c>OPTIMIZE FOR</c> is checked (Msg 322).
    /// </summary>
    public HashSet<string>? StatementVariables;

    /// <summary>The statement <see cref="StatementVariables"/> belongs to.</summary>
    public int StatementVariablesStart = -1;

    /// <summary>Notes that the statement being parsed reads <paramref name="name"/> (<see cref="StatementVariables"/>).</summary>
    public void NoteVariableRead(string name)
    {
        var statement = this.Batch.CurrentStatement.StartIndex;
        if (this.StatementVariablesStart != statement)
        {
            this.StatementVariablesStart = statement;
            this.StatementVariables?.Clear();
        }
        _ = (this.StatementVariables ??= new(BatchContext.VariableNameComparer)).Add(name);
    }

    /// <summary>Whether the statement being parsed reads <paramref name="name"/> (<see cref="NoteVariableRead"/>).</summary>
    public bool ReadsVariable(string name) =>
        this.StatementVariablesStart == this.Batch.CurrentStatement.StartIndex && this.StatementVariables is { } read && read.Contains(name);

    /// <summary>
    /// A reference wrote an <c>OVER</c> definition that differs from an earlier
    /// one's. Real judges that after every refusal above (a clause, a row
    /// limit, an <c>ORDER BY</c>, a conditional arm) has had its say, so the
    /// query spec raises it once those are settled.
    /// </summary>
    public bool SequenceOverMismatch;

    /// <summary>True while an <c>OVER</c> body is read, whose references are one of the clauses Msg 11720 names and escape the <c>ORDER BY</c> refusal.</summary>
    public bool InOverBody;

    /// <summary>True while a query's <c>TOP</c> count parses; a reference there is judged after every other one (<see cref="DeferredNextValueRef.InTop"/>).</summary>
    public bool InTopCount;

    /// <summary>
    /// Whether the walk reading this text reports what the session's
    /// <c>FIPS_FLAGGER</c> level flags — a compile or bind walk
    /// (<see cref="BatchContext.CreateTimeBinding"/>) under a level other than
    /// off (see <see cref="FipsFlagger"/>).
    /// </summary>
    public bool FlagsNonAnsi;

    /// <summary>
    /// Flags <paramref name="name"/>, a token just read, when it is an
    /// identifier longer than 18 characters: Msg 1025 at every level, state 1,
    /// or 2 bracketed — a double-quoted one isn't flagged — at the line of the
    /// statement holding it, each written occurrence once (probed 2026-10-17
    /// against SQL Server 2025).
    /// </summary>
    private void NoteNonAnsiIdentifier(Name name)
    {
        var value = name.Value;
        if (value.Length <= 18)
            return;
        byte state = 1;
        if (name is DelimitedIdentifier)
        {
            if (this.commandText[name.StartIndex] == '"')
                return;
            state = 2;
        }
        this.Batch.FlagNonAnsiIdentifier(name.StartIndex, SimulatedSqlException.FipsLongIdentifier(this.Batch, value, state));
    }

    /// <summary>Every reference parsed under <see cref="DeferNextValueRefusals"/>, in parse order; null until the first.</summary>
    public List<DeferredNextValueRef>? DeferredNextValueRefs;

    /// <summary>
    /// True while an <c>UPDATE</c> / <c>DELETE</c>'s own <c>FROM</c> clause is
    /// parsed, where real leaves a derived table's <c>NEXT VALUE FOR</c> legal
    /// (probe-confirmed) although every other derived table refuses it.
    /// </summary>
    public bool AllowNextValueForInFromClause;

    /// <summary>
    /// Collects the column references parsed while a <b>non-APPLY</b> FROM
    /// source's own arguments are read — a table-valued function's arguments,
    /// <c>STRING_SPLIT</c> / <c>OPENJSON</c>'s, a <c>VALUES</c> constructor's
    /// cells. SQL Server binds those in a scope that excludes the FROM's own
    /// sources (only <c>APPLY</c> grants laterality), so a reference landing
    /// on a sibling is Msg 4104 there; the collected list is what the check
    /// runs over once every source is parsed and the sibling set is known.
    /// Null everywhere else, including inside any nested query body — a
    /// <see cref="Selection"/> parse suspends it, so a derived table's own
    /// references never leak into the enclosing source's list.
    /// </summary>
    public List<Expressions.Reference>? FromSourceColumnSink;

    /// <summary>
    /// The FROM clause being parsed, which records the names its <c>ON</c>
    /// predicates and <c>APPLY</c> right sides bind against part of it (see
    /// <see cref="Selection.PartialScopeBinding"/>); null outside one.
    /// </summary>
    public Selection.PartialScopeBinding? FromBinding;

    /// <summary>
    /// Collects every column reference parsed while an <c>ON</c> predicate or
    /// an <c>APPLY</c> right side is read, at any depth — a nested query body
    /// keeps it, since its correlated names bind against the same part of the
    /// FROM clause — so a name bound there can be pinned once the clause is
    /// whole. Null outside those regions.
    /// </summary>
    public List<Expressions.Reference>? PartialScopeReferences;

    /// <summary>
    /// Constructs seen while parsing one branch of a WITH body, recorded
    /// rather than rejected on sight: a branch only becomes the <i>recursive
    /// member</i> — where SQL Server forbids them — once its parse turns up a
    /// self-reference, which can come after the construct itself. The WITH
    /// parser resets this per branch and raises afterwards.
    /// </summary>
    /// <remarks>
    /// Real applies the restriction to the recursive member's whole text, so
    /// a DISTINCT or aggregate inside a nested subquery counts too
    /// (probe-confirmed 2026-07-31) — which is why these are set at the parse
    /// sites rather than read off the branch's own plan.
    /// </remarks>
    public RecursiveMemberConstructs RecursiveBranchConstructs;

    /// <summary>How many references a recursive CTE's members have made to it, which whoever parses a part of one counts by difference.</summary>
    public int RecursiveReferencesParsed;

    /// <summary>
    /// When true, <see cref="Expression.Parse(ParserContext)"/>'s postfix
    /// loop treats a bare <c>:</c> (not followed by a second <c>:</c>) as
    /// end-of-expression rather than a syntax error. Lets the
    /// <c>JSON_OBJECT(key : value, ...)</c> grammar parse a key expression
    /// that stops at the <c>:</c> separator. Callers hold it with a
    /// <see cref="ParserScope"/> guard so nested key parses (e.g. a
    /// JSON_OBJECT used as a value inside another JSON_OBJECT's key) don't
    /// leak the flag outside their immediate scope. The <c>::</c>
    /// type-prefix postfix (<c>hierarchyid::Parse(...)</c> etc.) still
    /// resolves normally — only single-colon shapes are affected.
    /// </summary>
    public bool StopExpressionAtBareColon;

    /// <summary>
    /// Where a statement that is about to raise found its own end on a
    /// <c>(</c> opening the next statement (its start index), or -1: the
    /// cursor-recovery scan past a deferred statement otherwise reads that
    /// <c>(</c> as more of the failed statement and skips the next one.
    /// </summary>
    public int StatementEndedOnParen = -1;

    /// <summary>
    /// Parse-time chain of outer-scope column-type resolvers, used to plan
    /// the output schema of a correlated subquery whose projection references
    /// an enclosing SELECT's columns. Set by <see cref="Selection"/>'s
    /// FROM-source dispatch around the WHERE / GROUP BY / HAVING parse so
    /// any nested EXISTS / IN(SELECT) parser sees the chained resolver and
    /// passes it down. Each level captures the prior value so the chain
    /// recurses naturally; null means the top-level scope.
    /// </summary>
    public Func<MultiPartName, SqlType>? OuterTypeResolver;

    /// <summary>
    /// The FROM sources of the query level being parsed. Installed by
    /// <see cref="Selection"/> as soon as the FROM clause is parsed — before the
    /// select list and before WHERE — and restored on the way out, so each level
    /// offers its own scope. Null where no query scope exists (a CHECK
    /// constraint, a computed column).
    /// </summary>
    /// <remarks>
    /// Two parse-time decisions read it: a <c>CONTAINS</c> / <c>FREETEXT</c>
    /// predicate binds its column specification here (real reports Msg 1046
    /// where there is no scope), and a dotted name whose leaf is a spatial
    /// member name asks whether its qualifier is a spatial <i>column</i>, which
    /// is what tells <c>Location.Lat</c>'s property read apart from an
    /// <c>alias.column</c> reference.
    /// </remarks>
    public FromSource[]? ScopeSources;

    /// <summary>
    /// The <see cref="ScopeSources"/> of every query enclosing the one parsing,
    /// outermost first, pushed as each query block opens and popped as it
    /// closes — what a <c>MATCH</c> in a correlated subquery binds an outer
    /// node or edge against. One list for the parse's lifetime, so opening a
    /// block allocates nothing.
    /// </summary>
    public readonly List<FromSource[]> EnclosingScopes = [];

    /// <summary>
    /// The entries of <see cref="EnclosingScopes"/> that are an <c>APPLY</c>'s
    /// left side rather than an enclosing query, which a <c>MATCH</c> on the
    /// right side may not bind against (Msg 13920).
    /// </summary>
    public readonly HashSet<FromSource[]> ApplyLeftScopes = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Set while a <c>MERGE</c>'s <c>USING</c> table source parses, where an
    /// <c>ON</c> after a <c>CROSS JOIN</c> or <c>APPLY</c> is the statement's
    /// own rather than a misplaced join condition.
    /// </summary>
    public bool OnEndsTableSource;

    /// <summary>
    /// The columns a <c>CREATE TABLE</c> list has declared so far, or an
    /// <c>ALTER TABLE … ADD</c> target's, by name, while the list parses — how a computed column
    /// or a CHECK tells a CLR type column's member (<c>p.X</c>) or a spatial column's
    /// property (<c>loc.Lat</c>) from a two-part column name, with no query scope to ask.
    /// </summary>
    public Func<MultiPartName, SqlType?>? DeclaredColumnTypes;

    /// <summary>
    /// The Dynamic Data Masking counterpart of <see cref="OuterTypeResolver"/>:
    /// the mask an enclosing query's column reads through, so a correlated
    /// subquery or an <c>APPLY</c> body projecting it masks as a direct
    /// reference would (probed 2026-09-27 against SQL Server 2025). Installed
    /// only once the simulation has declared a mask.
    /// </summary>
    public Func<MultiPartName, DataMask?>? OuterMaskResolver;

    /// <summary>
    /// Whether a left source's column an <c>APPLY</c>'s right side reads is
    /// declared nullable, for a body that projects it and for the rowset
    /// functions whose columns take their nullability from their arguments
    /// (<c>Selection.ArgumentIsNullable</c>); null where nothing is applied.
    /// </summary>
    public Func<MultiPartName, bool>? AppliedColumnIsNullable;

    /// <summary>
    /// The joins between <see cref="ScopeSources"/>, installed alongside them,
    /// so a <c>MATCH</c> predicate can tell a comma-listed source from one
    /// joined with <c>JOIN</c> or <c>APPLY</c> (Msg 13920).
    /// </summary>
    public JoinSpec[]? ScopeJoins;

    /// <summary>
    /// The sources the current WHERE clause's <c>MATCH</c> predicates have
    /// bound, non-null only while a WHERE parses — which is also the only place
    /// <c>MATCH</c> is recognized.
    /// </summary>
    public Expressions.MatchScope? MatchScope;

    /// <summary>
    /// The <c>WITHIN GROUP (GRAPH PATH)</c> aggregates the query being parsed
    /// has met, which its <c>SHORTEST_PATH</c> computes; one list per query
    /// level, installed alongside <see cref="AggregateCollector"/>.
    /// </summary>
    public List<Expressions.GraphPathAggregate>? GraphPathAggregates;

    /// <summary>
    /// Common-table-expression bindings registered by a <c>WITH</c> prefix
    /// that scope to the immediately-following statement. Populated by
    /// <c>Simulation.ParseCteBindings</c> before the SELECT / INSERT /
    /// UPDATE / DELETE / MERGE dispatch and cleared at the top of the next
    /// statement iteration. Consulted by <c>Selection.ParseSingleFromSource</c>
    /// before falling through to <see cref="Database.Schemas"/>; matching
    /// names build a deferred-plan <see cref="FromSource"/> (re-runs per
    /// reference, parallel to derived tables in FROM). Null when no WITH
    /// prefix is in scope.
    /// </summary>
    public Dictionary<string, CteBinding>? CteBindings;

    /// <summary>The limit of the statement being parsed, once something of it asked (<see cref="RecursionOfStatement"/>); cleared as a statement begins, whose limit is no other's.</summary>
    public RecursionLimit? Recursion;

    /// <summary>The limit of the statement being parsed, for a CTE, view or inline function it reads to hold.</summary>
    public RecursionLimit RecursionOfStatement() => this.Recursion ??= new RecursionLimit();

    /// <summary>
    /// The namespace bindings a <c>WITH XMLNAMESPACES (…)</c> prefix declares,
    /// scoped — like <see cref="CteBindings"/> — to the immediately-following
    /// statement and cleared at the top of the next iteration. Read by every
    /// <c>FOR XML</c> clause the statement contains, nested subqueries
    /// included, since real re-declares the bindings on each serialized
    /// fragment's outermost element. Null when no such prefix is in scope.
    /// </summary>
    public ForXmlNamespaces? XmlNamespaces;

    /// <summary>
    /// Every table and view a <c>FROM</c> clause names while one is installed,
    /// subqueries and derived tables included — what a write through a
    /// partitioned view reads besides its target, which real refuses when it
    /// reaches a member table (Msg 4439), and the partitioned views a cursor's
    /// query reads. Null otherwise.
    /// </summary>
    public List<Schemas.SchemaObject>? PartitionedWriteReads;

    /// <summary>
    /// Accumulates the real tables / views / TVFs a query reads, so the
    /// outermost <see cref="Selection.Parse"/> can attach them to the built
    /// <see cref="Selection.ReferencedSecurables"/> for the execution-time
    /// SELECT check. Non-null only while a top-level query expression is being
    /// parsed (nested subqueries / derived tables append to the same list, so
    /// the top-level plan aggregates every read); module bodies parse with
    /// their own <see cref="ParserContext"/> and so never leak into a
    /// caller's list.
    /// </summary>
    public List<ReferencedSecurable>? SecurableSink;

    /// <summary>
    /// The CTEs the body being parsed reads, each with the lock hints of the
    /// reference, for <c>Simulation.CteUnderLockHints</c>; null outside a
    /// CTE's body.
    /// </summary>
    public List<(CteBinding Cte, Selection.TableHintInfo LockHints)>? CteReadSink;

    /// <summary>
    /// Accumulates, per table / view <c>object_id</c>, the set of 1-based column
    /// ordinals a query reads (select list / WHERE / JOIN ON / GROUP BY /
    /// HAVING / ORDER BY), so the outermost <see cref="Selection.Parse"/> can
    /// attach them to <see cref="Selection.ReadColumnsByObject"/> for the
    /// execution-time column-level SELECT check. Principal-independent, so it
    /// rides the cached plan; created alongside <see cref="SecurableSink"/> and
    /// null outside a top-level query expression (module bodies never leak into
    /// a caller's map). An empty column set means the object is read without
    /// naming a specific column (<c>COUNT(*)</c> / <c>SELECT 1</c>), which real
    /// SQL Server checks as requiring SELECT on <em>every</em> column.
    /// </summary>
    public Dictionary<Schemas.SchemaObject, ColumnReadTarget>? ReadColumnSink;

    /// <summary>
    /// The names a single-target <c>UPDATE</c>'s or <c>DELETE</c>'s SET list
    /// and WHERE read of the target, noted as they bind so that a subquery's
    /// correlated references, which no walk of the statement's own expressions
    /// reaches, join its column-level SELECT check; null outside such a
    /// statement.
    /// </summary>
    public List<string>? TargetReads;

    /// <summary>
    /// A binding error the current query expression owes, held until its
    /// whole statement has parsed: the <c>GROUP BY</c> item errors (Msg 144 /
    /// Msg 164) and the refusals of a quantified call (<c>QuantifiedCall</c>).
    /// Real parses a batch before binding any of it, so a syntax error anywhere
    /// past the offending clause outranks its binding error:
    /// <c>GROUP BY 'a' 'b'</c> is Msg 102 at <c>'b'</c>, not Msg 164
    /// (probe-confirmed, both messages), and the FROM clause's own Msg 208
    /// outranks a select-list call's. The first offender wins, which is the
    /// order an immediate throw produced. Only a top-level query expression
    /// flushes it, so a site outside one (<see cref="SecurableSink"/> null)
    /// throws instead.
    /// </summary>
    public SimulatedSqlException? PendingBindError;

    public Simulation Simulation => Command.simulation;

    /// <summary>
    /// The connection backing <see cref="Command"/>. Always a
    /// <see cref="SimulatedDbConnection"/>: <see cref="SimulatedDbCommand"/>'s
    /// constructor takes one and the setter rejects re-assignment, so once
    /// the command exists this cast is never wrong and never null. Used by
    /// transaction-related parsers and <see cref="Expressions.TranCountExpression"/>
    /// to reach the connection's <see cref="SimulatedDbConnection.CurrentTransaction"/>.
    /// </summary>
    public SimulatedDbConnection Connection => Command.Connection!;

    /// <summary>
    /// The database this batch is executing against. Threads through
    /// <see cref="SimulatedDbConnection.CurrentDatabase"/>; once
    /// <c>USE &lt;db&gt;</c> support lands, switching mid-batch flips this
    /// for subsequent statements without parsers having to thread a separate
    /// pointer.
    /// </summary>
    public Database CurrentDatabase => Connection.CurrentDatabase;

    /// <summary>
    /// A saved parse position: the tokenizer's character index, the current
    /// token, and the ordinal of that token within the batch's token sequence.
    /// All three restore together, and the parser moves the cursor both
    /// backwards and forwards through saved checkpoints — a lookahead that
    /// scans ahead, rewinds to re-parse from an earlier point, then jumps back
    /// to where the scan stopped is the <c>FROM</c>-clause probe's shape.
    /// </summary>
    public readonly struct Checkpoint(int index, Token? token, int memoPosition, int previousTokenEnd)
    {
        public readonly int Index = index;
        public readonly Token? Token = token;
        public readonly int MemoPosition = memoPosition;
        public readonly int PreviousTokenEnd = previousTokenEnd;
    }

    /// <summary>
    /// Snapshots the current tokenizer position and current token so a
    /// caller can probe the upcoming token via <see cref="MoveNext"/> and
    /// then restore to this point if the lookahead doesn't match. The
    /// tokenizer is index-driven (re-running <see cref="MoveNext"/> from
    /// the saved index produces the same token sequence), so a checkpoint
    /// + restore round-trip is byte-stable.
    /// </summary>
    public Checkpoint SaveCheckpoint() => new(this.index, this.Token, this.memoPosition, this.PreviousTokenEnd);

    /// <summary>
    /// Raw source text of the command from <paramref name="startIndex"/> up to the
    /// current (lookahead) <see cref="Token"/>, trailing whitespace trimmed —
    /// capturing an expression's original syntax for catalog <c>definition</c>
    /// columns (CHECK / DEFAULT). Pass the <see cref="Token.StartIndex"/> of the
    /// expression's first token, snapshotted before parsing; call once the
    /// expression parse has positioned <see cref="Token"/> on the following token
    /// (or run off the end, where the slice extends to the command's end).
    /// </summary>
    public string SourceTextFrom(int startIndex) =>
        this.commandText[startIndex..(this.Token?.StartIndex ?? this.commandText.Length)].TrimEnd();

    /// <summary>
    /// Whether the statement from <paramref name="startIndex"/> to the last
    /// token read names a temporary table, a <c>SELECT</c>'s <c>INTO</c>
    /// destination apart.
    /// </summary>
    public bool NamesTemporaryTable(int startIndex)
    {
        var index = startIndex;
        Token? first = null, previous = null;
        while (index < this.PreviousTokenEnd
            && Tokenizer.NextTokenPastBlanks(this.commandText, ref index, this.CurrentDatabase.Collation, this.QuotedIdentifiers, this.CurrentDatabase.CompatibilityLevel) is { } token)
        {
            first ??= token;
            if (token is Name { Value: ['#', ..] }
                && !(previous is ReservedKeyword { Keyword: Keyword.Into } && first is ReservedKeyword { Keyword: Keyword.Select or Keyword.With }))
            {
                return true;
            }
            previous = token;
        }
        return false;
    }

    /// <summary>
    /// Whether the columns of the query from <paramref name="startIndex"/> to
    /// the last token read take their values from any of
    /// <paramref name="variables"/>: one standing in a select list, but for
    /// what a <c>CAST</c> or <c>CONVERT</c> gives a type of its own, a row
    /// limit, a <c>CASE</c> or <c>IIF</c> only tests, and a subquery reads
    /// past its own list (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    public bool ColumnsReadAny(HashSet<string> variables, int startIndex)
    {
        var index = startIndex;
        // Per open parenthesis, and per CASE: whether what stands there goes
        // into a column, whether a comma changes that (an IIF's test), and
        // whether a CASE opened it.
        var open = new Stack<(bool Counts, bool AfterComma, bool IsCase)>();
        open.Push((false, false, false));
        Token? previous = null;
        while (index < this.PreviousTokenEnd
            && Tokenizer.NextTokenPastBlanks(this.commandText, ref index, this.CurrentDatabase.Collation, this.QuotedIdentifiers, this.CurrentDatabase.CompatibilityLevel) is { } token)
        {
            var (counts, afterComma, isCase) = open.Peek();
            switch (token)
            {
                case AtPrefixedString { Value: var name } when counts && variables.Contains(name):
                    return true;
                case Operator { Character: '(' }:
                    open.Push(previous switch
                    {
                        ReservedKeyword { Keyword: Keyword.Convert or Keyword.Over or Keyword.Top or Keyword.Try_Convert } => (false, false, false),
                        Name { Value: var function } when BuiltInToken.EqualsAny(function, "CAST", "PARSE", "TRY_CAST", "TRY_PARSE") => (false, false, false),
                        Name { Value: var function } when BuiltInToken.EqualsAny(function, "CHOOSE", "IIF") => (false, counts, false),
                        _ => (counts, counts, false),
                    });
                    break;
                case Operator { Character: ')' } when open.Count > 1:
                    _ = open.Pop();
                    break;
                case Operator { Character: ',' } when counts != afterComma && !isCase:
                    Replace((afterComma, afterComma, false));
                    break;
                case ReservedKeyword { Keyword: Keyword.Case }:
                    open.Push((false, counts, true));
                    break;
                case ReservedKeyword { Keyword: Keyword.End } when isCase:
                    _ = open.Pop();
                    break;
                case ReservedKeyword { Keyword: Keyword.When } when isCase:
                    Replace((false, afterComma, true));
                    break;
                case ReservedKeyword { Keyword: Keyword.Else or Keyword.Then } when isCase:
                    Replace((afterComma, afterComma, true));
                    break;
                // A subquery's list counts where the subquery itself does.
                case ReservedKeyword { Keyword: Keyword.Select } when open.Count == 1:
                    Replace((true, true, false));
                    break;
                case ReservedKeyword { Keyword: Keyword.From or Keyword.Where or Keyword.Group or Keyword.Having or Keyword.Order or Keyword.For or Keyword.Option } when !isCase:
                    Replace((false, false, false));
                    break;
                default:
                    break;
            }
            previous = token;
        }
        return false;

        void Replace((bool Counts, bool AfterComma, bool IsCase) state)
        {
            _ = open.Pop();
            open.Push(state);
        }
    }

    /// <summary>
    /// The expression from <paramref name="startIndex"/> to <see cref="Token"/>,
    /// as <see cref="SourceTextFrom"/> slices it, in the form real stores in a
    /// CHECK (a <paramref name="predicate"/>), DEFAULT or computed column's
    /// <c>definition</c>, wrapped in the one parenthesis pair every such
    /// column adds; null when the expression is outside the grammar
    /// <see cref="CanonicalDefinition"/> renders.
    /// </summary>
    public string? CanonicalDefinitionFrom(int startIndex, bool predicate)
    {
        var end = this.Token?.StartIndex ?? this.commandText.Length;
        var tokens = new List<Token>();
        var index = startIndex;
        while (index < end && Tokenizer.NextToken(this.commandText, ref index, this.CurrentDatabase.Collation, this.QuotedIdentifiers, this.CurrentDatabase.CompatibilityLevel) is Token token)
        {
            if (token is not (Tokens.Whitespace or Tokens.Comment))
                tokens.Add(token);
        }
        return CanonicalDefinition.Render(tokens, predicate) is { } canonical ? $"({canonical})" : null;
    }

    /// <summary>The line the command's text ends on, its trailing line break included.</summary>
    public int LastLine => Token.LineAt(this.commandText, this.commandText.Length);

    /// <summary>
    /// <see cref="Token.LineNumber"/> of a token of this context's text,
    /// counting only the line breaks between it and the token last asked
    /// about: every statement asks for the line it starts on, which counted
    /// from the text's start made a script's run quadratic in its statements.
    /// </summary>
    public int LineOf(Token token)
    {
        var index = token.StartIndex;
        var text = this.commandText.AsSpan();
        this.lineMemoLine = index >= this.lineMemoIndex
            ? this.lineMemoLine + text[this.lineMemoIndex..index].Count('\n')
            : this.lineMemoLine - text[index..this.lineMemoIndex].Count('\n');
        this.lineMemoIndex = index;
        return this.lineMemoLine;
    }

    /// <summary>Where <see cref="LineOf"/> last placed a token, and that token's line.</summary>
    private int lineMemoIndex;
    private int lineMemoLine = 1;

    /// <summary>
    /// The command-text character just ahead of <paramref name="token"/>, or
    /// <c>'\0'</c> at the start of the text.
    /// </summary>
    public char CharBefore(Token token) => token.StartIndex > 0 ? this.commandText[token.StartIndex - 1] : '\0';

    /// <summary>
    /// Whether this batch's raw text carries anything a <c>label:</c> or a
    /// <c>GOTO</c> could be spelled with — a necessary condition for both, so
    /// a false reading lets the label pre-scan skip its token walk outright.
    /// The two vectorized text searches are far cheaper than the walk they
    /// replace, and almost every batch fails them.
    /// </summary>
    public bool MightCarryLabelsOrGoto =>
        this.commandText.Contains(':', StringComparison.Ordinal)
        || this.commandText.Contains("goto", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The tokens from the one <paramref name="start"/> sat on up to, not
    /// including, <see cref="Token"/> — a statement's own, once it has parsed —
    /// when this parse holds its token sequence (replaying a memoized one or
    /// collecting one), so a reader of the statement's tokens needn't
    /// tokenize its text again; null otherwise.
    /// </summary>
    public List<Token>? StatementTokens(Checkpoint start)
    {
        var first = start.MemoPosition - 1;
        var end = this.Token is null ? this.memoPosition : this.memoPosition - 1;
        if (start.Token is null || first < 0 || end <= first)
            return null;
        if (this.memoTokens is { } sequence)
        {
            if (end > sequence.Length || !ReferenceEquals(sequence[first], start.Token))
                return null;
            return [.. sequence.AsSpan(first, end - first)];
        }
        if ((this.memoCollector ?? this.publishedTokens) is { } collected && end <= collected.Count && ReferenceEquals(collected[first], start.Token))
            return collected.GetRange(first, end - first);
        return null;
    }

    /// <summary>
    /// Whether this parse walks a token sequence it shares or is collecting
    /// one — the precondition for recording where a statement ends so a later
    /// parse of the same text can jump there (<see cref="CanJumpTo"/>).
    /// </summary>
    public bool HoldsTokenSequence => this.memoTokens is not null || this.memoCollector is not null;

    /// <summary>
    /// Whether <paramref name="checkpoint"/>, captured by another parse of the
    /// same text, names a position in the memoized sequence this parse walks:
    /// the token it sat on is the sequence's own at that ordinal. Only then can
    /// <see cref="RestoreCheckpoint"/> move this parse there without reading
    /// the tokens between.
    /// </summary>
    /// <remarks>
    /// A checkpoint past the last token — a statement ending the text with no
    /// separator — sits on no token, and names the end of the sequence.
    /// </remarks>
    public bool CanJumpTo(Checkpoint checkpoint) =>
        this.memoTokens is { } sequence
        && checkpoint.MemoPosition > 0
        && checkpoint.MemoPosition <= sequence.Length
        && this.memoPosition <= checkpoint.MemoPosition
        && (checkpoint.Token is null
            ? checkpoint.MemoPosition == sequence.Length
            : ReferenceEquals(sequence[checkpoint.MemoPosition - 1], checkpoint.Token));

    /// <summary>
    /// Moves this parse to <paramref name="checkpoint"/>, which
    /// <see cref="CanJumpTo"/> accepted, as reading the tokens up to it would
    /// have — including, at the end of the text, the last token read.
    /// </summary>
    public void JumpTo(Checkpoint checkpoint)
    {
        this.RestoreCheckpoint(checkpoint);
        if (checkpoint.Token is null)
            this.LastToken = this.memoTokens![^1];
    }

    /// <summary>
    /// Restores a checkpoint captured by <see cref="SaveCheckpoint"/>.
    /// </summary>
    public void RestoreCheckpoint(Checkpoint checkpoint)
    {
        this.index = checkpoint.Index;
        this.Token = checkpoint.Token;
        this.memoPosition = checkpoint.MemoPosition;
        this.PreviousTokenEnd = checkpoint.PreviousTokenEnd;
    }

    /// <summary>
    /// Advances <see cref="Token"/> to the next token, if one exists.
    /// </summary>
    public void MoveNextOptional()
    {
        _ = MoveNext();
    }

    /// <summary>
    /// Returns the next token in the enumeration, or null.
    /// </summary>
    /// <returns>The next token if the enumerator was advanced, otherwise null.</returns>
    public Token? GetNextOptional()
    {
        return MoveNext() ? this.Token : null;
    }

    /// <summary>
    /// Returns the next token in the enumeration, throwing an exception if the end was reached instead.
    /// </summary>
    /// <returns>The next token.</returns>
    /// <exception cref="SimulatedSqlException">Incorrect syntax near '{token}'.</exception>
    public Token GetNextRequired()
    {
        var previous = this.Token;
        return MoveNext() ? this.Token : throw SimulatedSqlException.SyntaxErrorNear(previous);
    }

    /// <summary>
    /// Returns the next token in the enumeration, throwing an exception if the end was reached instead or the token is the wrong type.
    /// </summary>
    /// <typeparam name="T">The expected type of the new token.</typeparam>
    /// <returns>The next token.</returns>
    /// <exception cref="SimulatedSqlException">Incorrect syntax near '{token}'.</exception>
    public T GetNextRequired<T>()
        where T : Token
    {
        var previous = this.Token;

        return MoveNext() && this.Token is T current ? current : throw SimulatedSqlException.SyntaxErrorNear(previous);
    }

    /// <summary>
    /// Advances <see cref="Token"/> to the next token in the enumeration, throwing an exception if the end was reached instead.
    /// The <see cref="ParserContext"/> used for this call is returned.
    /// </summary>
    /// <returns>This instance.</returns>
    /// <exception cref="SimulatedSqlException">Incorrect syntax near '{token}'.</exception>
    public ParserContext MoveNextRequiredReturnSelf()
    {
        this.MoveNextRequired();
        return this;
    }

    /// <summary>
    /// Advances <see cref="Token"/> to the next token in the enumeration, throwing an exception if the end was reached instead.
    /// </summary>
    /// <exception cref="SimulatedSqlException">Incorrect syntax near '{token}'.</exception>
    public void MoveNextRequired()
    {
        var previous = this.Token;
        if (!MoveNext())
            throw SimulatedSqlException.SyntaxErrorNear(previous);
    }

    /// <summary>
    /// Advances <see cref="Token"/> to the next token, throwing an exception
    /// if the end was reached or if the new token isn't of type
    /// <typeparamref name="T"/>. Use when the caller needs the type assertion
    /// but not the token value — pairs with <see cref="GetNextRequired{T}"/>
    /// the same way <see cref="MoveNextRequired"/> pairs with
    /// <see cref="GetNextRequired"/>.
    /// </summary>
    /// <typeparam name="T">The expected type of the new token.</typeparam>
    /// <exception cref="SimulatedSqlException">Incorrect syntax near '{token}'.</exception>
    public void MoveNextRequired<T>()
        where T : Token
    {
        var previous = this.Token;
        if (!MoveNext() || this.Token is not T)
            throw SimulatedSqlException.SyntaxErrorNear(previous);
    }

    /// <summary>
    /// Updates <see cref="Token"/> with the next usable token in <see cref="commandText"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="Whitespace"/> and <see cref="Comment"/> tokens are skipped.
    /// <see cref="index"/> is updated to the position of the next token.
    /// </remarks>
    /// <returns>True if another token was found, otherwise false.</returns>
    /// <exception cref="SimulatedSqlException">A literal real's lexer refuses, unless <see cref="ReadsPastLexErrors"/>.</exception>
    [MemberNotNullWhen(true, nameof(Token))]
    public bool MoveNext()
    {
        if (!this.MoveNextToken())
            return false;
        if (this.Token is Numeric { LexErrorNumber: not 0 } refused)
        {
            if (!this.ReadsPastLexErrors)
                throw refused.NewLexError();
            this.ReadPastLexError = true;
        }
        return true;
    }

    /// <summary>
    /// Whether a literal real's lexer refuses reads as its stand-in value
    /// rather than raising: set by the batch compile walk, which reports every
    /// such literal in the text itself, ahead of and around the walk's syntax
    /// errors, as real's lexer reads on past one.
    /// </summary>
    public bool ReadsPastLexErrors;

    /// <summary>Whether a parse under <see cref="ReadsPastLexErrors"/> read a literal real's lexer refuses.</summary>
    public bool ReadPastLexError;

    [MemberNotNullWhen(true, nameof(Token))]
    private bool MoveNextToken()
    {
        if (!this.memoBound)
        {
            BindTokenMemo();
        }
        else if ((this.memoTokens is not null || this.memoCollector is not null) && !TokenMemoInputsUnchanged())
        {
            // A mid-batch SET QUOTED_IDENTIFIER or USE changed what the
            // remaining characters tokenize to. Everything consumed so far was
            // read under the old inputs and stays valid — `index` is one past
            // it — so live tokenization simply resumes from here, and nothing
            // is published (the sequence would be a splice of two settings).
            this.memoTokens = null;
            this.memoCollector = null;
        }

        if (this.memoTokens is { } memo)
        {
            if (this.memoPosition < memo.Length)
            {
                var memoized = memo[this.memoPosition++];
                this.index = memoized.EndIndex;
                if (this.Token is { } previous)
                    this.PreviousTokenEnd = previous.EndIndex;
#if DEBUG
                tokens.Add(memoized);
#endif
                this.Token = memoized;
                if (this.FlagsNonAnsi && memoized is Name memoizedName)
                    this.NoteNonAnsiIdentifier(memoizedName);
                return true;
            }

            this.index = commandText.Length;
            if (this.Token is { } last)
            {
                this.PreviousTokenEnd = last.EndIndex;
                this.LastToken = last;
            }
            this.Token = null;
            return false;
        }

        var scanFrom = index;
        try
        {
            while (Tokenizer.NextTokenPastBlanks(commandText, ref index, this.CurrentDatabase.Collation, this.QuotedIdentifiers, this.CurrentDatabase.CompatibilityLevel) is Token token)
            {
                if (token is Whitespace or Comment)
                {
                    scanFrom = index;
                    continue;
                }

#if DEBUG
                tokens.Add(token);
#endif
                CollectToken(token);
                this.memoPosition++;
                if (this.Token is { } previous)
                    this.PreviousTokenEnd = previous.EndIndex;
                this.Token = token;
                if (this.FlagsNonAnsi && token is Name name)
                    this.NoteNonAnsiIdentifier(name);
                return true;
            }
        }
        catch (SimulatedSqlException refused)
        {
            // The tokenizer refused a character (Msg 102 / 103 / 105 / 113).
            // It leaves `index` past the text it was mid-way through, so a
            // later scan — the dispatch loop's error recovery — resumes beyond
            // the refused span and can still reach end-of-text. Collecting
            // through that would publish a sequence with the refused span
            // missing, and the next execution would parse the hole instead of
            // raising: the probe that found this reported Msg 105 once and
            // Msg 102 forever after. A text the tokenizer won't read is a text
            // with no sequence to share.
            this.memoCollector = null;
            // A string or comment the text ends inside is read as a token the
            // parse ends at, which settles whether the statement it cut off
            // adds a syntax error to the lexer's.
            if (refused.Number is not (105 or 113))
                throw;
            while (Tokenizer.IsBlank(commandText[scanFrom]))
                scanFrom++;
            if (this.Token is { } previous)
                this.PreviousTokenEnd = previous.EndIndex;
            this.Token = new UnterminatedToken(commandText, scanFrom, this.Token);
            index = commandText.Length;
            return true;
        }

        // End of text reached with no tokenization error: the collected
        // sequence is complete and safe to share. Publishing here — and only
        // here — is what keeps a text whose tokenizer raises mid-way out of
        // the memo, so its error fires at the same character every time.
        // The count check is defensive: a sequence with an unwritten slot
        // would be a hole, and the parse that produced it is not one worth
        // trusting to serve every later execution.
        if (this.memoCollector is { } collected && collected.Count == this.memoPosition)
        {
            this.publishedTokens = collected;
            if (!RewritesTokenizationInputs(collected))
            {
                Token[] sequence = [.. collected];
                this.Simulation.TokenMemo.Publish(this.memoKey, sequence);
                if (this.Batch.CompiledFor is { } running)
                    running.Parser.walkedTokens = (this.memoKey, sequence);
            }
            this.memoCollector = null;
        }

        if (this.Token is { } final)
        {
            this.PreviousTokenEnd = final.EndIndex;
            this.LastToken = final;
        }
        this.Token = null;
        return false;
    }

    /// <summary>
    /// Whether a completed token sequence names a construct that can change
    /// the tokenizer's own inputs partway through the same text — a
    /// <c>SET QUOTED_IDENTIFIER</c> (or the <c>ANSI_DEFAULTS</c> bundle that
    /// carries it), a <c>USE</c> switching the database whose collation and
    /// compatibility level the tokenizer reads, or an <c>ALTER</c> that could
    /// re-collate or re-level the current one. No single token sequence is
    /// correct for such a text, because its two halves tokenize under
    /// different settings.
    /// <para>
    /// The live parse handles this by abandoning the memo the moment the
    /// inputs move; this is the other half, and it exists because tokenizing
    /// runs ahead of dispatch. A lookahead that scans to end-of-text — the
    /// <c>FROM</c>-clause probe does, over a batch with no separators —
    /// completes the sequence <em>before</em> the statement that flips the
    /// setting has run, so abandonment alone would leave a wrong sequence
    /// already published. Judging the finished sequence needs no ordering
    /// assumption at all.
    /// </para>
    /// </summary>
    private static bool RewritesTokenizationInputs(List<Token> collected)
    {
        foreach (var token in collected)
        {
            switch (token)
            {
                case ReservedKeyword { Keyword: Keyword.Use or Keyword.Alter }:
                    return true;
                case Name name when name.Span.Equals("QUOTED_IDENTIFIER", StringComparison.OrdinalIgnoreCase)
                    || name.Span.Equals("ANSI_DEFAULTS", StringComparison.OrdinalIgnoreCase):
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Records a live-tokenized token at its ordinal position in the sequence
    /// being collected. Addressed by <see cref="memoPosition"/> rather than
    /// appended because the parser re-reads: a checkpoint restore rewinds the
    /// cursor and the tokens after it are read again. Re-reading the same
    /// character position under unchanged inputs produces an equal token, so
    /// overwriting the slot is a no-op in content; what matters is that the
    /// slot's <em>ordinal</em> is the one the token belongs at, which append
    /// would get wrong the moment a restore jumped the cursor forward again.
    /// </summary>
    private void CollectToken(Token token)
    {
        if (this.memoCollector is not { } collector)
            return;
        if (this.memoPosition < collector.Count)
            collector[this.memoPosition] = token;
        else if (this.memoPosition == collector.Count)
            collector.Add(token);
        else
            this.memoCollector = null; // Unreachable: a slot was never written.
    }

    /// <summary>
    /// Binds this parse to the simulation's token memo on the first
    /// <see cref="MoveNext"/>: either replaying a stored sequence for this
    /// text, or collecting one for the next execution. Deferred to first use
    /// rather than done in a field initializer so a context built and never
    /// walked costs nothing.
    /// </summary>
    private void BindTokenMemo()
    {
        this.memoBound = true;
        var database = this.CurrentDatabase;
        this.memoKey = new TokenMemoKey(commandText, database.Collation, database.CompatibilityLevel, this.QuotedIdentifiers);
        var memo = this.Simulation.TokenMemo;
        // The collected sequence also serves Query Store, which reads a
        // statement's tokens back rather than tokenizing its text a second
        // time.
        if (memo.TryGet(this.memoKey) is { } stored)
            this.memoTokens = stored;
        else if (this.walkedTokens is { } walked && walked.Key.Equals(this.memoKey))
            this.memoTokens = walked.Tokens;
        else
            this.memoCollector = [];
    }

    /// <summary>
    /// Tokenizes the whole text before its parse when no memoized sequence
    /// serves it, as the batch compile walk does, so a statement it parses for
    /// the run ends at a token the run's own parse reads (see
    /// <see cref="CanJumpTo"/>). A text the tokenizer refuses, or whose
    /// tokenization inputs change partway, is left to tokenize as it parses.
    /// </summary>
    public void TokenizeAhead()
    {
        if (this.memoBound)
            return;
        this.BindTokenMemo();
        if (this.memoCollector is null)
            return;
        var database = this.CurrentDatabase;
        var collected = new List<Token>();
        var at = 0;
        try
        {
            while (Tokenizer.NextTokenPastBlanks(this.commandText, ref at, database.Collation, this.QuotedIdentifiers, database.CompatibilityLevel) is Token token)
            {
                if (token is not (Whitespace or Comment))
                    collected.Add(token);
            }
        }
        catch (SimulatedSqlException)
        {
            return;
        }
        if (RewritesTokenizationInputs(collected))
            return;
        Token[] sequence = [.. collected];
        this.memoCollector = null;
        this.memoTokens = sequence;
        this.Simulation.TokenMemo.Publish(this.memoKey, sequence);
        if (this.Batch.CompiledFor is { } running)
            running.Parser.walkedTokens = (this.memoKey, sequence);
    }

    /// <summary>
    /// What a statement's parse leaves in this context besides its cursor,
    /// saved before the parse so that one abandoned partway — the batch compile
    /// walk's parse of a statement for the run, which declines by throwing — can
    /// be put back for the walk's own parse to begin over (see
    /// <see cref="RestoreStatementState"/>).
    /// </summary>
    public readonly struct StatementState(ParserContext context)
    {
        public readonly List<ReferencedSecurable>? SecurableSink = context.SecurableSink;
        public readonly int SecurablesSunk = context.SecurableSink?.Count ?? 0;
        public readonly Dictionary<Schemas.SchemaObject, ColumnReadTarget>? ReadColumnSink = context.ReadColumnSink;

        /// <summary>
        /// A sink's entries as they stood, where a statement begins with one
        /// open — a statement before it that failed partway left it so.
        /// </summary>
        public readonly KeyValuePair<Schemas.SchemaObject, ColumnReadTarget>[]? ReadColumnsSunk = context.ReadColumnSink?.ToArray();
        public readonly List<FromSource>? BodySeekShapeHolders = context.BodySeekShapeHolders;
        public readonly SimulatedSqlException? PendingBindError = context.PendingBindError;
        public readonly Expressions.Reference? ScalarOnlyColumnReference = context.ScalarOnlyColumnReference;
        public readonly List<Expressions.Reference>? FromSourceColumnSink = context.FromSourceColumnSink;
        public readonly List<Selection.JoinHintSite>? JoinHintSites = context.JoinHintSites;
        public readonly RecursionLimit? Recursion = context.Recursion;
        public readonly Token? LastToken = context.LastToken;
        public readonly RecursiveMemberConstructs RecursiveBranchConstructs = context.RecursiveBranchConstructs;
        public readonly int ColumnReferencesParsed = context.ColumnReferencesParsed;
        public readonly int AggregatesParsed = context.AggregatesParsed;
        public readonly int SubqueriesParsed = context.SubqueriesParsed;
        public readonly int GroupingCallsParsed = context.GroupingCallsParsed;
        public readonly int SequenceDrawsParsed = context.SequenceDrawsParsed;
        public readonly int UnwindowedSequenceDrawsParsed = context.UnwindowedSequenceDrawsParsed;
        public readonly int StatementVariablesStart = context.StatementVariablesStart;
        public readonly int PendingNamedWindows = context.PendingNamedWindows.Count;
        public readonly int NamedWindowDefinitions = context.NamedWindowDefinitions.Count;
        public readonly bool ReadsRowLocators = context.ReadsRowLocators;
        public readonly bool ForBrowseSeen = context.ForBrowseSeen;
        public readonly bool SimpleParameterizationBlocked = context.SimpleParameterizationBlocked;
        public readonly bool JoinOrderEnforced = context.JoinOrderEnforced;
        public readonly bool ReadPastLexError = context.ReadPastLexError;
    }

    /// <summary>Saves what a statement's parse may leave behind, for <see cref="RestoreStatementState"/>.</summary>
    public StatementState SaveStatementState() => new(this);

    /// <summary>Puts back what <paramref name="state"/> saved, and the cursor at <paramref name="start"/>.</summary>
    public void RestoreStatementState(in StatementState state, Checkpoint start)
    {
        this.SecurableSink = state.SecurableSink;
        state.SecurableSink?.RemoveRange(state.SecurablesSunk, state.SecurableSink.Count - state.SecurablesSunk);
        this.ReadColumnSink = state.ReadColumnSink;
        if (state.ReadColumnSink is { } readColumns)
        {
            readColumns.Clear();
            foreach (var (read, target) in state.ReadColumnsSunk!)
                readColumns[read] = target;
        }
        this.BodySeekShapeHolders = state.BodySeekShapeHolders;
        this.PendingBindError = state.PendingBindError;
        this.ScalarOnlyColumnReference = state.ScalarOnlyColumnReference;
        this.FromSourceColumnSink = state.FromSourceColumnSink;
        this.JoinHintSites = state.JoinHintSites;
        this.Recursion = state.Recursion;
        this.RecursiveBranchConstructs = state.RecursiveBranchConstructs;
        this.ColumnReferencesParsed = state.ColumnReferencesParsed;
        this.AggregatesParsed = state.AggregatesParsed;
        this.SubqueriesParsed = state.SubqueriesParsed;
        this.GroupingCallsParsed = state.GroupingCallsParsed;
        this.SequenceDrawsParsed = state.SequenceDrawsParsed;
        this.UnwindowedSequenceDrawsParsed = state.UnwindowedSequenceDrawsParsed;
        this.StatementVariablesStart = state.StatementVariablesStart;
        this.PendingNamedWindows.RemoveRange(state.PendingNamedWindows, this.PendingNamedWindows.Count - state.PendingNamedWindows);
        this.NamedWindowDefinitions.RemoveRange(state.NamedWindowDefinitions, this.NamedWindowDefinitions.Count - state.NamedWindowDefinitions);
        this.ReadsRowLocators = state.ReadsRowLocators;
        this.ForBrowseSeen = state.ForBrowseSeen;
        this.SimpleParameterizationBlocked = state.SimpleParameterizationBlocked;
        this.JoinOrderEnforced = state.JoinOrderEnforced;
        this.ReadPastLexError = state.ReadPastLexError;
        this.RestoreCheckpoint(start);
        this.LastToken = state.LastToken;
    }

    /// <summary>The memoized tokens from the current one on; empty while the text tokenizes as it parses.</summary>
    public ReadOnlySpan<Token> MemoizedTokensAhead() =>
        this.memoTokens is { } sequence && this.memoPosition > 0 ? sequence.AsSpan(this.memoPosition - 1) : default;

    /// <summary>
    /// Whether the tokenization inputs still match the ones
    /// <see cref="BindTokenMemo"/> captured. <c>QUOTED_IDENTIFIER</c> flips
    /// mid-batch at the textual position of its <c>SET</c>, and <c>USE</c>
    /// swaps the database whose collation tags string literals and whose
    /// compatibility level decides the reserved words — both change what the
    /// characters after them tokenize to.
    /// </summary>
    private bool TokenMemoInputsUnchanged()
    {
        var database = this.CurrentDatabase;
        return this.QuotedIdentifiers == this.memoKey.QuotedIdentifiers
            && ReferenceEquals(database.Collation, this.memoKey.Collation)
            && database.CompatibilityLevel == this.memoKey.CompatibilityLevel;
    }

#if DEBUG
    /// <summary>
    /// Contains all the non-whitespace tokens that have been read so far.
    /// </summary>
    private readonly List<Token> tokens = [];

    /// <summary>
    /// Returns a string representation of the tokenized command.
    /// The <see cref="Token"/> token is wrapped by '»' and '«'.
    /// </summary>
    /// <returns>The string representation.</returns>
    public override string ToString()
    {
        var command = this.commandText;
        Span<char> result = stackalloc char[command.Length + 2];
        if (this.Token is { } token)
        {
            token.Highlight(result);
        }
        else if (index >= command.Length)
        {
            command.CopyTo(result);
            result[^2] = '»';
            result[^1] = '«';
        }
        else
        {
            // Pre-MoveNext state: cursor at the start.
            result[0] = '»';
            result[1] = '«';
            command.CopyTo(result[2..]);
        }

        return new string(result);
    }
#endif
}

/// <summary>One <c>NEXT VALUE FOR</c> reference recorded for its query spec to settle, with the restriction it parsed under.</summary>
internal sealed class DeferredNextValueRef(NextValueForScope scope)
{
    public readonly NextValueForScope Scope = scope;

    /// <summary>The reference names an <c>OVER</c> of its own, which exempts it from the <c>ORDER BY</c> refusal alone.</summary>
    public bool Windowed;

    /// <summary>The reference sits in an <c>OVER</c> body — a window's <c>PARTITION BY</c> / <c>ORDER BY</c>, or a windowed aggregate's argument.</summary>
    public bool OverBody;

    /// <summary>The reference sits in the query's <c>TOP</c> count.</summary>
    public bool InTop;
}

/// <summary>
/// The construct a <c>NEXT VALUE FOR</c> reference sits inside, and with it
/// which of SQL Server's refusals applies. Probed against SQL Server 2025
/// (2026-08-05); each arm carries the message real raises, and every one of
/// them is a <em>parse</em>-time refusal of the whole batch, so the sequence
/// never advances and a <c>TRY</c> in the same batch never sees it.
/// <para>
/// <b>Declaration order is the precedence order</b>, lowest ordinal winning:
/// a reference that sits under two restrictions at once reports the earlier
/// arm. Every neighbouring pair was probed directly — a <c>DISTINCT</c>
/// statement whose <c>WHERE</c> holds the reference is Msg 11721 not 11720, a
/// <c>TOP</c> query whose <c>WHERE</c> holds it is 11720 not 11739, an
/// aggregate argument inside a <c>CASE</c> is 11725 not 11741, and so on.
/// <see cref="ParserContext.EnterNextValueForScope"/> is what applies the
/// order, so a construct nested inside a stricter one never relaxes it.
/// </para>
/// </summary>
internal enum NextValueForScope
{
    /// <summary>A position real accepts: a bare projection, a <c>VALUES</c> tuple, a column <c>DEFAULT</c>, a stored procedure's own statement.</summary>
    Allowed,

    /// <summary>A nested query or stored expression — a derived table, a CTE, a subquery, an <c>APPLY</c> body, a view / function body, a computed column, a <c>CHECK</c> constraint, a table type's default. Msg 11719.</summary>
    Nested,

    /// <summary>An aggregate's argument. Msg 11725.</summary>
    Aggregate,

    /// <summary>A statement that dedupes or combines rowsets — <c>DISTINCT</c>, <c>UNION</c>, <c>UNION ALL</c>, <c>EXCEPT</c>, <c>INTERSECT</c>. Msg 11721.</summary>
    Deduplicating,

    /// <summary>A statement carrying an <c>ORDER BY</c>, where the reference names no <c>OVER</c> of its own. Msg 11723.</summary>
    OrderedStatement,

    /// <summary>A clause of the query — <c>TOP</c> / <c>OVER</c> / <c>OUTPUT</c> / <c>ON</c> / <c>WHERE</c> / <c>GROUP BY</c> / <c>HAVING</c> / <c>ORDER BY</c>. Msg 11720.</summary>
    Clause,

    /// <summary>A statement carrying a <c>TOP</c> or an <c>OFFSET</c>. Msg 11739.</summary>
    RowLimited,

    /// <summary>An arm of <c>CASE</c> / <c>COALESCE</c> / <c>IIF</c> / <c>ISNULL</c> / <c>NULLIF</c>. Msg 11741 — which names <c>CHOOSE</c> too, though real accepts that one.</summary>
    Conditional,

    /// <summary>A <c>MERGE</c> action's own expression. Msg 11742 — only a default constraint on the target may draw from a sequence there.</summary>
    MergeAction,

    /// <summary>A statement real declines to define the reference in at all, such as <c>PRINT</c>. Msg 11738.</summary>
    Unsupported,
}

/// <summary>The kinds of module whose defining query <see cref="ParserContext.DefiningModuleQuery"/> marks.</summary>
internal enum DefiningModuleQuery
{
    None,
    View,
    InlineFunction,
}
