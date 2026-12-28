using SqlServerSimulator.Schemas;
using System.Globalization;

namespace SqlServerSimulator.Storage;

/// <summary>
/// The type of an Always Encrypted column's values, and of whatever takes one:
/// the ciphertext the client made of a value of <see cref="Plain"/>, which the
/// server stores, returns and, under deterministic encryption, compares byte
/// by byte, and never reads. Two are one type under one key, one kind of
/// encryption and one plain type, and each key interns its own
/// (<see cref="ColumnEncryptionKey.TypeOf"/>), so reference equality holds.
/// </summary>
internal sealed class EncryptedSqlType : SqlType
{
    /// <summary>The one algorithm real has.</summary>
    public const string AlgorithmName = "AEAD_AES_256_CBC_HMAC_SHA_256";

    /// <summary>The type the column is declared as, which the catalog and the client's metadata name.</summary>
    public readonly SqlType Plain;

    public readonly ColumnEncryptionKey Key;

    /// <summary>Whether one value encrypts differently each time, which leaves nothing to compare it by.</summary>
    public readonly bool Randomized;

    /// <summary>
    /// The longest ciphertext of a value of <see cref="Plain"/>, or
    /// <see cref="SqlType.MaxLengthSentinel"/> past what a <c>varbinary(n)</c>
    /// holds: a version byte, a 32-byte tag, a 16-byte vector and the value
    /// padded to 16-byte blocks, where a string or a binary counts its declared
    /// bytes and every other type two blocks (probed 2026-12-28 against SQL
    /// Server 2025).
    /// </summary>
    public readonly int CipherLength;

    internal EncryptedSqlType(SqlType plain, ColumnEncryptionKey key, bool randomized)
        : base(SqlTypeCategory.Other, TypePairClass.Binary)
    {
        (this.Plain, this.Key, this.Randomized) = (plain, key, randomized);
        var bytes = DeclaredBytes(plain) ?? 16;
        var length = 49 + (16 * ((bytes / 16) + 1));
        this.CipherLength = bytes == MaxLengthSentinel || length > 8000 ? MaxLengthSentinel : length;
    }

    /// <summary>What the values are to a client that asked for no column encryption: <c>varbinary</c>.</summary>
    public VarbinarySqlType Carrier => VarbinarySqlType.Get(this.CipherLength);

    /// <summary><c>sys.columns.encryption_type_desc</c>.</summary>
    public string EncryptionTypeName => this.Randomized ? "RANDOMIZED" : "DETERMINISTIC";

    /// <summary>Whether <paramref name="other"/> is encrypted alike, whatever its plain type.</summary>
    public bool SharesSchemeWith(EncryptedSqlType other) => ReferenceEquals(this.Key, other.Key) && this.Randomized == other.Randomized;

    /// <summary>This encryption of <paramref name="plain"/>.</summary>
    public EncryptedSqlType Of(SqlType plain) => this.Key.TypeOf(plain, this.Randomized);

    /// <summary>
    /// Whether a value of <paramref name="other"/> encrypted alike compares
    /// with one of this: the integers do with one another, the client
    /// encrypting each as eight bytes, and so do the two moneys, strings of
    /// one alphabet, binaries, and the fractional times whatever their scale.
    /// </summary>
    public bool IsComparableWith(SqlType other) => (this.Plain, other) switch
    {
        (CharSqlType or VarcharSqlType, CharSqlType or VarcharSqlType) => true,
        (NCharSqlType or NVarcharSqlType, NCharSqlType or NVarcharSqlType) => true,
        (BinarySqlType or VarbinarySqlType, BinarySqlType or VarbinarySqlType) => true,
        (DateTime2SqlType, DateTime2SqlType) or (TimeSqlType, TimeSqlType) or (DateTimeOffsetSqlType, DateTimeOffsetSqlType) => true,
        _ => ReferenceEquals(this.Plain, other)
            || (IsIntegerCategory(this.Plain) && IsIntegerCategory(other))
            || (IsMoneyCategory(this.Plain) && IsMoneyCategory(other)),
    };

