using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>ISNUMERIC(expression)</c>: an <c>int</c>, <c>1</c> for a value of a
/// numeric type and for text that reads as a number, <c>0</c> otherwise and
/// for NULL. What text does is <see cref="LooksNumeric"/>.
/// </summary>
/// <remarks>Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/isnumeric-transact-sql</remarks>
internal sealed class IsNumeric(ParserContext context) : Expression
{
    private readonly Expression operand = Parse(context);

    public override SqlValue Run(RuntimeContext runtime)
    {
        var v = this.operand.Run(runtime);
        return v.IsNull ? SqlValue.FromInt32(0)
            : v.Type.Category is SqlTypeCategory.Integer or SqlTypeCategory.Decimal
                or SqlTypeCategory.Approximate or SqlTypeCategory.Money
                ? SqlValue.FromInt32(1)
            : !SqlType.IsStringCategory(v.Type) || v.OutgrowsScalar(SqlType.Float) ? SqlValue.FromInt32(0)
            : SqlValue.FromInt32(LooksNumeric(SqlType.IsNationalStringCategory(v.Type) ? Tokenizer.InCodePage(v.AsString, v.Type.Collation ?? runtime.Batch.CurrentDatabase.Collation) : v.AsString) ? 1 : 0);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        RequireCheckableArgument(this.operand, this.operand.GetSqlType(batch, resolveColumnType), "isnumeric");
        return SqlType.Int32;
    }

    /// <summary>
    /// <c>ISNUMERIC</c> and <c>ISDATE</c> answer 0 for most types they can't
    /// read, but refuse the legacy LOBs, <c>xml</c>, <c>sql_variant</c> and
    /// the post-2008 date and time types outright — Msg 8116 while compiling
    /// (probed 2026-09-25 against SQL Server 2025; <c>datetime</c> and
    /// <c>smalldatetime</c> are accepted).
    /// </summary>
    internal static void RequireCheckableArgument(Expression operand, SqlType type, string functionName)
    {
        if ((type is TextSqlType or NTextSqlType or ImageSqlType or XmlSqlType or SqlVariantSqlType or DateTime2SqlType or TimeSqlType or DateTimeOffsetSqlType || type == SqlType.Date)
            && !IsUntypedNullLiteral(operand))
        {
            throw SimulatedSqlException.InvalidArgumentDataType(type.SqlServerName, 1, functionName);
        }
    }

    /// <summary>
    /// Whether <paramref name="text"/>, in its code page's characters
    /// (<c>N'２'</c> is numeric where that has <c>2</c> for it), reads as a
    /// number. One written plainly — a sign, digits with a point, an exponent,
    /// white space around — does if it converts to <c>float</c>, so
    /// <c>'1e5'</c> does and <c>'1e400'</c> or one with a tab after it doesn't;
    /// anything else does if it converts to <c>money</c>, so <c>'$'</c>,
    /// <c>','</c>, <c>'- 5'</c> and a tab alone do, but <c>'1.2.3'</c> doesn't,
    /// nor spaces alone (69,000 strings of up to four characters and every
    /// character alone, before and after a digit, probed 2026-12-31 against SQL
    /// Server 2025).
    /// </summary>
    private static bool LooksNumeric(string text) =>
        ReadsAsPlainNumber(text, out var converts) ? converts
            : !text.AsSpan().Trim(' ').IsEmpty
                && SqlValue.TryReadMoney(text, out var amount)
                && amount is >= -922337203685477.5808m and <= 922337203685477.5807m;

    /// <summary>
    /// Whether <paramref name="text"/> is a plain number, <paramref name="converts"/>
    /// telling whether <c>float</c> takes it. A NUL ends the text.
    /// </summary>
    private static bool ReadsAsPlainNumber(string text, out bool converts)
    {
        converts = false;
        var i = 0;
        while (i < text.Length && text[i] is ' ' or '\t' or '\n' or '\r')
            i++;
        var start = i;
        if (i < text.Length && text[i] is '+' or '-')
            i++;
        var whole = Digits(ref i);
        if (i < text.Length && text[i] == '.')
        {
            i++;
            whole += Digits(ref i);
        }
        if (whole == 0)
            return false;
        var mantissaEnd = i;
        var exponentStart = i;
        if (i < text.Length && text[i] is 'e' or 'E' or 'd' or 'D')
        {
            i++;
            exponentStart = i;
            if (i < text.Length && text[i] is '+' or '-')
                i++;
            if (Digits(ref i) == 0)
                return false;
        }
        var end = i;
        while (i < text.Length && text[i] is ' ' or '\t' or '\n' or '\r')
            i++;
        if (i < text.Length && text[i] != '\0')
            return false;
        // Only an exponent, or more digits than float has, can be past its range.
        converts = !text.AsSpan(end, i - end).ContainsAnyExcept(' ')
            && ((exponentStart == mantissaEnd && whole <= 300) || double.IsFinite(double.Parse(
                exponentStart == mantissaEnd ? text[start..end] : string.Concat(text.AsSpan(start, mantissaEnd - start), "e", text.AsSpan(exponentStart, end - exponentStart)),
                System.Globalization.CultureInfo.InvariantCulture)));
        return true;

        int Digits(ref int at)
        {
            var from = at;
            while (at < text.Length && char.IsAsciiDigit(text[at]))
                at++;
            return at - from;
        }
    }

    internal override string DebugDisplay() => $"ISNUMERIC({this.operand.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.operand);
}
