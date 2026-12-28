using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// Always Encrypted's keys and the column clause that names one (probed
// 2026-12-28 against SQL Server 2025).
partial class Simulation
{
    /// <summary>
    /// Whether some database has ever had an encrypted column, which every
    /// batch asks before it looks for the variables its statements encrypt.
    /// </summary>
    internal bool DeclaresColumnEncryption;

    /// <summary><c>COLUMN MASTER KEY</c> (true) or <c>COLUMN ENCRYPTION KEY</c> after the <c>COLUMN</c> at the cursor, which is left on <c>KEY</c>.</summary>
    private static bool ParsesColumnMasterKey(ParserContext context)
    {
        var master = IsKeyWord(context.GetNextRequired(), "MASTER");
        if (!master && !IsKeyWord(context.Token, "ENCRYPTION"))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        ExpectWord(context, "KEY");
        return master;
    }

    /// <summary><c>CREATE COLUMN { MASTER | ENCRYPTION } KEY</c>, cursor on <c>COLUMN</c>.</summary>
    private static bool TryParseCreateColumnKey(ParserContext context) =>
        ParsesColumnMasterKey(context) ? TryParseCreateColumnMasterKey(context) : TryParseCreateColumnEncryptionKey(context);

    /// <summary>
    /// <c>CREATE COLUMN MASTER KEY name WITH (KEY_STORE_PROVIDER_NAME = '…',
    /// KEY_PATH = '…' [, ENCLAVE_COMPUTATIONS (SIGNATURE = 0x…)])</c>, the
    /// first two in either order.
    /// </summary>
    private static bool TryParseCreateColumnMasterKey(ParserContext context)
    {
        var name = ParseKeyObjectName(context);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        RequireOperator(context, '(');
        string? provider = null;
        string? path = null;
        byte[]? signature = null;
        do
        {
            var option = context.GetNextRequired();
            if (IsKeyWord(option, "KEY_STORE_PROVIDER_NAME") && provider is null)
            {
                provider = ParseKeyLiteral(context);
            }
            else if (IsKeyWord(option, "KEY_PATH") && path is null)
            {
                path = ParseKeyLiteral(context);
            }
            else if (IsKeyWord(option, "ENCLAVE_COMPUTATIONS") && provider is not null && path is not null && signature is null)
            {
                RequireOperator(context, '(');
                ExpectWord(context, "SIGNATURE");
                signature = ParseKeyBinary(context);
                RequireOperator(context, ')');
            }
            else
            {
                throw SimulatedSqlException.SyntaxErrorNear(context);
            }
        }
        while (context.GetNextRequired() is Operator { Character: ',' });
        if (context.Token is not Operator { Character: ')' } || provider is null || path is null)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        EndKeyStatement(context);
        if (context.Batch.IsSkipping)
            return true;

        var batch = context.Batch;
        var database = context.CurrentDatabase;
        if (!PermissionEnforcement.HoldsDatabasePermission(batch, database, "ALTER ANY COLUMN MASTER KEY"))
            throw SimulatedSqlException.UserDoesNotHavePermission();
        var store = database.EncryptionKeys;
        lock (store.Gate)
        {
            var id = ++store.LastColumnMasterKeyId;
            if (store.ColumnMasterKeys.ContainsKey(name))
                throw SimulatedSqlException.NameTakenEndingOnlyStatement(name, 3);
            RecordSlotUndo<ColumnMasterKey>(context, store.ColumnMasterKeys, name, null);
            store.ColumnMasterKeys[name] = new(id, name, provider, path, signature, batch.CurrentStatement.UtcNow);
        }
        RecordKeyDdlEvent(context, "CREATE_COLUMN_MASTER_KEY", "COLUMN MASTER KEY", name, null, null);
        return true;
    }

