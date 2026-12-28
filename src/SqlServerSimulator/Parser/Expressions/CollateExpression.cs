using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL Server's postfix <c>expr COLLATE collation_name</c> operator. Wraps
/// a string-valued expression with an explicit collation override; the only
/// site that currently consults the override is <c>LIKE</c> (which reads
/// <see cref="Collation.CaseSensitive"/> via <see cref="ResolvedCollation"/>
/// to decide whether to flip <c>RegexOptions.IgnoreCase</c>). Other string
/// operators continue to route through <see cref="Collation.Baseline"/>,
/// matching the documented "COLLATE clause" caveat in
/// <c>docs/database-options.md</c>.
/// </summary>
/// <remarks>
/// <para>Precedence: tighter than <c>+</c> and the binary comparison
/// operators, looser than primary expressions. <c>'a' + 'b' COLLATE X</c>
/// parses as <c>'a' + ('b' COLLATE X)</c>; <c>'A' = 'a' COLLATE X</c>
/// parses as <c>'A' = ('a' COLLATE X)</c>. Probe-confirmed against
/// SQL Server 2025.</para>
/// <para>Chained COLLATE (<c>expr COLLATE A COLLATE B</c>) is a syntax
/// error in real SQL Server (Msg 156); the simulator rejects with the same
/// message number via the <c>SyntaxErrorNearKeyword</c> path.</para>
/// <para>The operand's type is judged while compiling, ahead of the
/// collation's name: a non-string operand is Msg 447 even under an unknown
/// collation, which is Msg 448 only over a string (probed 2026-09-26 against
/// SQL Server 2025). The same checks run per row for a site that never types
/// the expression.</para>
/// </remarks>
internal sealed class CollateExpression(Expression inner, Collation collation, string? unknownCollationName = null) : Expression
{
    /// <summary>The wrapped expression. Exposed so consumers (notably <see cref="BooleanExpression"/>'s LIKE handler) can peer through to enforce binding rules.</summary>
    public readonly Expression Inner = inner;

    /// <summary>The collation named by the postfix. <c>LIKE</c> reads <see cref="Collation.CaseSensitive"/> off this to choose the regex's case-folding behavior.</summary>
    public readonly Collation ResolvedCollation = collation;

