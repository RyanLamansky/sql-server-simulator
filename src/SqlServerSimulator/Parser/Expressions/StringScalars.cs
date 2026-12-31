using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// Shared implicit-coerce helpers for the string scalar expressions
/// (<see cref="Length"/>, <see cref="Lower"/>, <see cref="Upper"/>,
/// <see cref="LeftTrim"/>, <see cref="RightTrim"/>, <see cref="Reverse"/>,
/// <see cref="Left"/>, <see cref="Right"/>, <see cref="Replace"/>). Mirrors
/// the <see cref="MathScalars"/> pattern: centralizes the "non-string
/// operand implicitly casts to varchar" rule that real SQL Server applies
/// to every string scalar. Probe-confirmed against SQL Server 2025
/// (2026-05-22): <c>LOWER(12345)</c> / <c>LEN(CAST('2024-01-15' AS DATE))</c>
/// / <c>REPLACE(CAST('2024-01-15' AS DATE), '-', '/')</c> all parse, with
/// the result column reading as <c>varchar</c> regardless of the source
/// family (integer, decimal, float, money, date/time).
/// </summary>
internal static class StringScalars
{
    /// <summary>
    /// Returns <paramref name="value"/> typed at a string family, applying
    /// SQL Server's implicit-cast rule when the input isn't already a
    /// string. Numeric / date-time / uniqueidentifier sources flow through
    /// <see cref="SqlValue.CoerceTo"/> targeting <c>varchar</c> in the
    /// active database's collation — same path real SQL Server uses to
    /// render the value before applying the surrounding string function.
    /// Source families outside this set (varbinary, xml, spatial, table
    /// types) raise Msg 8116 via
    /// <see cref="SimulatedSqlException.InvalidArgumentDataType"/> so the
    /// caller surfaces the same error wording real SQL Server uses for
    /// genuinely-unsupported operands.
    /// </summary>
    public static SqlValue CoerceToVarchar(SqlValue value, BatchContext batch, string functionLowerName, int argumentIndex = 1, bool allowLegacyLob = false)
    {
        // The legacy LOB text types are string-category but a string function
        // refuses one, raising Msg 8116 that names the function and argument
        // (probe-confirmed 2026-07-31 across LEN / LEFT / RIGHT / UPPER /
        // LOWER / LTRIM / REVERSE / REPLACE / SUBSTRING / STUFF / CHARINDEX).
        // The exception is an argument that is searched rather than
        // transformed — CHARINDEX's haystack takes an ntext document happily —
        // which opts out via <paramref name="allowLegacyLob"/>.
        RejectLegacyLobInCoercion(value.Type, functionLowerName, argumentIndex, allowLegacyLob);
        if (SqlType.IsStringCategory(value.Type))
            return value;
        if (!IsCoerceableToVarchar(value.Type))
            throw SimulatedSqlException.InvalidArgumentDataType(value.Type.SqlServerName, argumentIndex, functionLowerName);
        var target = VarcharSqlType.Get(0, batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault);
        return value.CoerceTo(target);
    }

    /// <summary>
    /// <see cref="CoerceToVarchar"/> for an argument beside others that may
    /// make the result <paramref name="national"/>: a binary's bytes are then
    /// UTF-16's, two to a character (probed 2026-12-30 against SQL Server
    /// 2025: <c>REPLACE(0x4142, N'A', N'C')</c> is one character).
    /// </summary>
    public static SqlValue CoerceToText(SqlValue value, bool national, BatchContext batch, string functionLowerName, int argumentIndex = 1) =>
        national && value.Type is VarbinarySqlType or BinarySqlType
            ? value.CoerceTo(SqlType.NVarchar)
            : CoerceToVarchar(value, batch, functionLowerName, argumentIndex);

    /// <summary>
    /// Raises Msg 8116 when <paramref name="value"/> carries one of the legacy
    /// LOB types, naming the type, the 1-based <paramref name="argumentIndex"/>
    /// and <paramref name="functionLowerName"/>. Companion to
    /// <see cref="CoerceToVarchar"/> for the string scalars that read their
    /// argument through <see cref="SqlValue.CoerceTo"/> directly instead of
    /// through the shared coercion helper. Probe-confirmed 2026-07-31 across
    /// TRIM / ASCII / UNICODE / SOUNDEX / DIFFERENCE / TRANSLATE / PATINDEX /
    /// STRING_ESCAPE / STRING_AGG.
    /// <para><paramref name="allowAnsiText"/> covers <c>DIFFERENCE</c>, the one
    /// member of the family whose argument takes a <c>text</c> column — real
    /// converts it to <c>varchar</c> implicitly and refuses only <c>ntext</c>
    /// and <c>image</c>, where its own <c>SOUNDEX</c> refuses all three.</para>
    /// </summary>
    public static void RejectLegacyLob(SqlValue value, string functionLowerName, int argumentIndex = 1, bool allowAnsiText = false) =>
        RejectLegacyLobType(value.Type, functionLowerName, argumentIndex, allowAnsiText);

