using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;

namespace SqlServerSimulator.Storage;

/// <summary>
/// SQL Server's <c>varchar(N)</c>: variable-length string in the collation's
/// own ANSI code page, declared length 1-8000 <em>bytes</em> (so a DBCS or
/// UTF-8 code page fits fewer than N characters).
/// Each <c>(length, collation, coercibility)</c> trio is a distinct interned singleton via <see cref="Get(int, SqlServerSimulator.Collation, SqlServerSimulator.Coercibility)"/>;
/// the length-unspecified sentinel is <c>Get(0, …)</c> (returned from
/// arithmetic / column resolution paths that haven't pinned a length) and the
/// LOB <c>varchar(MAX)</c> form is <c>Get(-1, …)</c>.
/// </summary>
internal sealed class VarcharSqlType : SqlType
{
    public override int Precedence => 4;

    public readonly short length;

    private readonly Collation collation;

    private readonly Coercibility coercibility;

    private VarcharSqlType(short length, Collation collation, Coercibility coercibility)
        : base(SqlTypeCategory.String, TypePairClass.AnsiString)
    {
        // Runs once per interned (length, collation, coercibility) triple, so
        // the Msg 459 gate costs nothing on the cache-hit path.
        collation.RejectIfUnicodeOnly();
        this.length = length;
        this.collation = collation;
        this.coercibility = coercibility;
    }

    public override Type ClrType => typeof(string);

    public override string SqlServerName => "varchar";

    public override bool IsFixedLength => false;

    public override Collation Collation => this.collation;

    public override Coercibility Coercibility => this.coercibility;

    public override SqlType WithCollation(Collation collation, Coercibility coercibility) => Get(this.length, collation.ForVarcharStorage(), coercibility);

    public override int GetVariableByteCount(SqlValue value) => this.collation.StorageEncoding.GetByteCount(value.AsString);

    public override int Encode(SqlValue value, Span<byte> destination) => this.collation.StorageEncoding.GetBytes(value.AsString, destination);

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromVarchar(this, this.collation.StorageEncoding.GetString(source));

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromVarchar(ParameterText(raw));

    public override string ToString() => this.length switch
    {
        -1 => "varchar(MAX)",
        0 => "varchar",
        _ => $"varchar({this.length})",
    };

    private static readonly ConcurrentDictionary<(short Length, Collation Collation, Coercibility Coercibility), VarcharSqlType> cache = new();

    public static VarcharSqlType Get(int length, Collation collation, Coercibility coercibility) =>
        length is not (0 or SqlType.MaxLengthSentinel) and (< 1 or > 8000)
            ? throw new ArgumentOutOfRangeException(nameof(length), $"varchar length must be 1-8000, 0 (unspecified), or -1 (MAX); got {length}.")
            : cache.GetOrAdd(((short)length, collation.ForVarcharStorage(), coercibility), static key => new VarcharSqlType(key.Length, key.Collation, key.Coercibility));
}

/// <summary>
/// SQL Server's <c>nvarchar(N)</c>: variable-length UTF-16 LE string,
/// declared length 1-4000 code units. Same intern / singleton convention as
/// <see cref="VarcharSqlType"/>; length 0 is the unspecified sentinel and
/// length -1 is the LOB <c>nvarchar(MAX)</c> form.
/// </summary>
internal sealed class NVarcharSqlType : SqlType
{
    public override int Precedence => 6;

    public readonly short length;

    /// <summary>
    /// Whether the type is JSON text: what <c>JSON_QUERY</c>,
    /// <c>JSON_MODIFY</c>, the JSON builders and their aggregates and a
    /// wrapped <c>FOR JSON</c> return over text. A JSON producer embeds such a
    /// value as the JSON it is rather than as a quoted string, and the mark
    /// travels with the type — through a derived table, a view, a
    /// <c>UNION</c>, <c>ISNULL</c> or a <c>CASE</c> arm — until a conversion
    /// or an operator makes a new string (probed 2026-10-02 against SQL
    /// Server 2025). It has no other effect: the type is <c>nvarchar</c>
    /// everywhere else.
    /// </summary>
    public readonly bool jsonText;

    private readonly Collation collation;

    private readonly Coercibility coercibility;

    private NVarcharSqlType(short length, Collation collation, Coercibility coercibility, bool jsonText)
        : base(SqlTypeCategory.String, TypePairClass.UnicodeString)
    {
        this.length = length;
        this.collation = collation;
        this.coercibility = coercibility;
        this.jsonText = jsonText;
    }