    /// <summary>The collation name as written when it names no collation, whose Msg 448 waits for the operand's type check.</summary>
    private readonly string? unknownCollationName = unknownCollationName;

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var innerType = this.Inner.GetSqlType(batch, resolveColumnType);
        if (IsUntypedNullLiteral(this.Inner))
            throw SimulatedSqlException.CollateClauseRequiresString("NULL");
        if (innerType is EncryptedSqlType encrypted)
            return SqlType.IsCollatedString(encrypted.Plain) ? innerType : throw SimulatedSqlException.CollateClauseRequiresString(encrypted.DescribedText);
        RequireCollatable(innerType);
        return Rewrap(innerType, this.ResolvedCollation);
    }

    private void RequireCollatable(SqlType innerType)
    {
        if (innerType.Category != SqlTypeCategory.String || innerType is XmlSqlType)
            throw SimulatedSqlException.CollateClauseRequiresString(SimulatedSqlException.FamilyRootName(innerType));
        if (this.unknownCollationName is { } name)
            throw SimulatedSqlException.InvalidCollation(name);
    }

    /// <summary>
    /// Stamps the postfix collation onto <paramref name="type"/> at
    /// <see cref="Coercibility.Explicit"/> rank. A postfix settles an
    /// unresolved collation outright for the Unicode string family, but a
    /// <c>varchar</c> whose collation never resolved has bytes in no known
    /// code page and can't be re-collated at all — real reports that as
    /// <b>Msg 446 State 6</b> (probe-confirmed against SQL Server 2025:
    /// <c>concat(&lt;nvarchar pair&gt;) COLLATE X</c> returns rows where the
    /// <c>varchar</c> spelling of the same expression raises).
    /// </summary>
    private static SqlType Rewrap(SqlType type, Collation collation)
    {
        return !SqlType.IsNationalStringCategory(type) && UnresolvedCollation.On(type) is { } conflict
            ? throw SimulatedSqlException.UnresolvedCollationInOperation(
                conflict.RightName, conflict.LeftName, conflict.OperatorName, "COLLATE", 6)
            : SqlType.RefusesCollation(type, collation) ? throw SimulatedSqlException.LegacyLobCollationNotConvertible(collation)
            : type is SystemNameSqlType systemName ? systemName.Recollated(collation, Coercibility.Explicit)
            : type.WithCollation(collation, Coercibility.Explicit);
    }

    internal override bool ParallelSafe => this.Inner.ParallelSafe;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var value = this.Inner.Run(runtime);
        if (value.Type is EncryptedSqlType)
            return value;
        RequireCollatable(value.Type);
        var rewrapped = Rewrap(value.Type, this.ResolvedCollation);
        if (value.IsNull)
            return SqlValue.Null(rewrapped);
        if (rewrapped is not (CharSqlType or VarcharSqlType) || value.Type.Collation!.StorageEncoding == rewrapped.Collation!.StorageEncoding)
            return value.WithType(rewrapped);
        // Moving a non-Unicode string to a collation of another code page
        // converts its characters there and then — best fit or '?' — so what
        // reads it next (LOWER / UPPER included) sees the converted text
        // (probed 2026-09-28 against SQL Server 2025). A fixed-length char(N)
        // goes through FromString first so the new storage encoding re-pads /
        // re-truncates it to its N bytes.
        // A bounded varchar keeps its declared byte budget under the new code
        // page, so text growing there loses the characters past it — whole
        // characters only: 'aéb' COLLATE a UTF-8 collation is 'aé' in a
        // varchar(3), and 'é' alone is empty in a varchar(1) (probed 2026-10-02
        // against SQL Server 2025).
        var moved = rewrapped is CharSqlType ? SqlValue.FromString(rewrapped, value.AsString) : value.WithType(rewrapped);
        var stored = RowEncoder.StorageForm(moved, rewrapped);
        return rewrapped is VarcharSqlType { length: > 0 } bounded
            && Collation.ClipToByteBudget(stored.AsString, bounded.length, rewrapped.Collation.StorageEncoding) is var clipped
            && clipped.Length != stored.AsString.Length
                ? SqlValue.FromString(rewrapped, clipped)
                : stored;
    }

    internal override string DebugDisplay() => $"{this.Inner.DebugDisplay()} COLLATE {this.ResolvedCollation.Name}";

    internal override void Describe(NodeShape shape) => shape.Local(this.ResolvedCollation.Name).Child(this.Inner);

    internal override bool IsRowIndependent => this.Inner.IsRowIndependent;

    internal override bool ResultIsNullable(NullabilityContext context) => this.Inner.ResultIsNullable(context);

    internal override Expression DescribedOperand(NullabilityContext context) =>
        this.Inner.DescribedOperand(context) is Reference column
        && string.Equals(context.TypeOf(column).Collation?.Name, this.ResolvedCollation.Name, StringComparison.OrdinalIgnoreCase)
            ? column
            : this;

    // Real folds the postfix away when its operand is constant, so
    // `ORDER BY 'x' COLLATE Latin1_General_CI_AS` is Msg 408 (probe-confirmed).
    private protected override bool IsStructuralConstant => this.Inner.IsWrittenConstant;

    /// <summary>
    /// Consumes the <c>COLLATE collation_name</c> postfix when invoked from
    /// <see cref="Expression.Parse"/>'s binary-operator loop. The current
    /// token is the <c>COLLATE</c> reserved keyword; this method consumes
    /// the keyword and a single identifier (collation name), then leaves
    /// the cursor on the collation-name token so the caller's surrounding
    /// loop can advance via <c>GetNextOptional</c>. Rejects chained
    /// COLLATE (<c>expr COLLATE A COLLATE B</c>) with Msg 156 to match
    /// probed real-server behavior. An unknown name raises Msg 448 once the
    /// operand's type has been judged.
    /// </summary>
    public static CollateExpression ParsePostfix(Expression source, ParserContext context)
    {
        if (source is CollateExpression)
        {
            throw context.Token is ReservedKeyword written
                ? SimulatedSqlException.SyntaxErrorNearKeyword(written)
                : SimulatedSqlException.SyntaxErrorNearKeyword("collate");
        }
        context.MoveNextRequired();
        var collationName = context.Token switch
        {
            UnquotedString us => us.Value,
            Name n => n.Value,
            _ => throw SimulatedSqlException.SyntaxErrorNear(context),
        };
        return Collation.TryGet(ResolvePseudoCollationName(collationName, context.Batch)) is { } collation
            ? new CollateExpression(source, collation)
            : new CollateExpression(source, Collation.Baseline, collationName);
    }

    /// <summary>
    /// Expands the pseudo-collation keywords <c>database_default</c> and
    /// <c>catalog_default</c> to the active database's collation name — a
    /// non-contained database's catalog collation is its own, so the two are
    /// one on real (probed 2026-10-17 against SQL Server 2025: in a
    /// <c>Latin1_General_CS_AS</c> database <c>'a' = 'A' COLLATE
    /// catalog_default</c> is false and a column declared <c>COLLATE
    /// catalog_default</c> reports <c>Latin1_General_CS_AS</c>, master's
    /// <c>SQL_Latin1_General_CP1_CI_AS</c> in master and tempdb) — and passes
    /// any other name through unchanged for the caller's own recognition
    /// check. The keyword match is case-insensitive. Shared by the
    /// expression-level postfix and the CREATE TABLE / ALTER COLUMN /
    /// table-variable / temp-table column-definition parse sites, all of which
    /// resolve at bind time against the session's active database (safe under
    /// the plan cache, which keys per database), and real records the resolved
    /// name in <c>sys.columns.collation_name</c>. <c>N'x' COLLATE
    /// database_default</c> reports the active database's collation from
    /// <c>SQL_VARIANT_PROPERTY</c>, including for <c>#temp</c> columns (the
    /// session database, not tempdb).
    /// </summary>
    internal static string ResolvePseudoCollationName(string collationName, BatchContext batch) =>
        string.Equals(collationName, "database_default", StringComparison.OrdinalIgnoreCase)
        || string.Equals(collationName, "catalog_default", StringComparison.OrdinalIgnoreCase)
            ? batch.CurrentDatabase.Collation.Name
        : collationName;
}
