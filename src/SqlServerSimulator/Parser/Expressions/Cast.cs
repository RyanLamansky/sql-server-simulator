using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>CAST(expr AS type)</c> and <c>TRY_CAST(expr AS type)</c>: routes
/// the source value through <see cref="SqlValue.CoerceTo"/>. The target type
/// is resolved by <see cref="SqlType.GetByName"/>; a length specifier (e.g.
/// <c>varchar(10)</c>) caps the result, by truncating or raising as the
/// source type has it; see <c>docs/casting.md</c>.
/// </summary>
/// <remarks>
/// <para>The <c>TRY_CAST</c> form wraps the outer coercion in a catch that
/// converts the documented "conversion failed" error numbers (see
/// <see cref="IsConversionFailure"/>) into <c>NULL</c> of the target type.
/// Errors raised while evaluating the source expression itself (e.g.
/// divide-by-zero, an inner CAST that fails) propagate — only the cast-level
/// failure is swallowed, matching SQL Server.</para>
/// Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/cast-and-convert-transact-sql
/// </remarks>
internal sealed class Cast : Expression
{
    public readonly Expression Source;
    private readonly SqlType targetType;
    public readonly int? TargetMaxLength;
    private readonly bool tryMode;
    private readonly bool targetReportsNumeric;

    /// <summary>
    /// The schema collection an <c>xml(collection)</c> target names, or null:
    /// the result is validated and canonicalized against it, and it types the
    /// XQuery a method call on the result compiles.
    /// </summary>
    public readonly Schemas.XmlSchemaCollection? TargetCollection;

    /// <summary>Whether the typed target wrote <c>DOCUMENT</c>, admitting one top-level element only.</summary>
    private readonly bool targetDocument;

    /// <summary>The call's first argument, which a whole-statement bind error report places an illegal conversion at.</summary>
    private readonly Token? openToken;

