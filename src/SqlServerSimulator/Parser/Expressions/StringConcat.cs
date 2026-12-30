using System.Text;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// Discriminator selecting <c>CONCAT</c> vs <c>CONCAT_WS</c>. Determines the
/// minimum-argument count enforced via Msg 189 and whether the first argument
/// is interpreted as a separator.
/// </summary>
internal enum StringConcatKind
{
    /// <summary><c>CONCAT(expr1, expr2 [, ...])</c> — minimum 2 arguments.</summary>
    Concat,

    /// <summary><c>CONCAT_WS(separator, expr1, expr2 [, ...])</c> — minimum 3 arguments.</summary>
    ConcatWs,
}

/// <summary>
/// Backs <c>CONCAT</c> and <c>CONCAT_WS</c>. Both functions stringify each
/// argument via the standard CAST-to-varchar/nvarchar coercion path, skip NULL
/// arguments (rather than propagating NULL), and never return NULL — an
/// all-NULL input produces an empty string. Result type is <c>nvarchar</c>
/// when any argument is a national string type (<c>nvarchar</c> /
/// <c>nchar</c> / <c>ntext</c>); otherwise <c>varchar</c>.
/// </summary>
/// <remarks>
/// <para>
/// EF Core 10 emits <c>CONCAT</c> from server-evaluated <c>string.Concat</c>
/// and <c>CONCAT_WS</c> from <c>string.Join(sep, value1, value2, ...)</c> over
/// scalar arguments.
/// </para>
/// <para>
/// <c>CONCAT_WS</c> quirks confirmed against SQL Server 2025 (2026-05-09):
/// the separator being NULL silently degrades to empty-string (does NOT
/// propagate NULL); NULL value arguments are skipped entirely so no double
/// separators appear next to a missing value; the function requires at least
/// one separator and two values (3 arguments total) — fewer raises Msg 189.
/// </para>
/// <para>
/// Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/concat-transact-sql
/// </para>
/// </remarks>
internal sealed class StringConcat : Expression
{
    private readonly StringConcatKind kind;
    private readonly Expression[] arguments;

    public StringConcat(ParserContext context, StringConcatKind kind)
    {
        this.kind = kind;

        // The built-in arity table has already refused a short list (Msg 189),
        // so an empty one never reaches here.
        List<Expression> args = [];
        if (context.Token is not Tokens.Operator { Character: ')' })
        {
            args.Add(Expression.Parse(context));
            while (context.Token is Tokens.Operator { Character: ',' })
            {
                context.MoveNextRequired();
                args.Add(Expression.Parse(context));
            }
        }

        this.arguments = [.. args];
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var anyNational = false;
        var anyMax = false;
        var anyUnspecified = false;
        var width = 0;
        var separatorWidth = 0;
        var binaryExcess = 0;
        var collation = new CollationAccumulator();
        SqlType? unconvertible = null;
        var rowVersion = false;
        List<SimulatedSqlException>? vectorRefusals = null;
        for (var i = 0; i < this.arguments.Length; i++)
        {
            var type = this.arguments[i].GetSqlType(batch, resolveColumnType);
            // Each vector argument is refused, all of them reported, at state 9
            // (probed 2026-09-26 against SQL Server 2025).
            if (type is VectorSqlType)
                (vectorRefusals ??= []).Add(SimulatedSqlException.InvalidArgumentDataType(type.SqlServerName, i + 1, LowercaseName(this.kind), 9));
            if (type is XmlSqlType or JsonSqlType or SqlVariantSqlType or ImageSqlType or ClrUdtSqlType)
                unconvertible ??= type;
            rowVersion |= type == SqlType.RowVersion;
            anyNational |= SqlType.IsNationalStringCategory(type);
            anyMax |= IsMaxForm(type);
            collation.Fold(type, this.kind);
            var argumentWidth = IsBareNullLiteral(this.arguments[i]) ? 0 : ArgumentWidth(type);
            anyUnspecified |= argumentWidth == UnspecifiedWidth;
            if (this.kind == StringConcatKind.ConcatWs && i == 0)
                separatorWidth = Math.Max(0, argumentWidth);
            else
                width += Math.Max(0, argumentWidth);
            binaryExcess += BinaryExcess(type);
        }
        if (vectorRefusals is not null)
            throw vectorRefusals.Count == 1 ? vectorRefusals[0] : SimulatedSqlException.Aggregate(vectorRefusals);
        // Every argument converts to the result's string family, and an xml,
        // json, sql_variant, image or CLR-type one can't (probed 2026-09-25
        // and, for a CLR type, 2026-09-28 against SQL Server 2025: Msg 257
        // naming varchar or nvarchar, Msg 206 for image).
        if (unconvertible is not null)
        {
            var target = anyNational ? "nvarchar" : "varchar";
            throw unconvertible is ImageSqlType
                ? SimulatedSqlException.OperandTypeClash("image", target)
                : SimulatedSqlException.ImplicitConversionNotAllowed(unconvertible.SqlServerName, target);
        }
        // A rowversion converts to varchar and not to nvarchar (probed
        // 2026-12-30 against SQL Server 2025).
        return rowVersion && anyNational
            ? throw SimulatedSqlException.OperandTypeClash("timestamp", "nvarchar")
            : ResolveResultType(anyNational, anyMax, anyUnspecified, width + SeparatorTotal(separatorWidth) - (anyNational ? binaryExcess : 0), batch, collation);
    }

