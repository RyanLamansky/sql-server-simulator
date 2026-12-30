using System.Collections.Frozen;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// Whether a computed column's expression is <em>precise</em> — real's second
/// precondition (after determinism) for keying an index or statistics on a
/// non-persisted computed column, refused with Msg 2799 otherwise.
/// </summary>
/// <remarks>
/// <para>
/// The rule is "no <c>float</c> or <c>real</c> anywhere in the expression",
/// which reaches further than the column's own resolved type: real calls
/// <c>CAST(f AS int)</c>, <c>CAST(SQRT(i) AS int)</c> and
/// <c>CONVERT(int, CONVERT(float, i))</c> all imprecise even though each lands
/// on <c>int</c> (probe-confirmed against SQL Server 2025).
/// So the walk looks for an approximate type in five places: the column's own
/// type (unless a string made it so), a referenced column's type, an explicit <c>float</c> / <c>real</c>
/// conversion target, a built-in whose result is <c>float</c> whatever its
/// arguments, and a scientific-notation literal — the last three being what
/// <c>CAST(SQRT(i) AS int)</c> and <c>i + CAST(1.5e0 AS int)</c> turn on, since
/// neither leaves anything approximate in the column's own type.
/// </para>
/// <para>
/// Token-level like <see cref="ModuleDeterminism"/>'s own walk, and for the
/// same reason: the parsed expression tree exposes no generic child visitor, so
/// the definition text is what every whole-expression question is asked of.
/// </para>
/// </remarks>
internal static class ComputedColumnPrecision
{
    /// <summary>
    /// Built-ins that compute in <c>float</c>, so a call to one makes its
    /// expression imprecise even under a narrowing conversion: every
    /// expression class whose <c>GetSqlType</c> is unconditionally
    /// <see cref="SqlType.Float"/>, and <c>POWER</c>, <c>DEGREES</c> and
    /// <c>RADIANS</c>, which return their argument's type but compute alike
    /// (probed 2026-12-30 against SQL Server 2025: <c>POWER(i, 2)</c> can't be
    /// indexed). <see cref="FollowArgument"/> holds those that don't.
    /// </summary>
    private static readonly FrozenSet<string> ApproximateResultBuiltIns = new[]
    {
        "ACOS",
        "ASIN",
        "ATAN",
        "ATN2",
        "COS",
        "COT",
        "DEGREES",
        "EXP",
        "LOG",
        "LOG10",
        "PI",
        "POWER",
        "RADIANS",
        "RAND",
        "SIN",
        "SQRT",
        "SQUARE",
        "STR",
        "TAN",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Built-ins that read a string as <c>float</c> yet leave the expression
    /// precise, their own result included (probed 2026-12-30 against SQL Server
    /// 2025: <c>ABS(s)</c> and <c>ABS(s) + 1</c> can be indexed).
    /// </summary>
    private static readonly FrozenSet<string> FollowArgument = new[] { "ABS", "CEILING", "FLOOR", "ROUND", "SIGN" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether <paramref name="definition"/> — the computed column's parenthesized
    /// source text, resolving to <paramref name="resolvedType"/> over
    /// <paramref name="scopeColumns"/> — is free of <c>float</c> / <c>real</c>.
    /// A definition the tokenizer can't get through answers imprecise, the
    /// refusing direction.
    /// </summary>
    internal static bool IsPrecise(HeapColumn[] scopeColumns, SqlType resolvedType, string definition)
    {
        List<Token> tokens;
        try
        {
            tokens = [];
            var index = 0;
            while (Tokenizer.NextToken(definition, ref index, Collation.Baseline) is { } token)
            {
                if (token is not (Whitespace or Comment))
                    tokens.Add(token);
            }
        }
        catch (Exception e) when (e is SimulatedSqlException or NotSupportedException)
        {
            return false;
        }

        var approximateBuiltIns = ApproximateResultBuiltIns.GetAlternateLookup<ReadOnlySpan<char>>();
        if (IsApproximate(resolvedType) && !tokens.Exists(static token => token is UnquotedString { Value: var word } && FollowArgument.Contains(word)))
            return false;
        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            // A scientific-notation literal is a float in its own right.
            if (token is Numeric numeric && IsApproximate(numeric.Value.Type))
                return false;
            if (token is not Name name)
                continue;

            // An explicit conversion target or a float-returning call, matched
            // on the *undelimited* spelling, or delimited in a conversion's
            // type position as a stored definition writes it
            // (`CONVERT([float],…)`): a column delimited `[float]` elsewhere
            // reaches the column walk below instead, where its declared type
            // answers.
            var isApproximateType = name.Span.Equals("float", StringComparison.OrdinalIgnoreCase)
                || name.Span.Equals("real", StringComparison.OrdinalIgnoreCase);
            if ((token is UnquotedString && (isApproximateType || approximateBuiltIns.Contains(name.Span)))
                || (isApproximateType && IsConversionTarget(tokens, i)))
            {
                return false;
            }

            foreach (var column in scopeColumns)
            {
                if (Collation.Baseline.Equals(column.Name, name.Value) && IsApproximate(column.Type))
                    return false;
            }
        }

        return true;
    }

    // The type of `CONVERT(T, …)` / `TRY_CONVERT(T, …)`, or the one after a
    // CAST's AS.
    private static bool IsConversionTarget(List<Token> tokens, int index) =>
        (index >= 1 && tokens[index - 1] is ReservedKeyword { Keyword: Keyword.As })
        || (index >= 2 && tokens[index - 1] is Operator { Character: '(' }
            && (tokens[index - 2].Source.Equals("CONVERT", StringComparison.OrdinalIgnoreCase)
                || tokens[index - 2].Source.Equals("TRY_CONVERT", StringComparison.OrdinalIgnoreCase)));

    private static bool IsApproximate(SqlType type) => type == SqlType.Float || type == SqlType.Real;
}