    public override Type ClrType => typeof(string);

    public override string SqlServerName => "nvarchar";

    public override bool IsFixedLength => false;

    public override Collation Collation => this.collation;

    public override Coercibility Coercibility => this.coercibility;

    public override SqlType WithCollation(Collation collation, Coercibility coercibility) => Get(this.length, collation, coercibility, this.jsonText);

    public override int GetVariableByteCount(SqlValue value) => value.AsString.Length * 2;

    public override int Encode(SqlValue value, Span<byte> destination) => SystemNameSqlType.Utf16LeEncode(value.AsString, destination);

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromNVarchar(this, SystemNameSqlType.Utf16LeDecode(source));

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromNVarchar(ParameterText(raw));

    public override string ToString() => this.length switch
    {
        -1 => "nvarchar(MAX)",
        0 => "nvarchar",
        _ => $"nvarchar({this.length})",
    };

    private static readonly ConcurrentDictionary<(short Length, Collation Collation, Coercibility Coercibility, bool JsonText), NVarcharSqlType> cache = new();

    public static NVarcharSqlType Get(int length, Collation collation, Coercibility coercibility, bool jsonText = false) =>
        length is not (0 or SqlType.MaxLengthSentinel) and (< 1 or > 4000)
            ? throw new ArgumentOutOfRangeException(nameof(length), $"nvarchar length must be 1-4000, 0 (unspecified), or -1 (MAX); got {length}.")
            : cache.GetOrAdd(((short)length, collation.ForUnicodeStorage(), coercibility, jsonText), static key => new NVarcharSqlType(key.Length, key.Collation, key.Coercibility, key.JsonText));

    /// <summary>This type with the <see cref="jsonText"/> mark.</summary>
    public NVarcharSqlType AsJsonText() => Get(this.length, this.collation, this.coercibility, jsonText: true);
}

/// <summary>
/// SQL Server's <c>sysname</c>: <c>nvarchar(128) NOT NULL</c> alias used by
/// the system catalogs, interned per collation and rank as
/// <see cref="NVarcharSqlType"/> is. <see cref="SqlType.SystemName"/> is the
/// server-default collation (<see cref="Collation.Baseline"/>) at
/// <see cref="Coercibility.Implicit"/> rank; a database-scoped catalog
/// column carries its database's collation, and a variable or a <c>CAST</c>
/// the coercible-default rank (probed 2026-10-18 against SQL Server 2025:
/// each describes as user type 256 in its database's collation).
/// </summary>
internal sealed class SystemNameSqlType : SqlType
{
    private readonly Collation collation;

    private readonly Coercibility coercibility;

    private SystemNameSqlType(Collation collation, Coercibility coercibility)
        : base(SqlTypeCategory.String, TypePairClass.UnicodeString)
    {
        this.collation = collation;
        this.coercibility = coercibility;
    }

    private static readonly ConcurrentDictionary<(Collation Collation, Coercibility Coercibility), SystemNameSqlType> cache = new();

    /// <summary>The <c>sysname</c> in <paramref name="collation"/> at <paramref name="coercibility"/>.</summary>
    public static SystemNameSqlType Get(Collation collation, Coercibility coercibility) =>
        cache.GetOrAdd((collation.ForUnicodeStorage(), coercibility), static key => new SystemNameSqlType(key.Collation, key.Coercibility));

    public override int Precedence => 6;

    public override Type ClrType => typeof(string);

    public override bool IsFixedLength => false;

    public override Collation Collation => this.collation;

    public override Coercibility Coercibility => this.coercibility;

    /// <summary>
    /// The <c>sysname</c> in another collation or rank: a conversion, a
    /// variable or an operator's settled collation keeps the alias (probed
    /// 2026-10-18 against SQL Server 2025: <c>CAST(N'a' AS sysname)</c> and
    /// <c>ISNULL(@sysname, N'y')</c> describe as user type 256); a
    /// <c>COLLATE</c> naming another collation is the <c>nvarchar(128)</c> it
    /// aliases instead (<see cref="Recollated"/>).
    /// </summary>
    public override SqlType WithCollation(Collation collation, Coercibility coercibility) => Get(collation, coercibility);

