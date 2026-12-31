using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;
using System.Text;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Specializes in refining a SQL command string into sequence of <see cref="Token"/> instances.
/// </summary>
/// <remarks>
/// <para>
/// <b>Index contract.</b> Every parse function (and <see cref="NextToken"/>
/// itself) leaves <c>index</c> at the position of the next un-read character
/// — one past the last character consumed by the returned token. Callers
/// never need to "step back" or "step forward" to re-align: invoking
/// <see cref="NextToken"/> again with the same <c>ref index</c> reads the
/// next token. To begin tokenizing a new command, start with <c>index = 0</c>.
/// </para>
/// <para>
/// This invariant is what lets each parser end with <c>index - start</c> for
/// length math, with no off-by-one. Adding a new token type? Scan forward
/// while characters match, stop at the first that doesn't, return — the
/// natural exit position of that loop is already correct.
/// </para>
/// <para>
/// <b>Active collation.</b> String literals (<c>'foo'</c>, <c>N'foo'</c>)
/// produce <see cref="SqlValue"/>s tagged with the active database
/// collation at <see cref="Coercibility.CoercibleDefault"/>, matching
/// real SQL Server's rule that a string literal inherits the executing
/// database's collation. Callers thread <see cref="ParserContext.CurrentDatabase"/>'s
/// collation into <see cref="NextToken"/>; other literal kinds (varbinary,
/// money) don't carry collation and ignore the parameter.
/// </para>
/// </remarks>
static class Tokenizer
{
    /// <summary>
    /// Provides the next <see cref="Token"/> from the provided SQL command text beginning at <paramref name="index"/>.
    /// </summary>
    /// <param name="command">The command from which a token is produced.</param>
    /// <param name="index">The position of the next un-read character (0 to begin); updated to the next un-read position past the returned token.</param>
    /// <param name="activeCollation">Collation tagged onto string-literal <see cref="SqlValue"/>s; supplied by the caller's active <see cref="Database"/>.</param>
    /// <param name="quotedIdentifiers">The effective <c>QUOTED_IDENTIFIER</c> setting at this parse position: <see langword="true"/> (the default) tokenizes <c>"…"</c> as a delimited identifier, <see langword="false"/> as a varchar string literal. Threaded from <see cref="ParserContext.QuotedIdentifiers"/>.</param>
    /// <param name="compatibilityLevel">The active database's compatibility level, which decides the words reserved only from a given level — <c>REGEXP_LIKE</c> at 170. Threaded from the current <c>Database</c>.</param>
    /// <returns>The next token, or null if the end of <paramref name="command"/> has been reached.</returns>
    /// <exception cref="SimulatedSqlException">Incorrect or unsupported syntax.</exception>
    public static Token? NextToken(string command, ref int index, Collation activeCollation, bool quotedIdentifiers = true, CompatibilityLevel compatibilityLevel = CompatibilityLevel.Sql170) =>
        index >= command.Length ? null : command[index] switch
        {
            var blank when IsBlank(blank) => ParseWhitespace(command, ref index),
            // Only an uppercase N prefixes a Unicode literal: real reads `n'x'` as
            // the identifier n followed by a string (probed against SQL Server 2025).
            'N' when index + 1 < command.Length && command[index + 1] == '\'' => ParseNPrefixedStringLiteral(command, ref index, activeCollation),
            '_' or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') => ParseUnquotedStringOrReservedKeyword(command, ref index, compatibilityLevel),
            '0' when index + 1 < command.Length && (command[index + 1] == 'x' || command[index + 1] == 'X') => ParseHexLiteral(command, ref index),
            >= '0' and <= '9' => ParseNumeric(command, ref index),
            // A '.' immediately followed by a digit begins a decimal literal
            // with no leading integer part (<c>.5</c> = <c>0.5</c>); a bare '.'
            // (dotted-name separator) falls through to the operator case below.
            '.' when index + 1 < command.Length && command[index + 1] is >= '0' and <= '9' => ParseNumeric(command, ref index),
            '\'' => ParseStringLiteral(command, ref index, activeCollation),
            '"' when quotedIdentifiers => ParseQuoteDelimitedIdentifier(command, ref index),
            '"' => ParseDoubleQuotedStringLiteral(command, ref index, activeCollation),
            '@' => ParseAtOrDoubleAtPrefixedString(command, ref index),
            '#' => ParseHashPrefixedName(command, ref index),
            '-' => ParseMinusOrComment(command, ref index),
            '/' => ParseForwardSlashOrComment(command, ref index),
            '[' => ParseBracketDelimitedIdentifier(command, ref index),
            // '{' and '}' delimit ODBC escape sequences ({d '…'}, {fn F(…)}, …);
            // they carry no other meaning in T-SQL. Tokenized as single-char
            // operators and consumed by Expression.ParseOdbcEscape.
            '+' or '*' or '%' or '(' or ')' or ',' or '.' or ';' or ':' or '=' or '&' or '|' or '^' or '~' or '>' or '<' or '!' or '{' or '}' => new Operator(command, index++),
            '$' when IsDollarWord(command, index, "action") => ParseDollarWord(command, ref index, "action".Length),
            '$' when IsDollarWord(command, index, "partition") => ParseDollarWord(command, ref index, "partition".Length),
            '$' when IsDollarWord(command, index, "node_id") => ParseDollarWord(command, ref index, "node_id".Length),
            '$' when IsDollarWord(command, index, "edge_id") => ParseDollarWord(command, ref index, "edge_id".Length),
            '$' when IsDollarWord(command, index, "from_id") => ParseDollarWord(command, ref index, "from_id".Length),
            '$' when IsDollarWord(command, index, "to_id") => ParseDollarWord(command, ref index, "to_id".Length),
            '$' when IsDollarWord(command, index, "identity") => ParseDollarWord(command, ref index, "identity".Length),
            '$' when IsDollarWord(command, index, "rowguid") => ParseDollarWord(command, ref index, "rowguid".Length),
            '$' or '¢' or '£' or '¥' or '฿' or (>= '₠' and <= '₱') => ParseCurrencyLiteral(command, ref index),
            // Non-ASCII BMP letters (fullwidth, accented, Greek, CJK, ...) start identifiers on real SQL Server — probe-confirmed against SQL Server 2025.
            var c when char.IsLetter(c) => ParseUnquotedStringOrReservedKeyword(command, ref index, compatibilityLevel),
            var c => throw StrayCharacter(command, index, c) // Might throw on valid-but-unsupported syntax.
        };

