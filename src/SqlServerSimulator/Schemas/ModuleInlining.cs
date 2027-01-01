using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using System.Collections.Frozen;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// Computes <c>sys.sql_modules.inline_type</c> and
/// <c>sys.sql_modules.is_inlineable</c> — the scalar-UDF-inlining pair real
/// SQL Server reports for every module row.
/// </summary>
/// <remarks>
/// <para>
/// <b>The shape.</b> Probe-confirmed against SQL Server 2025: an inline TVF
/// reports 1 / 1, a plain scalar function reports 1 / 1, and a procedure,
/// view, DML or DDL trigger, or multi-statement TVF reports 0 / 0. Neither
/// column is compatibility-level gated — a scalar function created at level
/// 140 still reports 1 / 1, and lowering the level after the fact doesn't move
/// it; the level gates whether the optimizer actually inlines, not what the
/// catalog records.
/// </para>
/// <para>
/// <b>The split between the two.</b> <c>is_inlineable</c> answers whether the
/// body <em>could</em> be inlined; <c>inline_type</c> answers whether it
/// <em>would</em> be. They part only on <c>WITH INLINE = OFF</c>, which reports
/// 0 / 1.
/// </para>
/// <para>
/// <b>What keeps a body from inlining</b> was probed construct by construct
/// against SQL Server 2025 (2026-12-31); one outside that set reports 1 where
/// real may report 0:
/// </para>
/// <list type="bullet">
/// <item><description>a built-in that reads the clock, draws at random or
/// reports on the statement before (<see cref="Intrinsics"/>,
/// <see cref="GlobalVariables"/>), <c>STRING_AGG</c>, an <c>xml</c> method, or
/// a system view of <see cref="SystemViews"/>: in the body itself, or in a
/// view or inline table-valued function it reads, however deep, by name or
/// through a synonym. Neither a scalar function it calls nor a multi-statement
/// one passes any on;</description></item>
/// <item><description>more than one <c>RETURN</c>, a <c>WHILE</c>, a
/// <c>GOTO</c>, an <c>EXEC</c>, a cursor, a table variable, a common table
/// expression;</description></item>
/// <item><description>a variable assigned from itself by a statement that
/// queries — <c>SELECT @v = @v + col FROM t</c>, <c>SET @v += (SELECT …)</c> —
/// where <c>SET @v = @v + 1</c> inlines;</description></item>
/// <item><description>a <c>SELECT</c> assigning variables in an order, unless
/// it takes one row by <c>TOP 1</c> or <c>FETCH NEXT 1 ROW</c>;</description></item>
/// <item><description>a parameter of an alias or table type or a variable of
/// one the body names again, and
/// <c>WITH EXECUTE AS</c> anyone but <c>CALLER</c>.</description></item>
/// </list>
/// <para>
/// A body calling its own function inlines. Real settles the answer at
/// <c>CREATE</c>: a view altered afterwards to read the clock leaves it, and
/// so does one created after the function that names it.
/// </para>
/// </remarks>
internal static partial class ModuleInlining
{
    /// <summary>
    /// The built-ins that keep a body from inlining. The other session and
    /// metadata functions — <c>USER_ID</c>, <c>OBJECT_ID</c>,
    /// <c>IDENT_CURRENT</c>, the <c>ERROR_*</c> family — don't, so the set is
    /// narrower than <see cref="ModuleDeterminism"/>'s.
    /// </summary>
    private static readonly FrozenSet<string> Intrinsics = new[]
    {
        "CRYPT_GEN_RANDOM",
        "GETDATE",
        "GETUTCDATE",
        "NEWID",
        "RAND",
        "ROWCOUNT_BIG",
        "SCOPE_IDENTITY",
        "STRING_AGG",
        "SYSDATETIME",
        "SYSDATETIMEOFFSET",
        "SYSUTCDATETIME",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The <c>@@</c> variables that keep a body from inlining; <c>@@SPID</c>, <c>@@IDENTITY</c>, <c>@@TRANCOUNT</c> and the settings don't.</summary>
    private static readonly FrozenSet<string> GlobalVariables = new[]
    {
        "CONNECTIONS",
        "CPU_BUSY",
        "DBTS",
        "ERROR",
        "IDLE",
        "IO_BUSY",
        "MAX_CONNECTIONS",
        "NESTLEVEL",
        "PACKET_ERRORS",
        "PACK_RECEIVED",
        "PACK_SENT",
        "PROCID",
        "ROWCOUNT",
        "TIMETICKS",
        "TOTAL_ERRORS",
        "TOTAL_READ",
        "TOTAL_WRITE",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The <c>xml</c> data-type methods. A body invoking one is not
    /// inlineable (probe-confirmed on <c>.value()</c>).
    /// </summary>
    private static readonly FrozenSet<string> XmlMethods = new[]
    {
        "exist",
        "modify",
        "nodes",
        "query",
        "value",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The <c>(inline_type, is_inlineable)</c> pair for
    /// <paramref name="module"/>'s <c>sys.sql_modules</c> row.
    /// </summary>
    internal static (bool InlineType, bool IsInlineable) Evaluate(SchemaObject module) => module switch
    {
        InlineTableValuedFunction => (true, true),
        // A CLR routine has no sys.sql_modules row at all, so it never
        // reaches here; the guard keeps the token scan off an empty body.
        ClrScalarFunction => (false, false),
        ScalarFunction scalar => IsInlineable(scalar) ? (scalar.InlineOption != false, true) : (false, false),
        _ => (false, false),
    };

    /// <summary>Whether real inlines <paramref name="function"/> where the calling statement and the database's settings let it.</summary>
    internal static bool Inlines(ScalarFunction function) => Evaluate(function).InlineType;

    private static bool IsInlineable(ScalarFunction function) =>
        function.IsInlineable ??= IsInlineable(function.Schema, function.Parameters, function.BodyText, function.ExecuteAsClause);

    /// <summary>
    /// Whether a scalar function of <paramref name="schema"/> with these
    /// parameters, this body and this <c>EXECUTE AS</c> clause is inlineable,
    /// by what its names resolve to as it is created — what
    /// <c>WITH INLINE = ON</c> requires.
    /// </summary>
    internal static bool IsInlineable(Schema schema, IEnumerable<UdfParameter> parameters, string body, string? executeAsClause)
    {
        if (executeAsClause is not null && !executeAsClause.Equals("CALLER", StringComparison.OrdinalIgnoreCase))
            return false;
        foreach (var parameter in parameters)
        {
            if (parameter.TableType is not null || parameter.AliasType is not null)
                return false;
        }
        var tokens = Tokenize(body);
        return StatementsInline(tokens, schema) && !ReachesDisqualifier(tokens, schema, visited: null);
    }

    private static List<Token> Tokenize(string body)
    {
        List<Token> tokens = [];
        var index = 0;
        while (Tokenizer.NextToken(body, ref index, Collation.Baseline) is { } token)
        {
            if (token is not (Whitespace or Comment))
                tokens.Add(token);
        }
        return tokens;
    }

    // Whether the body is made of statements real inlines, whatever they read.
    private static bool StatementsInline(List<Token> tokens, Schema schema)
    {
        var returns = 0;
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i] is not ReservedKeyword { Keyword: var keyword })
                continue;
            switch (keyword)
            {
                case Keyword.Exec:
                case Keyword.Execute:
                case Keyword.Goto:
                case Keyword.While:
                case Keyword.Return when ++returns > 1:
                // A cursor variable alone is inlined.
                case Keyword.Cursor when tokens[i - 1] is not AtPrefixedString:
                // WITH c AS (…) or WITH c (…); a hint opens a parenthesis, and
                // GROUP BY … WITH ROLLUP ends its clause.
                case Keyword.With when i + 2 < tokens.Count && tokens[i + 1] is Name
                    && tokens[i + 2] is ReservedKeyword { Keyword: Keyword.As } or Operator { Character: '(' }:
                case Keyword.Declare when DeclaresTableOrAliasType(tokens, i, StatementEnd(tokens, i), schema):
                case Keyword.Select or Keyword.Set when AssignsFromItselfOrInOrder(tokens, i, StatementEnd(tokens, i)):
                    return false;
            }
        }
        return true;
    }