    /// <summary>
    /// What a <c>COLLATE</c> postfix makes of this type: the <c>sysname</c>
    /// itself under the collation it already has, else the
    /// <c>nvarchar(128)</c> it aliases (probed 2026-10-18 against SQL Server
    /// 2025: <c>name COLLATE Latin1_General_BIN</c> describes with no user
    /// type and selects into a table as <c>nvarchar(128)</c>, where
    /// <c>name COLLATE</c> its own collation stays user type 256).
    /// </summary>
    public SqlType Recollated(Collation collation, Coercibility coercibility) =>
        StringComparer.OrdinalIgnoreCase.Equals(collation.Name, this.collation.Name)
            ? Get(collation, coercibility)
            : NVarcharSqlType.Get(128, collation, coercibility);

    public override int GetVariableByteCount(SqlValue value) => value.AsString.Length * 2;

    public override int Encode(SqlValue value, Span<byte> destination) => Utf16LeEncode(value.AsString, destination);

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromSystemName(this, Utf16LeDecode(source));

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromNVarchar(ParameterText(raw)).CoerceTo(this);

    public override string ToString() => "sysname";

    /// <summary>
    /// Direct UTF-16 LE byte-copy of a .NET string, bypassing
    /// <see cref="Encoding.Unicode"/>'s <see cref="EncoderReplacementFallback"/>
    /// — which silently rewrites lone surrogates to <c>U+FFFD</c>. Real
    /// SQL Server preserves lone surrogates end-to-end (probe-confirmed:
    /// <c>SUBSTRING(N'😀X', 1, 1)</c> on a non-<c>_SC_</c> column returns
    /// the lone high surrogate, not <c>U+FFFD</c>); the simulator's
    /// nvarchar / nchar / sysname / ntext encoders all reuse this helper
    /// so the same fidelity applies to every UTF-16 storage path.
    /// </summary>
    internal static int Utf16LeEncode(string value, Span<byte> destination)
    {
        var src = MemoryMarshal.AsBytes(value.AsSpan());
        src.CopyTo(destination);
        return src.Length;
    }

    /// <summary><see cref="Utf16LeEncode"/> into a fresh array.</summary>
    internal static byte[] Utf16LeBytes(string value) => MemoryMarshal.AsBytes(value.AsSpan()).ToArray();

    /// <summary>Inverse of <see cref="Utf16LeEncode"/>: reinterprets the byte span as <c>char</c>s without surrogate validation.</summary>
    internal static string Utf16LeDecode(ReadOnlySpan<byte> source) =>
        new(MemoryMarshal.Cast<byte, char>(source));
}

/// <summary>
/// SQL Server's <c>varbinary(N)</c>: variable-length raw bytes, declared
/// length 1-8000. Same singleton convention as <see cref="VarcharSqlType"/>;
/// <see cref="Unspecified"/> = length 0, <see cref="MaxForm"/> = length -1.
/// </summary>
internal sealed class VarbinarySqlType : SqlType
{
    public override int Precedence => 2;

    public readonly short length;

    private VarbinarySqlType(short length) : base(SqlTypeCategory.Other, TypePairClass.Binary) => this.length = length;

    public override Type ClrType => typeof(byte[]);

    public override string SqlServerName => "varbinary";

    public override bool IsFixedLength => false;

    public override int GetVariableByteCount(SqlValue value) => value.AsBytes.Length;

    public override int Encode(SqlValue value, Span<byte> destination)
    {
        var bytes = value.AsBytes;
        bytes.CopyTo(destination);
        return bytes.Length;
    }

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromVarbinary(this, source.ToArray());

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromVarbinary((byte[])raw);

    public override string ToString() => this.length switch
    {
        -1 => "varbinary(MAX)",
        0 => "varbinary",
        _ => $"varbinary({this.length})",
    };

    private static readonly ConcurrentDictionary<short, VarbinarySqlType> cache = new();

    internal static readonly VarbinarySqlType Unspecified = new(0);

    internal static readonly VarbinarySqlType MaxForm = new(-1);

    public static VarbinarySqlType Get(int length) =>
        length is 0 ? Unspecified
        : length is SqlType.MaxLengthSentinel ? MaxForm
        : length is < 1 or > 8000
            ? throw new ArgumentOutOfRangeException(nameof(length), $"varbinary length must be 1-8000, 0 (unspecified), or -1 (MAX); got {length}.")
            : cache.GetOrAdd((short)length, l => new VarbinarySqlType(l));
}