    /// <summary>
    /// Type-level form of <see cref="RejectLegacyLob"/>, so the gate can run
    /// off a static type as well as a runtime value. Real SQL Server binds the
    /// rule while compiling — probe-confirmed that <c>SELECT LEN(nt) FROM t</c>
    /// raises on an empty rowset, inside a never-taken branch, and at
    /// <c>CREATE</c> of a module whose body carries it — and the two callers
    /// share this body so the compile-time and per-value gates can't drift.
    /// </summary>
    /// <para>An <c>xml</c>, <c>json</c> or <c>sql_variant</c> argument is
    /// refused the same way by every string scalar (probed 2026-09-25 and, for
    /// json, 2026-09-26 against SQL Server 2025), so the gate takes those
    /// as well.</para>
    public static void RejectLegacyLobType(SqlType type, string functionLowerName, int argumentIndex = 1, bool allowAnsiText = false)
    {
        if (type is NTextSqlType or ImageSqlType or XmlSqlType or JsonSqlType or SqlVariantSqlType || (!allowAnsiText && type is TextSqlType))
            throw SimulatedSqlException.InvalidArgumentDataType(type.SqlServerName, argumentIndex, functionLowerName);
    }

    /// <summary>
    /// The legacy-LOB half of <see cref="CoerceToVarchar"/>'s gate, split out
    /// so the compile-time path applies exactly the same rule. Narrower than
    /// <see cref="RejectLegacyLobType"/>: the coercing sites refuse
    /// <c>text</c> / <c>ntext</c> and leave <c>image</c> to the
    /// coerceable-family check that follows it at runtime. An <c>xml</c> or
    /// <c>sql_variant</c> is refused alongside them, except by an argument
    /// that takes a legacy LOB, which converts to <c>varchar</c> and so
    /// raises the Msg 257 that conversion does (probed 2026-09-25:
    /// <c>CHARINDEX('a', &lt;xml&gt;)</c>).
    /// </summary>
    public static void RejectLegacyLobInCoercion(SqlType type, string functionLowerName, int argumentIndex = 1, bool allowLegacyLob = false)
    {
        if (type is XmlSqlType or JsonSqlType or SqlVariantSqlType)
        {
            throw allowLegacyLob
                ? SimulatedSqlException.ImplicitConversionNotAllowed(type.SqlServerName, "varchar")
                : SimulatedSqlException.InvalidArgumentDataType(type.SqlServerName, argumentIndex, functionLowerName);
        }
        if (!allowLegacyLob && (type is TextSqlType or NTextSqlType))
            throw SimulatedSqlException.InvalidArgumentDataType(type.SqlServerName, argumentIndex, functionLowerName);
    }

    /// <summary>
    /// Compile-time argument bind for a string scalar's
    /// <see cref="Expression.GetSqlType"/> override: resolves the argument's
    /// static type — which is what carries an unknown column's Msg 207 out of
    /// a predicate — and applies <see cref="RejectLegacyLobType"/> to it.
    /// Returns the resolved type so the caller can derive its result from it.
    /// </summary>
    public static SqlType BindArgument(Expression argument, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, string functionLowerName, int argumentIndex = 1, bool allowAnsiText = false, bool propagatesUnresolvedCollation = false) =>
        BindArgumentType(argument.GetSqlType(batch, resolveColumnType), functionLowerName, argumentIndex, allowAnsiText, propagatesUnresolvedCollation);

    /// <summary>
    /// <see cref="BindArgument"/> over a type the caller already resolved, for
    /// a built-in that inspects its arguments' types before binding them: each
    /// argument's <see cref="Expression.GetSqlType"/> runs once, which keeps a
    /// deeply nested chain (thirty-odd <c>REPLACE</c>s around one value)
    /// linear rather than doubling per level.
    /// </summary>
    public static SqlType BindArgumentType(SqlType type, string functionLowerName, int argumentIndex = 1, bool allowAnsiText = false, bool propagatesUnresolvedCollation = false)
    {
        // A vector converts to no string implicitly (probed 2026-09-26 against
        // SQL Server 2025, LEN / LEFT / CHARINDEX).
        VectorArguments.RejectVector(type, functionLowerName, argumentIndex, 1);
        RejectLegacyLobType(type, functionLowerName, argumentIndex, allowAnsiText);
        if (!propagatesUnresolvedCollation)
            RequireSettledCollation(type, functionLowerName);
        return type;
    }