    // A batch's first token is read ahead of the dispatch that stamps lines.
    private static SimulatedSqlException StrayCharacter(string command, int index, char c)
    {
        var error = SimulatedSqlException.SyntaxErrorNear(c);
        error.Errors[0].LineNumber = Token.LineAt(command, index);
        return error;
    }

    /// <summary>
    /// <see cref="NextToken"/> past any run of the blanks it reads as a
    /// <see cref="Whitespace"/> token, for a reader that discards those: a
    /// parse meets one between most pairs of tokens, and building each only to
    /// drop it was a sixth of the token objects a one-off text allocated.
    /// </summary>
    public static Token? NextTokenPastBlanks(string command, ref int index, Collation activeCollation, bool quotedIdentifiers, CompatibilityLevel compatibilityLevel)
    {
        while (index < command.Length && IsBlank(command[index]))
            index++;
        return NextToken(command, ref index, activeCollation, quotedIdentifiers, compatibilityLevel);
    }

    /// <summary>
    /// Whether <paramref name="c"/> separates tokens and is otherwise nothing:
    /// every control character below the space, NUL among them, and the
    /// Unicode spaces and line ends, the no-break and zero-width ones included,
    /// as text pasted from a web page or a document has them. A byte order mark
    /// is none (each character probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    internal static bool IsBlank(char c) =>
        c is <= ' ' or '\u0085' or '\u00A0' or '\u1680' or (>= '\u2000' and <= '\u200B') or '\u2028' or '\u2029' or '\u202F' or '\u205F' or '\u3000';