/// <summary>
/// SQL Server's deprecated <c>text</c> type: variable-length CP1252 string,
/// stored off-row in LOB pages. Supports <c>LIKE</c>, <c>IS NULL</c>, and
/// <c>CAST</c>/<c>CONVERT</c> to <c>varchar</c>/<c>nvarchar</c>; comparison
/// (<c>=</c>, <c>&lt;&gt;</c>, etc.) raises Msg 402, and ORDER BY / GROUP BY
/// / DISTINCT raise Msg 306. Encoded identically to <c>varchar</c>, in its
/// collation's code page; the type identity is what gates the operation
/// restrictions. Interned per collation and rank as
/// <see cref="VarcharSqlType"/> is, so it is told by its class, never by
/// comparing with <see cref="SqlType.Text"/>.
/// </summary>
internal sealed class TextSqlType : SqlType
{
    private readonly Collation collation;

    private readonly Coercibility coercibility;

    private TextSqlType(Collation collation, Coercibility coercibility)
        : base(SqlTypeCategory.String, TypePairClass.Text)
    {
        collation.RejectIfUnicodeOnly();
        this.collation = collation;
        this.coercibility = coercibility;
    }

    private static readonly ConcurrentDictionary<(Collation Collation, Coercibility Coercibility), TextSqlType> cache = new();

    public static TextSqlType Get(Collation collation, Coercibility coercibility) =>
        cache.GetOrAdd((collation.ForVarcharStorage(), coercibility), static key => new(key.Collation, key.Coercibility));

    public override SqlType WithCollation(Collation collation, Coercibility coercibility) => Get(collation, coercibility);

    public override int Precedence => 10;

    public override Type ClrType => typeof(string);

    public override bool IsFixedLength => false;

    public override bool IsLob => true;

    public override Collation Collation => this.collation;

    public override Coercibility Coercibility => this.coercibility;

    public override int GetVariableByteCount(SqlValue value) => this.collation.StorageEncoding.GetByteCount(value.AsString);

    public override int Encode(SqlValue value, Span<byte> destination) => this.collation.StorageEncoding.GetBytes(value.AsString, destination);

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromText(this, this.collation.StorageEncoding.GetString(source));

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromVarchar(ParameterText(raw)).CoerceTo(this);

    public override string ToString() => "text";
}

/// <summary>
/// SQL Server's deprecated <c>ntext</c> type: variable-length UTF-16 LE
/// string, stored off-row in LOB pages. Same operation restrictions as
/// <see cref="TextSqlType"/>, and interned as it is.
/// </summary>
internal sealed class NTextSqlType : SqlType
{
    private readonly Collation collation;

    private readonly Coercibility coercibility;

    private NTextSqlType(Collation collation, Coercibility coercibility)
        : base(SqlTypeCategory.String, TypePairClass.Text)
    {
        this.collation = collation;
        this.coercibility = coercibility;
    }

    private static readonly ConcurrentDictionary<(Collation Collation, Coercibility Coercibility), NTextSqlType> cache = new();

    public static NTextSqlType Get(Collation collation, Coercibility coercibility) =>
        cache.GetOrAdd((collation.ForUnicodeStorage(), coercibility), static key => new(key.Collation, key.Coercibility));

    public override SqlType WithCollation(Collation collation, Coercibility coercibility) => Get(collation, coercibility);

    public override int Precedence => 11;

    public override Type ClrType => typeof(string);

    public override bool IsFixedLength => false;

    public override bool IsLob => true;

    public override Collation Collation => this.collation;

    public override Coercibility Coercibility => this.coercibility;

    public override int GetVariableByteCount(SqlValue value) => value.AsString.Length * 2;

    public override int Encode(SqlValue value, Span<byte> destination) => SystemNameSqlType.Utf16LeEncode(value.AsString, destination);

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromNText(this, SystemNameSqlType.Utf16LeDecode(source));

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromNVarchar(ParameterText(raw)).CoerceTo(this);

    public override string ToString() => "ntext";
}

/// <summary>
/// SQL Server's deprecated <c>image</c> type: variable-length raw bytes,
/// stored off-row in LOB pages. Same operation restrictions as
/// <see cref="TextSqlType"/>.
/// </summary>
internal sealed class ImageSqlType() : SqlType(SqlTypeCategory.Other, TypePairClass.Image)
{
    public override int Precedence => 9;

    public override Type ClrType => typeof(byte[]);

    public override bool IsFixedLength => false;

    public override bool IsLob => true;

    public override int GetVariableByteCount(SqlValue value) => value.AsBytes.Length;

    public override int Encode(SqlValue value, Span<byte> destination)
    {
        var bytes = value.AsBytes;
        bytes.CopyTo(destination);
        return bytes.Length;
    }

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromImage(source.ToArray());

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromVarbinary((byte[])raw).CoerceTo(this);