    public Cast(ParserContext context, bool tryMode = false)
    {
        this.tryMode = tryMode;
        this.openToken = context.Token;
        this.Source = Parse(RequireSourceBeforeAs(context, tryMode ? "try_cast" : "cast"));
        RequireAs(context, tryMode ? "try_cast" : "cast");

        context.MoveNextRequired();
        var typeName = TypeNameSynonyms.TryFoldMultiWordType(context)
            ?? context.Token as Name
            ?? throw SimulatedSqlException.SyntaxErrorNear(context);
        this.targetReportsNumeric = ReportsNumeric(typeName) || Simulation.IsNumericTypeWord(context);
        if (Simulation.TryParseXmlCastTarget(context, typeName) is var (collection, document))
            (this.targetType, this.TargetMaxLength, this.TargetCollection, this.targetDocument) = (SqlType.Xml, null, collection, document);
        else
            (this.targetType, this.TargetMaxLength) = ParseTargetTypeSpec(context, typeName);
        // A CLR type opens the statement's transaction (probed 2026-09-28
        // against SQL Server 2025).
        if (this.targetType is HierarchyIdSqlType or SpatialSqlType or ClrUdtSqlType)
            context.Batch.CurrentStatement.MarkOpensTransaction();

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>The <c>CAST</c> a <c>CONVERT</c> without a style stands for.</summary>
    internal static Cast For(Expression source, SqlType targetType, int? targetMaxLength, bool targetReportsNumeric, bool tryMode) =>
        new(source, targetType, targetMaxLength, targetReportsNumeric, openToken: null, tryMode);

    private Cast(Expression source, SqlType targetType, int? targetMaxLength, bool targetReportsNumeric, Token? openToken, bool tryMode = false)
    {
        this.tryMode = tryMode;
        this.Source = source;
        this.targetType = targetType;
        this.TargetMaxLength = targetMaxLength;
        this.targetReportsNumeric = targetReportsNumeric;
        this.openToken = openToken;
    }

    /// <summary>
    /// ODBC's <c>{fn CONVERT(value, SQL_type)}</c>, parsed from the token after
    /// its <c>(</c> and left on its <c>)</c>: a <c>CAST</c> of the value to the
    /// type the ODBC name stands for (probed 2026-10-26 against SQL Server
    /// 2025) — the character and binary names their 8000-byte form, the date
    /// and time names <c>datetime</c>, <c>SQL_DECIMAL</c> / <c>SQL_NUMERIC</c>
    /// <c>decimal(38, 4)</c> — an unknown name being Msg 155.
    /// </summary>
    public static Cast OdbcConvert(ParserContext context)
    {
        var openToken = context.Token;
        var source = Parse(RequireSourceBeforeAs(context, "convert"));
        if (context.Token is not Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var word = context.GetNextRequired() is Name name ? name.Value : throw SimulatedSqlException.SyntaxErrorNear(context);
        Span<char> upper = stackalloc char[word.Length];
        _ = word.ToUpperInvariant(upper);
        (SqlType Type, int? MaxLength) target = upper switch
        {
            "SQL_BIGINT" => (SqlType.BigInt, null),
            "SQL_BINARY" => (SqlType.GetBinary(8000), 8000),
            "SQL_BIT" => (SqlType.Bit, null),
            "SQL_CHAR" => (SqlType.GetChar(8000), 8000),
            "SQL_DATE" => (SqlType.DateTime, null),
            "SQL_DECIMAL" => (SqlType.GetDecimal(38, 4), null),
            "SQL_DOUBLE" => (SqlType.Float, null),
            "SQL_FLOAT" => (SqlType.Float, null),
            "SQL_GUID" => (SqlType.UniqueIdentifier, null),
            "SQL_INTEGER" => (SqlType.Int32, null),
            "SQL_LONGVARBINARY" => (VarbinarySqlType.Get(8000), 8000),
            "SQL_LONGVARCHAR" => (VarcharSqlType.Get(8000, Collation.Baseline, Coercibility.CoercibleDefault), 8000),
            "SQL_NUMERIC" => (SqlType.GetDecimal(38, 4), null),
            "SQL_REAL" => (SqlType.Real, null),
            "SQL_SMALLINT" => (SqlType.SmallInt, null),
            "SQL_TIME" => (SqlType.DateTime, null),
            "SQL_TIMESTAMP" => (SqlType.DateTime, null),
            "SQL_TINYINT" => (SqlType.TinyInt, null),
            "SQL_TYPE_DATE" => (SqlType.DateTime, null),
            "SQL_TYPE_TIME" => (SqlType.DateTime, null),
            "SQL_TYPE_TIMESTAMP" => (SqlType.DateTime, null),
            "SQL_VARBINARY" => (VarbinarySqlType.Get(8000), 8000),
            "SQL_VARCHAR" => (VarcharSqlType.Get(8000, Collation.Baseline, Coercibility.CoercibleDefault), 8000),
            "SQL_WCHAR" => (SqlType.GetNChar(4000), 4000),
            "SQL_WLONGVARCHAR" => (NVarcharSqlType.Get(4000, Collation.Baseline, Coercibility.CoercibleDefault), 4000),
            "SQL_WVARCHAR" => (NVarcharSqlType.Get(4000, Collation.Baseline, Coercibility.CoercibleDefault), 4000),
            _ => throw SimulatedSqlException.NotARecognizedOdbcDatatypeOption(word),
        };
        context.MoveNextRequired();
        return new Cast(source, target.Type, target.MaxLength, upper.SequenceEqual("SQL_NUMERIC"), openToken);
    }

    /// <summary>
    /// Validates a value converted to <c>xml(collection)</c> and answers its
    /// canonical form, as every typed write does. <c>TRY_CAST</c> doesn't
    /// soften a validation failure (probe-confirmed), and a <c>DOCUMENT</c>
    /// target refuses anything but one top-level element with Msg 6901.
    /// </summary>
    internal static SqlValue ValidateTypedXml(SqlValue value, Schemas.XmlSchemaCollection? collection, bool document)
    {
        if (collection is null || value.IsNull)
            return value;
        var canonical = XmlSchemaValidation.ValidateAndNormalize(collection, value.AsString, document);
        return ReferenceEquals(canonical, value.AsString) ? value : SqlValue.FromXml(canonical);
    }

    /// <summary>
    /// The cursor, unless it closes the list where the value belongs, which is
    /// Msg 1035 naming <paramref name="functionLowerName"/>.
    /// </summary>
    internal static ParserContext RequireSourceBeforeAs(ParserContext context, string functionLowerName) =>
        context.Token is Operator { Character: ')' }
            ? throw SimulatedSqlException.ExpectedAsIn(functionLowerName)
            : context;

    /// <summary>
    /// Requires the <c>AS</c> after a <c>CAST</c> / <c>PARSE</c> value: a list
    /// that closes or reaches a comma there is Msg 1035, any other token the
    /// ordinary Msg 102 near it.
    /// </summary>
    internal static void RequireAs(ParserContext context, string functionLowerName)
    {
        switch (context.Token)
        {
            case ReservedKeyword { Keyword: Keyword.As }:
                return;
            case Operator { Character: ')' or ',' }:
                throw SimulatedSqlException.ExpectedAsIn(functionLowerName);
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
    }

    /// <summary>
    /// True when the CAST/CONVERT target type name is named <c>numeric</c>
    /// rather than <c>decimal</c> (or its <c>dec</c> synonym) — the one input
    /// that makes the decimal-family result report the <c>numeric</c> type
    /// name at projection time. The two names are the same
    /// <see cref="SqlType"/>, so this is captured from the source token, not
    /// the resolved type. There is no numeric-named synonym, so an exact
    /// match on the bare word suffices.
    /// </summary>
    internal static bool ReportsNumeric(Name typeName) =>
        typeName.Span.Equals("numeric", StringComparison.OrdinalIgnoreCase);

    internal override bool IsNullWith(Predicate<Reference> isNull) => this.Source.IsNullWith(isNull);

    internal override bool ParallelSafe => this.Source.ParallelSafe;

    /// <summary>Whether the target is <c>varchar(max)</c> or another <c>MAX</c> type.</summary>
    internal bool ToMaxLength => this.TargetMaxLength == SqlType.MaxLengthSentinel || SqlType.IsMaxLength(this.targetType);

    /// <summary>
    /// The mask of the projection column this node computes part of, set by
    /// <see cref="DataMask.OfProjection"/>: a conversion error it raises for a
    /// principal who reads that column masked hides its value and types
    /// (<see cref="DataMasking.Redacted"/>).
    /// </summary>
    internal DataMask? ErrorMask;

    public override SqlValue Run(RuntimeContext runtime)
    {
        if (this.ErrorMask is null)
            return this.RunUnredacted(runtime);
        try
        {
            return this.RunUnredacted(runtime);
        }
        catch (SimulatedSqlException error) when (DataMasking.Redacted(error, runtime.Batch, this.ErrorMask) is { } redacted)
        {
            throw redacted;
        }
    }

    private SqlValue RunUnredacted(RuntimeContext runtime)
    {
        var sourceValue = this.Source.Run(runtime);
        var dbCollation = runtime.Batch.CurrentDatabase.Collation;
        if (sourceValue.Type is EncryptedSqlType encrypted)
            return sourceValue.CoerceTo(encrypted.ConvertedTo(this.targetType, dbCollation));
        SqlValue coerced;
        try
        {
            RejectRoundingUnderRoundAbort(sourceValue, this.targetType, runtime.Batch);
            coerced = this.tryMode && TryTruncationFails(sourceValue, this.targetType)
                ? SqlValue.Null(this.targetType)
                : ApplyExplicitCoercion(sourceValue, this.targetType, this.TargetMaxLength, ResultCollation(this.targetType, sourceValue.Type, dbCollation));
        }
        catch (SimulatedSqlException ex) when (this.tryMode && TrySwallows(ex, sourceValue, this.targetType))
        {
            coerced = SqlValue.Null(this.targetType);
        }
        catch (SimulatedSqlException ex) when (runtime.Batch.AbsorbsArithmeticFault(ex))
        {
            coerced = AbsorbedOverflow(this.targetType);
        }

        return this.targetType is SqlVariantSqlType
            ? SqlValue.NameVariantBase(sourceValue, coerced, this.Source.ResultReportsNumeric)
            : this.TargetCollection is not null
                ? ValidateTypedXml(coerced, this.TargetCollection, this.targetDocument)
                : RecollateStringResult(coerced, this.targetType, sourceValue.Type, dbCollation);
    }

    /// <summary>
    /// Under <c>SET NUMERIC_ROUNDABORT ON</c>, a conversion into <c>decimal</c>
    /// that would drop fractional digits is Msg 8115 state 7 rather than a
    /// rounding.
    /// The test is the source's scale against the target's, not the value, so
    /// <c>CAST(1.20 AS decimal(2, 1))</c> and a zero raise alike; a <c>money</c>
    /// source carries scale 4, a string the digits it writes after its point,
    /// and a NULL passes (probed 2026-09-25 against SQL Server 2025).
    /// An approximate or integer source never raises.
    /// </summary>
    internal static void RejectRoundingUnderRoundAbort(SqlValue source, SqlType target, BatchContext batch)
    {
        if (!batch.Connection.NumericRoundabort || source.IsNull || target is not DecimalSqlType { scale: var targetScale })
            return;
        var sourceScale = source.Type switch
        {
            DecimalSqlType { scale: var scale } => scale,
            MoneySqlType or SmallMoneySqlType => 4,
            _ when SqlType.IsStringCategory(source.Type) => FractionalDigitsWritten(source.AsString),
            _ => 0,
        };
        if (sourceScale > targetScale)
            throw SimulatedSqlException.ArithmeticOverflowToTarget("numeric", 7);
    }

    /// <summary>
    /// Converts a CASE-family arm's value to the type the arms unify to, which
    /// <c>NUMERIC_ROUNDABORT</c> refuses as it does a CAST when the unified
    /// <c>decimal</c> kept less scale than the arm carries
    /// (<c>COALESCE(decimal(38, 2), decimal(38, 0))</c>, probed 2026-09-25).
    /// </summary>
    internal static SqlValue CoerceArm(SqlValue value, SqlType target, BatchContext batch)
    {
        RejectRoundingUnderRoundAbort(value, target, batch);
        return value.CoerceTo(target);
    }

    /// <summary>The digits a numeric string writes after its decimal point.</summary>
    private static int FractionalDigitsWritten(string text)
    {
        var point = text.IndexOf('.', StringComparison.Ordinal);
        if (point < 0)
            return 0;
        var end = point + 1;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
            end++;
        return end - point - 1;
    }

    /// <summary>
    /// What a conversion the session lets overflow answers
    /// (<see cref="BatchContext.AbsorbsArithmeticFault"/>): NULL, except that a
    /// <c>real</c> target reads 0 (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    internal static SqlValue AbsorbedOverflow(SqlType targetType) =>
        targetType == SqlType.Real ? SqlValue.FromSingle(0) : SqlValue.Null(targetType);

    internal override XmlTyping ResultXmlTyping => new(this.TargetCollection, this.targetDocument);

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
        batch.BindErrors is { } report
            ? TypeWhileReporting(report, this.Source, this.openToken, this.targetType, this.targetReportsNumeric, batch, resolveColumnType)
            : RejectIllegalConversion(this.Source, this.Source.GetSqlType(batch, resolveColumnType), this.targetType, this.targetReportsNumeric, batch);

    /// <summary>
    /// <see cref="GetSqlType"/> while a statement is read for its whole bind
    /// error report: a source whose typing recorded an error converts to
    /// anything, as real's error-typed operand does, and an illegal conversion
    /// is recorded at <paramref name="at"/> rather than thrown. Shared by CAST
    /// and CONVERT.
    /// </summary>
    internal static SqlType TypeWhileReporting(BindErrorReport report, Expression source, Token? at, SqlType targetType, bool targetReportsNumeric, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var recorded = report.Count;
        var sourceType = source.GetSqlType(batch, resolveColumnType);
        if (report.Count > recorded)
            return targetType;
        try
        {
            return RejectIllegalConversion(source, sourceType, targetType, targetReportsNumeric, batch);
        }
        catch (SimulatedSqlException illegal) when (illegal.Number == 529 && report.Covers(at))
        {
            report.RecordTypeError(illegal, at!.StartIndex);
            return targetType;
        }
    }

    /// <summary>
    /// The compile-time half of Msg 529, shared by CAST and CONVERT: real
    /// settles conversion legality from the two types while it compiles, so
    /// the diagnostic is due here rather than at the first row. Returns the
    /// result type so the two callers stay one expression each. Real names a
    /// literal decimal <c>numeric</c>, as it does a target written
    /// <c>numeric</c>, and a CLR type by its three-part name in
    /// the current database (<c>probe.sys.hierarchyid</c>, probed 2026-09-25
    /// against SQL Server 2025). An encrypted value stays encrypted, as the
    /// target's type.
    /// </summary>
    internal static SqlType RejectIllegalConversion(Expression source, SqlType sourceType, SqlType targetType, bool targetReportsNumeric, BatchContext batch) =>
        sourceType is EncryptedSqlType encrypted ? encrypted.ConvertedTo(targetType, batch.CurrentDatabase.Collation)
        : UndeclaredParameterDeduction.NoteExact(source, targetType) ? ResultStringType(targetType, targetType, batch.CurrentDatabase.Collation) ?? targetType
        : RunsClrTypeCode(sourceType, targetType) && RequireClr(batch) ? targetType
        : sourceType is VectorSqlType sourceVector && targetType is VectorSqlType targetVector && sourceVector.IsFloat16 != targetVector.IsFloat16
            ? throw SimulatedSqlException.VectorBaseTypeConversion(sourceVector.BaseTypeName, targetVector.BaseTypeName)
        : source is not Value { IsUntypedNull: true } && IsIllegalExplicitConversion(sourceType, targetType)
            ? throw SimulatedSqlException.ExplicitConversionNotAllowed(
                ConversionName(sourceType, source, batch),
                targetReportsNumeric && targetType is DecimalSqlType ? "numeric" : ConversionName(targetType, null, batch))
            : ResultStringType(targetType, sourceType, batch.CurrentDatabase.Collation) ?? targetType;

    /// <summary>
    /// Whether converting between the two types runs a user-defined type's
    /// code — its <c>Parse</c>, <c>ToString</c> or XML serialization — which
    /// <c>clr enabled</c> gates, where a binary conversion reads or writes
    /// the stored bytes (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static bool RunsClrTypeCode(SqlType source, SqlType target) =>
        (source is ClrUdtSqlType && (IsCharacterString(target) || target is XmlSqlType))
        || (target is ClrUdtSqlType && (IsCharacterString(source) || source is XmlSqlType));

    // Never true: raises Msg 6263 or lets the conversion's other checks run.
    private static bool RequireClr(BatchContext batch)
    {
        Simulation.RequireClrWhileCompiling(batch);
        return false;
    }

    private static string ConversionName(SqlType type, Expression? source, BatchContext batch) =>
        type is HierarchyIdSqlType or SpatialSqlType ? $"{batch.CurrentDatabase.Name}.sys.{type.SqlServerName}"
        : type is ClrUdtSqlType udt ? udt.Udt.QualifiedName
        : type is DecimalSqlType ? SqlType.OperandName(type, source)
        : SimulatedSqlException.FamilyRootName(type);

    internal override bool ResultReportsNumeric => this.targetReportsNumeric;

    /// <summary>
    /// The bare column this cast converts to the type <paramref name="typeOf"/>
    /// says it already has — a conversion that changes nothing — or null.
    /// </summary>
    internal Reference? ColumnKeptAsIs(Func<MultiPartName, SqlType?> typeOf) =>
        this.Source is Reference column && typeOf(column.ReferencedName) == this.targetType && this.TargetMaxLength is null ? column : null;

    internal override void Describe(NodeShape shape) => shape.Local(this.tryMode).Local(this.targetType).Local(this.TargetMaxLength).Local(this.targetReportsNumeric).Child(this.Source);

    /// <summary>
    /// Collation of a CAST/CONVERT result whose target is a character type.
    /// Real SQL Server (probe-confirmed against SQL Server 2025): a character
    /// source expression's collation and coercibility carry through; a
    /// non-character source yields the database default collation with
    /// coercibility <see cref="Coercibility.CoercibleDefault"/> (so
    /// <c>CAST(int AS varchar)</c> concatenates and compares cleanly with
    /// literals and other database-collation values rather than raising Msg 457
    /// / 468). Returns <see langword="null"/> for non-string targets (nothing to
    /// re-collate). Shared by <see cref="Cast"/> and <c>ConvertExpression</c>.
    /// </summary>
    internal static SqlType? ResultStringType(SqlType targetType, SqlType sourceType, Collation dbCollation)
    {
        if (targetType.Collation is null)
            return null;
        if (sourceType.Collation is not { } sourceCollation)
            return targetType.WithCollation(dbCollation, Coercibility.CoercibleDefault);
        if (SqlType.RefusesCollation(targetType, sourceCollation))
            throw SimulatedSqlException.LegacyLobCollationNotConvertible(sourceCollation);
        // Carrying the source collation through means a conversion never
        // resolves a collation conflict — it inherits one. A Unicode target
        // carries the unresolved marker onward; a varchar target has to name a
        // code page and can't, which real reports as Msg 446 State 20 (spelled
        // CONVERT for a CAST too, probe-confirmed against SQL Server 2025).
        return !SqlType.IsNationalStringCategory(targetType) && UnresolvedCollation.On(sourceType) is { } conflict
            ? throw SimulatedSqlException.UnresolvedCollationInOperation(
                conflict.RightName, conflict.LeftName, conflict.OperatorName, "CONVERT", 20)
            : targetType.WithCollation(sourceCollation, sourceType.Coercibility);
    }

    /// <summary>
    /// The collation half of <see cref="ResultStringType"/>, without interning
    /// a <see cref="SqlType"/>. Needed before the coercion runs, because a
    /// <c>varchar(N)</c> byte budget has to be measured in the code page the
    /// result will carry rather than the parse-time target's.
    /// </summary>
    internal static Collation? ResultCollation(SqlType targetType, SqlType sourceType, Collation dbCollation) =>
        targetType.Collation is null ? null : sourceType.Collation ?? dbCollation;

    /// <summary>
    /// Applies <see cref="ResultStringType"/> to a coerced CAST/CONVERT value,
    /// re-typing it to the character result's collation. Non-string results
    /// pass through unchanged.
    /// </summary>
    internal static SqlValue RecollateStringResult(SqlValue coerced, SqlType targetType, SqlType sourceType, Collation dbCollation)
    {
        var recollated = ResultStringType(targetType, sourceType, dbCollation);
        return recollated is null ? coerced
            : coerced.IsNull ? SqlValue.Null(recollated)
            : recollated is CharSqlType && coerced.Type.Collation!.StorageEncoding != recollated.Collation!.StorageEncoding
                ? SqlValue.FromString(recollated, coerced.AsString)
                : coerced.WithType(recollated);
    }

    internal override string DebugDisplay() =>
        $"{(this.tryMode ? "TRY_CAST" : "CAST")}({this.Source.DebugDisplay()} AS {targetType})";

    internal override Expression? PureConversionOperand => this.Source;

    internal override SqlType? ConversionTarget => this.targetType;

    internal override Expression DescribedOperand(NullabilityContext context) =>
        this.TargetCollection is null && NoOpConversionOperand(this.Source.DescribedOperand(context), context.TypeOf(this), context) is { } column ? column : this;

    internal override bool IsRowIndependent => this.Source.IsRowIndependent;

    private protected override bool IsStructuralConstant => this.Source.IsWrittenConstant;

    /// <summary>
    /// Parses the optional <c>(length)</c> or <c>(precision, scale)</c> spec
    /// after a CAST/CONVERT target type name and resolves the type. The caller
    /// supplies the already-consumed type-name token; the helper advances past
    /// the spec (if any) and leaves <see cref="ParserContext.Token"/> on the
    /// first un-consumed token, ready for the wrapping function's closing
    /// paren. Errors use Msg 243 / 291 with the CAST-context wording.
    /// </summary>
    internal static (SqlType targetType, int? targetMaxLength) ParseTargetTypeSpec(ParserContext context, Name typeName)
    {
        int? declaredMaxLength = null;
        int? declaredScale = null;
        context.MoveNextRequired();

        // CAST takes system types only: a user alias type is refused at state
        // 2, and a qualified name is refused whole unless its schema is sys
        // (probed 2026-09-26 against SQL Server 2025).
        if (context.Token is Operator { Character: '.' })
        {
            var parts = new List<string> { typeName.Value };
            while (context.Token is Operator { Character: '.' })
            {
                if (context.GetNextRequired() is not Name part)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                parts.Add(part.Value);
                typeName = part;
                context.MoveNextRequired();
            }
            if (parts.Count == 2 && context.Batch.TryResolveAliasType(new MultiPartName(parts[0]).WithAddedPart(parts[1]), out var qualifiedAlias)
                && qualifiedAlias.UnderlyingType is ClrUdtSqlType)
            {
                return context.Token is Operator { Character: '(' } ? throw SimulatedSqlException.SyntaxErrorNear(context) : (qualifiedAlias.UnderlyingType, null);
            }
            if (parts.Count != 2 || !string.Equals(parts[0], "sys", StringComparison.OrdinalIgnoreCase))
            {
                var written = string.Join('.', parts);
                throw SimulatedSqlException.CannotFindDataTypeInCast(written, state: context.Batch.TryResolveAliasType(new MultiPartName(parts[0]).WithAddedPart(parts[1]), out _) ? (byte)2 : (byte)1);
            }
            // A vector named so needs no dimension count, and gets 30, where
            // one named alone does (probed 2026-12-27 against SQL Server 2025).
            if (context.Token is not Operator { Character: '(' } && BuiltInToken.Equals(typeName.Value, "vector"))
                declaredMaxLength = 30;
        }
        else if (context.Batch.TryResolveAliasType(new MultiPartName(typeName.Value), out var alias))
        {
            // A CLR user-defined type is the one kind of user type CAST takes.
            return alias.UnderlyingType is ClrUdtSqlType
                ? (context.Token is Operator { Character: '(' } ? throw SimulatedSqlException.SyntaxErrorNear(context) : (alias.UnderlyingType, null))
                : throw SimulatedSqlException.CannotFindDataTypeInCast(typeName.Value, state: 2);
        }

        if (context.Token is Operator { Character: '(' })
        {
            _ = context.GetNextRequired();
            declaredMaxLength = TypeNameSynonyms.ReadFirstTypeArgument(context, columnDefinition: false);
            switch (context.GetNextRequired())
            {
                case Operator { Character: ',' }:
                    _ = context.GetNextRequired();
                    declaredScale = TypeNameSynonyms.ReadSecondTypeArgument(context, typeName);
                    if (context.GetNextRequired() is not Operator { Character: ')' })
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    break;
                case Operator { Character: ')' }:
                    break;
                default:
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            context.MoveNextRequired();
        }

        // A name after the type is the syntax error at it ahead of the type's
        // lookup, PARSE's USING aside (probed 2026-10-21 against SQL Server
        // 2025: `CAST(a AS nosuch varchar(5))` is Msg 102 near 'varchar').
        if (context.Token is Tokens.Name and not UnquotedString { ContextualKeyword: ContextualKeyword.Using })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // Null columnName signals CAST/CONVERT context: errors use Msg 243
        // (unknown type), 291 (length on fixed type), and the
        // "type"/"convert specification" wording for Msg 131 size errors.
        return SqlType.GetByName(typeName, declaredMaxLength, declaredScale, 1, TypeSpecSite.Cast, columnName: null);
    }

    /// <summary>
    /// Whether an explicit <c>CAST</c> / <c>CONVERT</c> out of a legacy LOB type
    /// is one real SQL Server refuses outright with Msg 529 — the payload's
    /// parseability never enters into it, so <c>CAST(&lt;text '5'&gt; AS int)</c>
    /// is rejected as firmly as a non-numeric one. The two LOB families have
    /// different allow-lists (probe-confirmed 2026-07-24):
    /// <list type="bullet">
    /// <item><c>text</c> / <c>ntext</c> convert only within the string family —
    /// <c>char</c> / <c>nchar</c> / <c>varchar</c> / <c>nvarchar</c> /
    /// <c>text</c> / <c>ntext</c> / <c>xml</c>. Since <c>xml</c> is
    /// string-category here, the category test is the whole allow-list;
    /// <c>int</c>, <c>bigint</c>, <c>decimal</c>, <c>float</c>, <c>money</c>,
    /// <c>bit</c>, <c>date</c>, <c>datetime</c>, <c>uniqueidentifier</c>,
    /// <c>varbinary</c> and <c>sql_variant</c> all raise 529.</item>
    /// <item><c>image</c> converts only within the binary family —
    /// <c>varbinary</c> / <c>binary</c> / <c>image</c> / <c>timestamp</c>. Notably <c>xml</c> and
    /// <c>sql_variant</c> raise 529 from <c>image</c> even though <c>xml</c> is
    /// reachable from <c>text</c>.</item>
    /// </list>
    /// <c>TRY_CAST</c> / <c>TRY_CONVERT</c> raise it too rather than returning
    /// NULL — 529 is an illegal conversion, not a conversion failure, and is
    /// deliberately absent from <see cref="IsConversionFailure"/>.
    /// </summary>
    /// <remarks>
    /// This sits on the explicit-CAST seam on purpose. The <em>implicit</em>
    /// path answers with a different error entirely (Msg 206 operand-type clash
    /// for <c>textcol = 5</c>, Msg 402 for <c>textcol = 'x'</c>), so gating
    /// inside the shared <c>SqlValue.CoerceTo</c> would trade one divergence
    /// for another.
    /// </remarks>
    private static bool IsRejectedLegacyLobConversion(SqlType source, SqlType target) =>
        source is TextSqlType or NTextSqlType
            ? !SqlType.IsStringCategory(target)
            : source == SqlType.Image && target is not (VarbinarySqlType or BinarySqlType or ImageSqlType or RowVersionSqlType);

    /// <summary>
    /// Whether real refuses this explicit conversion outright — Msg 529, which
    /// it settles from the two <em>types</em> while compiling, before any value
    /// exists. That is why the gate sits on
    /// <see cref="GetSqlType(BatchContext, Func{MultiPartName, SqlType})"/> as
    /// well as on the value path: a typed NULL raises it, an empty rowset
    /// raises it, and a module body carrying one refuses its own
    /// <c>CREATE</c>.
    /// <para>
    /// The table is the probed one (SQL Server 2025, 2026-08-05: every ordered
    /// pair of the 28 common type names, 284 refusals). Reading it by source
    /// family:
    /// </para>
    /// <list type="bullet">
    /// <item>A <b>numeric</b> source (integer / decimal / money / float / real)
    /// reaches <c>datetime</c> and <c>smalldatetime</c> — the day-count
    /// conversions — but not <c>date</c>, <c>time</c>, <c>datetime2</c> or
    /// <c>datetimeoffset</c>.</item>
    /// <item>A <b>date/time</b> source runs the same rule backwards, with
    /// <c>datetime</c> / <c>smalldatetime</c> the only two that convert to a
    /// number; <c>date</c> and <c>time</c> additionally refuse each other,
    /// having no part in common.</item>
    /// <item><b><c>uniqueidentifier</c></b> and <b><c>xml</c></b> convert only
    /// to and from the string and binary families (<c>xml</c> refusing
    /// <c>sql_variant</c> as well, which <c>uniqueidentifier</c> accepts).</item>
    /// <item>A <b>binary</b> source reinterprets its bytes as any fixed-width
    /// value but not as <c>float</c> / <c>real</c>.</item>
    /// <item>Every source but the ANSI string family refuses <c>image</c>, and
    /// every source but a string refuses <c>text</c> / <c>ntext</c> — the
    /// mirror of the legacy-LOB allow-lists above.</item>
    /// <item>A <b><c>vector</c></b> converts to and from the character strings
    /// and <c>json</c>, and <c>json</c> to and from the character strings and
    /// <c>vector</c>; nothing else.</item>
    /// </list>
    /// Types outside that grid (<c>rowversion</c>, <c>hierarchyid</c>, the
    /// spatial pair, alias types) are not in the table and keep whatever the
    /// value path decides.
    /// </summary>
    internal static bool IsIllegalExplicitConversion(SqlType source, SqlType target)
    {
        if (source == target)
            return false;

        // timestamp converts as the binary(8) it is to the integer, decimal,
        // money, ANSI string, binary and legacy datetime families, image
        // included, and refuses everything else — a Unicode string only as a
        // target (probed 2026-10-02 against SQL Server 2025).
        if (source is RowVersionSqlType)
            return IsRefusedByRowVersion(target) || target is NCharSqlType or NVarcharSqlType or SystemNameSqlType;
        if (target is RowVersionSqlType)
            return IsRefusedByRowVersion(source);

        if (source is TextSqlType or NTextSqlType || source == SqlType.Image)
            return IsRejectedLegacyLobConversion(source, target);

        // A MAX string or binary can't be held by a sql_variant, even
        // explicitly (probed 2026-09-25 against SQL Server 2025).
        if (target is SqlVariantSqlType && source is VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel } or VarbinarySqlType { length: SqlType.MaxLengthSentinel })
            return true;

        // json converts to and from the character strings and vector alone
        // (probed 2026-09-26 against SQL Server 2025).
        if (source is JsonSqlType)
            return target is not (JsonSqlType or VectorSqlType) && !IsCharacterString(target);
        if (target is JsonSqlType)
            return source is not VectorSqlType && !IsCharacterString(source);

        // A vector converts to and from the character strings alone — not a
        // binary, not text / ntext, not sql_variant (probed 2026-09-26 against
        // SQL Server 2025).
        if (source is VectorSqlType)
            return target is not VectorSqlType && !IsCharacterString(target);
        if (target is VectorSqlType)
            return !IsCharacterString(source);

        // A CLR type converts to and from a character string or a binary and
        // nothing else, another CLR type included (probed 2026-09-25 against
        // SQL Server 2025).
        // A user-defined one converts to and from xml too, through the
        // class's XML serialization (probed 2026-09-28).
        if (source is ClrUdtSqlType)
            return !IsCharacterOrBinary(target) && target is not XmlSqlType;
        if (target is ClrUdtSqlType)
            return !IsCharacterOrBinary(source) && source is not XmlSqlType;
        if (source is HierarchyIdSqlType or SpatialSqlType)
            return !IsCharacterOrBinary(target);
        if (target is HierarchyIdSqlType or SpatialSqlType)
            return !IsCharacterOrBinary(source);

        // The legacy LOB targets take the mirror of those allow-lists: only a
        // character source reaches text / ntext (xml, which converts to every
        // other string type, does not), and only an ANSI-character or binary
        // one reaches image.
        if (target is TextSqlType or NTextSqlType)
            return !IsAnsiOrUnicodeString(source);
        if (target == SqlType.Image)
            return !IsAnsiString(source) && source is not (BinarySqlType or VarbinarySqlType);

        if (IsNumeric(source))
            return IsDateOnlyOrTimeFamily(target) || target == SqlType.UniqueIdentifier || target is XmlSqlType;

        // A legacy datetime / smalldatetime is the one date/time source that
        // converts to a number, and the only one a number reaches.
        if (IsDateTimeFamily(source))
        {
            var legacyDateTime = source == SqlType.DateTime || source == SqlType.SmallDateTime;
            return (!legacyDateTime && (IsNumeric(target) || IsIncompatibleDatePart(source, target)))
                || target == SqlType.UniqueIdentifier
                || target is XmlSqlType;
        }

        if (source == SqlType.UniqueIdentifier)
            return IsNumeric(target) || IsDateTimeFamily(target) || target is XmlSqlType;
        if (source is XmlSqlType)
            return IsNumeric(target) || IsDateTimeFamily(target) || target == SqlType.UniqueIdentifier || target is SqlVariantSqlType;
        if (source is SqlVariantSqlType)
            return target is XmlSqlType;
        return source is BinarySqlType or VarbinarySqlType && (target == SqlType.Float || target == SqlType.Real);
    }

    private static bool IsRefusedByRowVersion(SqlType other) =>
        other == SqlType.Float || other == SqlType.Real || other is TextSqlType or NTextSqlType
        || other == SqlType.UniqueIdentifier || IsDateOnlyOrTimeFamily(other)
        || other is SqlVariantSqlType or XmlSqlType or HierarchyIdSqlType or SpatialSqlType or ClrUdtSqlType or JsonSqlType or VectorSqlType;

    private static bool IsCharacterString(SqlType type) =>
        type is VarcharSqlType or NVarcharSqlType or CharSqlType or NCharSqlType or SystemNameSqlType;

    private static bool IsCharacterOrBinary(SqlType type) =>
        type is VarcharSqlType or NVarcharSqlType or CharSqlType or NCharSqlType or SystemNameSqlType or VarbinarySqlType or BinarySqlType;

    /// <summary>The two date/time parts that share nothing: a whole-day value
    /// and a within-day one convert to every other member of the family but
    /// not to each other.</summary>
    private static bool IsIncompatibleDatePart(SqlType source, SqlType target) =>
        (source == SqlType.Date && target is TimeSqlType) || (source is TimeSqlType && target == SqlType.Date);

    private static bool IsNumeric(SqlType type) =>
        SqlType.IsIntegerCategory(type) || type is DecimalSqlType || SqlType.IsMoneyCategory(type)
        || type == SqlType.Float || type == SqlType.Real;

    private static bool IsDateTimeFamily(SqlType type) =>
        type == SqlType.Date || type == SqlType.DateTime || type == SqlType.SmallDateTime
        || type is DateTime2SqlType or TimeSqlType or DateTimeOffsetSqlType;

    private static bool IsDateOnlyOrTimeFamily(SqlType type) =>
        type == SqlType.Date || type is DateTime2SqlType or TimeSqlType or DateTimeOffsetSqlType;

    private static bool IsAnsiString(SqlType type) => type is CharSqlType or VarcharSqlType;

    private static bool IsAnsiOrUnicodeString(SqlType type) =>
        IsAnsiString(type) || type is NCharSqlType or NVarcharSqlType;

    /// <summary>
    /// Converts <paramref name="value"/> to exactly <paramref name="targetType"/>
    /// the way <c>CAST</c> to that type would, cutting a string or binary to
    /// its declared length — the conversion an implicitly typed slot (an
    /// <c>ISNULL</c> replacement, a <c>LAG</c> default) applies.
    /// </summary>
    internal static SqlValue CoerceToDeclared(SqlValue value, SqlType targetType) =>
        ApplyCoercion(value, targetType, DeclaredLength(targetType));

    /// <summary>
    /// The declared length a value converted to <paramref name="type"/> is cut
    /// to, as a <c>CAST</c> to that type would be given it — null where the
    /// type carries none (MAX, unspecified, or not a string / binary type).
    /// </summary>
    internal static int? DeclaredLength(SqlType type) => type switch
    {
        VarcharSqlType { length: > 0 } t => t.length,
        NVarcharSqlType { length: > 0 } t => t.length,
        VarbinarySqlType { length: > 0 } t => t.length,
        CharSqlType { length: > 0 } t => t.length,
        NCharSqlType { length: > 0 } t => t.length,
        BinarySqlType { length: > 0 } t => t.length,
        _ => null,
    };

    /// <summary>
    /// A money value rendered for a fixed-length <c>char</c> / <c>nchar</c> of
    /// <paramref name="length"/>, padded on the left: real right-justifies
    /// money there, and only money (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SqlValue RightJustifiedMoney(SqlValue rendered, SqlValue source, int length) =>
        source.Type.Category == SqlTypeCategory.Money && !rendered.IsNull && rendered.AsString.Length < length
            ? SqlValue.FromString(rendered.Type, rendered.AsString.PadLeft(length))
            : rendered;

    /// <summary>
    /// Runs the value-level coercion shared by CAST and CONVERT: rejects
    /// uniqueidentifier-to-too-narrow-string with the target-specific Msg
    /// 8170 / 8115, then delegates to <see cref="SqlValue.CoerceTo"/>,
    /// rewraps <see cref="OverflowException"/> as the generic Msg 8115, and
    /// finally enforces the narrow-string rules described in
    /// <see cref="EnforceTargetMaxLength"/>.
    /// </summary>
    internal static SqlValue ApplyCoercion(SqlValue value, SqlType targetType, int? targetMaxLength, Collation? budgetCollation = null)
    {
        // What a variant holds converts by its own type's rules, cut to the
        // target's length among them.
        if (value.Type is SqlVariantSqlType && targetType is not SqlVariantSqlType && !value.IsNull)
            value = value.VariantContentFor(targetType);

        if (IsRejectedLegacyLobConversion(value.Type, targetType))
            throw SimulatedSqlException.ExplicitConversionNotAllowed(value.Type, targetType);

        // uniqueidentifier → too-narrow string: SQL Server raises a target-
        // specific error rather than silently truncating. char/varchar use
        // Msg 8170 with its dedicated text; nchar/nvarchar use the generic
        // arithmetic-overflow Msg 8115 (verified against SQL Server 2025: the
        // message names "nvarchar" for both nchar and nvarchar targets).
        // NULLs pass through silently. A MAX target (length sentinel -1) has
        // unbounded width, so it always holds the 36-char form — the `>= 0`
        // guard keeps it out of the too-narrow branch (a plain `< 36` treats
        // the -1 sentinel as narrower than 36 and wrongly raises Msg 8115).
        if (!value.IsNull
            && value.Type == SqlType.UniqueIdentifier
            && (targetMaxLength ?? VarFormOfFixedString(targetType)?.Length) is int max
            && max is >= 0 and < 36)
        {
            if (targetType is VarcharSqlType or CharSqlType)
                throw SimulatedSqlException.InsufficientResultSpaceForUniqueIdentifier();
            if (targetType is NVarcharSqlType or NCharSqlType)
                throw SimulatedSqlException.ArithmeticOverflow("nvarchar");
        }

        // A number into a fixed-length char / nchar overflows exactly as into
        // the var form of the same length — the '*' of an int, the numeric
        // Msg 8115, money's Msg 234, float's Msg 232 — where the padding
        // would otherwise truncate it silently (probed 2026-09-25 against
        // SQL Server 2025).
        if (!value.IsNull
            && value.Type.Category is SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money or SqlTypeCategory.Approximate
            && VarFormOfFixedString(targetType) is var (varTarget, length))
        {
            return RightJustifiedMoney(ApplyCoercion(value, varTarget, length, budgetCollation), value, length).CoerceTo(targetType);
        }

        if (!value.IsNull && value.Type is XmlSqlType && CoerceXmlToSizedTarget(value.AsString, targetType, targetMaxLength) is { } sized)
            return sized;

        var sourceType = value.Type;
        SqlValue coerced;
        try
        {
            // A string's conversion keeps its own collation, so it moves into
            // no other code page here; the result takes it afterwards.
            coerced = value.CoerceTo(budgetCollation is not null && SqlType.IsStringCategory(sourceType) && targetType is VarcharSqlType or CharSqlType
                ? targetType.WithCollation(budgetCollation, targetType.Coercibility)
                : targetType);
        }
        catch (OverflowException)
        {
            // The error is source-type-keyed — int-family sources report the
            // value-bearing Msg 220, float/real Msg 232, money its own
            // per-target splinter — with the generic Msg 8115 for everything
            // the chooser declines (bigint / decimal / smallmoney sources).
            throw SimulatedSqlException.TryConversionOverflow(value, targetType)
                ?? SimulatedSqlException.ArithmeticOverflow(targetType.ToString()!);
        }

        coerced = NarrowToCodePage(coerced, sourceType, budgetCollation);
        return EnforceTargetMaxLength(coerced, targetType, targetMaxLength, value, budgetCollation);
    }

    /// <summary>
    /// An xml instance converted to a string or binary type is refused rather
    /// than cut when it doesn't fit (Msg 6354), counting UTF-16 units into a
    /// string and the byte-order mark plus UTF-16 bytes into a binary, which
    /// is what a binary target holds; a character the target's code page has
    /// no best fit for is Msg 6355 (probed 2026-10-02 against SQL Server
    /// 2025). Returns the converted binary, or null to let the ordinary
    /// coercion convert a string that fits.
    /// </summary>
    private static SqlValue? CoerceXmlToSizedTarget(string text, SqlType targetType, int? targetMaxLength)
    {
        var length = targetType switch
        {
            CharSqlType c => c.length,
            NCharSqlType nc => nc.length,
            BinarySqlType b => b.length,
            _ => targetMaxLength ?? 0,
        };
        if (targetType is VarbinarySqlType or BinarySqlType)
        {
            var bytes = new byte[2 + (text.Length * 2)];
            bytes[0] = 0xFF;
            bytes[1] = 0xFE;
            _ = System.Text.Encoding.Unicode.GetBytes(text, 0, text.Length, bytes, 2);
            return length > 0 && bytes.Length > length ? throw SimulatedSqlException.XmlTooLongForTarget()
                : targetType is BinarySqlType fixedBinary ? SqlValue.FromBinary(fixedBinary, bytes)
                : SqlValue.FromVarbinary((VarbinarySqlType)targetType, bytes);
        }
        if (targetType is not (VarcharSqlType or NVarcharSqlType or CharSqlType or NCharSqlType))
            return null;
        if (length > 0 && text.Length > length)
            throw SimulatedSqlException.XmlTooLongForTarget();
        if (targetType is VarcharSqlType or CharSqlType && !System.Text.Ascii.IsValid(text))
        {
            var encoding = (targetType.Collation ?? Collation.Baseline).StorageEncoding;
            var narrowed = encoding.GetString(encoding.GetBytes(text));
            for (var i = 0; i < narrowed.Length && i < text.Length; i++)
            {
                if (narrowed[i] == '?' && text[i] != '?')
                    throw SimulatedSqlException.XmlCharacterNotInTargetCodePage();
            }
        }
        return null;
    }

    /// <summary>
    /// <see cref="ApplyCoercion"/> as <c>CAST</c> and <c>CONVERT</c> ask it,
    /// which alone cut a national string short of a pair the length would part.
    /// </summary>
    internal static SqlValue ApplyExplicitCoercion(SqlValue value, SqlType targetType, int? targetMaxLength, Collation? budgetCollation) =>
        CutShortOfPair(value, targetType, targetMaxLength) is not { } whole ? ApplyCoercion(value, targetType, targetMaxLength, budgetCollation)
        // A fixed width isn't padded back out.
        : targetType is NCharSqlType ? SqlValue.UnpaddedFixedLength(targetType, whole)
        : ApplyCoercion(SqlValue.FromString(value.Type, whole), targetType, targetMaxLength, budgetCollation);

    /// <summary>
    /// What is left of a sized national string under an <c>_SC</c> name cut to a
    /// national target's length where the cut would part a pair, else null:
    /// <c>CAST(N'a😀' COLLATE Latin1_General_100_CI_AS_SC AS nvarchar(2))</c> is
    /// <c>N'a'</c>. The cut of a MAX string parts it (probed 2026-12-31 against SQL
    /// Server 2025).
    /// </summary>
    private static string? CutShortOfPair(SqlValue value, SqlType targetType, int? targetMaxLength)
    {
        if (value.IsNull || value.Type is not (NVarcharSqlType { length: > 0 } or NCharSqlType) || value.Type.Collation?.IsSupplementaryCharacterAware != true)
            return null;
        var length = targetType is NCharSqlType fixedWidth ? fixedWidth.length : targetType is NVarcharSqlType ? targetMaxLength ?? 0 : 0;
        return length > 0 && value.AsString is var text && text.Length > length && StringScalars.WholeCharacters(text, length, value.Type) is var cut && cut.Length < length
            ? cut
            : null;
    }

    /// <summary>
    /// The var form of a sized <c>char</c> / <c>nchar</c> target and its
    /// length, through which a number converts so it overflows as into the
    /// var form rather than being padded and truncated; null for any other
    /// target.
    /// </summary>
    internal static (SqlType VarTarget, int Length)? VarFormOfFixedString(SqlType targetType)
    {
        var length = targetType switch
        {
            CharSqlType fixedChar => fixedChar.length,
            NCharSqlType fixedNChar => fixedNChar.length,
            _ => 0,
        };
        if (length <= 0)
            return null;
        var collation = targetType.Collation ?? Collation.Baseline;
        return targetType is CharSqlType
            ? (VarcharSqlType.Get(length, collation, targetType.Coercibility), length)
            : (NVarcharSqlType.Get(length, collation, targetType.Coercibility), length);
    }

    /// <summary>
    /// A national string converted to an ANSI type takes the result
    /// collation's code page — best-fit mapping and <c>?</c> included — as
    /// part of the conversion rather than only when stored, so the converted
    /// value compares as the stored one would: probe-confirmed 2026-09-23,
    /// <c>CAST(N'Ā' AS varchar(5)) = 'A'</c> is true, and a
    /// <c>COLLATE Greek_CI_AS</c> source keeps its Greek letters.
    /// </summary>
    private static SqlValue NarrowToCodePage(SqlValue coerced, SqlType sourceType, Collation? budgetCollation)
    {
        if (coerced.IsNull
            || coerced.Type is not (VarcharSqlType or CharSqlType or TextSqlType)
            || !(SqlType.IsNationalStringCategory(sourceType) || sourceType.Category == SqlTypeCategory.DateTime)
            || System.Text.Ascii.IsValid(coerced.AsString))
        {
            return coerced;
        }
        var encoding = (budgetCollation ?? coerced.Type.Collation ?? Collation.Baseline).StorageEncoding;
        return SqlValue.FromString(coerced.Type, encoding.GetString(encoding.GetBytes(coerced.AsString)));
    }

    /// <summary>
    /// Enforces the bounded-target-length rules for variable-length string
    /// (<c>varchar</c> / <c>nvarchar</c>) and binary (<c>varbinary</c>) CAST
    /// targets. The simulator's variable-length string types are stateless
    /// singletons that don't carry their declared length on the SqlType, so
    /// the length check happens here rather than in <see cref="SqlValue.CoerceTo"/>.
    /// Probe-confirmed rules against SQL Server 2025 (2026-05-09):
    /// <list type="bullet">
    /// <item>Strings, <c>varbinary</c>, and date/time-family sources →
    /// silent truncation.</item>
    /// <item><c>tinyint</c> / <c>smallint</c> / <c>int</c> source with a
    /// <c>varchar</c> target whose width can't hold the rendered value →
    /// asterisk fallback (<c>'*'</c>) — a legacy SQL Server quirk specific
    /// to <c>varchar</c>; the <c>nvarchar</c> path raises Msg 8115 instead.</item>
    /// <item><c>bigint</c> / <c>decimal</c> / <c>numeric</c> source → Msg 8115
    /// (with "expression" wording for integer sources, "numeric" wording for
    /// decimal/numeric).</item>
    /// <item><c>money</c> / <c>smallmoney</c> source → Msg 234 with its
    /// dedicated "insufficient result space" wording.</item>
    /// <item><c>float</c> / <c>real</c> source → Msg 232 embedding the
    /// formatted source value.</item>
    /// </list>
    /// Fixed-length <c>char(N)</c> / <c>nchar(N)</c> / <c>binary(N)</c>
    /// targets carry the declared length on the SqlType and are normalized
    /// inside <see cref="SqlValue.FromChar"/> / <see cref="SqlValue.FromNChar"/>
    /// / <see cref="SqlValue.FromBinary"/>; their <paramref name="targetMaxLength"/>
    /// arrives as <c>null</c> from <see cref="SqlType.GetByName"/> and they
    /// short-circuit this method.
    /// </summary>
    internal static SqlValue EnforceTargetMaxLength(SqlValue coerced, SqlType targetType, int? targetMaxLength, SqlValue source, Collation? budgetCollation)
    {
        var sourceType = source.Type;
        if (coerced.IsNull || targetMaxLength is not int max || max <= 0)
            return coerced;

        if (targetType is VarcharSqlType or NVarcharSqlType)
        {
            var text = coerced.AsString;
            // The error wording uses the bare type-family name ("varchar" /
            // "nvarchar") regardless of the target's declared length, so
            // ToString() — which would emit "varchar(5)" — is wrong here.
            var familyName = targetType is NVarcharSqlType ? "nvarchar" : "varchar";
            // nvarchar(N) budgets N UTF-16 code units; varchar(N) budgets N
            // *bytes* of the result collation's code page, which is fewer
            // characters under UTF-8 or a DBCS code page. The budget follows
            // the collation the result will carry — for CAST/CONVERT that is
            // the source's, which the parse-time target type doesn't know.
            // Null encoding means "one unit per char" — nvarchar, and every
            // single-byte code page, which is the overwhelmingly common case
            // and keeps the budget check O(1) rather than a byte-count walk.
            var encoding = targetType is NVarcharSqlType
                ? null
                : (budgetCollation ?? targetType.Collation ?? Collation.Baseline).StorageEncoding;
            if (encoding?.IsSingleByte == true)
                encoding = null;
            if (encoding is null ? text.Length <= max : encoding.GetByteCount(text) <= max)
                return coerced;

            var clipped = encoding is null ? text[..max] : Collation.ClipToByteBudget(text, max, encoding);
            return sourceType.Category switch
            {
                SqlTypeCategory.String or SqlTypeCategory.DateTime
                    => SqlValue.FromString(targetType, clipped),
                SqlTypeCategory.Other when sourceType is VarbinarySqlType or BinarySqlType or ImageSqlType or RowVersionSqlType
                    => SqlValue.FromString(targetType, clipped),
                SqlTypeCategory.Integer when sourceType != SqlType.BigInt && targetType is VarcharSqlType
                    => SqlValue.FromVarchar("*"),
                SqlTypeCategory.Integer
                    => throw SimulatedSqlException.ArithmeticOverflow(familyName),
                // An exact-numeric source names itself and takes state 5 into
                // a varchar / char target, while the Unicode targets take the
                // generic "expression" wording at state 2 — probed both ways.
                SqlTypeCategory.Decimal when targetType is NVarcharSqlType
                    => throw SimulatedSqlException.ArithmeticOverflow(familyName),
                SqlTypeCategory.Decimal
                    => throw SimulatedSqlException.ArithmeticOverflowToTarget(familyName, state: 5),
                SqlTypeCategory.Money
                    => throw SimulatedSqlException.InsufficientResultSpaceForMoney(sourceType, familyName),
                // float / real names its value into a varchar and takes the
                // generic form into an nvarchar (probed 2026-09-25).
                SqlTypeCategory.Approximate when targetType is NVarcharSqlType
                    => throw SimulatedSqlException.ArithmeticOverflow(familyName),
                SqlTypeCategory.Approximate
                    => throw SimulatedSqlException.ArithmeticOverflowForType(familyName, sourceType == SqlType.Real ? source.AsSingle : source.AsDouble, state: 2),
                _ => coerced,
            };
        }

        if (targetType is not VarbinarySqlType || coerced.AsBytes.Length <= max)
            return coerced;
        // A time, datetime2 or datetimeoffset won't be cut short of its layout
        // (a date is; see SqlValue.EncodeModernTemporal).
        return sourceType is TimeSqlType or DateTime2SqlType or DateTimeOffsetSqlType
            ? throw SimulatedSqlException.StringOrBinaryWouldBeTruncatedLegacy(state: 17)
            : SqlValue.FromVarbinary((VarbinarySqlType)targetType, coerced.AsBytes[..max]);
    }

    /// <summary>
    /// The refusals of a conversion to or from <c>vector</c> or <c>json</c>
    /// that <c>TRY_CAST</c> / <c>TRY_CONVERT</c> answer with NULL: malformed or
    /// non-numeric JSON, the wrong dimension count, an element outside
    /// float32, a text form too long for its target (probed 2026-09-26
    /// against SQL Server 2025). A json document's number out of range (Msg
    /// 1007) or nesting too deep (Msg 13645) still raises.
    /// </summary>
    internal static bool IsVectorConversionFailure(int number) => number is 13609 or 13639 or 13670 or 42204 or 42211 or 42241;

    /// <summary>
    /// Whether <c>TRY_CAST</c> / <c>TRY_CONVERT</c> answer NULL for this
    /// failure: every <see cref="IsConversionFailure"/> number, a vector's, a
    /// CLR type's library failure into that type, and a hierarchyid's into a
    /// binary or a Unicode string it doesn't fit — while one into a
    /// <c>char</c> / <c>varchar</c> still raises (probed 2026-10-02 against SQL
    /// Server 2025).
    /// </summary>
    internal static bool TrySwallows(SimulatedSqlException ex, SqlValue source, SqlType target) =>
        (IsConversionFailure(ex.Number) && !source.OutgrowsScalar(target)) || IsVectorConversionFailure(ex.Number)
        || ex.Number is 6207 or 9801
        || (ex.Number == 6522 && (target is ClrUdtSqlType or HierarchyIdSqlType || (source.Type is HierarchyIdSqlType && target is NCharSqlType or NVarcharSqlType)
            // Text that won't read as a spatial value, not bytes (probed
            // 2026-10-05 against SQL Server 2025).
            || (target is SpatialSqlType && SqlType.IsStringCategory(source.Type))));

    /// <summary>
    /// A <c>date</c> into a binary narrower than its three bytes, which
    /// <c>CAST</c> cuts but <c>TRY_CAST</c> / <c>TRY_CONVERT</c> answer NULL for
    /// (probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal static bool TryTruncationFails(SqlValue source, SqlType target) =>
        !source.IsNull && source.Type == SqlType.Date && target is BinarySqlType { length: < 3 } or VarbinarySqlType { length: > 0 and < 3 };

    /// <summary>
    /// Set of <see cref="SimulatedSqlException.Number"/> values that
    /// <c>TRY_CAST</c> / <c>TRY_CONVERT</c> swallow into <c>NULL</c> — the
    /// documented "conversion failed" surface. Anything else (Msg 529
    /// explicit-cast rejection, Msg 243 unknown type, etc.) propagates so
    /// the caller still sees genuine programming errors.
    /// </summary>
    internal static bool IsConversionFailure(int number) => number is
        210    // a binary the legacy date-time layout can't read
        or 220 // ArithmeticOverflowForDataType (integer → tinyint/smallint)
        or 232 // ArithmeticOverflowForType (float/real/money → integer)
        or 234 // InsufficientResultSpaceForMoney
        or 235 // money string syntax
        or 237 // MoneyPastIntegerRange
        or 241 // ConversionFailedDateTimeFromString
        or 242 // ConversionToDateTimeOutOfRange
        or 244 // OverflowConvertingNarrowInt (INT1/INT2)
        or 245 // ConversionFailedFromString
        or 248 // OverflowConvertingToInt
        or 292 // InsufficientResultSpaceForMoney (smallmoney)
        or 293 // smallmoney string syntax
        or 294 // CharToSmallMoneyOverflow
        or 295 // ConversionFailedSmallDateTimeFromString
        or 8114 // ConvertingDataTypeError
        or 8115 // ArithmeticOverflow
        or 8152 // a scale-prefixed date type's layout into too narrow a binary
        or 8169 // ConversionFailedFromStringToUniqueIdentifier
        or 8170 // InsufficientResultSpaceForUniqueIdentifier
        or 6354 // XmlTooLongForTarget
        or 6355 // XmlCharacterNotInTargetCodePage
        or (>= 9400 and <= 9465) // XmlParsingFailed
        or 9807; // InputCharacterStringStyleMismatch
}
