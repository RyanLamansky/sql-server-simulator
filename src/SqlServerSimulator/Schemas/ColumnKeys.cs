using SqlServerSimulator.Storage;
using System.Collections.Concurrent;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// An Always Encrypted column master key: where a client finds the key that
/// protects column encryption keys, which the server never does.
/// </summary>
internal sealed class ColumnMasterKey(int id, string name, string providerName, string path, byte[]? signature, DateTime createDate)
{
    public readonly int Id = id;
    public readonly string Name = name;
    public readonly string ProviderName = providerName;
    public readonly string Path = path;

    /// <summary>The signature <c>ENCLAVE_COMPUTATIONS</c> gave, null for a key without one.</summary>
    public readonly byte[]? Signature = signature;
    public readonly DateTime CreateDate = createDate;
}

/// <summary>One protection of a column encryption key by a column master key.</summary>
internal sealed class ColumnEncryptionKeyValue(ColumnMasterKey masterKey, string algorithmName, byte[] encryptedValue)
{
    public readonly ColumnMasterKey MasterKey = masterKey;
    public readonly string AlgorithmName = algorithmName;
    public readonly byte[] EncryptedValue = encryptedValue;
}

/// <summary>
/// The protections a column encryption key holds, replaced whole by an
/// <c>ALTER</c> so its undo puts the ones before back.
/// </summary>
internal sealed class ColumnEncryptionKeyValues(ColumnEncryptionKeyValue[] values, DateTime modifyDate)
{
    public readonly ColumnEncryptionKeyValue[] Values = values;
    public readonly DateTime ModifyDate = modifyDate;
}

/// <summary>
/// An Always Encrypted column encryption key: one object for the key's life,
/// which every type encrypted by it names (<see cref="EncryptedSqlType"/>);
/// what an <c>ALTER</c> changes is in
/// <see cref="EncryptionKeyStore.ColumnEncryptionKeyValues"/>.
/// </summary>
internal sealed class ColumnEncryptionKey(Database database, int id, string name, DateTime createDate)
{
    public readonly Database Database = database;
    public readonly int Id = id;
    public readonly string Name = name;
    public readonly DateTime CreateDate = createDate;

    private readonly ConcurrentDictionary<(SqlType Plain, bool Randomized), EncryptedSqlType> types = new();

    /// <summary>The one type of <paramref name="plain"/>'s values encrypted by this key.</summary>
    public EncryptedSqlType TypeOf(SqlType plain, bool randomized) =>
        this.types.GetOrAdd((plain, randomized), static (key, owner) => new EncryptedSqlType(key.Plain, owner, key.Randomized), this);

    /// <summary>
    /// The version a client caches the key's metadata by: when it was last
    /// changed, as the eight bytes of a <c>datetime</c>, its time's four ahead
    /// of its day's, each little-endian.
    /// </summary>
    public byte[] MetadataVersion
    {
        get
        {
            var changed = this.Values.ModifyDate;
            var bytes = new byte[8];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes, (int)((changed.TimeOfDay.Ticks + 16_666) / 33_333.333333));
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), (changed.Date - new DateTime(1900, 1, 1)).Days);
            return bytes;
        }
    }

    /// <summary>The key's protections as they stand.</summary>
    public ColumnEncryptionKeyValues Values => this.Database.EncryptionKeys.ColumnEncryptionKeyValues[this.Name];
}