    /// <summary>
    /// The index past the statement whose first token is at
    /// <paramref name="start"/>, or past the query block when that one is
    /// nested: a <c>;</c>, a parenthesis closing one outside it, or, at its own
    /// level, a word that begins another statement or ends the block it is in.
    /// </summary>
    private static int StatementEnd(List<Token> tokens, int start)
    {
        var (depth, cases) = (0, 0);
        for (var i = start + 1; i < tokens.Count; i++)
        {
            switch (tokens[i])
            {
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case Operator { Character: ')' } when --depth < 0:
                case Operator { Character: ';' }:
                    return i;
                case ReservedKeyword { Keyword: Keyword.Case } when depth == 0:
                    cases++;
                    break;
                case ReservedKeyword { Keyword: Keyword.End } when depth == 0 && cases > 0:
                    cases--;
                    break;
                case ReservedKeyword { Keyword: Keyword.Select } when tokens[i - 1] is ReservedKeyword { Keyword: Keyword.Union or Keyword.All or Keyword.Except or Keyword.Intersect }:
                    break;
                case ReservedKeyword { Keyword: Keyword.Begin or Keyword.Close or Keyword.Deallocate or Keyword.Declare or Keyword.Delete or Keyword.Else or Keyword.End or Keyword.Goto or Keyword.If or Keyword.Insert or Keyword.Open or Keyword.Return or Keyword.Select or Keyword.Set or Keyword.Update or Keyword.While }
                    when depth == 0 && cases == 0:
                    return i;
            }
        }
        return tokens.Count;
    }