    /// <summary>Whether every value of <paramref name="source"/> is one of <see cref="Plain"/>, a string's or a binary's by its declared length.</summary>
    public bool Holds(SqlType source)
    {
        if (!this.IsComparableWith(source))
            return false;
        if (DeclaredBytes(this.Plain) is { } room)
            return room == MaxLengthSentinel || (DeclaredBytes(source) is >= 0 and var needed && needed <= room);
        return (this.Plain, source) switch
        {
            (DateTime2SqlType into, DateTime2SqlType from) => into.precision >= from.precision,
            (TimeSqlType into, TimeSqlType from) => into.precision >= from.precision,
            (DateTimeOffsetSqlType into, DateTimeOffsetSqlType from) => into.precision >= from.precision,
            _ => ReferenceEquals(this.Plain, source)
                || (this.Plain.Category is SqlTypeCategory.Integer or SqlTypeCategory.Money && source.Precedence <= this.Plain.Precedence),
        };
    }

    /// <summary>
    /// What <c>CAST</c> makes of a value: the same ciphertext as one of
    /// <paramref name="target"/>, which Msg 529 refuses unless it holds every
    /// value of <see cref="Plain"/> (probed 2026-12-28 against SQL Server
    /// 2025: <c>int</c> to <c>bigint</c> and <c>varchar(20)</c> to
    /// <c>char(20)</c> convert, <c>smallint</c>, <c>varchar(5)</c> and
    /// <c>nvarchar(20)</c> don't, nor under <c>TRY_CAST</c>).
    /// </summary>
    public EncryptedSqlType ConvertedTo(SqlType target, Collation database)
    {
        var converted = this.Of(IsCollatedString(target) ? target.WithCollation(this.Collation ?? database, Coercibility.Implicit) : target);
        return converted.Holds(this.Plain) ? converted : throw SimulatedSqlException.ExplicitConversionNotAllowed(this.DescribedText, converted.DescribedText);
    }

    /// <summary>A string's or a binary's declared length in bytes, <see cref="SqlType.MaxLengthSentinel"/> for a MAX one; null for any other type.</summary>
    private static int? DeclaredBytes(SqlType type) => type switch
    {
        CharSqlType c => c.length,
        VarcharSqlType v => v.length,
        NCharSqlType n => 2 * n.length,
        NVarcharSqlType { length: MaxLengthSentinel } => MaxLengthSentinel,
        NVarcharSqlType n => 2 * n.length,
        BinarySqlType b => b.length,
        VarbinarySqlType b => b.length,
        _ => null,
    };

    /// <summary>The parenthesized scheme real's messages describe.</summary>
    public string SchemeText =>
        $"(encryption_type = '{this.EncryptionTypeName}', encryption_algorithm_name = '{AlgorithmName}', column_encryption_key_name = '{this.Key.Name}', column_encryption_key_database_name = '{this.Key.Database.Name}')";

    /// <summary>The type as real's messages spell it, with the collation of a <c>char</c> or <c>varchar</c> one.</summary>
    public string DescribedText =>
        $"{PlainText(this.Plain)} encrypted with {this.SchemeText}{(this.Plain is CharSqlType or VarcharSqlType ? $" collation_name = '{this.Plain.Collation!.Name}'" : "")}";

    private static string PlainText(SqlType plain) => plain switch
    {
        DecimalSqlType d => string.Create(CultureInfo.InvariantCulture, $"decimal({d.precision},{d.scale})"),
        _ => plain.DeclaredText,
    };

    public override int Precedence => this.Plain.Precedence;

    public override Collation? Collation => this.Plain.Collation;

    public override Coercibility Coercibility => this.Plain.Coercibility;

    public override Type ClrType => typeof(byte[]);

    public override string SqlServerName => this.Plain.SqlServerName;

    public override bool IsFixedLength => false;

    public override int GetVariableByteCount(SqlValue value) => value.AsBytes.Length;

    public override int Encode(SqlValue value, Span<byte> destination)
    {
        var bytes = value.AsBytes;
        bytes.CopyTo(destination);
        return bytes.Length;
    }

    public override SqlValue Decode(ReadOnlySpan<byte> source) => SqlValue.FromCiphertext(this, source.ToArray());

    /// <summary>The scheme with the plain type, so a plan or a parameter signature keyed by it tells two encryptions apart.</summary>
    public override string ToString() => this.DescribedText;
}
