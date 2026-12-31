using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// <c>STRING_SPLIT(input, separator [, enable_ordinal])</c> rowset-returning
/// function support. Implemented as a <see cref="Selection"/> factory in the
/// same shape as <c>OPENJSON</c> so the rest of the FROM-source machinery
/// (alias / qualifier / lateral re-execution per outer row, JOIN / APPLY
/// composition) reuses the existing derived-table codepath.
/// </summary>
/// <remarks>
/// Probe-confirmed schema (SQL Server 2025):
/// <list type="bullet">
/// <item><description>2-arg form: <c>(value <i>input_string_type</i>)</c>.</description></item>
/// <item><description>3-arg form with <c>enable_ordinal = 1</c>: <c>(value <i>input_string_type</i>, ordinal bigint)</c>.</description></item>
/// <item><description>3-arg form with <c>enable_ordinal IN (0, NULL)</c>: schema collapses to the 2-arg form.</description></item>
/// <item><description>The third argument must be a parse-time constant on real SQL Server (the schema is shape-fixed at compile time); the simulator enforces this by walking the third arg for any variable reference (<strong>Msg 8748</strong> — covers <c>@v</c> and its <c>CAST</c> / paren / arithmetic wrappers) and evaluating it against an empty resolver to catch column references.</description></item>
/// </list>
/// Runtime errors:
/// <list type="bullet">
/// <item><description>NULL / empty / multi-character separator → <strong>Msg 214</strong>.</description></item>
/// <item><description>Non-int third-arg type → <strong>Msg 8116</strong>.</description></item>
/// <item><description>Third-arg value outside {0, 1, NULL} → <strong>Msg 4199</strong>.</description></item>
/// </list>
/// </remarks>
internal sealed partial class Selection
{
    /// <summary>
    /// Builds a <see cref="Selection"/> for <c>STRING_SPLIT(...)</c>. Captures
    /// the type-of-input decision at parse time so the projected schema is
    /// stable for downstream column resolution.
    /// </summary>
    private static Selection FromStringSplit(Expression input, Expression separator, bool emitOrdinal, SqlType valueColumnType, bool nullable)
    {
        SqlType[] schema = emitOrdinal ? [valueColumnType, SqlType.BigInt] : [valueColumnType];
        string[] columnNames = emitOrdinal ? ["value", "ordinal"] : ["value"];

        // The value is as nullable as the string split, the ordinal never
        // (probed 2026-12-28 against SQL Server 2025).
        return new Selection(schema, columnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            (batch, outerResolver) => EnumerateStringSplitRows(input, separator, schema, emitOrdinal, valueColumnType, batch, outerResolver))
        {
            ColumnNullability = emitOrdinal ? [nullable, false] : [nullable],
        };
    }

    private static IEnumerable<byte[]> EnumerateStringSplitRows(
        Expression input,
        Expression separator,
        SqlType[] schema,
        bool emitOrdinal,
        SqlType valueColumnType,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var resolver = outerResolver ?? (n => throw SimulatedSqlException.InvalidColumnName(n));
        var runtime = new RuntimeContext(resolver, batch);

        // Separator argument: validated before checking the input — NULL /
        // empty / multi-char separator surfaces Msg 214 regardless of whether
        // the input is NULL. Real SQL Server has the same ordering (probe:
        // NULL sep raises 214 even when the string is also NULL).
        var sepValue = separator.Run(runtime);
        if (sepValue.IsNull
            || !SqlType.IsStringCategory(sepValue.Type)
            || sepValue.AsString.Length is not (1 or 2))
        {
            throw SimulatedSqlException.StringSplitSeparatorMustBeSingleChar();
        }
        var separatorString = sepValue.AsString;

        var inputValue = input.Run(runtime);
        var collation = StringScalars.CollationFor(batch, inputValue.Type, sepValue.Type);

        // A surrogate pair is one character under an _SC collation, which the
        // input's collation can settle as well as the separator's own
        // (probed 2026-09-25 against SQL Server 2025); anywhere else it is two.
        if (separatorString.Length == 2
            && !(char.IsSurrogatePair(separatorString[0], separatorString[1]) && collation.IsSupplementaryCharacterAware))
        {
            throw SimulatedSqlException.StringSplitSeparatorMustBeSingleChar();
        }
        if (inputValue.IsNull)
            yield break;
        var inputString = inputValue.AsString;

        // Empty-input behavior: probe shows STRING_SPLIT('', ',') returns one
        // row with an empty value, AND when enable_ordinal=1 the row's
        // ordinal is 1 — the loop below emits the tail segment unconditionally,
        // so that falls out.
        //
        // The separator is matched under the collation the input and separator
        // resolve to, so an accent-insensitive split on N'e' also splits at an
        // é and a width-insensitive split on N' ' also splits at an ideographic
        // space. What the split then *consumes* is one separator character, not
        // however much of the input the match ate: splitting N'assb' on ß on
        // real yields `a` and `sb`, where REPLACE of the same pair eats both
        // units (probe-confirmed against SQL Server 2025).
        var ordinal = 1L;
        var start = 0;
        while (true)
        {
            var found = collation.IndexOf(inputString, separatorString, start, out _);
            var end = found < 0 ? inputString.Length : found;
            var segment = inputString[start..end];
            SqlValue[] values = emitOrdinal
                ? [SqlValue.FromString(valueColumnType, segment), SqlValue.FromInt64(ordinal)]
                : [SqlValue.FromString(valueColumnType, segment)];
            yield return RowEncoder.EncodeRow(schema, values);
            if (found < 0)
                yield break;
            ordinal++;
            start = found + separatorString.Length;
        }
    }