    // DECLARE @t TABLE (…), or DECLARE @a int, @b dbo.PhoneNumber.
    private static bool DeclaresTableOrAliasType(List<Token> tokens, int declare, int end, Schema schema)
    {
        var depth = 0;
        for (var i = declare + 1; i < end; i++)
        {
            switch (tokens[i])
            {
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case Operator { Character: ')' }:
                    depth--;
                    break;
                case AtPrefixedString variable when depth == 0 && (i == declare + 1 || tokens[i - 1] is Operator { Character: ',' }):
                    var type = i + 1;
                    if (type < end && tokens[type] is ReservedKeyword { Keyword: Keyword.As })
                        type++;
                    if (type >= end)
                        break;
                    if (tokens[type] is ReservedKeyword { Keyword: Keyword.Table })
                        return true;
                    // One declared and never named again counts for nothing.
                    if (tokens[type] is not Name name || (tokens.FindAll(token => token is AtPrefixedString other && other.Span.Equals(variable.Span, StringComparison.OrdinalIgnoreCase)).Count < 2 && !IsInitialized(tokens, type, end)))
                        break;
                    if (type + 2 < end && tokens[type + 1] is Operator { Character: '.' } && tokens[type + 2] is Name leaf)
                    {
                        if (schema.Database.Schemas.TryGetValue(name.Value, out var named) && named.AliasTypes.ContainsKey(leaf.Value))
                            return true;
                    }
                    else if (schema.AliasTypes.ContainsKey(name.Value) || (schema.Database.Schemas.TryGetValue(Database.DefaultSchemaName, out var dbo) && dbo.AliasTypes.ContainsKey(name.Value)))
                    {
                        return true;
                    }
                    break;
            }
        }
        return false;
    }

    // Whether the variable whose type is at index type is given a value there.
    private static bool IsInitialized(List<Token> tokens, int type, int end)
    {
        var depth = 0;
        for (var i = type; i < end && !(depth == 0 && tokens[i] is Operator { Character: ',' }); i++)
        {
            if (tokens[i] is Operator { Character: '=' })
                return true;
            depth += tokens[i] is Operator { Character: '(' } ? 1 : tokens[i] is Operator { Character: ')' } ? -1 : 0;
        }
        return false;
    }