    /// <summary>
    /// <c>CREATE COLUMN ENCRYPTION KEY name WITH VALUES (COLUMN_MASTER_KEY =
    /// key, ALGORITHM = '…', ENCRYPTED_VALUE = 0x…) [, (…)]</c>. The algorithm
    /// is the client's to know, so any name is taken.
    /// </summary>
    private static bool TryParseCreateColumnEncryptionKey(ParserContext context)
    {
        var name = ParseKeyObjectName(context);
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        ExpectWord(context, "VALUES");
        var written = new List<(string MasterKey, string Algorithm, byte[] Value)>();
        do
        {
            if (written.Count == 2)
                throw SimulatedSqlException.SyntaxErrorNearText(",");
            written.Add(ParseColumnEncryptionKeyValue(context));
        }
        while (context.GetNextOptional() is Operator { Character: ',' });
        EndKeyStatement(context, alreadyPast: true);
        if (context.Batch.IsSkipping)
            return true;

        var batch = context.Batch;
        var database = context.CurrentDatabase;
        if (!PermissionEnforcement.HoldsDatabasePermission(batch, database, "ALTER ANY COLUMN ENCRYPTION KEY"))
            throw SimulatedSqlException.UserDoesNotHavePermission();
        var store = database.EncryptionKeys;
        lock (store.Gate)
        {
            var id = ++store.LastColumnEncryptionKeyId;
            var values = written.ConvertAll(value => new ColumnEncryptionKeyValue(FindColumnMasterKey(store, value.MasterKey), value.Algorithm, value.Value));
            if (values is [var one, var other] && one.MasterKey == other.MasterKey)
                throw SimulatedSqlException.ColumnMasterKeyHasAValue(one.MasterKey.Name);
            if (store.ColumnEncryptionKeys.ContainsKey(name))
                throw SimulatedSqlException.NameTakenEndingOnlyStatement(name, 3);
            RecordSlotUndo<ColumnEncryptionKey>(context, store.ColumnEncryptionKeys, name, null);
            RecordSlotUndo<ColumnEncryptionKeyValues>(context, store.ColumnEncryptionKeyValues, name, null);
            var now = batch.CurrentStatement.UtcNow;
            store.ColumnEncryptionKeyValues[name] = new([.. values], now);
            store.ColumnEncryptionKeys[name] = new(database, id, name, now);
        }
        RecordKeyDdlEvent(context, "CREATE_COLUMN_ENCRYPTION_KEY", "COLUMN ENCRYPTION KEY", name, null, null);
        return true;
    }

    /// <summary>
    /// <c>ALTER COLUMN ENCRYPTION KEY name { ADD | DROP } VALUE (…)</c>, cursor
    /// on <c>COLUMN</c>: how a client puts a new master key in an old one's
    /// place. A key holds one or two values. A master key takes no
    /// <c>ALTER</c>.
    /// </summary>
    private static bool TryParseAlterColumnKey(ParserContext context)
    {
        if (ParsesColumnMasterKey(context))
            throw SimulatedSqlException.SyntaxErrorNearText("MASTER");
        var name = ParseKeyObjectName(context);
        var add = IsKeyWord(context.Token, "ADD");
        if (!add && !IsKeyWord(context.Token, "DROP"))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        ExpectWord(context, "VALUE");
        var (masterKeyName, algorithm, encryptedValue) = add ? ParseColumnEncryptionKeyValue(context) : (ParseOnlyColumnMasterKey(context), "", []);
        EndKeyStatement(context);
        if (context.Batch.IsSkipping)
            return true;

        var batch = context.Batch;
        var database = context.CurrentDatabase;
        var store = database.EncryptionKeys;
        lock (store.Gate)
        {
            if (!PermissionEnforcement.HoldsDatabasePermission(batch, database, "ALTER ANY COLUMN ENCRYPTION KEY") || !store.ColumnEncryptionKeys.TryGetValue(name, out var key))
                throw SimulatedSqlException.ColumnKeyNotFound("column encryption key", name);
            var masterKey = FindColumnMasterKey(store, masterKeyName);
            var before = key.Values;
            ColumnEncryptionKeyValue[] after;
            if (add)
            {
                if (before.Values.Length == 1 && before.Values[0].MasterKey == masterKey)
                    throw SimulatedSqlException.ColumnMasterKeyHasAValue(masterKey.Name);
                after = before.Values.Length == 2
                    ? throw SimulatedSqlException.ColumnEncryptionKeyHasTwoValues()
                    : [.. before.Values, new(masterKey, algorithm, encryptedValue)];
            }
            else
            {
                after = [.. before.Values.Where(value => value.MasterKey != masterKey)];
                if (after.Length == 0)
                    throw SimulatedSqlException.ColumnEncryptionKeyNeedsAValue();
                if (after.Length == before.Values.Length)
                    throw SimulatedSqlException.ColumnKeyNotFound("column master key", masterKeyName);
            }
            RecordSlotUndo(context, store.ColumnEncryptionKeyValues, key.Name, before);
            store.ColumnEncryptionKeyValues[key.Name] = new(after, batch.CurrentStatement.UtcNow);
        }
        RecordKeyDdlEvent(context, "ALTER_COLUMN_ENCRYPTION_KEY", "COLUMN ENCRYPTION KEY", name, null, null);
        return true;
    }