    private static Whitespace ParseWhitespace(string command, ref int index)
    {
        var start = index;
        while (++index < command.Length && IsBlank(command[index]))
        {
        }

        return new(command, start, index - start);
    }

    /// <summary>
    /// True when <paramref name="c"/> can continue an unquoted identifier
    /// (including <c>@</c>-name and <c>#</c>-name) body: letters, digits,
    /// underscore, plus non-spacing combining marks — probe-confirmed
    /// (2026-07-13) against SQL Server 2025: a decomposed identifier
    /// spelling (<c>zzcafe</c> + U+0301 COMBINING ACUTE ACCENT) both
    /// tokenizes and resolves to a table created as composed
    /// <c>zzcafé</c>.
    /// </summary>
    private static bool IsIdentifierBodyChar(char c) =>
        char.IsLetterOrDigit(c)
        // SQL Server allows @, $, #, _ after the first character of a regular
        // identifier (a leading @ / # is dispatched separately as a variable /
        // temp name; these only apply mid-identifier). ORMs emit crafted aliases
        // like `crafted_alia$` (Django's annotations tests).
        || c is '_' or '$' or '#' or '@'
        || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark;

    private static Token ParseUnquotedStringOrReservedKeyword(string command, ref int index, CompatibilityLevel compatibilityLevel)
    {
        var start = index;
        while (++index < command.Length)
        {
            if (!IsIdentifierBodyChar(command[index]))
                break;
        }

        return UnquotedString.CheckReserved(command, start, index - start, compatibilityLevel);
    }

    /// <summary>
    /// Parses a <c>#</c>-prefixed local-temp or <c>##</c>-prefixed global-temp
    /// identifier. The leading <c>#</c> (and optional second <c>#</c>) are part
    /// of the token's value; the trailing identifier body follows the same
    /// letter/digit/underscore rule as a regular unquoted name. The bare forms
    /// <c>#</c> and <c>##</c> are valid identifiers in SQL Server, so the
    /// trailing body is allowed to be empty.
    /// </summary>
    private static Token ParseHashPrefixedName(string command, ref int index)
    {
        var start = index;
        index++; // leading '#'
        if (index < command.Length && command[index] == '#')
            index++; // optional second '#' for ## globals
        while (index < command.Length)
        {
            if (!IsIdentifierBodyChar(command[index]))
                break;
            index++;
        }
        // CheckReserved short-circuits to UnquotedString because no reserved
        // keyword begins with '#'.
        return UnquotedString.CheckReserved(command, start, index - start);
    }

    /// <summary>
    /// Parses a SQL numeric literal — integer (<c>123</c>), decimal-with-
    /// fractional-part (<c>123.456</c>), leading-dot fractional (<c>.5</c> =
    /// <c>0.5</c>), or scientific (<c>1.5e2</c>, <c>1E+10</c>). The starting
    /// digit — or leading <c>.</c> — is at <paramref name="index"/>. The scan
    /// is as greedy as real's lexer (probed 2026-09-24 against SQL Server
    /// 2025): after the digits it takes a <c>.</c> whatever follows, then any
    /// digits, then an <c>e</c> / <c>E</c> with an optional sign and any
    /// digits — so <c>1.</c> is <c>numeric</c>, <c>1e</c> and <c>1e+</c> are
    /// the <c>float</c> 1, and <c>1.x</c> / <c>1ex</c> are a literal and an
    /// alias. The token's typed value is computed inside
    /// <see cref="Numeric"/>'s constructor.
    /// </summary>
    private static Numeric ParseNumeric(string command, ref int index)
    {
        var start = index;

        // Leading-dot form (.5): the dispatch guard already confirmed a digit
        // follows, so consume the '.' and the fractional digits, and skip the
        // integer-part / fractional-part scans below (there is no integer part
        // and a second '.' is not part of this literal).
        if (command[index] == '.')
        {
            index++;
            while (index < command.Length && command[index] is >= '0' and <= '9')
                index++;
        }
        else
        {
            while (++index < command.Length && command[index] is >= '0' and <= '9')
            {
            }

            if (index < command.Length && command[index] == '.')
            {
                index++;
                while (index < command.Length && command[index] is >= '0' and <= '9')
                    index++;
            }
        }

        if (index < command.Length && command[index] is 'e' or 'E')
        {
            index++;
            if (index < command.Length && command[index] is '+' or '-')
                index++;
            while (index < command.Length && command[index] is >= '0' and <= '9')
                index++;
        }

        return new(command, start, index - start);
    }