    public override string ToString() => "image";
}

/// <summary>
/// SQL Server's <c>char(N)</c>: fixed-length string in the collation's own
/// ANSI code page, declared length 1-8000 bytes. Each <c>(length, collation, coercibility)</c> trio is a
/// distinct interned singleton. Stored values are right-padded with U+0020
/// to the declared length, both in memory and on disk; comparison and
/// equality strip trailing spaces via the type's collation so
/// <c>char(5) 'abc  '</c> equals <c>varchar 'abc'</c>.
/// </summary>
internal sealed class CharSqlType : SqlType
{
    public override int Precedence => 3;

    public readonly short length;

    private readonly Collation collation;

    private readonly Coercibility coercibility;

    /// <summary>
    /// True for the form a nullable <c>char(N)</c> column declared under
    /// <c>SET ANSI_PADDING OFF</c> takes: real stores it as a <c>varchar</c>,
    /// trailing spaces trimmed down to one, while every surface still names
    /// it <c>char(N)</c> (probed 2026-10-06 against SQL Server 2025). Values
    /// of this form are trimmed as they are made
    /// (<see cref="SqlValue.FromChar"/>), and the row encoder stores them
    /// variable-length.
    /// </summary>
    public readonly bool trimsTrailingSpaces;

    private CharSqlType? paddingOff;

    private CharSqlType(short length, Collation collation, Coercibility coercibility, bool trimsTrailingSpaces = false)
        : base(SqlTypeCategory.String, TypePairClass.AnsiString)
    {
        // Interned per triple, so the Msg 459 gate runs once per pairing.
        collation.RejectIfUnicodeOnly();
        this.length = length;
        this.collation = collation;
        this.coercibility = coercibility;
        this.trimsTrailingSpaces = trimsTrailingSpaces;
    }

    /// <summary>This type's <see cref="trimsTrailingSpaces"/> form, interned per instance.</summary>
    public CharSqlType PaddingOffForm()
    {
        if (this.trimsTrailingSpaces)
            return this;
        if (this.paddingOff is null)
            _ = Interlocked.CompareExchange(ref this.paddingOff, new CharSqlType(this.length, this.collation, this.coercibility, trimsTrailingSpaces: true), null);
        return this.paddingOff;
    }

    public override Type ClrType => typeof(string);

    public override string SqlServerName => "char";

    public override bool IsFixedLength => !this.trimsTrailingSpaces;

    public override int FixedLength => this.length;

    public override int GetVariableByteCount(SqlValue value) => this.collation.StorageEncoding.GetByteCount(value.AsString);

    public override Collation Collation => this.collation;

    public override Coercibility Coercibility => this.coercibility;

    public override SqlType WithCollation(Collation collation, Coercibility coercibility)
    {
        var collated = Get(this.length, collation.ForVarcharStorage(), coercibility);
        return this.trimsTrailingSpaces ? collated.PaddingOffForm() : collated;
    }

    public override int Encode(SqlValue value, Span<byte> destination) => this.collation.StorageEncoding.GetBytes(value.AsString, destination);

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromChar(this, this.collation.StorageEncoding.GetString(source));

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromVarchar(ParameterText(raw)).CoerceTo(this);

    public override string ToString() => $"char({this.length})";

    public static CharSqlType Get(int length, Collation collation, Coercibility coercibility) =>
        length is < 1 or > 8000
            ? throw new ArgumentOutOfRangeException(nameof(length), $"char length must be 1-8000; got {length}.")
            : cache.GetOrAdd(((short)length, collation.ForVarcharStorage(), coercibility), static key => new CharSqlType(key.Item1, key.Item2, key.Item3));

    private static readonly ConcurrentDictionary<(short, Collation, Coercibility), CharSqlType> cache = new();

    /// <summary>
    /// Shared CP1252 encoder — the default collation's storage encoding, and
    /// the interned instance <see cref="Collation.AnsiEncoding"/> returns for
    /// code page 1252. Also the one place the code-pages provider is
    /// registered, which every other ANSI code page depends on.
    /// </summary>
    internal static readonly Encoding Cp1252Encoder = LoadCp1252();

    private static Encoding LoadCp1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return WindowsBestFitFallback.Wrap(Encoding.GetEncoding(1252));
    }
}