    /// <summary><c>DROP COLUMN { MASTER | ENCRYPTION } KEY name</c>, cursor on <c>COLUMN</c>: refused while a column encryption key, or a column, rests on it.</summary>
    private static bool TryParseDropColumnKey(ParserContext context)
    {
        var master = ParsesColumnMasterKey(context);
        var name = ParseKeyObjectName(context);
        EndKeyStatement(context, alreadyPast: true);
        if (context.Batch.IsSkipping)
            return true;

        var database = context.CurrentDatabase;
        var store = database.EncryptionKeys;
        var allowed = PermissionEnforcement.HoldsDatabasePermission(context.Batch, database, master ? "ALTER ANY COLUMN MASTER KEY" : "ALTER ANY COLUMN ENCRYPTION KEY");
        lock (store.Gate)
        {
            if (master)
            {
                if (!allowed || !store.ColumnMasterKeys.TryGetValue(name, out var masterKey))
                    throw SimulatedSqlException.ColumnKeyNotFound("column master key", name);
                foreach (var (_, encryptionKey) in store.ColumnEncryptionKeys.ToArray().OrderBy(static entry => entry.Value.Id))
                {
                    if (Array.Exists(encryptionKey.Values.Values, value => value.MasterKey == masterKey))
                        throw SimulatedSqlException.ColumnMasterKeyInUse(encryptionKey.Name);
                }
                RecordSlotUndo(context, store.ColumnMasterKeys, name, masterKey);
                _ = store.ColumnMasterKeys.TryRemove(name, out _);
            }
            else
            {
                if (!allowed || !store.ColumnEncryptionKeys.TryGetValue(name, out var key))
                    throw SimulatedSqlException.ColumnKeyNotFound("column encryption key", name);
                if (ColumnEncryptedBy(database, key) is var (table, column))
                    throw SimulatedSqlException.ColumnEncryptionKeyInUse(key.Name, table.Name, column.Name);
                RecordSlotUndo(context, store.ColumnEncryptionKeyValues, name, key.Values);
                RecordSlotUndo(context, store.ColumnEncryptionKeys, name, key);
                _ = store.ColumnEncryptionKeys.TryRemove(name, out _);
                _ = store.ColumnEncryptionKeyValues.TryRemove(name, out _);
            }
        }
        var kind = master ? "COLUMN MASTER KEY" : "COLUMN ENCRYPTION KEY";
        RecordKeyDdlEvent(context, master ? "DROP_COLUMN_MASTER_KEY" : "DROP_COLUMN_ENCRYPTION_KEY", kind, name, null, null);
        return true;
    }