    /// <summary>
    /// The compile-time rule for an argument a built-in reads as text without
    /// converting anything to get there — <c>STRING_ESCAPE</c>, <c>ISJSON</c>,
    /// <c>JSON_VALUE</c>, <c>COMPRESS</c> and the subjects of
    /// <c>SUBSTRING</c> / <c>PATINDEX</c> / <c>TRIM</c>: a string (<c>xml</c>
    /// aside), a binary where <paramref name="acceptsBinary"/> says, a legacy
    /// LOB where <paramref name="acceptsLegacyLob"/> says, and otherwise Msg
    /// 8116 naming the type as real spells it (<c>numeric</c> for a literal,
    /// probed 2026-09-25 against SQL Server 2025). A bare <c>NULL</c> passes;
    /// the functions that refuse one do so while parsing.
    /// </summary>
    public static SqlType RequireStringArgument(Expression argument, SqlType type, string functionName, int argumentIndex, bool acceptsBinary = false, bool acceptsLegacyLob = true)
    {
        var accepted = type switch
        {
            TextSqlType or NTextSqlType => acceptsLegacyLob,
            ImageSqlType => acceptsLegacyLob && acceptsBinary,
            BinarySqlType or VarbinarySqlType => acceptsBinary,
            _ when type == SqlType.RowVersion => acceptsBinary && functionName == "substring",
            XmlSqlType => false,
            _ => SqlType.IsStringCategory(type),
        };
        return accepted || Expression.IsUntypedNullLiteral(argument)
            ? type
            : throw SimulatedSqlException.InvalidArgumentDataType(SqlType.OperandName(type, argument), argumentIndex, functionName);
    }

    /// <summary>
    /// Raises Msg 4191 when a string scalar's argument arrived carrying an
    /// unresolved collation — the gate for a function that has to know which
    /// collation it is operating under. Probe-confirmed against SQL Server 2025
    /// across LEN / UPPER / LOWER / LTRIM / RTRIM / TRIM / SUBSTRING /
    /// CHARINDEX / PATINDEX / REPLACE / REVERSE / STUFF / LEFT / RIGHT /
    /// SOUNDEX / DIFFERENCE / TRANSLATE / UNICODE / STRING_AGG, each naming
    /// itself and nothing else.
    /// <para>Its complement is the set that only moves characters around and
    /// so propagates the conflict outward instead — <c>REPLICATE</c>,
    /// <c>STRING_ESCAPE</c>, <c>QUOTENAME</c>, <c>SPACE</c>, plus the ones that
    /// never look at collation at all (<c>DATALENGTH</c>, <c>ASCII</c>,
    /// <c>HASHBYTES</c>, <c>FORMAT</c>) — where the conflict travels on to
    /// whatever consumes the result (probe-confirmed the same way).</para>
    /// <para>The name is the function's own, which is already how the Msg 8116
    /// gate spells it — including real's one against-the-grain case, where
    /// <c>TRIM</c> reports <c>Trim</c> capitalized and every sibling is
    /// lower-case.</para>
    /// </summary>
    public static void RequireSettledCollation(SqlType type, string operationName) =>
        UnresolvedCollation.Require(type, operationName);

    /// <summary>
    /// <see cref="BindArgument"/> for the two-argument <c>LTRIM</c> /
    /// <c>RTRIM</c> shape: the source is argument 1 and the optional character
    /// set argument 2, mirroring <see cref="ResolveTrimCharacters"/>'s runtime
    /// gate. Returns the result's type, a bare NULL source's as
    /// <see cref="BindSource"/> reads it.
    /// </summary>
    public static SqlType BindTrimmed(Expression source, Expression? trimChars, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, string functionLowerName)
    {
        var type = BindSource(source, batch, resolveColumnType, functionLowerName, coerced: false);
        if (trimChars is null)
            return ResolveRewrittenType(type, batch);
        var trimmedType = BindArgument(trimChars, batch, resolveColumnType, functionLowerName, argumentIndex: 2);
        RequireResolvableCollations(functionLowerName, type, trimmedType);
        return ResolveRewrittenType(type, batch, trimmedType);
    }

    /// <summary>
    /// <see cref="BindArgument"/> for an argument whose runtime path goes
    /// through <see cref="CoerceToVarchar"/> rather than
    /// <see cref="RejectLegacyLob"/>, so it applies that site's narrower gate.
    /// </summary>
    public static SqlType BindCoercedArgument(Expression argument, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, string functionLowerName, int argumentIndex = 1, bool propagatesUnresolvedCollation = false)
    {
        var type = argument.GetSqlType(batch, resolveColumnType);
        RejectLegacyLobInCoercion(type, functionLowerName, argumentIndex);
        if (!propagatesUnresolvedCollation)
            RequireSettledCollation(type, functionLowerName);
        return type;
    }

    /// <summary>
    /// Narrows a scalar function's integer argument — a length, position,
    /// count, index or code point — to <c>int</c>. A value outside int range
    /// raises Msg 8115 the way real does, instead of leaking .NET's
    /// <see cref="OverflowException"/>. Probe-confirmed 2026-07-31 for
    /// SUBSTRING / CHARINDEX / STUFF / REPLICATE / SPACE / CHOOSE / CHAR /
    /// NCHAR alongside the LEFT / RIGHT pair that first needed it.
    /// </summary>
    public static int CoerceLengthArgument(SqlValue count) => ScalarArguments.CoerceToInt(count);

