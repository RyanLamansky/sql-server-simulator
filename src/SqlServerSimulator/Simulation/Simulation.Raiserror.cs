using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses and dispatches a <c>RAISERROR</c> statement.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Grammar: <c>RAISERROR ( msg , severity , state [, arg]... ) [WITH option[, option]...]</c>
    /// where each of <c>msg</c> / <c>severity</c> / <c>state</c> / <c>arg</c>
    /// is a literal token, a signed numeric literal, an <c>@variable</c>
    /// reference, or <c>NULL</c>. Arbitrary expressions (e.g. <c>CAST(...)</c>,
    /// function calls, arithmetic) are rejected at parse time — real SQL
    /// Server's grammar is the same restriction (probe-confirmed: <c>CAST</c>
    /// inside a RAISERROR arg position raises Msg 102). Options are <c>LOG</c>,
    /// <c>NOWAIT</c>, and <c>SETERROR</c>, comma-separated.
    /// </para>
    /// <para>
    /// Severity routing (probe-confirmed against SQL Server 2025 (2026-05-12)):
    /// </para>
    /// <list type="bullet">
    /// <item>A NULL variable or negative severity → treated as 0 (informational, no
    /// error path, message discarded — same as PRINT).</item>
    /// <item>Severity 0-10 → informational. Doesn't throw; doesn't enter
    /// <c>TRY/CATCH</c>; doesn't update <c>@@ERROR</c> unless
    /// <c>WITH SETERROR</c> forces it to 50000.</item>
    /// <item>Severity 11-18 → catchable error. Throws
    /// <see cref="SimulatedSqlException"/> with <c>Class = severity</c>,
    /// <c>Number = 50000</c>, <c>State = state</c>.</item>
    /// <item>Severity 19 and up → Msg 2754 unless a sysadmin (or the
    /// unrestricted in-process default) writes <c>WITH LOG</c>; severity 19
    /// then raises as 11-18 does. Severity 20 and up ends the session: the
    /// error arrives with real's Msg 2745 / 596 / 0 companions, uncatchable,
    /// and the connection closes.</item>
    /// </list>
    /// <para>
    /// State: NULL is 0, a negative state reports 1, and anything past 255
    /// wraps modulo 256 — <c>300</c> reports 44 (probed 2026-09-24 against
    /// SQL Server 2025).
    /// </para>
    /// <para>
    /// <c>msg</c> dispatch: a string-typed value (or NULL — rendered as a
    /// single space, matching probe) is the inline-message form, formatted
    /// via <see cref="MessageFormatter"/> with the substitution args. A
    /// numeric value is treated as a registered <c>sys.messages</c> id —
    /// a user message <c>sp_addmessage</c> registered formats its text; an id
    /// that is not registered falls into one of two error paths: <c>&lt; 13000</c> or
    /// <c>= 50000</c> raises Msg 2732 (the "invalid number" path —
    /// 50000 is reserved as the synthesized id for inline-string raises,
    /// so passing it literally is rejected), and any other numeric id raises
    /// Msg 18054 (the "not found in sys.messages" path). Apps using
    /// <c>RAISERROR(N, ...)</c> with N in the valid user-defined range work
    /// on real SQL Server only after <c>sp_addmessage</c> registration
    /// (probe-confirmed wording verbatim).
    /// </para>
    /// <para>
    /// <c>WITH</c> option handling (probe-confirmed): <c>LOG</c> raises Msg
    /// 2778 for a session that isn't a sysadmin or <c>ALTER TRACE</c> holder,
    /// whatever the severity, and otherwise writes the error log
    /// (<see cref="LogRaisedError"/>); <c>NOWAIT</c> is accepted
    /// and ignored (no streaming model);
    /// <c>SETERROR</c> forces <c>@@ERROR</c> to 50000 for sev ≤ 10 (sev ≥ 11
    /// already populates <c>@@ERROR</c> through the standard error path).
    /// </para>
    /// </remarks>
    private static void ParseRaiserrorStatement(BatchContext batch)
    {
        var context = batch.Parser;
        context.MoveNextRequired(); // consume RAISERROR
        if (context.Token is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();

        var msgValue = ParseRaiserrorArgument(batch, RaiserrorArgument.Message);
        ExpectComma(context);
        var severityValue = ParseRaiserrorArgument(batch, RaiserrorArgument.Number);
        ExpectComma(context);
        var stateValue = ParseRaiserrorArgument(batch, RaiserrorArgument.Number);

        var substitutions = new List<SqlValue>();
        while (context.Token is Operator { Character: ',' })
        {
            context.MoveNextRequired();
            substitutions.Add(ParseRaiserrorArgument(batch, RaiserrorArgument.Substitution));
        }
        if (substitutions.Count > 20)
            throw SimulatedSqlException.RaiserrorTooManySubstitutionParameters();
        // A substitution may be an integer (not bit), a string or a binary
        // value, and any other type is Msg 2748 whether a specifier reads it or
        // not — all but decimal, which MessageFormatter refuses only when
        // consumed (probed 2026-09-24 against SQL Server 2025). The position
        // counts the message, severity and state.
        for (var i = 0; i < substitutions.Count; i++)
        {
            var type = substitutions[i].Type;
            if (!((type.Category == SqlTypeCategory.Integer && type is not BitSqlType) || type.Category == SqlTypeCategory.String
                || type is VarbinarySqlType or BinarySqlType or DecimalSqlType))
            {
                throw SimulatedSqlException.SubstitutionParameterTypeNotAllowed(type.SqlServerName, i + 4);
            }
        }

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();

        var withLog = false;
        var withNowait = false;
        var withSetError = false;
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            context.MoveNextRequired();
            while (true)
            {
                switch (context.Token)
                {
                    case UnquotedString { ContextualKeyword: ContextualKeyword.Log }:
                        withLog = true;
                        break;
                    case UnquotedString { ContextualKeyword: ContextualKeyword.NoWait }:
                        withNowait = true;
                        break;
                    case UnquotedString { ContextualKeyword: ContextualKeyword.SetError }:
                        withSetError = true;
                        break;
                    case UnquotedString option:
                        throw UnlessANameFollows(context, SimulatedSqlException.WithOptionNotRecognized(option.Value));
                    default:
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                }
                context.MoveNextOptional();
                if (context.Token is not Operator { Character: ',' })
                    break;
                context.MoveNextRequired();
            }
        }
        if (batch.IsSkipping)
            return;

        // WITH LOG without sysadmin or ALTER TRACE: probe-confirmed Msg 2778
        // (whose wording names only the System Administrator), fired even
        // before severity validation (probe shows it from sev=10). The
        // in-process default's dbo passes, as it does every server-scope gate.
        var security = batch.Connection.Security;
        var isSysadmin = security.EffectiveIsDbo || batch.Connection.Simulation.IsLoginSysadmin(security.Effective.LoginName);
        if (withLog && !isSysadmin && !batch.Connection.Simulation.SessionHoldsServerPermission(batch.Connection, Permission.AlterTrace))
            throw SimulatedSqlException.RaiserrorLogRequiresSysadmin();

        // A numeric message id names a registered message; the inline form is
        // id 50000. A negative severity takes the registered message's own, so
        // that lookup comes first for it (probed 2026-09-30 against SQL Server
        // 2025); a NULL one is 0 and any other severity is the caller's.
        var rawSeverity = CoerceToInt32OrNull(severityValue);
        var messageNumber = 50000;
        var isInlineForm = msgValue.Type.Category == SqlTypeCategory.String;
        var registered = !isInlineForm && rawSeverity is < 0
            ? LookUpRegisteredMessage(batch, msgValue, rawSeverity.Value, NormalizeRaiserrorState(stateValue), withSetError)
            : null;

        // Severity: NULL → 0 (informational, no error).
        var severity = registered is not null ? registered.Severity : rawSeverity is { } sev && sev >= 0 ? sev : 0;
        if (severity > 18 && rawSeverity is >= 0)
        {
            if (!withLog)
                throw SimulatedSqlException.RaiserrorSeverityRequiresSysadmin();
        }

        var state = NormalizeRaiserrorState(stateValue);

        // Resolve the message: string-typed values are inline format strings;
        // numeric values are msg_id lookups against the registry.
        string formatted;
        try
        {
            formatted = MessageText();
        }
        catch (SimulatedSqlException unmade) when (rawSeverity is null or (>= 0 and < 11) && batch.Connection.OpenTryFrames > 0)
        {
            // Below the severities a TRY catches, a message that can't be made
            // is lost inside one, though the refusal is of severity 16: nothing
            // is sent and the batch goes on, @@ERROR telling of it in a
            // procedure the TRY called alone, whose status does too (probed
            // 2026-12-29 against SQL Server 2025).
            batch.Connection.LastErrorNumber = batch.TryFrameDepth > 0 ? 0 : unmade.AtAtErrorNumber;
            batch.CurrentStatement.SuppressErrorReset = true;
            if (batch.TryFrameDepth == 0 && batch.ProcFrame is { } frame)
            {
                frame.LostError = unmade.AtAtErrorNumber;
                frame.MaxErrorSeverity = Math.Max(frame.MaxErrorSeverity, unmade.Class);
            }
            return;
        }

        // WITH LOG, or a registered message sp_addmessage marked @with_log
        // whoever raises it, writes the error log at any severity (probed
        // 2026-10-16 against SQL Server 2025).
        if (withLog || registered?.UsEnglish.IsEventLogged == true)
            LogRaisedError(batch, messageNumber, severity, state, formatted);

        // Severity 20 and up ends the session.
        if (severity >= 20)
        {
            batch.Connection.SessionEnding = true;
            throw SimulatedSqlException.RaiserrorEndsSession(formatted, (byte)Math.Min(severity, 25), state, batch.Connection.Spid, messageNumber);
        }

        if (severity >= 11)
        {
            // Catchable error. The TRY/CATCH dispatch wrapper handles the
            // Class / State / Number capture from this exception.
            throw SimulatedSqlException.RaiserrorRaised(formatted, (byte)severity, state, messageNumber);
        }

        // Informational severity (0-10): no throw. The message routes through
        // the connection's InfoMessage event (severity / state / number 50000
        // captured on the SimulatedError); coalesces with any PRINTs in the
        // same batch. WITH SETERROR forces @@ERROR to 50000 for the next
        // statement to observe.
        var message = batch.InfoMessage(@class: (byte)severity, state: state, number: messageNumber, message: formatted);
        message.SendsNow = withNowait;
        batch.Connection.PendingMessages.Enqueue(message);
        if (withSetError)
        {
            batch.Connection.LastErrorNumber = messageNumber;
            batch.CurrentStatement.SuppressErrorReset = true;
        }

        string MessageText()
        {
            string formatString;
            if (isInlineForm)
            {
                // A NULL message renders as a single space (probe).
                formatString = msgValue.IsNull ? " " : msgValue.AsString;
                // Empty string also renders as a single space (probe-confirmed).
                if (formatString.Length == 0)
                    formatString = " ";
            }
            else
            {
                registered ??= LookUpRegisteredMessage(batch, msgValue, severity, state, withSetError || severity >= 11);
                messageNumber = registered.MessageId;
                formatString = string.Empty;
            }

            try
            {
                return CapRaisedMessage(registered is null ? MessageFormatter.Format(formatString, substitutions) : registered.Format(substitutions));
            }
            catch (SimulatedSqlException unfit) when (withSetError || severity >= 11)
            {
                throw unfit.LeavingAtAtError(messageNumber);
            }
        }
    }

    /// <summary>Leaves a module's caller <c>@@ERROR</c> at 0 where its last statement left <see cref="Parser.ProcFrame.LostError"/>.</summary>
    private static void ForgetLostError(SimulatedDbConnection connection, ProcFrame frame)
    {
        if (frame.LostError is { } lost && connection.LastErrorNumber == lost)
            connection.LastErrorNumber = 0;
    }

    /// <summary>
    /// Parses one RAISERROR argument value at the current cursor. Accepted
    /// forms (matching real SQL Server's grammar, probe-confirmed via
    /// Msg 102 on <c>CAST</c> in arg position): a string / numeric
    /// <see cref="Literal"/>, a signed <see cref="Numeric"/> literal, an
    /// <c>@variable</c> reference (read as its current value), or — as a
    /// substitution — an <c>@@</c> variable or the <c>NULL</c> keyword. Leaves the cursor on the first
    /// un-consumed token (the trailing <c>,</c> or <c>)</c>).
    /// </summary>
    /// <remarks>
    /// The message, severity and state take no <c>NULL</c> keyword (Msg 156)
    /// and a numeric literal there must be an <c>int</c> (Msg 1080, the
    /// value echoed unsigned); the severity and state take no string literal
    /// (Msg 102). A substitution literal past <c>int</c> or with a fraction
    /// arrives as <c>bigint</c>, truncated, so <c>%I64d</c> prints 5.5 as 5 and
    /// <c>%d</c> refuses 5.0, while a negated one inside <c>int</c>'s range is
    /// an <c>int</c> (all probed 2026-10-02 against SQL Server 2025).
    /// </remarks>
    private static SqlValue ParseRaiserrorArgument(BatchContext batch, RaiserrorArgument position)
    {
        var context = batch.Parser;
        var negate = false;
        switch (context.Token)
        {
            case Operator { Character: '-' }:
                negate = true;
                context.MoveNextRequired();
                break;
            case Operator { Character: '+' }:
                context.MoveNextRequired();
                break;
        }

        SqlValue value;
        switch (context.Token)
        {
            case Literal lit:
                if (negate || position == RaiserrorArgument.Number)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                value = position == RaiserrorArgument.Message && lit.Text is { } text ? SqlValue.FromNVarchar(text) : lit.Value;
                break;
            case Numeric num:
                if (position != RaiserrorArgument.Substitution && num.Value.Type is DecimalSqlType or BigIntSqlType)
                    throw SimulatedSqlException.IntegerValueOutOfRange(num.Value.Type is DecimalSqlType ? num.Value.AsDecimal38.ToString() : num.Value.AsInt64.ToString(System.Globalization.CultureInfo.InvariantCulture));
                value = num.Value.Type is DecimalSqlType ? num.Value.CoerceTo(SqlType.BigInt) : num.Value;
                if (negate)
                    value = NegateNumeric(value);
                break;
            case ReservedKeyword { Keyword: Keyword.Null } keyword:
                if (negate)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                if (position != RaiserrorArgument.Substitution)
                    throw SimulatedSqlException.SyntaxErrorNearKeyword(keyword);
                value = SqlValue.Null(SqlType.NVarchar);
                break;
            case AtPrefixedString varRef:
                if (negate) throw SimulatedSqlException.SyntaxErrorNear(context);
                value = batch.GetVariableSlot(varRef.Value).Value;
                break;
            // A substitution alone may be an @@ variable, by itself (probed
            // 2026-12-27 against SQL Server 2025).
            case DoubleAtPrefixedString when position == RaiserrorArgument.Substitution && !negate:
                return Expression.ReadSystemVariable(batch);
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.MoveNextOptional();
        return value;
    }

    /// <summary>Which of <c>RAISERROR</c>'s argument slots a value fills.</summary>
    private enum RaiserrorArgument
    {
        Message,
        Number,
        Substitution,
    }

    /// <summary>
    /// A message — <c>RAISERROR</c>'s at any severity, <c>THROW</c>'s, an
    /// error's own — past 2,047 characters is cut to its first 2,044 and <c>...</c>, whatever
    /// a substitution's width asked for (probed 2026-10-02 against SQL Server
    /// 2025: <c>ERROR_MESSAGE()</c> then reads 2,047 characters).
    /// </summary>
    internal static string CapRaisedMessage(string message) =>
        message.Length <= 2047 ? message : string.Concat(message.AsSpan(0, 2044), "...");

    private static byte NormalizeRaiserrorState(SqlValue stateValue) => CoerceToInt32OrNull(stateValue) switch
    {
        null => 0,
        < 0 => 1,
        var st => (byte)(st & 0xFF),
    };

    /// <summary>
    /// The registered message a numeric <c>RAISERROR</c> id names, in the
    /// session's language: Msg 2732 for an id below 13000 or 50000, Msg 18054
    /// for one <c>sys.messages</c> doesn't carry, after which <c>@@ERROR</c>
    /// reads the id when <paramref name="setsAtAtError"/>.
    /// </summary>
    private static RegisteredMessage LookUpRegisteredMessage(BatchContext batch, SqlValue msgValue, int severity, byte state, bool setsAtAtError)
    {
        var messageId = CoerceToInt32OrNull(msgValue) ?? 0;
        if (messageId is 50000 or < 13000)
            throw SimulatedSqlException.RaiserrorMsgIdInvalid(messageId);
        return RegisteredMessage.Find(batch.Connection.Simulation, messageId, batch.Connection.Language.MsgLangId)
            ?? throw SimulatedSqlException.RaiserrorMsgIdNotFound(messageId, severity, state, setsAtAtError);
    }

    private static SqlValue NegateNumeric(SqlValue v) =>
        v.IsNull ? v
        : v.Type == SqlType.Int32 ? SqlValue.FromInt32(-v.AsInt32)
        : v.Type == SqlType.BigInt ? (v.AsInt64 == -(long)int.MinValue ? SqlValue.FromInt32(int.MinValue) : SqlValue.FromInt64(-v.AsInt64))
        : v.Type == SqlType.SmallInt ? SqlValue.FromInt16((short)-v.AsInt32)
        : v;

    /// <summary>
    /// Coerces a RAISERROR control argument (severity / state / numeric msg_id)
    /// to an int. Accepts the int family (tinyint/smallint/int) and bigint;
    /// other types fall back to NULL so the caller can apply the standard
    /// "NULL → 0" rule (probe-confirmed: NULL severity / state silently
    /// behaves as 0, not an error).
    /// </summary>
    private static int? CoerceToInt32OrNull(SqlValue value) =>
        value.IsNull ? null
        : value.Type == SqlType.Int32 ? value.AsInt32
        : value.Type == SqlType.SmallInt ? value.AsInt16
        : value.Type == SqlType.TinyInt ? value.AsByte
        : value.Type == SqlType.BigInt ? (int)value.AsInt64
        : null;

    private static void ExpectComma(ParserContext context)
    {
        if (context.Token is not Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
    }
}
