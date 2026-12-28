namespace SqlServerSimulator;

// Always Encrypted: the keys, the column clause, and a value or a parameter
// whose encryption isn't what its place wants (probed 2026-12-28 against SQL
// Server 2025).
partial class SimulatedSqlException
{
    /// <summary>Msg 33293: a column master key or column encryption key that isn't there or can't be seen, at <paramref name="state"/> 7 in key DDL and 8 in a column's clause.</summary>
    internal static SimulatedSqlException ColumnKeyNotFound(string kind, string name, byte state = 7) =>
        new($"Cannot find the {kind} \"{name}\" because it does not exist or you do not have permissions.", 33293, 16, state);

    /// <summary>Msg 15580: <c>DROP COLUMN MASTER KEY</c> of one a column encryption key is protected by.</summary>
    internal static SimulatedSqlException ColumnMasterKeyInUse(string encryptionKey) =>
        new($"Cannot drop column master key because column encryption key '{encryptionKey}' is encrypted by it.", 15580, 16, 8);

    /// <summary>Msg 33287: <c>DROP COLUMN ENCRYPTION KEY</c> of one a column is encrypted by.</summary>
    internal static SimulatedSqlException ColumnEncryptionKeyInUse(string name, string table, string column) =>
        new($"Cannot drop column encryption key '{name}' because the key is referenced by column '{table}.{column}'.", 33287, 16, 8);

    /// <summary>Msg 33288: a third encrypted value for a column encryption key.</summary>
    internal static SimulatedSqlException ColumnEncryptionKeyHasTwoValues() =>
        new("The encrypted value for the column encryption key cannot be added. There can be no more than two encrypted values for each column encryption key. Drop an existing encrypted value before adding the new one.", 33288, 16, 1);

    /// <summary>Msg 33275: dropping the last encrypted value of a column encryption key.</summary>
    internal static SimulatedSqlException ColumnEncryptionKeyNeedsAValue() =>
        new("The encrypted value for this column encryption key cannot be dropped. Each column encryption key must have at least one encrypted value.", 33275, 16, 1);

    /// <summary>Msg 33292: a column's <c>ALGORITHM</c> other than the one real has.</summary>
    internal static SimulatedSqlException ColumnEncryptionAlgorithmNotSupported(string algorithm) =>
        new($"The encryption algorithm '{algorithm}' is not supported. Please specify a valid encryption algorithm.", 33292, 16, 9);

    /// <summary>Msg 33289: a deterministic string column under a collation other than a BIN2 one.</summary>
    internal static SimulatedSqlException EncryptedColumnCollationNotBin2(string column) =>
        new($"Cannot create or alter encrypted column '{column}'. Character strings that do not use a *_BIN2 collation cannot be encrypted using deterministic encryption.", 33289, 16, 38);

    /// <summary>Msg 33280: a column of a type no encryption takes.</summary>
    internal static SimulatedSqlException TypeNotSupportedForEncryption(string column, string typeName, byte state = 5) =>
        new($"Cannot create or alter encrypted column '{column}' because data type '{typeName}' is not supported for encryption.", 33280, 16, state);

    /// <summary>Msg 33286: an encrypted column of an alias or CLR type.</summary>
    internal static SimulatedSqlException EncryptedColumnOfUserType(string column) =>
        new($"Cannot encrypt column '{column}', because it is of a user-defined type.", 33286, 16, 3);

    /// <summary>Msg 33285 with Msg 1750: a DEFAULT on an encrypted column, which real names the wrong way round.</summary>
    internal static SimulatedSqlException DefaultOnEncryptedColumn(string column, string table) =>
        FollowedByConstraintNotCreated(new($"Cannot set default constraint on encrypted column '{column}.{table}'. Default constraints are unsupported on encrypted columns.", 33285, 16, 1));

    /// <summary>Msg 33283: a clause or property encrypted columns don't take.</summary>
    internal static SimulatedSqlException ClauseNotSupportedForEncryptedColumns(string clause, byte state) =>
        new($"'{clause}' clause is unsupported for encrypted columns.", 33283, 16, state);