    /// <summary>
    /// <see cref="CoerceLengthArgument(SqlValue)"/> for a position or length in
    /// a value of <paramref name="textType"/>: a MAX-typed one is counted in
    /// <c>bigint</c>, so a number past <c>int</c> lies past its end rather than
    /// overflowing (probed 2026-12-30 against SQL Server 2025 for SUBSTRING,
    /// STUFF, LEFT, RIGHT and CHARINDEX).
    /// </summary>
    public static int CoerceLengthArgument(SqlValue count, SqlType textType) =>
        SqlType.IsMaxLength(textType) && (count.Type is DecimalSqlType || count.Type == SqlType.BigInt)
            ? (int)Math.Clamp(count.CoerceTo(SqlType.BigInt).AsInt64, -int.MaxValue, int.MaxValue)
            : ScalarArguments.CoerceToInt(count);

    /// <summary>
    /// The result type of a function that rewrites its string argument's
    /// characters — UPPER / LOWER / LTRIM / RTRIM / TRIM / REVERSE: a
    /// fixed-width <c>char(n)</c> / <c>nchar(n)</c> argument comes back as
    /// <c>varchar(n)</c> / <c>nvarchar(n)</c>, which is what lets a trim shed
    /// the padding (probed 2026-09-30 against SQL Server 2025); any other
    /// type is <see cref="ResolveResultType"/>'s answer. Trimming the
    /// characters of an <c>nvarchar</c> (<paramref name="trimmedType"/>) from a
    /// <c>varchar</c> makes the result <c>nvarchar</c> of the same length
    /// (probed 2026-12-30).
    /// </summary>
    public static SqlType ResolveRewrittenType(SqlType sourceType, BatchContext batch, SqlType? trimmedType) =>
        ResolveRewrittenType(sourceType, batch) is VarcharSqlType narrow && trimmedType is not null && SqlType.IsNationalStringCategory(trimmedType)
            ? NVarcharSqlType.Get(narrow.length == SqlType.MaxLengthSentinel ? SqlType.MaxLengthSentinel : Math.Min((int)narrow.length, 4000), narrow.Collation, narrow.Coercibility)
            : ResolveRewrittenType(sourceType, batch);

    /// <inheritdoc cref="ResolveRewrittenType(SqlType, BatchContext, SqlType?)"/>
    public static SqlType ResolveRewrittenType(SqlType sourceType, BatchContext batch) => sourceType switch
    {
        CharSqlType fixedChar => VarcharSqlType.Get(fixedChar.length, fixedChar.Collation, fixedChar.Coercibility),
        NCharSqlType fixedNChar => NVarcharSqlType.Get(fixedNChar.length, fixedNChar.Collation, fixedNChar.Coercibility),
        _ => ResolveResultType(sourceType, batch),
    };

    /// <summary>
    /// Returns the projection-schema string type for a string scalar
    /// applied to an input typed at <paramref name="sourceType"/>. String
    /// sources pass through (the function preserves the input type);
    /// implicit-castable sources promote to <c>varchar</c> in the active
    /// database collation, matching the runtime coercion in
    /// <see cref="CoerceToVarchar"/>; everything else passes through (the
    /// runtime path raises the same Msg 8116 at that point — projection
    /// schema only needs to be roughly correct since the value never
    /// materializes).
    /// </summary>
    /// <remarks>
    /// A <c>sysname</c> source is the <c>nvarchar(128)</c> it aliases (probed
    /// 2026-10-18 against SQL Server 2025: <c>UPPER(name)</c> describes with no
    /// user type, <c>LEFT(name, 3)</c> as <c>nvarchar(3)</c>).
    /// </remarks>
    public static SqlType ResolveResultType(SqlType sourceType, BatchContext batch) =>
        sourceType is SystemNameSqlType sysname ? NVarcharSqlType.Get(128, sysname.Collation, sysname.Coercibility)
        : SqlType.IsStringCategory(sourceType) || !IsCoerceableToVarchar(sourceType)
            ? sourceType
            : VarcharSqlType.Get(ConvertedWidth(sourceType), batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault);

    /// <summary>
    /// The width a value of <paramref name="type"/> has once it converts to a
    /// string — the width a string scalar over a non-string argument reports
    /// (<c>UPPER(12)</c> is <c>varchar(12)</c>, <c>LEFT(&lt;date&gt;, 50)</c>
    /// <c>varchar(40)</c>, <c>REPLICATE(0x4142, 3)</c> <c>varchar(6)</c>) and the
    /// width a <c>CONCAT</c> argument contributes. A string type contributes its
    /// declared length, a binary its byte length (a <c>varbinary(max)</c>
    /// <see cref="SqlType.MaxLengthSentinel"/>), and the fixed-width types their
    /// conversion maxima: bit 1, tinyint 4, smallint 6, int 12, bigint 24,
    /// real / float 23, money / smallmoney 40, decimal / numeric 41, the date
    /// and time types, uniqueidentifier and rowversion 40 (probed 2026-07-22,
    /// 2026-10-01 and 2026-12-30 against SQL Server 2025). A var-family string or binary of no
    /// declared length answers 0.
    /// </summary>
    public static int ConvertedWidth(SqlType type) => type switch
    {
        VarcharSqlType v => v.length,
        NVarcharSqlType nv => nv.length,
        CharSqlType c => c.length,
        NCharSqlType nc => nc.length,
        VarbinarySqlType vb => vb.length,
        BinarySqlType b => b.length,
        SystemNameSqlType => 128,
        _ when type == SqlType.Bit => 1,
        _ when type == SqlType.TinyInt => 4,
        _ when type == SqlType.SmallInt => 6,
        _ when type == SqlType.Int32 => 12,
        _ when type == SqlType.BigInt => 24,
        _ => type.Category switch
        {
            SqlTypeCategory.Approximate => 23,
            SqlTypeCategory.Decimal => 41,
            SqlTypeCategory.DateTime => 40,
            SqlTypeCategory.Money => 40,
            SqlTypeCategory.UniqueIdentifier => 40,
            _ when type == SqlType.RowVersion => 40,
            _ => 0,
        },
    };