    /// <summary>
    /// Whether the <c>SELECT</c> or <c>SET</c> at <paramref name="start"/>
    /// assigns a variable from itself while it queries — a <c>FROM</c>, a
    /// <c>WHERE</c> or a subquery anywhere in it — or, a <c>SELECT</c>,
    /// assigns in an order without taking just one row.
    /// </summary>
    private static bool AssignsFromItselfOrInOrder(List<Token> tokens, int start, int end)
    {
        var (assigns, fromItself, queries, orders, takesOneRow) = (false, false, false, false, TakesTopOne(tokens, start));
        var depth = 0;
        AtPrefixedString? assigned = null;
        for (var i = start + 1; i < end; i++)
        {
            switch (tokens[i])
            {
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case Operator { Character: ')' }:
                    depth--;
                    break;
                case Operator { Character: ',' } when depth == 0:
                    assigned = null;
                    break;
                case ReservedKeyword { Keyword: Keyword.From or Keyword.Where } when depth == 0:
                    queries = true;
                    assigned = null;
                    break;
                case ReservedKeyword { Keyword: Keyword.Select }:
                    queries = true;
                    break;
                case ReservedKeyword { Keyword: Keyword.Order } when depth == 0:
                    orders = true;
                    break;
                case ReservedKeyword { Keyword: Keyword.Fetch } when depth == 0 && i + 2 < end && IsOne(tokens[i + 2]):
                    takesOneRow = true;
                    break;
                case AtPrefixedString variable when assigned is null && depth == 0 && i + 1 < end && tokens[i + 1] is Operator { Character: var sign }:
                    var compound = sign != '=' && i + 2 < end && tokens[i + 2] is Operator { Character: '=' or '|' } after
                        && (after.Character == '=' || (sign == '|' && i + 3 < end && tokens[i + 3] is Operator { Character: '=' }));
                    if (sign != '=' && !compound)
                        break;
                    assigns = true;
                    fromItself |= compound;
                    assigned = variable;
                    break;
                case AtPrefixedString read when assigned is not null && read.Span.Equals(assigned.Span, StringComparison.OrdinalIgnoreCase):
                    fromItself = true;
                    break;
            }
        }
        return (fromItself && queries) || (assigns && orders && !takesOneRow);
    }

    // SELECT [DISTINCT] TOP 1 or TOP (1), not of a percentage.
    private static bool TakesTopOne(List<Token> tokens, int select)
    {
        var i = select + 1;
        if (i < tokens.Count && tokens[i] is ReservedKeyword { Keyword: Keyword.Distinct or Keyword.All })
            i++;
        if (i + 1 >= tokens.Count || tokens[i] is not ReservedKeyword { Keyword: Keyword.Top })
            return false;
        i++;
        var parenthesized = tokens[i] is Operator { Character: '(' };
        if (parenthesized)
            i++;
        if (i >= tokens.Count || !IsOne(tokens[i]))
            return false;
        i++;
        if (parenthesized && (i >= tokens.Count || tokens[i++] is not Operator { Character: ')' }))
            return false;
        return i >= tokens.Count || tokens[i] is not ReservedKeyword { Keyword: Keyword.Percent };
    }

    private static bool IsOne(Token token) => token is Numeric && token.Source is "1";

    /// <summary>
    /// Whether <paramref name="tokens"/>, a body in <paramref name="schema"/>,
    /// hold a built-in, <c>xml</c> method or system view that keeps a function
    /// from inlining, or read a view or inline table-valued function that does.
    /// </summary>
    private static bool ReachesDisqualifier(List<Token> tokens, Schema schema, HashSet<SchemaObject>? visited)
    {
        var intrinsics = Intrinsics.GetAlternateLookup<ReadOnlySpan<char>>();
        var globals = GlobalVariables.GetAlternateLookup<ReadOnlySpan<char>>();
        var xmlMethods = XmlMethods.GetAlternateLookup<ReadOnlySpan<char>>();
        for (var i = 0; i < tokens.Count; i++)
        {
            switch (tokens[i])
            {
                case ReservedKeyword { Keyword: Keyword.Current_Date or Keyword.Current_Timestamp }:
                    return true;
                case DoubleAtPrefixedString global when globals.Contains(global.Span):
                    return true;
                // An unqualified call is a built-in's: real refuses a bare
                // user-function call.
                case Name name when i + 1 < tokens.Count && tokens[i + 1] is Operator { Character: '(' }
                    && (i > 0 && tokens[i - 1] is Operator { Character: '.' } ? xmlMethods : intrinsics).Contains(name.Span):
                    return true;
            }
        }

        foreach (var (qualifier, leaf) in SourcesNamedBy(tokens, schema))
        {
            if (qualifier is not null && BuiltInToken.Equals(qualifier, "sys") ? SystemViews.Contains(leaf)
                : qualifier is not null && BuiltInToken.Equals(qualifier, "INFORMATION_SCHEMA") ? InformationSchemaViews.Contains(leaf)
                : SourceReachesDisqualifier(schema, qualifier, leaf, visited ??= []))
            {
                return true;
            }
        }
        return false;
    }