    private static Token ParseAtOrDoubleAtPrefixedString(string command, ref int index)
    {
        var start = index;
        if (++index == command.Length)
            throw SimulatedSqlException.MustDeclareScalarVariable(string.Empty);

        bool doubleAt;
        if (command[index] == '@')
        {
            doubleAt = true;
            index++;
        }
        else
        {
            doubleAt = false;
        }

        while (index < command.Length)
        {
            if (!IsIdentifierBodyChar(command[index]))
                break;
            index++;
        }

        // An `@@` name no built-in function claims is an ordinary variable
        // whose name starts with `@`, so DECLARE, a parameter list, SET and
        // every read take it as `@a` (probed 2026-10-17 against SQL Server
        // 2025: `DECLARE @@x int = 5; SELECT @@x` is 5, `DECLARE @@ROWCOUNT
        // int` Msg 102).
        return doubleAt && DoubleAtPrefixedString.NamesBuiltIn(command.AsSpan(start + 2, index - start - 2)) ?
            new DoubleAtPrefixedString(command, start, index - start) :
            new AtPrefixedString(command, start, index - start);
    }

    private static Token ParseMinusOrComment(string command, ref int index)
    {
        var start = index;
        return ++index == command.Length || command[index] != '-'
            ? new Operator(command, start)
            : Comment.ParseSingleLine(start, ref index, command);
    }

    private static Token ParseForwardSlashOrComment(string command, ref int index)
    {
        var start = index;
        return ++index == command.Length || command[index] != '*'
            ? new Operator(command, start)
            : Comment.ParseBlock(start, ref index, command);
    }

    /// <summary>
    /// A literal without <c>N</c> is <c>varchar</c> in the active database's
    /// code page, so a character the page lacks becomes its best fit or
    /// <c>?</c> as it is read: <c>UNICODE('水')</c> is 63 under a Latin1
    /// collation, and the literal stores <c>?</c> even into an <c>nvarchar</c>
    /// column (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    private static string InCodePage(string body, Collation activeCollation)
    {
        if (System.Text.Ascii.IsValid(body))
            return body;
        var encoding = activeCollation.StorageEncoding;
        return encoding.GetString(encoding.GetBytes(body));
    }

    /// <summary>
    /// Parses a SQL string literal: <c>'foo'</c>, with <c>''</c> as the
    /// embedded-apostrophe escape. The opening quote is at <paramref name="index"/>;
    /// returns a <see cref="Literal"/> typed as <see cref="SqlType.Varchar"/>
    /// tagged with <paramref name="activeCollation"/> at
    /// <see cref="Coercibility.CoercibleDefault"/>.
    /// </summary>
    private static Literal ParseStringLiteral(string command, ref int index, Collation activeCollation)
    {
        var start = index;
        var body = JoinContinuedLines(ParseQuotedBody(command, ref index, '\''));
        var literalType = VarcharSqlType.Get(VarcharLiteralLength(body.Length), activeCollation, Coercibility.CoercibleDefault);
        return new Literal(SqlValue.FromVarchar(literalType, InCodePage(body, activeCollation)), command, start, index - start, body);
    }