/// <summary>
/// SQL Server's <c>nchar(N)</c>: fixed-length UTF-16 LE string, declared
/// length 1-4000 code units (storage 2N bytes). Each
/// <c>(length, collation, coercibility)</c> trio is a distinct interned
/// singleton. Padding and trailing-space-aware comparison work identically
/// to <see cref="CharSqlType"/>.
/// </summary>
internal sealed class NCharSqlType : SqlType
{
    public override int Precedence => 5;

    public readonly short length;

    private readonly Collation collation;

    private readonly Coercibility coercibility;

    private NCharSqlType(short length, Collation collation, Coercibility coercibility)
        : base(SqlTypeCategory.String, TypePairClass.UnicodeString)
    {
        this.length = length;
        this.collation = collation;
        this.coercibility = coercibility;
    }

    public override Type ClrType => typeof(string);

    public override string SqlServerName => "nchar";

    public override bool IsFixedLength => true;

    public override int FixedLength => this.length * 2;

    public override Collation Collation => this.collation;

    public override Coercibility Coercibility => this.coercibility;

    public override SqlType WithCollation(Collation collation, Coercibility coercibility) => Get(this.length, collation, coercibility);

    public override int Encode(SqlValue value, Span<byte> destination) => SystemNameSqlType.Utf16LeEncode(value.AsString, destination);

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromNChar(this, SystemNameSqlType.Utf16LeDecode(source));

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromNVarchar(ParameterText(raw)).CoerceTo(this);

    public override string ToString() => $"nchar({this.length})";

    public static NCharSqlType Get(int length, Collation collation, Coercibility coercibility) =>
        length is < 1 or > 4000
            ? throw new ArgumentOutOfRangeException(nameof(length), $"nchar length must be 1-4000; got {length}.")
            : cache.GetOrAdd(((short)length, collation.ForUnicodeStorage(), coercibility), static key => new NCharSqlType(key.Item1, key.Item2, key.Item3));

    private static readonly ConcurrentDictionary<(short, Collation, Coercibility), NCharSqlType> cache = new();
}

/// <summary>
/// SQL Server's <c>binary(N)</c>: fixed-length raw bytes, declared length
/// 1-8000. Each declared length is a distinct singleton. Stored payloads are
/// right-padded with <c>0x00</c> to the declared length.
/// </summary>
internal sealed class BinarySqlType(short length, bool trimsTrailingZeros = false) : SqlType(SqlTypeCategory.Other, TypePairClass.Binary)
{
    public override int Precedence => 1;

    public readonly short length = length;

    /// <summary>
    /// True for the form a nullable <c>binary(N)</c> column declared under
    /// <c>SET ANSI_PADDING OFF</c> takes: stored as a <c>varbinary</c>,
    /// trailing zero bytes trimmed down to one, while every surface still
    /// names it <c>binary(N)</c> — the binary twin of
    /// <see cref="CharSqlType.trimsTrailingSpaces"/>.
    /// </summary>
    public readonly bool trimsTrailingZeros = trimsTrailingZeros;

    private BinarySqlType? paddingOff;

    /// <summary>This type's <see cref="trimsTrailingZeros"/> form, interned per instance.</summary>
    public BinarySqlType PaddingOffForm()
    {
        if (this.trimsTrailingZeros)
            return this;
        if (this.paddingOff is null)
            _ = Interlocked.CompareExchange(ref this.paddingOff, new BinarySqlType(this.length, trimsTrailingZeros: true), null);
        return this.paddingOff;
    }

    public override Type ClrType => typeof(byte[]);

    public override string SqlServerName => "binary";

    public override bool IsFixedLength => !this.trimsTrailingZeros;

    public override int FixedLength => this.length;

    public override int GetVariableByteCount(SqlValue value) => value.AsBytes.Length;

    public override int Encode(SqlValue value, Span<byte> destination)
    {
        var bytes = value.AsBytes;
        bytes.CopyTo(destination);
        return bytes.Length;
    }

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromBinary(this, source.ToArray());

    public override SqlValue ConvertParameter(object raw) => SqlValue.FromVarbinary((byte[])raw).CoerceTo(this);

    public override string ToString() => $"binary({this.length})";

    public static BinarySqlType Get(int length) =>
        length is < 1 or > 8000
            ? throw new ArgumentOutOfRangeException(nameof(length), $"binary length must be 1-8000; got {length}.")
            : cache.GetOrAdd((short)length, l => new BinarySqlType(l));

    private static readonly ConcurrentDictionary<short, BinarySqlType> cache = new();
}