    // CONCAT / CONCAT_WS never return NULL — NULL arguments are skipped and an
    // all-NULL input yields the empty string (a NULL CONCAT_WS separator degrades
    // to empty too), so the result-set metadata reports the column NOT NULL
    // regardless of operand nullability (probe-confirmed against SQL Server 2025;
    // exposed by go-mssqldb / tedious COLMETADATA fNullable).
    internal override bool ResultIsNullable(NullabilityContext context) => false;

    internal override bool ParallelSafe => AllParallelSafe(this.arguments);

    public override SqlValue Run(RuntimeContext runtime)
    {
        var values = new SqlValue[this.arguments.Length];
        for (var i = 0; i < this.arguments.Length; i++)
            values[i] = this.arguments[i].Run(runtime);
        var resultType = this.ResultTypeOf(values, runtime.Batch);

        if (this.kind == StringConcatKind.Concat)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < values.Length; i++)
            {
                if (values[i].IsNull)
                    continue;
                _ = sb.Append(StringifyForConcat(values[i], resultType));
            }
            return SqlValue.FromString(resultType, StringScalars.ClipToFamilyCap(sb.ToString(), resultType));
        }

        // CONCAT_WS: values[0] is the separator. NULL separator silently
        // degrades to empty string (probe-confirmed) — does NOT propagate NULL
        // and does NOT raise an error.
        var separator = values[0].IsNull ? string.Empty : StringifyForConcat(values[0], resultType);
        var output = new StringBuilder();
        var emittedAny = false;
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i].IsNull)
                continue;
            if (emittedAny)
                _ = output.Append(separator);
            _ = output.Append(StringifyForConcat(values[i], resultType));
            emittedAny = true;
        }
        return SqlValue.FromString(resultType, StringScalars.ClipToFamilyCap(output.ToString(), resultType));
    }

    /// <summary>
    /// The result type for arguments of <paramref name="values"/>' types: any
    /// national-string input promotes to nvarchar, and any MAX-typed input
    /// widens the result to MAX so a concatenation larger than the bounded wire
    /// prefix streams as PLP. Read off the runtime types rather than a
    /// GetSqlType cache because Run is reachable when GetSqlType wasn't called
    /// — e.g. when this expression is nested inside a function whose own
    /// GetSqlType doesn't cascade into operand types. Only each value's type
    /// counts, so a NULL of a variable's type stands for its value
    /// (<see cref="StringAppend"/>).
    /// </summary>
    internal SqlType ResultTypeOf(SqlValue[] values, BatchContext batch)
    {
        var anyNational = false;
        var anyMax = false;
        var anyUnspecified = false;
        var width = 0;
        var separatorWidth = 0;
        var binaryExcess = 0;
        var collation = new CollationAccumulator();
        for (var i = 0; i < this.arguments.Length; i++)
        {
            anyNational |= SqlType.IsNationalStringCategory(values[i].Type);
            anyMax |= IsMaxForm(values[i].Type);
            collation.Fold(values[i].Type, this.kind);
            var argumentWidth = IsBareNullLiteral(this.arguments[i]) ? 0 : ArgumentWidth(values[i].Type);
            anyUnspecified |= argumentWidth == UnspecifiedWidth;
            if (this.kind == StringConcatKind.ConcatWs && i == 0)
                separatorWidth = Math.Max(0, argumentWidth);
            else
                width += Math.Max(0, argumentWidth);
            binaryExcess += BinaryExcess(values[i].Type);
        }
        return ResolveResultType(anyNational, anyMax, anyUnspecified, width + SeparatorTotal(separatorWidth) - (anyNational ? binaryExcess : 0), batch, collation);
    }

    /// <summary>
    /// The arguments past the first when this is a <c>CONCAT</c> whose first
    /// argument reads the variable named <paramref name="variableName"/> — what
    /// assigning its value to that variable appends (<see cref="StringAppend"/>)
    /// — or null.
    /// </summary>
    internal Expression[]? ArgumentsAfterVariable(string variableName) =>
        this.kind == StringConcatKind.Concat && this.arguments[0] is VariableReference reference
            && BatchContext.VariableNameComparer.Equals(reference.VariableName, variableName)
            ? this.arguments[1..]
            : null;

    /// <summary>
    /// Coerces a non-NULL <see cref="SqlValue"/> to the result string type and
    /// returns the underlying string. String-category sources copy through;
    /// other categories pass through <see cref="SqlValue.CoerceTo"/>, which
    /// applies the same default formats as a <c>CAST(expr AS varchar)</c> /
    /// <c>CAST(expr AS nvarchar)</c>. A <c>varchar</c> argument of another code
    /// page than a <c>varchar</c> result's copies its bytes through unconverted,
    /// read in the result's code page, where <c>+</c> converts them:
    /// <c>CONCAT('ßé', s)</c> over a Greek <c>s</c> reads <c>ίι</c> (probed
    /// 2026-10-25 against SQL Server 2025).
    /// </summary>
    internal static string StringifyForConcat(SqlValue value, SqlType resultType) =>
        !SqlType.IsStringCategory(value.Type) ? value.CoerceTo(resultType).AsString
        : value.Type is VarcharSqlType or CharSqlType && resultType is VarcharSqlType
            && resultType.Collation is { } result && value.Type.Collation is { } own && own.StorageEncoding != result.StorageEncoding
            ? result.StorageEncoding.GetString(own.StorageEncoding.GetBytes(value.AsString))
            : value.AsString;


    /// <summary>
    /// A MAX-form argument (<c>varchar(max)</c> / <c>nvarchar(max)</c> /
    /// <c>varbinary(max)</c> or a <c>text</c> / <c>ntext</c> LOB) makes CONCAT /
    /// CONCAT_WS return a MAX result — probe-confirmed against SQL Server 2025.
    /// A bounded / literal argument does not, and a bounded result past the
    /// family maximum is clipped to it.
    /// </summary>
    internal static bool IsMaxForm(SqlType type) =>
        type.IsLob
            || type is NVarcharSqlType { length: SqlType.MaxLengthSentinel }
            || type is VarcharSqlType { length: SqlType.MaxLengthSentinel }
            || type is VarbinarySqlType { length: SqlType.MaxLengthSentinel };

    /// <summary>
    /// National family wins <c>nvarchar</c> over <c>varchar</c>; a MAX input
    /// widens the chosen family to its MAX form. Otherwise the result is a
    /// bounded <c>varchar(width)</c> / <c>nvarchar(width)</c> — the sum of the
    /// per-argument widths (capped at 8000 / 4000, floored at 1) SQL Server
    /// projects for the described result (probe-confirmed 2026-07-22:
    /// <c>CONCAT('a',1,NULL,'b')</c> → <c>varchar(14)</c>,
    /// <c>CONCAT_WS('-','a','b','c')</c> → <c>varchar(5)</c>).
    /// </summary>
    /// <remarks>
    /// <paramref name="anyUnspecified"/> — an argument carrying the
    /// length-unspecified string form, which a bound ADO.NET / RPC string
    /// parameter reaches the expression tree as — leaves the sum unusable, so
    /// the result falls back to the family container the other length-deriving
    /// scalars use for an unbounded operand (LEFT / STUFF / REPLICATE). Summing
    /// such an argument as zero would project <c>nvarchar(1)</c> for a value of
    /// any length, and a bounded COLMETADATA narrower than the ROW value's own
    /// length prefix is a protocol error on the wire.
    /// </remarks>
    private static SqlType ResolveResultType(bool anyNational, bool anyMax, bool anyUnspecified, int width, BatchContext batch, CollationAccumulator collation)
    {
        var resolved = collation.Value ?? batch.CurrentDatabase.Collation;
        SqlType maxForm = anyNational ? SqlType.NVarcharMax : SqlType.VarcharMax;
        SqlType boundedForm = anyNational ? SqlType.NVarchar : SqlType.Varchar;
        if (anyMax)
            return maxForm.WithCollation(resolved, collation.Rank);
        var family = boundedForm.WithCollation(resolved, collation.Rank);
        return anyUnspecified
            ? StringScalars.ContainerResultType(family, batch)
            : StringScalars.SizedResultType(family, width, batch);
    }

    /// <summary>
    /// Left-folds the string arguments' collations the way real does — a
    /// column outranks a literal, an explicit <c>COLLATE</c> outranks both,
    /// and the separator argument participates like any other. Non-string
    /// arguments stringify into the accumulated collation and contribute
    /// nothing; an all-non-string call leaves the accumulator empty and the
    /// result takes the database collation.
    /// </summary>
    /// <remarks>
    /// A conflict between two equally-ranked operands raises differently by
    /// rank (probe-confirmed against SQL Server 2025): two explicit
    /// <c>COLLATE</c> postfixes take the operator's own <b>Msg 468</b>, while
    /// anything else leaves the result carrying an
    /// <see cref="UnresolvedCollation"/> that travels outward until something
    /// demands a definite collation — an output column (Msg 451), a string
    /// scalar or comparison (Msg 4191), a <c>varchar</c> conversion (Msg 456 /
    /// 446). Where a target supplies the collation (INSERT … SELECT,
    /// <c>SELECT @v = …</c>, UPDATE SET) nothing ever demands one and real
    /// settles the conflict against the target silently.
    /// <para>CONCAT / CONCAT_WS propagate for both string families, where the
    /// <c>+</c> / <c>||</c> operators report a <c>varchar</c> result's conflict
    /// on the spot with Msg 457 — a <c>varchar</c> can't be materialized
    /// without a code page, and those operators materialize where CONCAT
    /// doesn't.</para>
    /// </remarks>
    private struct CollationAccumulator
    {
        public Collation? Value;
        public Coercibility Rank;

        /// <summary>
        /// Whether <see cref="Value"/> is a conflict between this call's own
        /// arguments, which an explicit <c>COLLATE</c> on any later argument
        /// still settles: real resolves the argument list as a whole, so
        /// <c>CONCAT(a, b, c COLLATE x)</c> is <c>x</c> however <c>a</c> and
        /// <c>b</c> differ (probed 2026-10-15 against SQL Server 2025).
        /// </summary>
        private bool ownConflict;

        public void Fold(SqlType type, StringConcatKind kind)
        {
            if (type.Category != SqlTypeCategory.String)
                return;
            if (this.Value is null)
            {
                this.Value = type.Collation ?? Collation.Baseline;
                this.Rank = type.Coercibility;
                return;
            }
            if (this.ownConflict && type.Coercibility == Coercibility.Explicit)
            {
                (this.Value, this.Rank, this.ownConflict) = (type.Collation!, Coercibility.Explicit, false);
                return;
            }
            if (Collation.Resolve(this.Value, this.Rank, type) is { } resolved)
            {
                (this.Value, this.Rank) = resolved;
                return;
            }
            var operatorName = LowercaseName(kind);
            if (this.Rank == Coercibility.Explicit)
                throw SimulatedSqlException.CollationConflict(type.Collation!.Name, this.Value.Name, operatorName);
            this.Value = UnresolvedCollation.For(type.Collation!, this.Value, operatorName);
            this.Rank = Coercibility.NoCollation;
            this.ownConflict = true;
        }
    }

    /// <summary>
    /// The separators' total contribution to a CONCAT_WS width: one separator
    /// between each pair of value arguments (value count = argument count − 1,
    /// so separator count = argument count − 2). Zero for CONCAT, which has no
    /// separator argument.
    /// </summary>
    private int SeparatorTotal(int separatorWidth) =>
        this.kind == StringConcatKind.ConcatWs ? separatorWidth * Math.Max(0, this.arguments.Length - 2) : 0;

    /// <summary>
    /// The width an argument of unspecified declared length contributes —
    /// no width at all, since none is known. Real never sees this case (every
    /// operand it binds carries a declared length), but the simulator's
    /// <c>varchar</c> / <c>nvarchar</c> types have a length-0 "size from the
    /// value" form that the string-valued container results carry, and it must
    /// not read as a width of zero.
    /// </summary>
    internal const int UnspecifiedWidth = -1;

    /// <summary>
    /// The maximum string width a single CONCAT / CONCAT_WS argument of
    /// <paramref name="type"/> contributes to the result length — the width
    /// <see cref="StringScalars.ConvertedWidth"/> gives the argument once it
    /// converts to a string, a binary's byte length included. A var-family
    /// string or binary of no declared length contributes
    /// <see cref="UnspecifiedWidth"/>, which drives the whole result to the
    /// family container. MAX-form arguments never drive the width — they route
    /// through <see cref="IsMaxForm"/> and force a MAX result before the sum is
    /// read. A bare untyped NULL literal contributes 0 (the caller
    /// special-cases it via <see cref="Expression.IsBareNullLiteral"/>).
    /// </summary>
    internal static int ArgumentWidth(SqlType type) => StringScalars.ConvertedWidth(type) switch
    {
        > 0 and var width => width,
        _ => type is VarcharSqlType or NVarcharSqlType or VarbinarySqlType ? UnspecifiedWidth : 8000,
    };

    /// <summary>
    /// How much shorter than its bytes a binary argument is in an
    /// <c>nvarchar</c> result, which reads two of them a character (probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static int BinaryExcess(SqlType type) =>
        type is VarbinarySqlType or BinarySqlType && StringScalars.ConvertedWidth(type) is > 0 and var bytes ? bytes / 2 : 0;

    private static string LowercaseName(StringConcatKind kind) => kind switch
    {
        StringConcatKind.Concat => "concat",
        StringConcatKind.ConcatWs => "concat_ws",
        _ => throw new InvalidOperationException($"Unknown {nameof(StringConcatKind)} {kind}."),
    };

    internal override string DebugDisplay() =>
        $"{LowercaseName(this.kind).ToUpperInvariant()}({string.Join(", ", this.arguments.Select(a => a.DebugDisplay()))})";

    internal override void Describe(NodeShape shape) => shape.Local(this.kind).Children(this.arguments);
}