    /// <summary>
    /// <see cref="BindArgument"/> / <see cref="BindCoercedArgument"/> for the
    /// string a scalar transforms — the operand its result is typed from. A bare
    /// <c>NULL</c> there has no type of its own and reads as <c>varchar(1)</c>,
    /// so <c>UPPER(NULL)</c> and <c>LEFT(NULL, 5)</c> are <c>varchar(1)</c> and
    /// <c>REPLICATE(NULL, 2)</c> <c>varchar(2)</c> (probed 2026-10-01 against
    /// SQL Server 2025).
    /// </summary>
    public static SqlType BindSource(Expression argument, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, string functionLowerName, bool coerced, bool propagatesUnresolvedCollation = false)
    {
        var type = coerced
            ? BindCoercedArgument(argument, batch, resolveColumnType, functionLowerName, propagatesUnresolvedCollation: propagatesUnresolvedCollation)
            : BindArgument(argument, batch, resolveColumnType, functionLowerName, propagatesUnresolvedCollation: propagatesUnresolvedCollation);
        return Expression.IsUntypedNullLiteral(argument)
            ? VarcharSqlType.Get(1, batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault)
            : type;
    }

    /// <summary>
    /// Clips a string a scalar or operator built past its result's bound — a
    /// <c>+</c> / <c>||</c> / <c>CONCAT</c> / <c>CONCAT_WS</c> / <c>REPLACE</c> /
    /// <c>STUFF</c> / <c>REGEXP_REPLACE</c> result whose type isn't MAX — to
    /// the family maximum, 8000 for the <c>varchar</c> family and 4000 for
    /// <c>nvarchar</c>. Real truncates silently rather than raising Msg 8152:
    /// <c>REPLICATE('a', 8000) + 'b'</c> is 8000 bytes long (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// The cap counts bytes, and cuts no character in half under an <c>_SC</c>
    /// name (probed 2026-12-31 against SQL Server 2025).
    /// </remarks>
    public static string ClipToFamilyCap(string value, SqlType resultType)
    {
        if (IsMaxForm(resultType))
            return value;
        var cap = FamilyCap(resultType);
        return SqlType.IsNationalStringCategory(resultType) || resultType.Collation is null || resultType.Collation.StorageEncoding.IsSingleByte
            ? value.Length <= cap ? value : WholeCharacters(value, cap, resultType)
            : value.Length * 3L <= cap ? value : Collation.ClipToByteBudget(value, cap, resultType.Collation.StorageEncoding);
    }

    /// <summary>The first <paramref name="units"/> code units of <paramref name="value"/>, less the character they would part where <paramref name="type"/>'s collation counts whole ones.</summary>
    internal static string WholeCharacters(string value, int units, SqlType type) =>
        SqlType.IsNationalStringCategory(type) ? SupplementaryCharacters.Of(type).Fitting(value, units) : value[..units];

    /// <summary>
    /// Resolves the trim-character set for the two-argument <c>LTRIM</c> /
    /// <c>RTRIM</c> forms. A missing second argument returns
    /// <see langword="null"/>, which is the caller's signal to take the legacy
    /// one-argument space strip; a SQL NULL argument comes back as a NULL
    /// <see cref="SqlValue"/> and makes the whole call NULL (probe-confirmed
    /// against SQL Server 2025). A legacy LOB set raises Msg 8116 naming
    /// argument 2, the position the character set occupies in both functions;
    /// any other type reads as the <c>varchar</c> it converts to (probed
    /// 2026-09-25: <c>LTRIM('a', 0x41)</c> is empty).
    /// </summary>
    public static SqlValue? ResolveTrimCharacters(Expression? trimChars, RuntimeContext runtime, string functionLowerName)
    {
        if (trimChars is null)
            return null;
        var value = trimChars.Run(runtime);
        RejectLegacyLob(value, functionLowerName, argumentIndex: 2);
        return SqlType.IsStringCategory(value.Type) ? value : value.CoerceTo(VarcharSqlType.Get(0, runtime.Batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault));
    }