    /// <summary>
    /// Parses a double-quoted string literal — the <c>SET QUOTED_IDENTIFIER
    /// OFF</c> reading of <c>"foo"</c>, with <c>""</c> as the embedded-quote
    /// escape (an apostrophe needs no escape inside it). Typed exactly like a
    /// single-quoted literal: <see cref="SqlType.Varchar"/> tagged with
    /// <paramref name="activeCollation"/> at
    /// <see cref="Coercibility.CoercibleDefault"/>. There is no N-prefixed
    /// double-quoted form — <c>N"foo"</c> tokenizes as the identifier
    /// <c>N</c> followed by this literal (probe-confirmed).
    /// </summary>
    private static Literal ParseDoubleQuotedStringLiteral(string command, ref int index, Collation activeCollation)
    {
        var start = index;
        var body = JoinContinuedLines(ParseQuotedBody(command, ref index, '"'));
        var literalType = VarcharSqlType.Get(VarcharLiteralLength(body.Length), activeCollation, Coercibility.CoercibleDefault);
        return new Literal(SqlValue.FromVarchar(literalType, InCodePage(body, activeCollation)), command, start, index - start, body);
    }

    /// <summary>
    /// Parses an N-prefixed Unicode string literal: <c>N'foo'</c>. The leading
    /// N (or n) is at <paramref name="index"/>; the body uses the same
    /// <c>''</c>-escape rules as a plain string literal but the result is
    /// typed as <see cref="SqlType.NVarchar"/> tagged with
    /// <paramref name="activeCollation"/> at
    /// <see cref="Coercibility.CoercibleDefault"/>.
    /// </summary>
    private static Literal ParseNPrefixedStringLiteral(string command, ref int index, Collation activeCollation)
    {
        var start = index;
        index++; // skip the N
        var body = JoinContinuedLines(ParseQuotedBody(command, ref index, '\''));
        var literalType = NVarcharSqlType.Get(NVarcharLiteralLength(body.Length), activeCollation, Coercibility.CoercibleDefault);
        return new Literal(SqlValue.FromNVarchar(literalType, body), command, start, index - start, body);
    }

    /// <summary>
    /// Result length for a <c>varchar</c> / hex literal of
    /// <paramref name="valueUnits"/> characters or bytes: SQL Server types a
    /// literal at its exact value width (probe-confirmed: <c>'abc'</c> →
    /// <c>varchar(3)</c>, trailing spaces counted), with an empty literal
    /// floored to width 1 (<c>''</c> → <c>varchar(1)</c>, <c>0x</c> →
    /// <c>varbinary(1)</c>) and anything over the 8000-byte bound widening to
    /// <c>varchar(MAX)</c> / <c>varbinary(MAX)</c>.
    /// </summary>
    private static int VarcharLiteralLength(int valueUnits) =>
        valueUnits == 0 ? 1 : valueUnits > 8000 ? SqlType.MaxLengthSentinel : valueUnits;

    /// <summary>
    /// Result length for an <c>nvarchar</c> literal of
    /// <paramref name="codeUnits"/> UTF-16 code units: exact width, floored to
    /// 1 for the empty literal (<c>N''</c> → <c>nvarchar(1)</c>) and widened to
    /// <c>nvarchar(MAX)</c> past the 4000-code-unit bound.
    /// </summary>
    private static int NVarcharLiteralLength(int codeUnits) =>
        codeUnits == 0 ? 1 : codeUnits > 4000 ? SqlType.MaxLengthSentinel : codeUnits;