    /// <summary>
    /// Parses a <c>STRING_SPLIT(string, separator [, enable_ordinal])</c>
    /// source from <paramref name="context"/>. Enters with
    /// <see cref="ParserContext.Token"/> on the <c>STRING_SPLIT</c> name; on
    /// return the cursor sits on the first token past the closing <c>)</c>.
    /// </summary>
    public static Selection ParseStringSplit(ParserContext context, Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
        var input = Expression.Parse(context);

        if (context.Token is not Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        var separator = Expression.Parse(context);

        var emitOrdinal = false;
        if (context.Token is Operator { Character: ',' })
        {
            context.MoveNextRequired();
            var enableOrdinalExpr = Expression.Parse(context);

            // SQL Server requires the third arg to be a parse-time constant
            // (the schema is fixed at compile time) and raises Msg 8748 for
            // any variable-bearing shape — probe-confirmed 2026-07-10 that
            // `@v`, `CAST(@v AS int)`, `@v + 0`, and `(@v)` all reject, while
            // the constant forms `CAST(1 AS int)`, `(1)`, and `1 + 0` are
            // accepted. The gate walks the parse tree for any
            // VariableReference (the empty-resolver Run trick below can't see
            // one — VariableReference reads its declared slot directly, not
            // the column resolver), then evaluates with an empty resolver to
            // catch column references.
            if (enableOrdinalExpr.ContainsVariableReference)
                throw SimulatedSqlException.StringSplitEnableOrdinalMustBeConstant();
            SqlValue enableOrdinalValue;
            try
            {
                var dummyRuntime = new RuntimeContext(
                    n => throw new InvalidOperationException("Not parse-time constant."),
                    context.Batch);
                enableOrdinalValue = enableOrdinalExpr.Run(dummyRuntime);
            }
            catch (InvalidOperationException)
            {
                throw SimulatedSqlException.StringSplitEnableOrdinalMustBeConstant();
            }

            if (enableOrdinalValue.IsNull)
            {
                emitOrdinal = false;
            }
            else if (enableOrdinalValue.Type.Category != SqlTypeCategory.Integer || enableOrdinalValue.Type == SqlType.Bit)
            {
                throw SimulatedSqlException.InvalidArgumentDataType(enableOrdinalValue.Type.SqlServerName, argumentIndex: 3, "string_split");
            }
            else
            {
                var asLong = enableOrdinalValue.CoerceTo(SqlType.BigInt).AsInt64;
                emitOrdinal = asLong switch
                {
                    0 => false,
                    1 => true,
                    _ => throw SimulatedSqlException.StringSplitInvalidEnableOrdinal(asLong),
                };
            }
        }

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();

        // Project the value column in the input's string family at its width —
        // the national one where the separator is of it (probed 2026-12-31) —
        // a fixed-width input as the variable form (a char(5) input splits into
        // varchar(5) values, unpadded) and a bare NULL as varchar(1). Anything
        // but a non-LOB string is Msg 8116 while compiling — a number, a date,
        // a binary, text and ntext alike (probed 2026-10-01 against SQL Server
        // 2025).
        var typeResolver = outerTypeResolver ?? (_ => SqlType.NVarchar);
        var inputType = input.GetSqlType(context.Batch, typeResolver);
        var valueColumnType = inputType switch
        {
            _ when Expression.IsUntypedNullLiteral(input) => VarcharSqlType.Get(1, context.Batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault),
            CharSqlType fixedChar => VarcharSqlType.Get(fixedChar.length, fixedChar.Collation, fixedChar.Coercibility),
            NCharSqlType fixedNChar => NVarcharSqlType.Get(fixedNChar.length, fixedNChar.Collation, fixedNChar.Coercibility),
            VarcharSqlType or NVarcharSqlType or SystemNameSqlType => inputType,
            _ => throw SimulatedSqlException.InvalidArgumentDataType(SqlType.OperandName(inputType, input), 1, "string_split"),
        };
        if (valueColumnType is VarcharSqlType { length: var width } ansi && SqlType.IsNationalStringCategory(separator.GetSqlType(context.Batch, typeResolver)))
            valueColumnType = NVarcharSqlType.Get(Math.Min(width, (short)4000), ansi.Collation, ansi.Coercibility);
        var (collation, coercibility) = GeneratedTextCollation(valueColumnType, context.CurrentDatabase);
        valueColumnType = valueColumnType.WithCollation(collation, coercibility);
        return OverArguments(context, FromStringSplit(input, separator, emitOrdinal, valueColumnType, ArgumentIsNullable(context, input, typeResolver)), input, separator);
    }
}