    /// <summary>
    /// Strips the characters of <paramref name="set"/> from
    /// <paramref name="text"/>, comparing each candidate character under
    /// <paramref name="collation"/>. The set is a set, not a substring:
    /// <c>TRIM('ab' FROM 'abxba')</c> is <c>x</c>.
    /// <para>Probe-confirmed against SQL Server 2025 that the comparison is the
    /// collation's — <c>TRIM(N'e' FROM N'café')</c> is <c>caf</c> under an
    /// <c>_AI</c> collation, <c>TRIM(N'E' FROM N'cafe')</c> is <c>caf</c> under
    /// a <c>_CI</c> one, and a set of <c>N' '</c> strips an ideographic space
    /// under a width-insensitive one. The input is walked one code unit at a
    /// time, so a combining mark is its own candidate.</para>
    /// </summary>
    public static string TrimUnderCollation(string text, string set, Collation collation, bool leading, bool trailing)
    {
        var matcher = new Collation.ElementMatcher(collation, set);
        var start = 0;
        var end = text.Length;
        while (leading && start < end && matcher.IndexOf(text.AsSpan(start, 1)) >= 0)
            start++;
        while (trailing && end > start && matcher.IndexOf(text.AsSpan(end - 1, 1)) >= 0)
            end--;
        return text[start..end];
    }

    /// <summary>
    /// The legacy one-argument <c>LTRIM</c> / <c>RTRIM</c> / <c>TRIM</c> strip,
    /// which is <strong>not</strong> collation-driven: real removes U+0020 and
    /// nothing else, so an ideographic space survives a bare <c>TRIM</c> even
    /// under a width-insensitive collation where the two-argument form's
    /// <c>N' '</c> set removes it (probe-confirmed — the one place the two
    /// forms disagree).
    /// </summary>
    public static string TrimSpaces(string text, bool leading, bool trailing)
    {
        var start = 0;
        var end = text.Length;
        while (leading && start < end && text[start] == ' ')
            start++;
        while (trailing && end > start && text[end - 1] == ' ')
            end--;
        return text[start..end];
    }

    private static bool IsCoerceableToVarchar(SqlType type) =>
        SqlType.IsIntegerCategory(type)
            || type is DecimalSqlType
            || SqlType.IsMoneyCategory(type)
            || SqlType.IsApproximateNumericCategory(type)
            || SqlType.IsDateTimeCategory(type)
            || type == SqlType.UniqueIdentifier
            || type is VarbinarySqlType or BinarySqlType || type == SqlType.RowVersion;

    /// <summary>
    /// The family maximum width — 4000 for the national (nvarchar / nchar)
    /// family, 8000 for CP1252 (varchar / char) — used to cap length-deriving
    /// string scalars (<c>REPLICATE</c> / <c>SPACE</c> / <c>STUFF</c>) whose
    /// result can grow past the operand width.
    /// </summary>
    public static int FamilyCap(SqlType type) =>
        type is NVarcharSqlType or NCharSqlType ? 4000 : 8000;

    /// <summary>
    /// True when <paramref name="type"/> carries unbounded length (a
    /// <c>varchar(MAX)</c> / <c>nvarchar(MAX)</c> or a <c>text</c> / <c>ntext</c>
    /// LOB), in which case a length-deriving scalar propagates MAX-ness rather
    /// than computing a bounded width.
    /// </summary>
    public static bool IsMaxForm(SqlType type) =>
        type.IsLob
            || type is VarcharSqlType { length: SqlType.MaxLengthSentinel }
            || type is NVarcharSqlType { length: SqlType.MaxLengthSentinel };

    /// <summary>
    /// Declared width of a bounded var / fixed string type, or 0 for the
    /// length-unspecified sentinel and any non-simple-string type. MAX-form
    /// callers are expected to branch on <see cref="IsMaxForm"/> first.
    /// </summary>
    public static int DeclaredWidth(SqlType type) => type switch
    {
        VarcharSqlType v when v.length > 0 => v.length,
        NVarcharSqlType nv when nv.length > 0 => nv.length,
        CharSqlType c => c.length,
        NCharSqlType nc => nc.length,
        _ => 0,
    };

    /// <summary>
    /// The value of a length / count / position argument that real folds while
    /// compiling, so a length-deriving scalar can report the width SQL Server
    /// does. Real folds a written constant whose type is exactly <c>int</c> —
    /// a literal, <c>(2)</c>, <c>1 + 1</c>, <c>-(-2)</c>, <c>CAST(2 AS int)</c>,
    /// <c>ABS(-2)</c>, <c>LEN('ab')</c> — and nothing else: a decimal
    /// (<c>2.0</c>), a <c>bigint</c> or <c>tinyint</c> and a binary leave the
    /// width at the container (probed 2026-10-01 against SQL Server 2025). The
    /// value may be negative; a NULL or a fold that raises answers
    /// <see langword="null"/>. Callers fold once, while parsing.
    /// </summary>
    public static int? FoldCount(Expression expression, BatchContext batch)
    {
        if (Expression.IsUntypedNullLiteral(expression) || !expression.IsWrittenConstant)
            return null;
        try
        {
            if (expression.GetSqlType(batch, static _ => throw new NotSupportedException()) != SqlType.Int32)
                return null;
        }
        catch (Exception e) when (e is SimulatedSqlException or NotSupportedException)
        {
            return null;
        }
        return ConstantFolding.TryFold(expression, batch, out var folded) && !folded.IsNull
            ? folded.CoerceTo(SqlType.Int32).AsInt32
            : null;
    }