    /// <summary>
    /// Scans a quote-delimited body whose opening <paramref name="quote"/> is
    /// at <paramref name="index"/>, unescaping the doubled-quote form, and
    /// leaves <paramref name="index"/> one past the closing quote. Shared by
    /// the <c>'…'</c> / <c>N'…'</c> / <c>"…"</c> literal parsers and the
    /// quote-delimited-identifier parser — all four use the same
    /// doubled-delimiter escape and the same Msg 105 on end-of-input
    /// (probe-confirmed for <c>"</c> against SQL Server 2025, echoing the
    /// scanned body in the message).
    /// </summary>
    private static string ParseQuotedBody(string command, ref int index, char quote)
    {
        var openIndex = index;
        // A body holding no doubled delimiter is the text up to the first
        // one, read without building it a character at a time.
        var close = command.IndexOf(quote, openIndex + 1);
        if (close >= 0 && (close + 1 == command.Length || command[close + 1] != quote))
        {
            index = close + 1;
            return command.Substring(openIndex + 1, close - openIndex - 1);
        }

        var builder = new StringBuilder();
        while (++index < command.Length)
        {
            var c = command[index];
            if (c != quote)
            {
                _ = builder.Append(c);
                continue;
            }

            if (index + 1 < command.Length && command[index + 1] == quote)
            {
                _ = builder.Append(quote);
                index++;
                continue;
            }

            index++;
            return builder.ToString();
        }

        throw SimulatedSqlException.UnclosedStringLiteral(builder.ToString(), Token.LineAt(command, openIndex));
    }

    /// <summary>
    /// A string literal's <paramref name="body"/> with its continued lines
    /// joined: a backslash ending a line goes with the line's end, <c>LF</c>
    /// or <c>CR LF</c>, and one ahead of a <c>CR</c> alone goes by itself. A
    /// quoted identifier keeps them (probed 2026-12-31 against SQL Server
    /// 2025).
    /// </summary>
    private static string JoinContinuedLines(string body)
    {
        var from = body.AsSpan().IndexOf('\\');
        if (from < 0 || !body.AsSpan(from).ContainsAny('\r', '\n'))
            return body;
        var builder = new StringBuilder(body.Length);
        for (var i = 0; i < body.Length; i++)
        {
            if (body[i] == '\\' && ContinuationLength(body, i) is var skipped and > 0)
                i += skipped - 1;
            else
                _ = builder.Append(body[i]);
        }
        return builder.ToString();
    }

    /// <summary>How many characters of <paramref name="text"/> a backslash at <paramref name="index"/> takes away, itself among them; none where no line ends after it.</summary>
    private static int ContinuationLength(string text, int index) => (index + 1 < text.Length ? text[index + 1] : '\0') switch
    {
        '\n' => 2,
        '\r' => index + 2 < text.Length && text[index + 2] == '\n' ? 3 : 1,
        _ => 0,
    };

    /// <summary>
    /// Parses a double-quote-delimited identifier — the default
    /// <c>SET QUOTED_IDENTIFIER ON</c> reading of <c>"foo"</c>, with
    /// <c>""</c> as the embedded-quote escape (<c>[</c> / <c>]</c> /
    /// <c>'</c> are ordinary characters inside). An empty body raises
    /// Msg 1038 — probe-confirmed at every identifier position, not just
    /// aliases. Unclosed raises Msg 105, unlike the historically lenient
    /// bracket form.
    /// </summary>
    private static DelimitedIdentifier ParseQuoteDelimitedIdentifier(string command, ref int index)
    {
        var start = index;
        var value = ParseQuotedBody(command, ref index, '"');
        return value.Length == 0
            ? throw SimulatedSqlException.EmptyColumnAlias()
            : new(value, command, start, index - start);
    }

