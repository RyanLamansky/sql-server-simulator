using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>FORMATMESSAGE(msg_number_or_string, [param, ...])</c>: renders a
/// printf-style format string against substitution arguments. The
/// <c>msg_id</c> overload (first argument numeric) formats the
/// registered user message (<c>sp_addmessage</c>) for that id, and for an
/// unregistered id returns real's terse text
/// <c>Error: {id}, Severity: {severity}, State: 1. (Params:)…</c>
/// (probed 2026-09-30 against SQL Server 2025). Result type is
/// <c>nvarchar</c>, cut to 2,047 characters as <c>RAISERROR</c>'s is.
/// </summary>
/// <remarks>
/// <para>
/// The format is <see cref="MessageFormatter"/>'s, as <c>RAISERROR</c>'s is,
/// but what that refuses — a specifier it doesn't know, an argument of another
/// type than its specifier's — and an empty format string make the whole result
/// SQL Server's terse text for a message it couldn't format, its trailing CRLF
/// included, rather than an error. An argument of a type no specifier takes is
/// Msg 2748 as the batch compiles, whether or not one reads it (probed
/// 2026-07-10 and 2027-01-01 against SQL Server 2025).
/// </para>
/// <para>
/// Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/formatmessage-transact-sql
/// </para>
/// </remarks>
internal sealed class FormatMessage : Expression
{
    /// <summary>
    /// SQL Server's terse in-server formatting-error diagnostic, returned as
    /// the whole result whenever formatting fails without a hard type error.
    /// Byte-exact capture from SQL Server 2025 (2026-07-10), trailing CRLF
    /// included.
    /// </summary>
    private static string TerseFormattingError(int messageId, int severity) =>
        $"Error: {messageId}, Severity: {severity}, State: 1. (Params:). The error is printed in terse mode because there was error during formatting. Tracing, ETW, notifications etc are skipped.\r\n";

    private readonly Expression formatArg;
    private readonly Expression[] substitutionArgs;

    public FormatMessage(ParserContext context)
    {
        this.formatArg = Parse(context);
        List<Expression> args = [];
        while (context.Token is Tokens.Operator { Character: ',' })
        {
            context.MoveNextRequired();
            args.Add(Parse(context));
        }
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.substitutionArgs = [.. args];
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var formatValue = this.formatArg.Run(runtime);
        var arguments = new List<SqlValue>(this.substitutionArgs.Length);
        foreach (var argument in this.substitutionArgs)
        {
            // Each argument but a national one goes over as nvarchar(4000).
            var value = argument.Run(runtime);
            if (!value.IsNull && value.Type is VarcharSqlType or CharSqlType && value.AsString.Length > 4000)
                throw SimulatedSqlException.StringOrBinaryWouldBeTruncatedLegacy(state: value.AsString.Length > 8000 ? (byte)10 : (byte)4);
            arguments.Add(MessageFormatter.AsSubstitution(value));
        }
        if (formatValue.IsNull)
            return SqlValue.Null(ErrorFunctionCtor.MessageType);

        // A number names a message sp_addmessage registered; a system
        // message's, which isn't carried, is NULL as an unknown one's is.
        string? message;
        if (formatValue.Type.Category == SqlTypeCategory.Integer)
        {
            var batch = runtime.Batch;
            if ((formatValue.Type == SqlType.BigInt && formatValue.AsInt64 is < int.MinValue or > int.MaxValue)
                || RegisteredMessage.Find(batch.Connection.Simulation, formatValue.CoerceTo(SqlType.Int32).AsInt32, batch.Connection.Language.MsgLangId) is not { } registered)
            {
                return SqlValue.Null(ErrorFunctionCtor.MessageType);
            }
            message = Rendered(registered.Text.Length == 0, () => registered.Format(arguments)) ?? TerseFormattingError(registered.MessageId, registered.Severity);
        }
        else
        {
            var format = formatValue.CoerceTo(SqlType.NVarchar).AsString;
            message = Rendered(format.Length == 0, () => MessageFormatter.Format(format, arguments)) ?? TerseFormattingError(50000, -1);
        }
        return SqlValue.FromNVarchar(ErrorFunctionCtor.MessageType, Simulation.CapRaisedMessage(message));

        static string? Rendered(bool isEmpty, Func<string> render)
        {
            try
            {
                return isEmpty ? null : render();
            }
            catch (SimulatedSqlException refused) when (refused.Number is 2786 or 2787)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// The first argument is a message number or a format string: an
    /// integer or a string, not a bit, a decimal, a date or a binary (Msg
    /// 8116, probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var formatType = this.formatArg.GetSqlType(batch, resolveColumnType);
        if (!IsUntypedNullLiteral(this.formatArg)
            && !SqlType.IsStringCategory(formatType)
            && (formatType.Category != SqlTypeCategory.Integer || formatType is BitSqlType))
        {
            throw SimulatedSqlException.InvalidArgumentDataType(SqlType.OperandName(formatType, this.formatArg), 1, "formatmessage");
        }
        List<SimulatedSqlException>? refused = null;
        for (var i = 0; i < this.substitutionArgs.Length; i++)
        {
            var argument = this.substitutionArgs[i];
            if (!IsUntypedNullLiteral(argument) && argument.GetSqlType(batch, resolveColumnType) is var type && !MessageFormatter.TakesType(type, argument.ResultReportsNumeric || Reference.MayReadNumeric(argument)))
                (refused ??= []).Add(SimulatedSqlException.SubstitutionParameterTypeNotAllowed(type.SqlServerName, i + 1));
        }
        if (refused is not null)
            throw SimulatedSqlException.Aggregate(refused);
        return ErrorFunctionCtor.MessageType;
    }

    internal override string DebugDisplay() => $"FORMATMESSAGE({this.formatArg.DebugDisplay()}, ...)";

    internal override void Describe(NodeShape shape) => shape.Child(this.formatArg).Children(this.substitutionArgs);
}