    private static bool SourceReachesDisqualifier(Schema schema, string? qualifier, string leaf, HashSet<SchemaObject> visited)
    {
        var database = schema.Database;
        var found = qualifier is null
            ? SourceIn(schema, leaf) ?? (database.Schemas.TryGetValue(Database.DefaultSchemaName, out var dbo) ? SourceIn(dbo, leaf) : null)
            : database.Schemas.TryGetValue(qualifier, out var named) ? SourceIn(named, leaf) : null;
        if (found is null || !visited.Add(found))
            return false;
        return found switch
        {
            View view => ReachesDisqualifier(Tokenize(view.BodyText), view.Schema, visited),
            InlineTableValuedFunction function => ReachesDisqualifier(Tokenize(function.BodyText), function.Schema, visited),
            Synonym { BaseObject: { Count: <= 2 } target } synonym => SourceReachesDisqualifier(synonym.Schema, target.ImmediateQualifier, target.Leaf, visited),
            _ => false,
        };
    }

    private static SchemaObject? SourceIn(Schema schema, string leaf) =>
        schema.HeapTables.ContainsKey(leaf) ? null
        : schema.Views.TryGetValue(leaf, out var view) ? view
        : schema.Functions.TryGetValue(leaf, out var function) ? function
        : schema.Synonyms.TryGetValue(leaf, out var synonym) ? synonym
        : null;

    /// <summary>
    /// The names in this database standing where a <c>FROM</c> clause names
    /// a source: past <c>FROM</c>, <c>JOIN</c>, <c>APPLY</c>, a comma of its
    /// own level or a parenthesis opened at one of those.
    /// </summary>
    private static List<(string? Qualifier, string Leaf)> SourcesNamedBy(List<Token> tokens, Schema schema)
    {
        List<(string?, string)> names = [];
        var outer = new Stack<bool>();
        var (inFrom, expected) = (false, false);
        for (var i = 0; i < tokens.Count; i++)
        {
            switch (tokens[i])
            {
                case Operator { Character: '(' }:
                    outer.Push(inFrom);
                    inFrom = expected;
                    continue;
                case Operator { Character: ')' }:
                    inFrom = outer.Count > 0 && outer.Pop();
                    break;
                case ReservedKeyword { Keyword: Keyword.From or Keyword.Join }:
                case UnquotedString { ContextualKeyword: ContextualKeyword.Apply } when inFrom:
                case Operator { Character: ',' } when inFrom:
                    (inFrom, expected) = (true, true);
                    continue;
                case ReservedKeyword { Keyword: Keyword.Where or Keyword.Group or Keyword.Order or Keyword.Having or Keyword.Union or Keyword.Except or Keyword.Intersect or Keyword.Select }:
                    inFrom = false;
                    break;
                case Name first when expected:
                    if (i + 3 < tokens.Count && tokens[i + 1] is Operator { Character: '.' } && tokens[i + 2] is Operator { Character: '.' } && tokens[i + 3] is Name omitted)
                    {
                        i += 3;
                        if (schema.Database.Collation.Equals(first.Value, schema.Database.Name))
                            names.Add((null, omitted.Value));
                    }
                    else if (i + 2 < tokens.Count && tokens[i + 1] is Operator { Character: '.' } && tokens[i + 2] is Name second)
                    {
                        i += 2;
                        // The function's own database may be written out.
                        if (i + 2 < tokens.Count && tokens[i + 1] is Operator { Character: '.' } && tokens[i + 2] is Name third)
                        {
                            i += 2;
                            if (schema.Database.Collation.Equals(first.Value, schema.Database.Name))
                                names.Add((second.Value, third.Value));
                        }
                        else
                        {
                            names.Add((first.Value, second.Value));
                        }
                    }
                    else
                    {
                        names.Add((null, first.Value));
                    }
                    break;
            }
            expected = false;
        }
        return names;
    }
}
