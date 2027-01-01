using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;

namespace SqlServerSimulator;

partial class SimulatedSqlException
{
    /// <summary>
    /// Mimics SQL Server error 113: a block comment (<c>/* … */</c>) opened but
    /// never closed before end of input. <paramref name="lineNumber"/> is the
    /// tokenizer's end-of-input line — probe-confirmed real SQL Server reports
    /// the *last* line the unclosed comment reached, not the line it opened on
    /// (SQL Server 2025, 2026-07-19).
    /// </summary>
    internal static SimulatedSqlException MissingEndCommentMark(int lineNumber) =>
        WithLine(new("Missing end comment mark '*/'.", 113, 15, 1), lineNumber);

    /// <summary>
    /// <see cref="MissingEndCommentMark(int)"/> where the statement the
    /// comment cut off needed more, followed on the same line by the Msg 102
    /// real's parser raises at the end of its input, naming
    /// <paramref name="previous"/>, the last token it read (probed 2026-10-15
    /// against SQL Server 2025: <c>select 1 + /*x</c> is near <c>'+'</c>).
    /// </summary>
    internal static SimulatedSqlException MissingEndCommentMark(int lineNumber, Token? previous) =>
        Aggregate([MissingEndCommentMark(lineNumber), WithLine(SyntaxErrorNear(previous), lineNumber)]);

    /// <summary>
    /// Stamps <paramref name="lineNumber"/> onto <paramref name="exception"/>'s
    /// first error so a tokenizer-thrown mid-token failure (Msg 105 / 113)
    /// carries the tokenizer's own position rather than the last-consumed
    /// token's line. <see cref="ResolveDiagnostics"/> preserves an already-set
    /// non-zero line, so the enclosing dispatch frame leaves it intact.
    /// </summary>
    private static SimulatedSqlException WithLine(SimulatedSqlException exception, int lineNumber)
    {
        exception.Errors[0].LineNumber = lineNumber;
        return exception;
    }

    /// <summary>
    /// Msg 173: a table list's column with no data type — its name followed by
    /// the list's <c>,</c> or <c>)</c>, the end of the batch, a type's length
    /// list (<c>c (20)</c>, probed 2026-10-21), or a column constraint
    /// (<c>NULL</c>, <c>DEFAULT</c>, <c>PRIMARY KEY</c>, …), in a table, a
    /// table variable, a table type, a function's return table and
    /// <c>ALTER TABLE … ADD</c> alike, raised while the batch compiles (probed
    /// 2026-10-16 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ColumnDefinitionWithoutDataType(string columnName) =>
        new($"The definition for column '{columnName}' must include a data type.", 173, 15, 13);