    /// <summary>
    /// Parses a SQL binary literal: <c>0xDEADBEEF</c>. The leading <c>0</c> is
    /// at <paramref name="index"/>. An odd-length hex body is left-padded with
    /// a leading nibble of <c>0</c> (matching SQL Server's behavior). A bare
    /// <c>0x</c> with no hex digits is a zero-length varbinary, which SQL
    /// Server also accepts. A backslash ending a line continues the digits on
    /// the next (<see cref="JoinContinuedLines"/>), which is how a script
    /// breaks an assembly's bytes; before a <c>CR</c> alone it doesn't. Returns
    /// a <see cref="Literal"/> typed as <see cref="SqlType.Varbinary"/>.
    /// </summary>
    private static Literal ParseHexLiteral(string command, ref int index)
    {
        var start = index;
        index += 2; // skip '0x' / '0X'
        var bodyStart = index;
        StringBuilder? continued = null;
        while (index < command.Length)
        {
            if (IsHexDigit(command[index]))
            {
                index++;
            }
            else if (command[index] == '\\' && ContinuationLength(command, index) is var skipped and > 1)
            {
                _ = (continued ??= new()).Append(command, bodyStart, index - bodyStart);
                bodyStart = index += skipped;
            }
            else
            {
                break;
            }
        }

        var digits = command.AsSpan(bodyStart, index - bodyStart);
        if (continued is not null)
            digits = continued.Append(digits).ToString();
        var bytes = digits.Length % 2 == 0 ? Convert.FromHexString(digits) : Convert.FromHexString(string.Concat("0", digits));

        var literalType = VarbinarySqlType.Get(VarcharLiteralLength(bytes.Length));
        return new Literal(SqlValue.FromVarbinary(literalType, bytes), command, start, index - start);
    }

    private static bool IsHexDigit(char c) =>
        c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');

    /// <summary>
    /// Whether a <c>$</c> at <paramref name="index"/> begins one of the
    /// <c>$</c>-words T-SQL has: <c>$action</c> (the MERGE OUTPUT pseudo-column),
    /// <c>$partition</c> (the partition-function qualifier) or one of the four
    /// graph pseudo-columns (<c>$node_id</c> / <c>$edge_id</c> / <c>$from_id</c> /
    /// <c>$to_id</c>, see <c>GraphColumns</c>) or <c>$identity</c> / <c>$rowguid</c>
    /// (<see cref="HeapColumn.FindKeyPseudoColumn"/>), matched without
    /// regard to case and not followed by more identifier characters. Any
    /// other <c>$</c> starts a money literal.
    /// </summary>
    private static bool IsDollarWord(string command, int index, string word)
    {
        var end = index + 1 + word.Length;
        if (end > command.Length)
            return false;
        if (!command.AsSpan(index + 1, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase))
            return false;
        return end == command.Length || !IsIdentifierBodyChar(command[end]);
    }

    /// <summary>
    /// Emits a <c>$</c>-word as a single <see cref="UnquotedString"/> whose
    /// text keeps the <c>$</c>, which no other unquoted identifier can start
    /// with: the MERGE OUTPUT parser detects <c>$action</c> by string
    /// comparison, and the expression parser reads <c>$partition</c> as a
    /// partition-function call (<see cref="UnquotedString.IsDollarPartition"/>).
    /// </summary>
    private static UnquotedString ParseDollarWord(string command, ref int index, int wordLength)
    {
        var start = index;
        index += wordLength + 1;
        return (UnquotedString)UnquotedString.CheckReserved(command, start, wordLength + 1);
    }