    /// <summary>
    /// True when <paramref name="expression"/> is a numeric literal whose value
    /// is negative — the shape SQL Server settles while compiling, raising
    /// Msg 536 before a row is read. A non-constant, non-numeric or
    /// non-negative operand returns <see langword="false"/> and leaves the
    /// diagnostic to the per-value check, which reports Msg 537 instead.
    /// </summary>
    public static bool IsConstantNegativeCount(Expression expression) =>
        Expression.IntegerLiteralValue(expression) is < 0;

    /// <summary>
    /// The text <paramref name="value"/> carries into <paramref name="collation"/>:
    /// a <c>char</c> / <c>varchar</c> value under another code page's collation
    /// converts there as a comparison converts it — best fit or <c>?</c>,
    /// within its own declared byte budget — so a <c>varchar(1)</c>
    /// <c>'ä'</c> searched for under a <c>_UTF8</c> collation reads empty
    /// (probed 2026-10-06 against SQL Server 2025 over <c>CHARINDEX</c>,
    /// <c>PATINDEX</c>, <c>REPLACE</c> and <c>LIKE</c>, either operand).
    /// </summary>
    public static string TextUnder(SqlValue value, Collation collation) =>
        value.Type is VarcharSqlType or CharSqlType && value.Type.Collation is { } own && own.StorageEncoding != collation.StorageEncoding
            ? value.CoerceTo(value.Type.WithCollation(collation, value.Type.Coercibility)).AsString
            : value.AsString;

    /// <summary>
    /// The collation a character-matching scalar (<see cref="CharIndex"/>,
    /// <see cref="Replace"/>, <see cref="Translate"/>, the <c>TRIM</c> family,
    /// <c>STRING_SPLIT</c>) searches under, given its operands. SQL Server
    /// matches under the collation its arguments resolve to, so an explicit
    /// <c>COLLATE</c> on <em>any</em> argument decides the whole call —
    /// `REPLACE(name, 'r. r.', '' COLLATE …_CS_AS)` leaves a differently-cased
    /// match alone (probe-confirmed, and the shape ORMs emit to force a
    /// case-sensitive replace on a case-insensitive database), and so does a
    /// <c>COLLATE</c> written on <c>TRANSLATE</c>'s translation list or on
    /// <c>STRING_SPLIT</c>'s separator.
    /// </summary>
    /// <remarks>
    /// The resolved collation drives the whole comparison — case, accent,
    /// kanatype and width — through <c>Collation.IndexOf</c>, the same
    /// primitive <c>LIKE</c> matches literal runs with.
    /// <para>Allocation-free per call: the operand list is a
    /// <c>params ReadOnlySpan</c> rather than an array, and the fold carries a
    /// <c>(Collation, Coercibility)</c> accumulator through
    /// <c>Collation.Resolve(Collation, Coercibility, SqlType)</c> rather
    /// than synthesizing a throwaway <see cref="SqlType"/> per step — both
    /// would otherwise cost per row on a string-scalar hot path.</para>
    /// </remarks>
    public static Collation CollationFor(BatchContext batch, params ReadOnlySpan<SqlType> operands)
    {
        var resolved = operands.Length == 0 ? null : operands[0].Collation;
        var coercibility = operands.Length == 0 ? Coercibility.CoercibleDefault : operands[0].Coercibility;
        for (var i = 1; i < operands.Length; i++)
        {
            if (Collation.Resolve(resolved ?? Collation.Baseline, coercibility, operands[i]) is not { } step)
            {
                // Unresolvable peers are refused while compiling
                // (RequireResolvableCollations); a value whose type only the
                // runtime knows keeps the database default.
                resolved = null;
                break;
            }

            (resolved, coercibility) = (step.Collation, step.Coercibility);
        }

        // One national operand has all of them compared as Unicode.
        resolved ??= batch.CurrentDatabase.Collation;
        foreach (var operand in operands)
        {
            if (SqlType.IsNationalStringCategory(operand))
                return resolved.ForUnicodeStorage();
        }
        return resolved;
    }

    /// <summary>
    /// Raises <b>Msg 468</b> naming <paramref name="operationName"/> when the
    /// string operands of a scalar that matches one argument against another
    /// carry collations that don't resolve to one — two columns of different
    /// implicit collations, or two disagreeing <c>COLLATE</c> clauses — the
    /// later operand's collation named first, as real names them while
    /// compiling (probed 2026-10-02 against SQL Server 2025 over <c>REPLACE</c>,
    /// <c>CHARINDEX</c>, <c>PATINDEX</c>, <c>STUFF</c>, <c>TRANSLATE</c>, the
    /// <c>TRIM</c> family, <c>DIFFERENCE</c>, <c>GREATEST</c> / <c>LEAST</c>
    /// and the <c>REGEXP_*</c> scalars). A non-string operand, and one already
    /// carrying an unresolved collation, which its own gate reports, are
    /// passed over.
    /// </summary>
    public static void RequireResolvableCollations(string operationName, params ReadOnlySpan<SqlType> operands)
    {
        Collation? settled = null;
        var rank = Coercibility.CoercibleDefault;
        foreach (var operand in operands)
        {
            if (operand.Category != SqlTypeCategory.String || operand.Collation is null || operand.Coercibility == Coercibility.NoCollation)
                continue;
            if (settled is null)
            {
                (settled, rank) = (operand.Collation, operand.Coercibility);
                continue;
            }
            (settled, rank) = Collation.Resolve(settled, rank, operand) is { } step
                ? (step.Collation, step.Coercibility)
                : throw SimulatedSqlException.CollationConflict(operand.Collation.Name, settled.Name, operationName);
        }
    }