    /// <summary>
    /// Mimics SQL Server error 1080: an integral literal in a grammar slot
    /// that demands an <c>int</c> (<c>SET TEXTSIZE</c> / <c>SET ROWCOUNT</c>)
    /// exceeds the int range. Probe-confirmed against SQL Server 2025
    /// (2026-07-19): <c>SET TEXTSIZE 2147483648</c> → Msg 1080, Level 15.
    /// </summary>
    internal static SimulatedSqlException IntegerValueOutOfRange(string literal) =>
        new($"The integer value {literal} is out of range.", 1080, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 140: <c>UPDATE(column)</c> used outside a
    /// trigger body. Probe-confirmed verbatim, including the wording naming
    /// the <c>IF UPDATE</c> form. <c>COLUMNS_UPDATED()</c> is deliberately
    /// *not* covered — it returns NULL in the same position rather than
    /// raising.
    /// </summary>
    internal static SimulatedSqlException UpdateOnlyWithinCreateTrigger() =>
        new("Can only use IF UPDATE within a CREATE TRIGGER statement.", 140, 15, 1);

    /// <summary>
    /// Msg 181: <c>OUTPUT</c> on a function's parameter (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OutputOptionNotAllowed() =>
        new("Cannot use the OUTPUT option in a DECLARE, CREATE AGGREGATE or CREATE FUNCTION statement.", 181, 15, 1);

    /// <summary>
    /// Msg 1097: <c>UPDATE(column)</c> in a DDL trigger's body, which has no
    /// statement columns to report on (probed 2026-10-04 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException UpdateNotWithinThisTrigger() =>
        new("Cannot use If UPDATE within this CREATE TRIGGER statement.", 1097, 15, 1);

    /// <summary>
    /// Msg 2114: <c>UPDATE(column)</c> naming a computed column, persisted or
    /// not, which no statement assigns (probed 2026-10-04 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException UpdateOfComputedColumn(string columnName) =>
        new($"Column '{columnName}' cannot be used in an IF UPDATE clause because it is a computed column.", 2114, 16, 1);

    /// <summary>Msg 151: a currency literal outside <c>money</c>'s range, named as written.</summary>
    internal static SimulatedSqlException InvalidMoneyLiteral(string literal, int lineNumber) =>
        WithLine(new($"'{literal}' is an invalid money value.", 151, 15, 1), lineNumber);

    /// <summary>
    /// Mimics SQL Server error 105: a string literal or quote-delimited
    /// identifier opened with <c>'</c> or <c>"</c> was never closed before
    /// end of input. Real SQL Server echoes the scanned body in the message
    /// (probe-confirmed for the <c>"</c> form against SQL Server 2025).
    /// <paramref name="lineNumber"/> is the tokenizer's line at the *opening*
    /// quote — probe-confirmed real SQL Server reports the line the literal
    /// opened on, even when its body runs across several lines to end of input
    /// (SQL Server 2025, 2026-07-19). Real follows it with a Msg 102 near the
    /// same body, for <c>'</c>, <c>N'</c>, <c>"</c> and <c>[</c> alike
    /// (probe-confirmed 2026-09-24). A long body is cut, the Msg 105 to the
    /// 2,047 characters any raised message keeps and the Msg 102's to 129, as
    /// every literal named there is (probed 2026-10-02). The Msg 102 is the
    /// parser's, which a statement complete before the literal doesn't raise
    /// (<see cref="UnclosedQuotationMark"/>; see <see cref="UnterminatedToken"/>).
    /// </summary>
    internal static SimulatedSqlException UnclosedStringLiteral(string body, int lineNumber) =>
        Aggregate([
            UnclosedQuotationMark(body, lineNumber),
            WithLine(new($"Incorrect syntax near '{(body.Length > 129 ? body[..129] : body)}'.", 102, 15, 1), lineNumber),
        ]);

    /// <summary>
    /// <see cref="UnclosedStringLiteral"/>'s Msg 105 alone, the report of a
    /// batch whose statements parsed whole before the literal opened.
    /// </summary>
    internal static SimulatedSqlException UnclosedQuotationMark(string body, int lineNumber) =>
        WithLine(new(Simulation.CapRaisedMessage($"Unclosed quotation mark after the character string '{body}'."), 105, 15, 1), lineNumber);

    /// <summary>
    /// Mimics SQL Server error 339: an <c>INSERT</c> supplied the <c>DEFAULT</c>
    /// keyword (the message also covers <c>NULL</c>) as the value for an
    /// identity column. Probe-confirmed (SQL Server 2025) that this fires with
    /// <c>SET IDENTITY_INSERT</c> both ON and OFF and preempts the
    /// IDENTITY_INSERT gate (Msg 544).
    /// </summary>
    internal static SimulatedSqlException DefaultOrNullNotAllowedForIdentity() =>
        new("DEFAULT or NULL are not allowed as explicit identity values.", 339, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 8631: expression parsing consumed the thread's
    /// stack down to the runtime's safety threshold. Real SQL Server raises
    /// this from an actual stack probe (probe-confirmed 2026-07-15: a
    /// 6000-term <c>1 + 1 + …</c> chain fails, 3000 succeeds — the threshold
    /// is stack-dependent, not a fixed count); the simulator mirrors that via
    /// <see cref="System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack"/>,
    /// so the depth it tolerates scales with the calling thread's stack size.
    /// Class 17 — batch-aborting, matching real.
    /// </summary>
    internal static SimulatedSqlException ServerStackLimitReached() =>
        new("Internal error: Server stack limit has been reached. Please look for potentially deep nesting in your query, and try to simplify it.", 8631, 17, 1);

    /// <summary>
    /// Mimics SQL Server error 191: parenthesized-expression nesting exceeded
    /// the structural limit. Probe-confirmed 2026-07-15: 1000 nested parens
    /// succeed on the reference, 2000 raise this — the simulator's limit is
    /// deliberately lower (512) so the structural Msg 191 fires before the
    /// stack probe converts the same shape into Msg 8631 on default-size
    /// (1 MB) threads.
    /// </summary>
    internal static SimulatedSqlException StatementNestedTooDeeply() =>
        new("Some part of your SQL statement is nested too deeply. Rewrite the query or break it up into smaller queries.", 191, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 125: <c>CASE</c> / <c>IIF</c> expressions were
    /// lexically nested beyond ten levels. Probe-confirmed 2026-07-18: Class
    /// 15, exact wording verbatim, and the <b>state</b> identifies the
    /// construct being entered when the eleventh level is reached — <c>4</c>
    /// for a searched/simple <c>CASE</c>, <c>2</c> for <c>IIF</c> (which
    /// desugars to a searched CASE). Nesting in a <c>WHEN</c> condition
    /// counts identically to a <c>THEN</c> / <c>ELSE</c> result, and the
    /// count is not reset by an intervening scalar-subquery boundary.
    /// </summary>
    internal static SimulatedSqlException CaseExpressionsNestedTooDeeply(byte state) =>
        new("Case expressions may only be nested to level 10.", 125, 15, state);

    internal static SimulatedSqlException SyntaxErrorNearKeyword(ReservedKeyword token) => new($"Incorrect syntax near the keyword '{token}'.", 156, 15, 1);

    /// <summary>
    /// Msg 156 variant that takes the keyword text directly — for sites
    /// where the parser detected the misplaced keyword via lookahead /
    /// post-parse semantic check rather than the original ReservedKeyword
    /// token. Lowercased to match the existing factory's output. Used by
    /// the SELECT INTO + UNION rejection path (INTO is only valid on the
    /// first branch of a set-op chain).
    /// </summary>
    internal static SimulatedSqlException SyntaxErrorNearKeyword(string keyword, byte state = 1) => new($"Incorrect syntax near the keyword '{keyword}'.", 156, 15, state);

    /// <summary>
    /// Mimics SQL Server's Msg 10782 — a <c>BEGIN ATOMIC</c> block in the body
    /// of a module that isn't natively compiled, raised as the module compiles.
    /// Severity 15, state 1, probed 2026-09-25 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException BeginAtomicOutsideNativeModule() =>
        new("BEGIN ATOMIC is supported only in natively compiled modules.", 10782, 15, 1);

    /// <summary>
    /// Msg 102 naming the parser's current token, falling back to the last
    /// token the batch produced once the input has run out — real names the
    /// token it last consumed rather than an empty slot (probed 2026-08-05:
    /// <c>SELECT 1 WHERE 1 IN (1</c> → <c>near '1'</c>). A reserved keyword
    /// the parser stands on is named as one, Msg 156, whichever construct it
    /// broke (probed 2026-09-24 against SQL Server 2025: a bare
    /// <c>VALUES</c> statement, <c>DELETE … ORDER BY</c>) — but not the last
    /// token named at the end of the input (<c>SELECT</c> alone is Msg 102).
    /// </summary>
    internal static SimulatedSqlException SyntaxErrorNear(ParserContext context) => context.Token switch
    {
        ReservedKeyword keyword => SyntaxErrorNearKeyword(keyword),
        // Real's tokenizer reads a compound-assignment operator as one token,
        // so a misplaced one — the old `*=` outer join — is named whole
        // (probed 2026-09-26: `WHERE x.a *= y.b` is near '*=').
        Operator { Character: '=' } equals when context.CharBefore(equals) is var op && op is '+' or '-' or '*' or '/' or '%' or '&' or '|' or '^' =>
            new($"Incorrect syntax near '{op}='.", 102, 15, 1),
        null => SyntaxErrorNear(context.LastToken),
        var token => SyntaxErrorNear(token),
    };

    /// <summary>
    /// Mimics SQL Server error 102, naming the offending token. The name comes
    /// from <c>Token.ErrorText</c> rather than the token's source text, because
    /// real names a literal by the value it denotes: <c>'q'</c> is reported as
    /// <c>near 'q'</c>, not <c>near ''q''</c>. A null token — end of input —
    /// leaves the slot empty, matching real's <c>near ''.</c>
    /// </summary>
    internal static SimulatedSqlException SyntaxErrorNear(Token? token, byte state = 1) => token is UnterminatedToken unterminated
        ? unterminated.WithSyntaxError
        : new($"Incorrect syntax near '{token?.ErrorText}'.", 102, 15, state);

    /// <summary>
    /// Mimics SQL Server error 1067: a <c>SET SHOWPLAN_*</c> switch beside
    /// another statement (state 2), in a list or in a module body (state 1),
    /// probed 2026-10-04 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException ShowplanNotAlone(byte state) =>
        new("The SET SHOWPLAN statements must be the only statements in the batch.", 1067, 15, state);

    internal static SimulatedSqlException SyntaxErrorNear(string text, byte state) => new($"Incorrect syntax near '{text}'.", 102, 15, state);

    internal static SimulatedSqlException SyntaxErrorNear(char c) => new($"Incorrect syntax near '{c}'.", 102, 15, 1);

    /// <summary>
    /// Msg 102 near text real spells its own way rather than as written —
    /// a filtered index's <c>NOT IN</c> is reported near <c>'NOT'</c> in
    /// capitals whatever the source's case (probed 2026-09-24).
    /// </summary>
    internal static SimulatedSqlException SyntaxErrorNearText(string text) => new($"Incorrect syntax near '{text}'.", 102, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1038: a select-list column alias resolved to
    /// the empty string — <c>AS ''</c>, <c>AS []</c>, <c>AS ""</c>, bare
    /// <c>''</c>, or the alias-on-left <c>'' = expr</c>. Shares SQL Server's
    /// wording with the SELECT INTO missing-column-name diagnostic but lands
    /// at State 4 (probe-confirmed against SQL Server 2025), distinct from
    /// SELECT INTO's State 5. An empty credential name (<c>CREATE CREDENTIAL
    /// []</c>) is the same error (probed 2026-10-06).
    /// </summary>
    internal static SimulatedSqlException EmptyColumnAlias() =>
        new("An object or column name is missing or empty. For SELECT INTO statements, verify each column has a name. For other statements, look for empty alias names. Aliases defined as \"\" or [] are not allowed. Change the alias to a valid name.", 1038, 15, 4);

    /// <summary>
    /// Mimics SQL Server error 195: a <c>SET</c> statement names an option
    /// that isn't in the recognized set — and the parser saw enough of the
    /// rest of the shape (ON/OFF or a value token) to recognize it was meant
    /// as a SET option. Wording is probe-confirmed verbatim against SQL Server
    /// 2025 (2026-05-14): the offending name is preserved verbatim (uppercase
    /// in the probe) inside single quotes. The narrower failure mode where the
    /// name isn't followed by anything parseable falls through to the generic
    /// Msg 102 path instead. State 5 when ON / OFF follows the name, 7 when a
    /// value does (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException UnrecognizedSetOption(string name, bool onOff) =>
        new($"'{name}' is not a recognized SET option.", 195, 15, onOff ? (byte)5 : (byte)7);

    /// <summary>
    /// Mimics SQL Server error 111: the given <paramref name="statementKind"/>
    /// (e.g. <c>"CREATE/ALTER PROCEDURE"</c>, <c>"CREATE VIEW"</c>) must be
    /// the first statement in a query batch. Probe-confirmed wording per
    /// kind against SQL Server 2025 (2026-05-13): PROCEDURE merges CREATE
    /// and ALTER into one label; VIEW / FUNCTION / TRIGGER / SCHEMA each
    /// use their separate <c>CREATE</c> / <c>ALTER</c> labels.
    /// <para>The state byte identifies the offending statement kind — real
    /// carries a distinct one per kind (probe-confirmed 2026-07-31).
    /// <c>CREATE OR ALTER</c> reports under the
    /// plain <c>CREATE</c> label and state, not the ALTER one.</para>
    /// </summary>
    internal static SimulatedSqlException MustBeFirstStatementInBatch(string statementKind) =>
        new($"'{statementKind}' must be the first statement in a query batch.", 111, 15, statementKind switch
        {
            "ALTER FUNCTION" => 5,
            "ALTER TRIGGER" => 7,
            "ALTER VIEW" => 10,
            "CREATE DEFAULT" => 13,
            "CREATE FUNCTION" => 4,
            "CREATE RULE" => 12,
            "CREATE SCHEMA" => 14,
            "CREATE TRIGGER" => 6,
            "CREATE VIEW" => 9,
            _ => 1,
        });

    /// <summary>
    /// Mimics SQL Server's Msg 10708 — <c>SET col += DEFAULT</c> and the other
    /// compound assignments, which take no <c>DEFAULT</c> (probed 2026-09-26
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DefaultOnCompoundAssignment(char op) =>
        new($"DEFAULT is not allowed on the right hand side of \"{Parser.Expressions.TwoSidedExpression.CompoundText(op)}\"", 10708, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 1035: <c>CAST</c> / <c>TRY_CAST</c> /
    /// <c>PARSE</c> / <c>TRY_PARSE</c> whose argument list closes, or reaches
    /// a comma, where its <c>AS</c> belongs — named by the function's own
    /// lowercase word (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ExpectedAsIn(string functionLowerName) =>
        new($"Incorrect syntax near '{functionLowerName}', expected 'AS'.", 1035, 15, 10);

    /// <summary>
    /// Mimics SQL Server error 189 with an explicit upper bound: a built-in
    /// function received the wrong number of arguments where the accepted count
    /// is a small range (e.g. <c>"The CertPrivateKey function requires 2 to 3
    /// arguments."</c>). Probe-confirmed against SQL Server 2025 (2026-07-20) —
    /// the function name is rendered as the arity table spells it.
    /// </summary>
    internal static SimulatedSqlException FunctionArgumentCountRange(string functionName, int min, int max, byte state = 1) =>
        new($"The {functionName} function requires {min} to {max} arguments.", 189, 15, state);

    /// <summary>
    /// Mimics SQL Server error 3901: <c>BEGIN TRANSACTION WITH MARK</c> without
    /// a transaction name. Real needs the name to label the log mark, so the
    /// unnamed form is refused — and refused at run time, leaving
    /// <c>@@TRANCOUNT</c> at 0 rather than opening the transaction anyway
    /// (probe-confirmed). Class 16, State 1, wording verbatim.
    /// </summary>
    internal static SimulatedSqlException TransactionNameRequiredForMark() =>
        new("The transaction name must be specified when it is used with the mark option.", 3901, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3902: a <c>COMMIT</c> was issued with no
    /// active transaction. Probe-confirmed against SQL Server 2025
    /// (2026-05-08): Class 16, State 1, exact wording verbatim — state 3 for a
    /// transaction-manager commit request (probed 2026-09-28).
    /// </summary>
    internal static SimulatedSqlException NoCorrespondingBeginCommit(byte state = 1) =>
        new("The COMMIT TRANSACTION request has no corresponding BEGIN TRANSACTION.", 3902, 16, state);

    /// <summary>
    /// Mimics SQL Server error 3609: a trigger body's <c>ROLLBACK</c> ended the
    /// transaction — the user's, or the firing statement's own auto-commit
    /// one — so the batch ends when the body returns, attributed to the firing
    /// statement rather than the trigger (probed 2026-09-26 against SQL Server
    /// 2025).
    /// </summary>
    /// <remarks>State 1 from a DML trigger, 2 from a DDL trigger (probed 2026-09-27).</remarks>
    internal static SimulatedSqlException TransactionEndedInTrigger(byte state) =>
        new("The transaction ended in the trigger. The batch has been aborted.", 3609, 16, state) { TerminatesBatch = true };

    /// <summary>Mimics SQL Server error 3965: a transaction-manager request to promote a transaction with none open (captured 2026-12-28 against SQL Server 2025).</summary>
    internal static SimulatedSqlException NoTransactionToPromote() =>
        new("The PROMOTE TRANSACTION request failed because there is no local transaction active.", 3965, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3903: a <c>ROLLBACK</c> was issued with no
    /// active transaction. Probe-confirmed against SQL Server 2025
    /// (2026-05-08): Class 16, State 1, exact wording verbatim — state 2 for a
    /// transaction-manager rollback request (probed 2026-09-28).
    /// </summary>
    internal static SimulatedSqlException NoCorrespondingBeginRollback(byte state = 1) =>
        new("The ROLLBACK TRANSACTION request has no corresponding BEGIN TRANSACTION.", 3903, 16, state);

    /// <summary>
    /// Mimics SQL Server error 6401: <c>ROLLBACK TRANSACTION &lt;name&gt;</c>
    /// inside an open transaction that carries no savepoint (and no
    /// transaction) by that name. Probe-confirmed against SQL Server 2025
    /// (2026-08-05): Class 16, State 1, and the name is echoed exactly as
    /// written. With no transaction open at all it is Msg 3903 instead.
    /// </summary>
    /// <remarks>
    /// Reached by every client that rolls back to a savepoint it believes it
    /// took — a transaction-aborting error discards the savepoints along with
    /// the transaction, and Django's <c>atomic</c> block hits exactly this on
    /// the way out (see the transaction-aborting error class in <c>docs/transactions.md</c>).
    /// </remarks>
    internal static SimulatedSqlException CannotRollBackUnknownSavepoint(string name) =>
        new($"Cannot roll back {name}. No transaction or savepoint of that name was found.", 6401, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3930: a statement that would write to the log
    /// ran inside a doomed transaction (one an error under
    /// <c>SET XACT_ABORT ON</c> made uncommittable). Probe-confirmed against
    /// SQL Server 2025: Class 16, State 1, raised by DML, DDL,
    /// <c>SAVE TRANSACTION</c> and <c>COMMIT</c> alike, while a read completes
    /// normally. The error itself ends the batch and rolls the transaction
    /// back, and a nested <c>TRY</c> can catch it.
    /// </summary>
    internal static SimulatedSqlException UncommittableTransactionCannotWrite() =>
        new("The current transaction cannot be committed and cannot support operations that write to the log file. Roll back the transaction.", 3930, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3998: the batch ended with a doomed transaction
    /// still open, so the server rolls it back and reports this. Probe-confirmed
    /// against SQL Server 2025: Class 16, State 1, emitted after the batch's own
    /// results.
    /// </summary>
    internal static SimulatedSqlException UncommittableTransactionAtEndOfBatch() =>
        new("Uncommittable transaction is detected at the end of the batch. The transaction is rolled back.", 3998, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 507: <c>SET ROWCOUNT</c> was given a NULL or
    /// negative value through a variable. Probe-confirmed against SQL Server
    /// 2025: Class 16, State 2, and a NULL takes the same message as a negative
    /// value. A negative <em>literal</em> never reaches here — the <c>-</c>
    /// isn't in the grammar, so real reports Msg 102 near it.
    /// </summary>
    internal static SimulatedSqlException InvalidRowCountArgument() =>
        new("Invalid argument for SET ROWCOUNT. Must be a non-null non-negative integer.", 507, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 2743: <c>SET DATEFIRST</c> was given a value
    /// that isn't an <c>int</c> — a literal past the int range, or a
    /// <c>bigint</c> variable. Probe-confirmed against SQL Server 2025:
    /// Class 16, State 3. (<c>SET ROWCOUNT</c> reports Msg 1080 for the literal
    /// and accepts the <c>bigint</c> variable, so the two options split here.)
    /// </summary>
    internal static SimulatedSqlException DateFirstRequiresInteger() =>
        new("SET DATEFIRST option requires integer parameter.", 2743, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 2741: <c>SET DATEFORMAT</c> naming no order of
    /// the six (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DateFormatInvalid(string value) =>
        new($"SET DATEFORMAT date order '{value}' is invalid.", 2741, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 16208: <c>IGNORE NULLS</c> or <c>RESPECT NULLS</c>
    /// on a function that takes neither — anything but <c>FIRST_VALUE</c>,
    /// <c>LAST_VALUE</c>, <c>LAG</c> and <c>LEAD</c> (probed 2026-09-24 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NullTreatmentNotSupported(string functionLowerName, string treatment) =>
        new($"The function '{functionLowerName}' does not support {treatment}.", 16208, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 2755: <c>SET DEADLOCK_PRIORITY</c> given
    /// anything but <c>LOW</c>, <c>NORMAL</c>, <c>HIGH</c> or an integer in
    /// -10..10 — a literal or a variable's value alike (probed 2026-09-28
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DeadlockPriorityInvalid() =>
        new("SET DEADLOCK_PRIORITY option is invalid. Valid options are {HIGH | NORMAL | LOW | [-10 ... 10] of type integer}.", 2755, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1059: <c>SET PARSEONLY</c> inside a procedure,
    /// trigger or function body, refused as the module is created at line 0
    /// wherever the <c>SET</c> sits (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ParseOnlyInModule() =>
        new SimulatedSqlException("Cannot set or reset the 'parseonly' option within a procedure or function.", 1059, 15, 1).PinLine(0);

    /// <summary>
    /// Mimics SQL Server error 2743 state 2: <c>SET DATEFORMAT</c> or
    /// <c>SET LANGUAGE</c> given NULL or a number (probed 2026-10-04 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OptionRequiresString(string option) =>
        new($"SET {option} option requires character string parameter.", 2743, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 2743: <c>SET CONTEXT_INFO</c> given a NULL, a
    /// string or more than 128 bytes (probed 2026-09-28 and 2026-10-04 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ContextInfoRequiresBinary() =>
        new("SET CONTEXT_INFO option requires varbinary (128) NOT NULL parameter.", 2743, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 2742: <c>SET DATEFIRST</c> was given a value
    /// outside 1..7. Probe-confirmed against SQL Server 2025: Class 16,
    /// State 1, with the offending value echoed into the message, and a NULL
    /// variable rendered as <c>0</c>.
    /// </summary>
    internal static SimulatedSqlException DateFirstOutOfRange(long value) =>
        new($"SET DATEFIRST {value.ToString(System.Globalization.CultureInfo.InvariantCulture)} is out of range.", 2742, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 132: two <c>label:</c> declarations in one batch
    /// or module body share a name. Probe-confirmed against SQL Server 2025
    /// (2026-08-08): Class 15 — a compile-phase refusal, so it fires with no
    /// <c>GOTO</c> referencing the label at all.
    /// </summary>
    internal static SimulatedSqlException DuplicateLabel(string label) =>
        new($"The label '{label}' has already been declared. Label names must be unique within a query batch or stored procedure.", 132, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 133: a <c>GOTO</c> names a label its batch or
    /// module body doesn't declare. Class 15, and settled while compiling — an
    /// unreachable <c>GOTO</c> aborts the batch before any statement runs
    /// (probe-confirmed).
    /// </summary>
    internal static SimulatedSqlException UndeclaredLabel(string label) =>
        new($"A GOTO statement references the label '{label}' but the label has not been declared.", 133, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1026: a <c>GOTO</c> would enter a <c>TRY</c> or
    /// <c>CATCH</c> block it isn't already inside. Jumping <em>out</em> of one
    /// is legal (probe-confirmed); only entry is refused.
    /// </summary>
    internal static SimulatedSqlException GotoCannotJumpIntoTryOrCatch() =>
        new("GOTO cannot be used to jump into a TRY or CATCH scope.", 1026, 15, 0);

    /// <summary>
    /// Mimics SQL Server error 2740: <c>SET LANGUAGE</c> named neither an
    /// official language name nor an alias. Probe-confirmed against SQL Server
    /// 2025 (2026-08-08): Class 16, State 1, the batch continuing past it —
    /// and swallowed entirely inside a <c>TRY</c> block, which is why the
    /// caller checks the frame depth before raising.
    /// </summary>
    internal static SimulatedSqlException LanguageNotFound(string name) =>
        new($"SET LANGUAGE failed because '{name}' is not an official language name or a language alias on this SQL Server.", 2740, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 169 state 10: a CLR table-valued function's
    /// <c>ORDER</c> clause naming a column twice (probed 2026-10-07 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OrderClauseColumnRepeated() =>
        new("A column has been specified more than once in the order by list. Columns in the order by list must be unique.", 169, 15, 10);

    /// <summary>
    /// Mimics SQL Server error 169 state 1: a query's <c>ORDER BY</c> naming
    /// one column or expression twice, which ends the batch while it compiles
    /// (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OrderByColumnRepeated() =>
        new("A column has been specified more than once in the order by list. Columns in the order by list must be unique.", 169, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 319: a CTE-prefixed statement (a <c>WITH</c>
    /// clause introducing a common table expression) followed another
    /// statement with no <c>;</c> separator. Probe-confirmed verbatim text /
    /// Class 15 / State 1. The wording is structural: real SQL Server lists
    /// every grammar slot where <c>WITH</c> appears (CTE, xmlnamespaces,
    /// change-tracking context) since the parser can't distinguish at this
    /// point. A <c>WITH</c> at batch start, or immediately after a <c>;</c>,
    /// is fine — only a back-to-back <c>statement WITH cte</c> sequence
    /// triggers this.
    /// </summary>
    internal static SimulatedSqlException CteRequiresPrecedingSemicolon(byte state = 1) =>
        new("Incorrect syntax near the keyword 'with'. If this statement is a common table expression, an xmlnamespaces clause or a change tracking context clause, the previous statement must be terminated with a semicolon.", 319, 15, state);

    /// <summary>
    /// Mimics SQL Server error 336: the <c>WITH</c> of a CTE follows a FROM
    /// source of an unterminated statement, where a table hint could have
    /// opened, so real names the CTE rather than the keyword Msg 319 names
    /// (probed 2026-09-24).
    /// </summary>
    internal static SimulatedSqlException CteAfterUnterminatedStatement(string cteName) =>
        new($"Incorrect syntax near '{cteName}'. If this is intended to be a common table expression, you need to explicitly terminate the previous statement with a semi-colon.", 336, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 5324: a <c>MERGE</c> statement had a
    /// <c>WHEN MATCHED</c> (or <c>WHEN NOT MATCHED BY SOURCE</c>) clause
    /// carrying a search condition appear <em>after</em> a clause of the
    /// same family with no search condition. Real SQL Server requires the
    /// unconditional fallback to be last in the family. Probe-confirmed
    /// against SQL Server 2025 (2026-05-13): Class 16, State 1, exact
    /// wording verbatim. The <paramref name="clauseFamily"/> is either
    /// <c>"WHEN MATCHED"</c> or <c>"WHEN NOT MATCHED BY SOURCE"</c> —
    /// <c>WHEN NOT MATCHED [BY TARGET]</c> has at most one clause total
    /// (Msg 10714) and so doesn't share this path. It reports among the
    /// statement's binder errors, after its names, and ends the batch's compile
    /// there (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException MergeUnconditionalMustBeLast(string clauseFamily) =>
        new($"In a MERGE statement, a '{clauseFamily}' clause with a search condition cannot appear after a '{clauseFamily}' clause with no search condition.", 5324, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10716: a DML statement nested as a query's
    /// source carries no <c>OUTPUT</c> clause, refused ahead of where it stands
    /// (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlWithoutOutput() =>
        new("A nested INSERT, UPDATE, DELETE, or MERGE statement must have an OUTPUT clause.", 10716, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10729: a DML statement nested in a <c>SELECT</c>
    /// that isn't an <c>INSERT</c>'s immediate source — a plain query, a
    /// subquery, a CTE, or a derived table under the source (probed 2026-10-19
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlOutsideInsertSource() =>
        new("A nested INSERT, UPDATE, DELETE, or MERGE statement is not allowed in a SELECT statement that is not the immediate source of rows for an INSERT statement.", 10729, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10731: a DML statement nested inside a DML
    /// statement that is itself nested as an <c>INSERT</c>'s source (probed
    /// 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlInsideNestedDml() =>
        new("A nested INSERT, UPDATE, DELETE, or MERGE statement is not allowed inside another nested INSERT, UPDATE, DELETE, or MERGE statement.", 10731, 15, 1);

    /// <summary>
    /// Msg 10718: a nested DML statement ends in an <c>OPTION</c> clause,
    /// reported at the line the nested statement begins on (probed 2026-12-27
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlQueryHint(int line) =>
        new SimulatedSqlException("Query hints are not allowed in nested INSERT, UPDATE, DELETE, or MERGE statements.", 10718, 15, 1).PinLine(line);

    /// <summary>
    /// Mimics SQL Server error 10727: the <c>FROM</c> clause reading a nested
    /// DML statement joins or applies another source, a comma included
    /// (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlBesideJoin() =>
        new("A nested INSERT, UPDATE, DELETE, or MERGE statement is not allowed on either side of a JOIN or APPLY operator.", 10727, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10732: the query reading a nested DML statement
    /// is a branch of a set operation (probed 2026-10-26 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlBesideSetOperator() =>
        new("A nested INSERT, UPDATE, DELETE, or MERGE statement is not allowed on either side of a UNION, INTERSECT, or EXCEPT operator.", 10732, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10717: the query reading a nested DML statement
    /// carries a clause it may not — <paramref name="clause"/> is <c>TOP or
    /// OFFSET</c>, <c>GROUP BY</c>, <c>HAVING</c> or <c>ORDER BY</c> (probed
    /// 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlClauseNotAllowed(string clause) =>
        new($"The {clause} clause is not allowed when the FROM clause contains a nested INSERT, UPDATE, DELETE, or MERGE statement.", 10717, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10722: the query reading a nested DML statement
    /// is <c>DISTINCT</c> (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlDistinct() =>
        new("The DISTINCT keyword is not allowed when the FROM clause contains a nested INSERT, UPDATE, DELETE, or MERGE statement.", 10722, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 5322: the query reading a nested DML statement
    /// aggregates (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlAggregate() =>
        new("An aggregate function is not allowed in the SELECT clause when the FROM clause contains a nested INSERT, UPDATE, DELETE, or MERGE statement.", 5322, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 5323: the query reading a nested DML statement
    /// holds a subquery in its <paramref name="clause"/> clause, <c>SELECT</c>
    /// or <c>WHERE</c> (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlSubquery(string clause) =>
        new($"Subqueries are not allowed in the {clause} clause when the FROM clause contains a nested INSERT, UPDATE, DELETE, or MERGE statement.", 5323, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 5329: the query reading a nested DML statement
    /// computes a windowed function (probed 2026-10-26 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException NestedDmlWindowFunction() =>
        new("Windowed functions are not allowed in the SELECT clause when the FROM clause contains a nested INSERT, UPDATE, DELETE, or MERGE statement.", 5329, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 355: the target of an <c>INSERT</c> reading a
    /// nested DML statement has an enabled trigger (probed 2026-10-26 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedWriteTargetHasTriggers(string table) =>
        new($"The target table '{table}' of the INSERT statement cannot have any enabled triggers when the FROM clause contains a nested INSERT, UPDATE, DELETE, or MERGE statement.", 355, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 356: the target of an <c>INSERT</c> reading a
    /// nested DML statement references or is referenced by a foreign key
    /// (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NestedWriteTargetInForeignKey(string table) =>
        new($"The target table '{table}' of the INSERT statement cannot be on either side of a (primary key, foreign key) relationship when the FROM clause contains a nested INSERT, UPDATE, DELETE, or MERGE statement.", 356, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 8672: a <c>MERGE</c> statement's
    /// <c>WHEN MATCHED ... THEN UPDATE</c> branch attempted to update the
    /// same target row from multiple source rows. SQL Server's <c>DELETE</c>
    /// matched branch is forgiving (multiple matches collapse to one delete),
    /// but <c>UPDATE</c> raises this. Probe-confirmed against SQL Server 2025
    /// (2026-05-13): Class 16, State 1, exact wording verbatim. It ends the
    /// batch and rolls the transaction back as under <c>XACT_ABORT</c>, a
    /// <c>CATCH</c> seeing <c>XACT_STATE()</c> 0 (probed 2026-09-28).
    /// </summary>
    internal static SimulatedSqlException MergeMultiMatch() =>
        new("The MERGE statement attempted to UPDATE or DELETE the same row more than once. This happens when a target row matches more than one source row. A MERGE statement cannot UPDATE/DELETE the same row of the target table multiple times. Refine the ON clause to ensure a target row matches at most one source row, or use the GROUP BY clause to group the source rows.", 8672, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 10710: a <c>MERGE</c> statement specified an
    /// <c>UPDATE</c> or <c>DELETE</c> action in a <c>WHEN NOT MATCHED</c> /
    /// <c>WHEN NOT MATCHED BY TARGET</c> clause where only <c>INSERT</c> is
    /// legal. Probe-confirmed against SQL Server 2025 (2026-05-13): Class 15,
    /// State 1, exact wording verbatim.
    /// </summary>
    internal static SimulatedSqlException MergeUpdateNotAllowedInNotMatched() =>
        new("An action of type 'UPDATE' is not allowed in the 'WHEN NOT MATCHED' clause of a MERGE statement.", 10710, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10711: a <c>MERGE</c> statement specified an
    /// <c>INSERT</c> action in a <c>WHEN MATCHED</c> or <c>WHEN NOT MATCHED
    /// BY SOURCE</c> clause where only <c>UPDATE</c> / <c>DELETE</c> is
    /// legal. Probe-confirmed against SQL Server 2025 (2026-05-13): Class
    /// 15, State 1, exact wording verbatim. The <paramref name="clauseType"/>
    /// is either <c>"WHEN MATCHED"</c> or <c>"WHEN NOT MATCHED BY SOURCE"</c>.
    /// </summary>
    internal static SimulatedSqlException MergeInsertNotAllowedInClause(string clauseType) =>
        new($"An action of type 'INSERT' is not allowed in the '{clauseType}' clause of a MERGE statement.", 10711, 15, 1);

    /// <summary>Msg 10739: a qualified name in the column list of a <c>MERGE</c>'s insert action, which an <c>INSERT</c>'s own list takes.</summary>
    internal static SimulatedSqlException MergeInsertColumnsQualified() =>
        new("The insert column list used in the MERGE statement cannot contain multi-part identifiers. Use single part identifiers instead.", 10739, 15, 1);

    /// <summary>
    /// Msg 10723: a <c>MERGE</c> update action's <c>SET @variable = column =
    /// expression</c>, the UPDATE statement's form, which a MERGE refuses as
    /// its batch compiles (probed 2026-10-20 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException MergeVariableColumnAssignment() =>
        new("In a MERGE statement, a variable cannot be set to a column and expression in the same assignment in the SET clause of an UPDATE action. Assignments of the form 'SET @variable = column = expression' are not valid in the SET clause of an UPDATE action in a MERGE statement. Modify the SET clause to only specify assignments of the form 'SET @variable = column' or 'SET @variable = expression'.", 10723, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10714: a <c>MERGE</c> statement had more than
    /// one <c>WHEN NOT MATCHED [BY TARGET]</c> clause. Real SQL Server allows
    /// at most one INSERT branch (unlike <c>WHEN MATCHED</c> and <c>WHEN
    /// NOT MATCHED BY SOURCE</c>, both of which can have multiple
    /// AND-conditioned clauses). Probe-confirmed against SQL Server 2025
    /// (2026-05-13): Class 15, State 1, exact wording verbatim — note the
    /// idiosyncratic <c>"a 'INSERT' clause"</c> phrasing.
    /// </summary>
    internal static SimulatedSqlException MergeMultipleNotMatchedClauses() =>
        MergeActionRepeated("WHEN NOT MATCHED", "INSERT");

    /// <summary>
    /// Msg 10714 for any clause family repeating an action — two <c>WHEN
    /// MATCHED … UPDATE</c>, two <c>WHEN NOT MATCHED BY SOURCE … DELETE</c>
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException MergeActionRepeated(string clauseFamily, string action) =>
        new($"An action of type '{clauseFamily}' cannot appear more than once in a '{action}' clause of a MERGE statement.", 10714, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10713: a <c>MERGE</c> statement was not
    /// followed by a <c>;</c>. Probe-confirmed verbatim text (note the
    /// hyphenated <c>"semi-colon"</c>) / Class 15 / State 1. <c>MERGE</c> is
    /// the only statement family the server requires to be terminated with a
    /// semicolon, regardless of whether another statement follows or the
    /// batch ends.
    /// </summary>
    internal static SimulatedSqlException MergeMustBeTerminated() =>
        new("A MERGE statement must be terminated by a semi-colon (;).", 10713, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 4145: an <c>IF</c> condition (or any other
    /// slot SQL Server typed as a Boolean predicate) received a value-typed
    /// expression instead of a Boolean expression — e.g.
    /// <c>IF 1</c>, <c>IF NULL</c>, <c>IF (cast(null as bit))</c>,
    /// <c>IF 'abc'</c>. Probe-confirmed against SQL Server 2025 (2026-05-11):
    /// Class 15, State 1, exact wording verbatim.
    /// <para>
    /// The "near 'X'" suffix is the token following the whole non-boolean
    /// expression, closing parentheses included, and the last token of the
    /// batch once nothing follows (probed 2026-08-05: <c>IF 'abc'</c> →
    /// <c>near 'abc'</c>, <c>IF ((1)) PRINT 'x'</c> → <c>near 'PRINT'</c>,
    /// <c>SELECT 1 WHERE (1)</c> → <c>near ')'</c>). The parser has already
    /// consumed the opening parens of a paren-wrapped value by the time the
    /// slot is judged, so the matching closers are stepped over here — one per
    /// boolean group still open — against a checkpoint, leaving the failing
    /// parse's cursor where it was.
    /// </para>
    /// </summary>
    internal static SimulatedSqlException NonBooleanInConditionContext(ParserContext context)
    {
        var token = TokenAfterOpenBooleanGroups(context, out var balanced, out var stray, out var atEnd);
        if (balanced)
        {
            return !context.InFilterPredicate && (atEnd || !ContinuesNoCondition(token)) ? NonBooleanInConditionContext(token?.ErrorText)
                : token is ReservedKeyword keyword ? SyntaxErrorNearKeyword(keyword)
                : SyntaxErrorNear(token);
        }

        // A group the batch ends inside is a syntax error, which real reports
        // ahead of the type check (probed 2026-08-05: `IF ((1)` is Msg 102
        // near ')'), naming the last token consumed. So is a stray token where
        // a closer belongs: the plain syntax error at it — Msg 156 for a
        // reserved word, Msg 102 for anything else (probed 2026-09-29 over
        // fifty tokens, `IF ((1) SELECT 1` and `IF ((1) x` among them) — except
        // a comma (the row constructor's) or AND / OR, which keep the type check.
        return token switch
        {
            Operator { Character: ',' } or ReservedKeyword { Keyword: Keyword.And or Keyword.Or } when stray => NonBooleanInConditionContext(token.ErrorText),
            ReservedKeyword keyword when stray => SyntaxErrorNearKeyword(keyword),
            _ => SyntaxErrorNear(token),
        };
    }

    /// <summary>
    /// Whether <paramref name="token"/>, following a complete non-boolean
    /// condition, is one no parse could read after a condition — a value, a
    /// delimited name or a variable, an operator or keyword only an expression
    /// opens with, a clause no condition precedes — which real reports as the
    /// syntax error at it rather than the type check (probed 2026-10-21
    /// against SQL Server 2025 after <c>WHERE</c>, <c>ON</c>, <c>IF</c> and
    /// <c>WHILE</c>: <c>WHERE id 1</c> is Msg 102 near '1', where
    /// <c>WHERE id zz</c>, <c>WHERE id BEGIN</c> and <c>WHERE id (</c> keep
    /// Msg 4145).
    /// </summary>
    private static bool ContinuesNoCondition(Token? token) => token switch
    {
        Numeric or Literal or DelimitedIdentifier or AtPrefixedString or DoubleAtPrefixedString => true,
        Operator { Character: '~' or '{' } => true,
        ReservedKeyword { Keyword: Keyword.Exists or Keyword.Null or Keyword.Case or Keyword.Into or Keyword.From } => true,
        _ => false,
    };

    /// <summary>Msg 4145 reported near a token the caller names.</summary>
    internal static SimulatedSqlException NonBooleanInConditionContext(string? near) =>
        new($"An expression of non-boolean type specified in a context where a condition is expected, near '{near}'.", 4145, 15, 1);

    private static Token? TokenAfterOpenBooleanGroups(ParserContext context, out bool balanced, out bool stray, out bool atEnd)
    {
        balanced = true;
        stray = false;
        atEnd = context.Token is null;
        if (context.BooleanGroupDepth == 0)
            return context.Token ?? context.LastToken;

        var checkpoint = context.SaveCheckpoint();
        try
        {
            for (var remaining = context.BooleanGroupDepth; remaining > 0; remaining--)
            {
                if (context.Token is not Operator { Character: ')' })
                {
                    // The group is unclosed whether the batch ends inside it or a
                    // stray token stands where the closer belongs; the caller
                    // tells them apart by the token.
                    balanced = false;
                    stray = context.Token is not null;
                    break;
                }
                context.MoveNextOptional();
            }
            atEnd = context.Token is null;
            return context.Token ?? context.LastToken;
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Mimics SQL Server error 135: a <c>BREAK</c> statement appeared outside
    /// any enclosing <c>WHILE</c>. Probe-confirmed against SQL Server 2025
    /// (2026-05-11): Class 15, State 1, exact wording verbatim. Fires even
    /// from un-taken IF branches — SQL Server applies the loop-scope check
    /// at compile time, so the simulator does too (distinct from the
    /// un-taken-branch deferred-name-resolution gap, where un-taken branches
    /// escape Msg 208).
    /// </summary>
    internal static SimulatedSqlException BreakOutsideLoop() =>
        new("Cannot use a BREAK statement outside the scope of a WHILE statement.", 135, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 136: a <c>CONTINUE</c> statement appeared
    /// outside any enclosing <c>WHILE</c>. Probe-confirmed against SQL
    /// Server 2025 (2026-05-11): Class 15, State 1, exact wording verbatim.
    /// Same compile-time semantics as Msg 135.
    /// </summary>
    internal static SimulatedSqlException ContinueOutsideLoop() =>
        new("Cannot use a CONTINUE statement outside the scope of a WHILE statement.", 136, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 178: a <c>RETURN</c> statement carries a
    /// value (e.g. <c>RETURN 5</c>) in a context where the value form isn't
    /// allowed — at batch level, only the bare <c>RETURN</c> form is legal.
    /// The value form is reserved for stored procedures and scalar functions.
    /// Probe-confirmed against SQL Server 2025 (2026-05-11): Class 15,
    /// State 1, exact wording verbatim. Fires at compile time — even from
    /// un-taken IF branches, same pattern as Msg 135 (BREAK).
    /// </summary>
    internal static SimulatedSqlException ReturnWithValueNotAllowed() =>
        new("A RETURN statement with a return value cannot be used in this context.", 178, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1075: a bare <c>RETURN</c> inside a scalar
    /// function, whose every <c>RETURN</c> must carry the value it returns.
    /// Probe-confirmed against SQL Server 2025 (2026-08-02): Class 15, State 1,
    /// exact wording verbatim, wherever in the body the statement sits — a
    /// mid-body <c>IF … RETURN</c> and a trailing bare <c>RETURN</c> report it
    /// alike. The counterpart of Msg 178: a multi-statement TVF's <c>RETURN</c>
    /// takes the bare form and a procedure's takes either.
    /// </summary>
    internal static SimulatedSqlException ScalarFunctionReturnNeedsArgument() =>
        new("RETURN statements in scalar valued functions must include an argument.", 1075, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 455: a function body whose last statement isn't
    /// a <c>RETURN</c>. Probe-confirmed against SQL Server 2025 (2026-08-01):
    /// Class 16, State 2, exact wording verbatim, for a scalar UDF and a
    /// multi-statement TVF alike. Reported at <c>CREATE</c> / <c>ALTER</c>.
    /// </summary>
    internal static SimulatedSqlException FunctionMustEndWithReturn() =>
        new("The last statement included within a function must be a return statement.", 455, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 444: a <c>SELECT</c> inside a function body that
    /// would send its rows to the client. Probe-confirmed against SQL Server
    /// 2025 (2026-08-01): Class 16, exact wording verbatim, with state
    /// <c>2</c> when the query reads a rowset (a FROM clause at any depth, or a
    /// set operator) and <c>3</c> for a wholly-computed projection such as
    /// <c>SELECT 1</c> or <c>SELECT @x</c>.
    /// </summary>
    internal static SimulatedSqlException FunctionSelectReturnsDataToClient(bool readsData) =>
        new("Select statements included within a function cannot return data to a client.", 444, 16, readsData ? (byte)2 : (byte)3);

    /// <summary>
    /// Mimics SQL Server error 443: a side-effecting operator inside a function
    /// body. Probe-confirmed against SQL Server 2025 (2026-08-01): Class 16,
    /// exact wording verbatim, with the operator spelled the way real spells it
    /// — upper-case for a statement (<c>'INSERT'</c>, <c>'BEGIN TRANSACTION'</c>,
    /// <c>'SET OPTION ON'</c>, <c>'EXECUTE STRING'</c>) and catalog-cased for a
    /// built-in (<c>'newid'</c>, <c>'rand'</c>, <c>'Crypt_Gen_Random'</c>) — and
    /// the state that operator family carries (see
    /// <c>FunctionBodyShape</c>'s state constants).
    /// </summary>
    internal static SimulatedSqlException SideEffectingOperatorInFunction(string operatorName, byte state) =>
        new($"Invalid use of a side-effecting operator '{operatorName}' within a function.", 443, 16, state);

    /// <summary>
    /// Mimics SQL Server error 10704: a no-arg <c>THROW;</c> was used outside
    /// any enclosing <c>CATCH</c> block. Probe-confirmed against SQL Server
    /// 2025 (2026-05-12): Class 15, State 1, exact wording verbatim. The
    /// re-raise form only makes sense inside a CATCH (where there's an
    /// in-flight error to re-raise); outside CATCH the parser surfaces this
    /// to nudge the user toward either inserting the statement into a CATCH
    /// or supplying the (number, message, state) parameter form.
    /// </summary>
    internal static SimulatedSqlException ThrowMustBeInsideCatch() =>
        new("To rethrow an error, a THROW statement must be used inside a CATCH block. Insert the THROW statement inside a CATCH block, or add error parameters to the THROW statement.", 10704, 15, 1) { TerminatesBatch = true };

    /// <summary>
    /// Constructs a <c>THROW &lt;number&gt;, &lt;message&gt;, &lt;state&gt;</c>-raised
    /// exception with the user-supplied number / message / state. Real SQL
    /// Server fixes the severity at <c>16</c> for the value form regardless
    /// of which <c>number</c> the user supplies (probe-confirmed against
    /// SQL Server 2025: <c>THROW 50001, 'custom', 7</c> reports Class 16
    /// State 7). The factory also serves the no-arg <c>THROW;</c> re-raise
    /// by reconstructing from the in-flight error's captured number /
    /// message / state.
    /// </summary>
    internal static SimulatedSqlException ThrowRaised(int number, string message, byte state) =>
        new(message, number, 16, state) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 35100: a <c>THROW</c> number below 50000,
    /// including the 0 a NULL variable reads as (probe-confirmed 2026-09-23
    /// against SQL Server 2025). Class 16, State 10, and it ends the batch as
    /// the THROW it replaces would have.
    /// </summary>
    internal static SimulatedSqlException ThrowNumberOutOfRange(int number) =>
        new($"Error number {number} in the THROW statement is outside the valid range. Specify an error number in the valid range of 50000 to 2147483647.", 35100, 16, 10) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 2756: a negative <c>THROW</c> state, literal or
    /// variable (probe-confirmed 2026-09-23 against SQL Server 2025). Class 16,
    /// State 1; it ends the batch.
    /// </summary>
    internal static SimulatedSqlException ThrowStateNegative(int state) =>
        new($"Invalid value {state} for state. State value must not be less than 0.", 2756, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// The no-argument <c>THROW;</c> re-raise form, reconstructed from the
    /// enclosing CATCH's in-flight error. Unlike the value form, real SQL
    /// Server preserves the <em>original</em> error's line and procedure
    /// (probe-confirmed: a <c>THROW;</c> re-raising a divide-by-zero from line
    /// 2 still reports line 2, not the <c>THROW</c> statement's line), so this
    /// pre-stamps them and marks the exception resolved to keep the enclosing
    /// dispatch frame from overwriting with the <c>THROW</c> statement's line.
    /// The original severity is kept too — a re-raised severity-14 primary key
    /// violation is class 14 again (probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ThrowReRaised(CaughtError caught)
    {
        var last = new SimulatedSqlException(caught.Message, caught.Number, caught.Severity, caught.State) { TerminatesBatch = true, Reraised = true, AbortsAsUnderXactAbort = caught.Aborts, atAtErrorOverride = 0 };
        last.PreserveDiagnostics(caught.Line, caught.Procedure);
        if (caught.Preceding is not { Length: > 0 } preceding)
            return last;

        // An error raised as several is sent again whole, each entry as it
        // was, with the re-raised one closing it (probed 2026-09-30 against
        // SQL Server 2025).
        List<SimulatedError> entries = [.. preceding, last.Errors[0]];
        return new(string.Join(Environment.NewLine, entries.Select(entry => entry.Message)), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(entries))
        {
            TerminatesBatch = true,
            Reraised = true,
            AbortsAsUnderXactAbort = caught.Aborts,
            atAtErrorOverride = 0,
            diagnosticsResolved = true,
        };
    }

    /// <summary>
    /// Mimics SQL Server error 2787: a <c>RAISERROR</c> format string contains
    /// a specifier the runtime doesn't accept. Real SQL Server's RAISERROR
    /// printf-style formatter supports a fixed subset of C runtime specifiers
    /// (<c>%s %d %i %u %o %x %X %ld %li %I64d %I64i</c>); anything else (e.g.
    /// <c>%c</c>, <c>%p</c>, a trailing lone <c>%</c>) raises this. The
    /// <paramref name="spec"/> argument is the offending token verbatim, with
    /// the leading <c>%</c> included (probe-confirmed wording: <c>"Invalid
    /// format specification: '%c'."</c>). Class 16 State 1.
    /// </summary>
    internal static SimulatedSqlException RaiserrorInvalidFormatSpec(string spec) =>
        new($"Invalid format specification: '{spec}'.", 2787, 16, 1) { RaisedByRaiserror = true };

    /// <summary>
    /// Msg 2787 state 2: a localized registered message whose positional
    /// placeholders (<c>%1!</c>) don't fit — one past the us_english version's
    /// specifiers, repeated, or a plain <c>%s</c>. The echoed text starts after
    /// the offending <c>%</c>, which the state-1 wording keeps (probed
    /// 2026-09-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException RaiserrorInvalidLocalizedFormatSpec(string spec) =>
        new($"Invalid format specification: '{spec}'.", 2787, 16, 2) { RaisedByRaiserror = true };

    /// <summary>
    /// Mimics SQL Server error 2786: a <c>RAISERROR</c> substitution argument's
    /// runtime type doesn't match the corresponding format specifier (e.g.
    /// <c>%d</c> with a string-typed arg, <c>%s</c> with an int, <c>%d</c>
    /// with a bigint — <c>%I64d</c> is the bigint specifier). Real SQL Server
    /// reports the 1-based <paramref name="paramIndex"/> in the message text
    /// (probe-confirmed: <c>"The data type of substitution parameter 1 does not
    /// match the expected type of the format specification."</c>). Class 16
    /// State 1.
    /// </summary>
    internal static SimulatedSqlException RaiserrorTypeMismatch(int paramIndex) =>
        new($"The data type of substitution parameter {paramIndex} does not match the expected type of the format specification.", 2786, 16, 1) { RaisedByRaiserror = true };

    /// <summary>
    /// Mimics SQL Server error 2747: a <c>RAISERROR</c> call supplied more
    /// than 20 substitution arguments. Probe-confirmed wording verbatim
    /// (<c>"Too many substitution parameters for RAISERROR. Cannot exceed 20
    /// substitution parameters."</c>). Class 16 State 1. The cap applies to
    /// arguments passed even when the format string has no specifiers — the
    /// 20-arg limit is structural, not driven by the specifier count.
    /// </summary>
    internal static SimulatedSqlException RaiserrorTooManySubstitutionParameters() =>
        new("Too many substitution parameters for RAISERROR. Cannot exceed 20 substitution parameters.", 2747, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2748: a <c>FORMATMESSAGE</c> (or RAISERROR)
    /// substitution argument has a data type that can never be a substitution
    /// parameter (<c>bit</c> / <c>decimal</c> / <c>money</c> / <c>float</c> /
    /// <c>datetime</c> / <c>uniqueidentifier</c> / etc. — only the integer
    /// family excluding <c>bit</c>, the string family, and the binary family
    /// are permitted). Real SQL Server echoes the type name and the 1-based
    /// parameter position (probe-confirmed verbatim: <c>"Cannot specify float
    /// data type (parameter 1) as a substitution parameter."</c>). Class 16
    /// State 1.
    /// </summary>
    internal static SimulatedSqlException SubstitutionParameterTypeNotAllowed(string typeName, int paramIndex) =>
        new($"Cannot specify {typeName} data type (parameter {paramIndex}) as a substitution parameter.", 2748, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2732: a <c>RAISERROR</c> call passed a numeric
    /// <c>msg_id</c> outside the valid user-defined range (must be 13000
    /// through 2147483647) or used the reserved value <c>50000</c> as a
    /// literal id (real SQL Server reserves 50000 for the synthesized id of
    /// the inline-message-string form, so passing it literally fails). Real
    /// SQL Server's text echoes the rejected id (probe-confirmed: <c>"Error
    /// number 50000 is invalid. The number must be from 13000 through
    /// 2147483647 and it cannot be 50000."</c>). Class 16 State 1.
    /// </summary>
    internal static SimulatedSqlException RaiserrorMsgIdInvalid(int msgId) =>
        new($"Error number {msgId} is invalid. The number must be from 13000 through 2147483647 and it cannot be 50000.", 2732, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 18054: a <c>RAISERROR</c> call passed a numeric
    /// <c>msg_id</c> in the valid user-defined range (13000-2147483647 excluding
    /// 50000) but <c>sp_addmessage</c> has registered no message under it
    /// (probe-confirmed against SQL Server 2025: <c>"Error 60000, severity 16, state 1 was raised, but
    /// no message with that error number was found in sys.messages. If error
    /// is larger than 50000, make sure the user-defined message is added using
    /// sp_addmessage."</c>). Class 16 State 1.
    /// </summary>
    internal static SimulatedSqlException RaiserrorMsgIdNotFound(int msgId, int severity, byte state, bool setsAtAtError) =>
        new($"Error {msgId}, severity {severity}, state {state} was raised, but no message with that error number was found in sys.messages. If error is larger than 50000, make sure the user-defined message is added using sp_addmessage.", 18054, 16, 1)
        {
            RaisedByRaiserror = true,
            atAtErrorOverride = setsAtAtError ? msgId : null,
        };

    /// <summary>
    /// Mimics SQL Server error 2754: a <c>RAISERROR</c> call specified
    /// severity &gt; 18 from a non-sysadmin connection (real SQL Server gates
    /// the high-severity range behind sysadmin role + <c>WITH LOG</c>). The
    /// simulator has no principal model and matches the probe's non-sysadmin
    /// behavior here — apps targeting real SQL Server from a non-sysadmin
    /// connection see the same wall. Probe-confirmed wording verbatim
    /// (<c>"Error severity levels greater than 18 can only be specified by
    /// members of the sysadmin role, using the WITH LOG option."</c>). Class
    /// 16 State 1.
    /// </summary>
    internal static SimulatedSqlException RaiserrorSeverityRequiresSysadmin() =>
        new("Error severity levels greater than 18 can only be specified by members of the sysadmin role, using the WITH LOG option.", 2754, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2778: a <c>RAISERROR</c> call used the
    /// <c>WITH LOG</c> option from a non-sysadmin connection. Probe-confirmed
    /// wording verbatim (<c>"Only System Administrator can specify WITH LOG
    /// option for RAISERROR command."</c>). Class 16 State 2 — note the
    /// state is 2, not 1 like its severity-gated sibling (Msg 2754).
    /// </summary>
    internal static SimulatedSqlException RaiserrorLogRequiresSysadmin() =>
        new("Only System Administrator can specify WITH LOG option for RAISERROR command.", 2778, 16, 2);

    /// <summary>
    /// Constructs the <see cref="SimulatedSqlException"/> a successful
    /// <c>RAISERROR</c> raises for severities ≥ 11 (catchable by TRY/CATCH).
    /// Always uses error number <c>50000</c> (the inline-message-string form's
    /// synthesized id). Class is the supplied severity; state is the supplied
    /// state. Sev ≤ 10 is the informational path — those don't throw; the
    /// caller writes <c>@@ERROR</c> directly when <c>WITH SETERROR</c> is set
    /// and discards the message otherwise. <c>RaisedByRaiserror</c> marks the
    /// one raising construct <c>SET XACT_ABORT ON</c> leaves alone.
    /// </summary>
    internal static SimulatedSqlException RaiserrorRaised(string message, byte severity, byte state, int number = 50000) =>
        new(message, number, severity, state) { RaisedByRaiserror = true };

    /// <summary>
    /// A <c>RAISERROR … WITH LOG</c> at severity 20 or more, which ends the
    /// session: the raised error, then Msg 2745 naming the session, Msg 596 at
    /// severity 21 and the severity-20 Msg 0 SqlClient reports a severed
    /// command with (probed 2026-09-25 against SQL Server 2025). It rolls the
    /// transaction back and no <c>CATCH</c> intercepts it; the caller marks
    /// the connection so the command closes it once this has been delivered.
    /// </summary>
    internal static SimulatedSqlException RaiserrorEndsSession(string message, byte severity, byte state, int spid, int number = 50000)
    {
        List<SimulatedError> entries =
        [
            .. new SimulatedSqlException(message, number, severity, state).Errors,
            .. new SimulatedSqlException($"Process ID {spid} has raised user error {number}, severity {severity}. SQL Server is terminating this process.", 2745, 16, 2).Errors,
            .. new SimulatedSqlException("Cannot continue the execution because the session is in the kill state.", 596, 21, 1).Errors,
            .. new SimulatedSqlException("A severe error occurred on the current command.  The results, if any, should be discarded.", 0, 20, 0).Errors,
        ];
        return new(string.Join(Environment.NewLine, entries.Select(entry => entry.Message)), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(entries))
        {
            AbortsTransaction = true,
            EndsSession = true,
        };
    }

    /// <summary>
    /// Msg 1018 naming the hint as written — an <c>INDEX</c> hint in the
    /// legacy no-<c>WITH</c> parenthesized form, which real refuses rather than
    /// reading as an argument list; also what a table variable's legacy
    /// <c>(hint)</c> form raises for any recognized hint, since a table
    /// variable takes none, and a <c>CREATE INDEX</c> inside a
    /// <c>CREATE SCHEMA</c> element list (probed 2026-09-26 against SQL Server
    /// 2025). Verbatim, real's inconsistent capitalization of the second
    /// sentence included.
    /// </summary>
    internal static SimulatedSqlException TableHintNeedsWithKeyword(ReadOnlySpan<char> written) =>
        new($"Incorrect syntax near '{written}'. If this is intended as a part of a table hint, A WITH keyword and parenthesis are now required. See SQL Server Books Online for proper syntax.", 1018, 15, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 155 — a word sitting between a join type and
    /// <c>JOIN</c> that isn't one of the four inline join-algorithm hints
    /// (<c>MERGE</c> / <c>HASH</c> / <c>LOOP</c> / <c>REMOTE</c>). Wording,
    /// severity and state probe-confirmed against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException NotARecognizedJoinOption(string word) =>
        new($"'{word}' is not a recognized join option.", 155, 15, 1);
}