    /// <summary>The first column <paramref name="key"/> encrypts, or null.</summary>
    private static (HeapTable Table, HeapColumn Column)? ColumnEncryptedBy(Database database, ColumnEncryptionKey key)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
            {
                if (Array.Find(table.Columns, column => column.Type is EncryptedSqlType encrypted && ReferenceEquals(encrypted.Key, key)) is { } column)
                    return (table, column);
            }
        }
        return null;
    }

    private static ColumnMasterKey FindColumnMasterKey(EncryptionKeyStore store, string name) =>
        store.ColumnMasterKeys.TryGetValue(name, out var key) ? key : throw SimulatedSqlException.ColumnKeyNotFound("column master key", name);

    /// <summary><c>(COLUMN_MASTER_KEY = key, ALGORITHM = '…', ENCRYPTED_VALUE = 0x…)</c> after the cursor, which is left on the closing parenthesis.</summary>
    private static (string MasterKey, string Algorithm, byte[] Value) ParseColumnEncryptionKeyValue(ParserContext context)
    {
        RequireOperator(context, '(');
        ExpectWord(context, "COLUMN_MASTER_KEY");
        var masterKey = ParseOptionName(context);
        string? algorithm = null;
        byte[]? value = null;
        while (context.GetNextRequired() is Operator { Character: ',' })
        {
            var option = context.GetNextRequired();
            if (IsKeyWord(option, "ALGORITHM") && algorithm is null)
                algorithm = ParseKeyLiteral(context);
            else if (IsKeyWord(option, "ENCRYPTED_VALUE") && value is null)
                value = ParseKeyBinary(context);
            else
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        // One left out is an error at the VALUES ahead of the list.
        return algorithm is null || value is null ? throw SimulatedSqlException.SyntaxErrorNearText("values") : (masterKey, algorithm, value);
    }

    /// <summary><c>(COLUMN_MASTER_KEY = key)</c> after the cursor, which is left on the closing parenthesis.</summary>
    private static string ParseOnlyColumnMasterKey(ParserContext context)
    {
        RequireOperator(context, '(');
        ExpectWord(context, "COLUMN_MASTER_KEY");
        var name = ParseOptionName(context);
        RequireOperator(context, ')');
        return name;
    }

    private static void RequireOperator(ParserContext context, char character)
    {
        if (context.GetNextRequired() is not Operator op || op.Character != character)
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>The <c>= name</c> after an option's word.</summary>
    private static string ParseOptionName(ParserContext context)
    {
        RequireOperator(context, '=');
        return context.GetNextRequired() is Name { Value: var name } ? name : throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>The <c>= 0x…</c> after an option's word.</summary>
    private static byte[] ParseKeyBinary(ParserContext context)
    {
        RequireOperator(context, '=');
        return context.GetNextRequired() is Literal { Value: { Type: VarbinarySqlType } value } ? value.AsBytes : throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>
    /// A column's <c>ENCRYPTED WITH (COLUMN_ENCRYPTION_KEY = key,
    /// ENCRYPTION_TYPE = { DETERMINISTIC | RANDOMIZED }, ALGORITHM = '…')</c>,
    /// its options in any order and none left out, cursor on
    /// <c>ENCRYPTED</c> and left past the clause.
    /// </summary>
    private readonly struct ColumnEncryptionClause
    {
        private readonly string keyName;
        private readonly bool randomized;
        private readonly string algorithm;

        public ColumnEncryptionClause(ParserContext context)
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.With })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            RequireOperator(context, '(');
            string? key = null;
            bool? random = null;
            string? named = null;
            do
            {
                var option = context.GetNextRequired();
                if (IsKeyWord(option, "COLUMN_ENCRYPTION_KEY") && key is null)
                {
                    key = ParseOptionName(context);
                }
                else if (IsKeyWord(option, "ENCRYPTION_TYPE") && random is null)
                {
                    RequireOperator(context, '=');
                    random = IsKeyWord(context.GetNextRequired(), "RANDOMIZED")
                        || (IsKeyWord(context.Token, "DETERMINISTIC") ? false : throw SimulatedSqlException.SyntaxErrorNear(context));
                }
                else if (IsKeyWord(option, "ALGORITHM") && named is null)
                {
                    named = ParseKeyLiteral(context);
                }
                else
                {
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                }
            }
            while (context.GetNextRequired() is Operator { Character: ',' });
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (key is null || random is null || named is null)
                throw SimulatedSqlException.SyntaxErrorNearText("ENCRYPTED");
            (this.keyName, this.randomized, this.algorithm) = (key, random.Value, named);
            context.MoveNextOptional();
        }

        /// <summary>The type of a column of <paramref name="plain"/> encrypted as the clause says, in <paramref name="database"/>.</summary>
        public EncryptedSqlType Encrypt(BatchContext batch, Database database, string column, SqlType plain, AliasType? alias)
        {
            if (alias is not null || plain is ClrUdtSqlType)
                throw SimulatedSqlException.EncryptedColumnOfUserType(column);
            if (plain is SystemNameSqlType)
                throw SimulatedSqlException.TypeNotSupportedForEncryption(column, "sysname", 4);
            if (plain.IsLob || plain is SqlVariantSqlType or VectorSqlType or RowVersionSqlType or HierarchyIdSqlType)
                throw SimulatedSqlException.TypeNotSupportedForEncryption(column, plain is SpatialSqlType or HierarchyIdSqlType ? "sys." + plain : plain is RowVersionSqlType ? "timestamp" : plain.ToString()!);
            if (!BuiltInToken.Equals(this.algorithm, EncryptedSqlType.AlgorithmName))
                throw SimulatedSqlException.ColumnEncryptionAlgorithmNotSupported(this.algorithm);
            if (!database.EncryptionKeys.ColumnEncryptionKeys.TryGetValue(this.keyName, out var key))
                throw SimulatedSqlException.ColumnKeyNotFound("column encryption key", this.keyName, 8);
            if (!this.randomized && SqlType.IsCollatedString(plain) && !plain.Collation!.Name.EndsWith("_BIN2", StringComparison.OrdinalIgnoreCase))
                throw SimulatedSqlException.EncryptedColumnCollationNotBin2(column);
            batch.Connection.Simulation.DeclaresColumnEncryption = true;
            return key.TypeOf(plain, this.randomized);
        }
    }

    /// <summary>Refuses a randomized column as a key, which nothing could look up, with the Msg 1750 a constraint or an inline index follows it by (Msg 33573).</summary>
    private static void RejectRandomizedKeyColumn(HeapColumn column, string tableName, bool viaConstraint = false)
    {
        if (column.Type is not EncryptedSqlType { Randomized: true })
            return;
        var refused = SimulatedSqlException.RandomizedColumnAsKey(tableName, column.Name);
        throw viaConstraint ? SimulatedSqlException.FollowedByConstraintNotCreated(refused) : refused;
    }

    /// <summary>
    /// The type an <c>ALTER COLUMN</c> that names <paramref name="plain"/>
    /// gives <paramref name="existing"/>, where either is encrypted: the same
    /// ciphertext as a type that holds every value the column's does. The keys
    /// real encrypts in place under are an enclave's (probed 2026-12-28 against
    /// SQL Server 2025: Msg 33543, Msg 33544 with another type, Msg 206 where
    /// the encryption stays and the type is narrower or another's).
    /// </summary>
    private static EncryptedSqlType AlteredEncryptedType(BatchContext batch, HeapColumn existing, SqlType plain, ColumnEncryptionClause? clause, AliasType? alias)
    {
        var altered = clause?.Encrypt(batch, batch.CurrentDatabase, existing.Name, plain, alias);
        if (altered is null || existing.Type is not EncryptedSqlType current || !altered.SharesSchemeWith(current))
        {
            throw string.Equals(plain.ToString(), existing.PlainType.ToString(), StringComparison.Ordinal) && plain.Collation?.StorageEncoding == existing.PlainType.Collation?.StorageEncoding
                ? SimulatedSqlException.CannotReencryptColumnInPlace(existing.Name)
                : SimulatedSqlException.CannotChangeEncryptionAndType(existing.Name);
        }
        return altered.Holds(current.Plain) ? altered : throw SimulatedSqlException.OperandTypeClash(current, altered);
    }

    /// <summary>The database a table of <paramref name="tableName"/> is made in, whose column encryption keys its columns name: a temporary one's or a variable's is tempdb.</summary>
    private static Database ColumnKeyDatabase(ParserContext context, string tableName, bool isTableVariable) =>
        isTableVariable || tableName.StartsWith('#') ? context.Connection.Simulation.Databases[TempdbDatabaseName] : context.CurrentDatabase;
}