    /// <summary>
    /// The width <paramref name="characters"/> characters can take in
    /// <paramref name="type"/>'s storage: two UTF-16 units each under a
    /// supplementary-character collation, four bytes each in a UTF-8
    /// <c>varchar</c>, one otherwise — what <c>LEFT</c>, <c>RIGHT</c> and
    /// <c>SUBSTRING</c> with a constant count size their result by (probed
    /// 2026-10-02 against SQL Server 2025: <c>LEFT(&lt;nvarchar(5)&gt;, 2)</c>
    /// is <c>nvarchar(4)</c> under <c>Latin1_General_100_CI_AS_SC</c>).
    /// </summary>
    public static int CharacterSpan(SqlType type, int characters)
    {
        var bounded = Math.Min(characters, 8000);
        return type is NVarcharSqlType or NCharSqlType && type.Collation?.IsSupplementaryCharacterAware == true ? bounded * 2
            : type is VarcharSqlType or CharSqlType && type.Collation?.AnsiCodePage == 65001 ? bounded * 4
            : bounded;
    }

    /// <summary>
    /// <c>UPPER</c> / <c>LOWER</c>'s result: the rewritten type, widened
    /// eightfold for a bounded UTF-8 <c>varchar</c>, as real sizes it for a case
    /// mapping that may lengthen the bytes (probed 2026-10-02 against SQL
    /// Server 2025: <c>UPPER(&lt;varchar(5)&gt;)</c> under a <c>_UTF8</c>
    /// collation is <c>varchar(40)</c>).
    /// </summary>
    public static SqlType CaseMappedType(SqlType sourceType, BatchContext batch)
    {
        var rewritten = ResolveRewrittenType(sourceType, batch);
        return rewritten is VarcharSqlType { length: > 0 } bounded && bounded.Collation?.AnsiCodePage == 65001
            ? VarcharSqlType.Get(Math.Min(8000, bounded.length * 8), bounded.Collation, bounded.Coercibility)
            : rewritten;
    }

    /// <summary>
    /// The container-width form (varchar(8000) / nvarchar(4000)) of the same
    /// variable-length string family as <paramref name="sourceType"/>,
    /// preserving its collation and coercibility — the result type SQL Server
    /// assigns to growable scalars (<c>REPLACE</c> / <c>TRANSLATE</c>) that
    /// don't compute a tighter bound, which a <c>SELECT … INTO</c> column
    /// takes (probed 2026-09-25 against SQL Server 2025). A MAX source stays
    /// MAX; fixed-length (char / nchar) sources drop to the variable form since
    /// the result length varies.
    /// </summary>
    public static SqlType ContainerResultType(SqlType sourceType, BatchContext batch)
    {
        var collation = sourceType.Collation ?? batch.CurrentDatabase.Collation;
        var coercibility = sourceType.Coercibility;
        var isMax = sourceType is VarcharSqlType { length: SqlType.MaxLengthSentinel } or NVarcharSqlType { length: SqlType.MaxLengthSentinel };
        return sourceType is NVarcharSqlType or NCharSqlType or NTextSqlType
            ? NVarcharSqlType.Get(isMax ? SqlType.MaxLengthSentinel : 4000, collation, coercibility)
            : VarcharSqlType.Get(isMax ? SqlType.MaxLengthSentinel : 8000, collation, coercibility);
    }

    /// <summary>
    /// A bounded var* result type of <paramref name="width"/> characters in the
    /// same family / collation as <paramref name="sourceType"/>, for a
    /// length-deriving scalar whose projected width is known
    /// (<c>REPLICATE</c> / <c>SPACE</c> / <c>STUFF</c> with a constant count).
    /// A width of 0 floors to 1 — SQL Server has no zero-width string type, so
    /// <c>SPACE(0)</c> / <c>LEFT(x, 0)</c> project as <c>varchar(1)</c>
    /// (probe-confirmed).
    /// </summary>
    public static SqlType SizedResultType(SqlType sourceType, int width, BatchContext batch)
    {
        var collation = sourceType.Collation ?? batch.CurrentDatabase.Collation;
        var coercibility = sourceType.Coercibility;
        var national = sourceType is NVarcharSqlType or NCharSqlType or NTextSqlType;
        var bounded = Math.Max(1, Math.Min(national ? 4000 : 8000, width));
        return national
            ? NVarcharSqlType.Get(bounded, collation, coercibility)
            : VarcharSqlType.Get(bounded, collation, coercibility);
    }
}