    /// <summary>
    /// Parses a money literal: a single currency symbol followed by an
    /// optional sign, optional digits, and an optional fractional part.
    /// Lone currency symbols are valid (parse to <c>0.0000</c>) — verified
    /// against SQL Server 2025. Scientific notation is not accepted (the
    /// digit scanner stops at <c>e</c>/<c>E</c>).
    /// </summary>
    private static Literal ParseCurrencyLiteral(string command, ref int index)
    {
        var start = index;
        index++; // consume the currency symbol
        if (index < command.Length && (command[index] == '+' || command[index] == '-'))
            index++;
        // Skip optional whitespace between symbol/sign and digits — SQL
        // Server accepts <c>$ 5</c>.
        while (index < command.Length && command[index] is ' ' or '\t')
            index++;
        while (index < command.Length && command[index] is >= '0' and <= '9')
            index++;
        // SQL Server accepts <c>$5.</c> (lone trailing dot) — consume the
        // dot here even when no fractional digits follow.
        if (index < command.Length && command[index] == '.')
        {
            index++;
            while (index < command.Length && command[index] is >= '0' and <= '9')
                index++;
        }
        var body = command.AsSpan(start, index - start);
        // A value outside money's range is Msg 151 naming the literal as
        // written, which ends the batch as it compiles (probed 2026-10-07
        // against SQL Server 2025: $922337203685478, and the
        // $922337203685477.5808 that -$922337203685477.5808 negates).
        SqlValue value;
        try
        {
            value = ParseLiteralBody(body) is { } amount
                ? SqlValue.FromMoney(SqlType.Money, amount)
                : throw SimulatedSqlException.InvalidMoneyLiteral(body.ToString(), Token.LineAt(command, start));
        }
        catch (SimulatedSqlException overflow) when (overflow.Number == 8115)
        {
            throw SimulatedSqlException.InvalidMoneyLiteral(body.ToString(), Token.LineAt(command, start));
        }
        return new Literal(value, command, start, index - start);
    }

    /// <summary>
    /// Lightweight parse for the literal-form body (currency symbol
    /// already consumed). Produces a <see cref="decimal"/>, null for digits
    /// past its range; range checks happen later inside
    /// <see cref="SqlValue.FromMoney(SqlType, decimal)"/>.
    /// </summary>
    private static decimal? ParseLiteralBody(ReadOnlySpan<char> body)
    {
        // Strip the currency symbol that's always at index 0.
        body = body[1..].Trim();
        if (body.Length == 0)
            return 0m;
        var negative = false;
        if (body[0] is '+' or '-')
        {
            negative = body[0] == '-';
            body = body[1..].TrimStart();
        }
        // A lone point (`$.`) is zero, as no digits are.
        return body is [] or ['.'] ? 0m
            : decimal.TryParse(
                body,
                System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,
                out var d)
                    ? (negative ? -d : d)
                    : null;
    }

    /// <summary>
    /// Parses a bracket-delimited identifier: <c>[foo]</c>, with <c>]]</c>
    /// as the embedded-bracket escape. A properly-closed empty <c>[]</c>
    /// raises Msg 1038 (probe-confirmed at every identifier position, same
    /// as the empty <c>""</c> form); an unclosed <c>[</c> is Msg 105, as an
    /// unclosed quote is.
    /// </summary>
    private static DelimitedIdentifier ParseBracketDelimitedIdentifier(string command, ref int index)
    {
        var start = index;
        // As in ParseQuotedBody, a name holding no ]] escape is the text up to
        // the first ].
        var close = command.IndexOf(']', start + 1);
        if (close >= 0 && (close + 1 == command.Length || command[close + 1] != ']'))
        {
            index = close + 1;
            return close == start + 1
                ? throw SimulatedSqlException.EmptyColumnAlias()
                : new(command.Substring(start + 1, close - start - 1), command, start, close + 1 - start);
        }

        var builder = new StringBuilder();
        while (++index < command.Length)
        {
            var c = command[index];
            if (c != ']')
            {
                _ = builder.Append(c);
                continue;
            }

            if (index + 1 < command.Length && command[index + 1] == ']')
            {
                _ = builder.Append(']');
                index++;
                continue;
            }

            break;
        }

        if (index >= command.Length)
            throw SimulatedSqlException.UnclosedStringLiteral(builder.ToString(), Token.LineAt(command, start));

        var length = index + 1 - start;
        index++;
        if (builder.Length == 0)
            throw SimulatedSqlException.EmptyColumnAlias();

        return new(builder.ToString(), command, start, length);
    }
}