    /// <summary>Msg 33573: a randomized column as a key of a constraint, an index or statistics.</summary>
    internal static SimulatedSqlException RandomizedColumnAsKey(string table, string column) =>
        new($"Column '{table}.{column}' is encrypted using randomized encryption with a non enclave-enabled column encryption key and is therefore not valid for use as a key column in a constraint, index, or statistics.", 33573, 16, 1);

    /// <summary>Msg 33281: the two sides of a foreign key encrypted differently.</summary>
    internal static SimulatedSqlException ForeignKeyEncryptionMismatch(string referencedTable, string referencedColumn, string table, string column, string constraint) =>
        new($"Column '{referencedTable}.{referencedColumn}' has a different encryption scheme than referencing column '{table}.{column}' in foreign key '{constraint}'.", 33281, 16, 1);

    /// <summary>Msg 33543: an <c>ALTER COLUMN</c> that would encrypt, decrypt or re-encrypt what the column holds.</summary>
    internal static SimulatedSqlException CannotReencryptColumnInPlace(string column) =>
        new($"Cannot alter column '{column}'. The statement attempts to encrypt, decrypt or re-encrypt the column in-place using a secure enclave, but the current and/or the target column encryption key for the column is not enclave-enabled.", 33543, 16, 1);

    /// <summary>Msg 33291: a second value of a column encryption key under one master key.</summary>
    internal static SimulatedSqlException ColumnMasterKeyHasAValue(string masterKey) =>
        new($"There is already a column encryption key value associated with the column master key '{masterKey}'.", 33291, 16, 1);

    /// <summary>Msg 33544: an <c>ALTER COLUMN</c> that would change a column's encryption and its type at once.</summary>
    internal static SimulatedSqlException CannotChangeEncryptionAndType(string column) =>
        new($"Cannot alter column '{column}'. The statement attempts to change the encryption scheme of the column and one or more of the following column properties: collation (to a different code page), data type. Such changes cannot be combined in a single statement. Try using multiple statements.", 33544, 16, 1);

    /// <summary>Msg 16008: a mask on an encrypted column.</summary>
    internal static SimulatedSqlException CannotMaskEncryptedColumn() =>
        new("Cannot add a masking function to a column that is encrypted.", 16008, 16, 1);

    /// <summary>Msg 33296: a table made in a database other than its columns' key's, a temporary one above all.</summary>
    internal static SimulatedSqlException ColumnEncryptionKeyOfAnotherDatabase(string table) =>
        new($"Cannot create table '{table}' since it references a column encryption key from a different database.", 33296, 16, 1);

    /// <summary>
    /// Msg 33277: columns or variables whose encryption the expression they are
    /// in doesn't take. <paramref name="expected"/> is what it takes, short of
    /// the closing <c>or PLAINTEXT</c>.
    /// </summary>
    internal static SimulatedSqlException EncryptionSchemeMismatch(IEnumerable<string> names, string scheme, string expected, int line = 1) =>
        new($"Encryption scheme mismatch for columns/variables {string.Join(", ", names.Select(static name => $"'{name}'"))}. The encryption scheme for the columns/variables is {scheme} and the expression near line '{line}' expects it to be {expected}PLAINTEXT.", 33277, 16, 2);

    /// <summary>What a comparison for equality takes, of <see cref="EncryptionSchemeMismatch"/>.</summary>
    internal const string EqualityEncryption = "DETERMINISTIC, or RANDOMIZED, a BIN2 collation for string data types, and an enclave-enabled column encryption key, or ";

    /// <summary>What an ordering takes, of <see cref="EncryptionSchemeMismatch"/>.</summary>
    internal const string OrderingEncryption = "RANDOMIZED, a BIN2 collation for string data types, and an enclave-enabled column encryption key, or ";

    /// <summary>Msg 33514, after what a parameter's encryption isn't: the client is to ask for its metadata again.</summary>
    internal static SimulatedSqlException IncorrectEncryptionMetadata(SimulatedSqlException reason) =>
        Aggregate([reason, new("Incorrect encryption metadata was received from the client. The error occurred during the invocation of the batch and therefore the client can refresh the encryption metadata by calling sp_describe_parameter_encryption and retry.", 33514, 16, 1)]);
}
