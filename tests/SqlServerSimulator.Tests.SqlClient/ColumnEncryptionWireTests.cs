using Microsoft.Data.SqlClient;
using System.Data;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Always Encrypted through SqlClient, which asks what a statement's parameters
/// are encrypted by, encrypts them, and decrypts what comes back, the server
/// seeing ciphertext alone (each scenario played on SQL Server 2025 on
/// 2026-12-28 with the same answers).
/// </summary>
[TestClass]
public sealed class ColumnEncryptionWireTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Ssn = "123-45-6789";

    /// <summary>Keeps the column key in the clear behind a byte, as no real provider would.</summary>
    private sealed class PlainKeyProvider : SqlColumnEncryptionKeyStoreProvider
    {
        public static readonly byte[] Key = [.. Enumerable.Range(1, 32).Select(static i => (byte)(i * 7))];

        public override byte[] DecryptColumnEncryptionKey(string masterKeyPath, string encryptionAlgorithm, byte[] encryptedColumnEncryptionKey) => encryptedColumnEncryptionKey[1..];

        public override byte[] EncryptColumnEncryptionKey(string masterKeyPath, string encryptionAlgorithm, byte[] columnEncryptionKey) => [1, .. columnEncryptionKey];
    }

    private static async Task<SimulatedNetworkListener> ListenAsync(CancellationToken cancellationToken)
    {
        static string Encrypted(string type) => $"encrypted with (column_encryption_key = cek, encryption_type = {type}, algorithm = 'AEAD_AES_256_CBC_HMAC_SHA_256')";
        var simulation = new Simulation();
        foreach (var sql in new[]
        {
            "create column master key cmk with (key_store_provider_name = 'PLAIN', key_path = 'path')",
            $"create column encryption key cek with values (column_master_key = cmk, algorithm = 'RSA_OAEP', encrypted_value = 0x01{Convert.ToHexString(PlainKeyProvider.Key)})",
            $"create table t (id int primary key, ssn char(11) collate Latin1_General_BIN2 {Encrypted("deterministic")} null, pay money {Encrypted("randomized")} null, big varchar(max) collate Latin1_General_BIN2 {Encrypted("randomized")} null, note varchar(10) null)",
            "create index i on t (ssn)",
            "create procedure p_add @id int, @ssn char(11), @pay money as insert t (id, ssn, pay) values (@id, @ssn, @pay)",
            "create procedure p_find @ssn char(11) as select id, ssn, pay from t where ssn = @ssn",
            "create procedure p_nested @s char(11) as begin declare @x char(11) = @s; exec p_find @x end",
            "create procedure p_out @id int, @ssn char(11) output, @n int output as select @ssn = ssn, @n = 5 from t where id = @id",
        })
        {
            using var connection = simulation.CreateDbConnection();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            _ = command.ExecuteNonQuery();
        }
        return await simulation.ListenLocalAsync(0, cancellationToken);
    }

    private static async Task<SqlConnection> OpenEncryptingAsync(SimulatedNetworkListener listener, CancellationToken cancellationToken, string extra = "")
    {
        var connection = new SqlConnection(Wire.ConnectionString(listener, ";Column Encryption Setting=Enabled" + extra));
        connection.RegisterColumnEncryptionKeyStoreProvidersOnConnection(new Dictionary<string, SqlColumnEncryptionKeyStoreProvider> { ["PLAIN"] = new PlainKeyProvider() });
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static SqlCommand Command(SqlConnection connection, string sql, params (string Name, SqlDbType Type, int Size, object? Value)[] parameters)
    {
        var command = new SqlCommand(sql, connection) { CommandType = sql.StartsWith("p_", StringComparison.Ordinal) ? CommandType.StoredProcedure : CommandType.Text };
        foreach (var (name, type, size, value) in parameters)
            command.Parameters.Add(name, type, size).Value = value ?? DBNull.Value;
        return command;
    }

    private static (string, SqlDbType, int, object?) SsnParameter(string? value = Ssn, string name = "@ssn") => (name, SqlDbType.Char, 11, value);

    private async Task<string> RowsAsync(SqlCommand command)
    {
        await using (command)
        {
            await using var reader = await command.ExecuteReaderAsync(this.TestContext.CancellationToken);
            var rows = new List<string>();
            while (await reader.ReadAsync(this.TestContext.CancellationToken))
                rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "null" : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{reader.GetValue(i)}"))));
            return string.Join('|', rows);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(";MultipleActiveResultSets=True")]
    public async Task ValuesRoundTrip_AndCompare(string extra)
    {
        await using var listener = await ListenAsync(this.TestContext.CancellationToken);
        await using var connection = await OpenEncryptingAsync(listener, this.TestContext.CancellationToken, extra);
        var large = new string('x', 20_000);
        AreEqual("", await this.RowsAsync(Command(connection, "insert t (id, ssn, pay, big, note) values (@id, @ssn, @pay, @big, @note)",
            ("@id", SqlDbType.Int, 0, 1), SsnParameter(), ("@pay", SqlDbType.Money, 0, 12.5m), ("@big", SqlDbType.VarChar, -1, large), ("@note", SqlDbType.VarChar, 10, "plain"))));
        AreEqual("", await this.RowsAsync(Command(connection, "p_add", ("@id", SqlDbType.Int, 0, 2), SsnParameter("999-99-9999"), ("@pay", SqlDbType.Money, 0, null))));

        AreEqual($"1 {Ssn} 12.5000 plain|2 999-99-9999 null null", await this.RowsAsync(Command(connection, "select id, ssn, pay, note from t order by id")));
        AreEqual(large, await this.RowsAsync(Command(connection, "select big from t where id = 1")));
        AreEqual("1", await this.RowsAsync(Command(connection, "select id from t where ssn = @ssn", SsnParameter())));
        AreEqual("2", await this.RowsAsync(Command(connection, "select id from t where ssn in (@a, @b)", SsnParameter("999-99-9999", "@a"), SsnParameter("000-00-0000", "@b"))));
        AreEqual($"1 {Ssn} 12.5000", await this.RowsAsync(Command(connection, "p_find", SsnParameter())));
        AreEqual("2 999-99-9999 null", await this.RowsAsync(Command(connection, "p_nested", SsnParameter("999-99-9999", "@s"))));
        AreEqual("1 99.0000 12.5000", await this.RowsAsync(Command(connection, "update t set pay = @pay output inserted.id, inserted.pay, deleted.pay where ssn = @ssn", ("@pay", SqlDbType.Money, 0, 99m), SsnParameter())));
        AreEqual("INSERT 555-55-5555", await this.RowsAsync(Command(connection,
            "merge t using (select @id i, @ssn s) q on t.id = q.i when matched then update set ssn = q.s when not matched then insert (id, ssn) values (q.i, q.s) output $action, inserted.ssn;",
            ("@id", SqlDbType.Int, 0, 5), SsnParameter("555-55-5555"))));
    }

    [TestMethod]
    [DataRow("insert t (id, ssn) select 2, @ssn")]
    [DataRow("insert t (id, ssn) select 2, @ssn union all select 3, @ssn")]
    [DataRow("insert t (id, ssn) select a, b from (values (2, @ssn)) q (a, b)")]
    [DataRow("with c as (select @ssn s) insert t (id, ssn) select 2, s from c")]
    [DataRow("update t set ssn = (select @ssn) output inserted.id")]
    [DataRow("select id from t where ssn = cast(@ssn as varchar(20))")]
    [DataRow("select id from t where ssn = (select @ssn)")]
    [DataRow("select id from t where ssn in (select @ssn)")]
    [DataRow("select id from t where ssn = case when 1 = 1 then @ssn end")]
    [DataRow("select id from t where ssn = isnull(@ssn, ssn)")]
    [DataRow("select id from t cross apply (select @ssn s) q where q.s = t.ssn")]
    [DataRow("select id from t join (values (@ssn)) q (s) on q.s = t.ssn")]
    [DataRow("declare @x char(11) = (select @ssn); select id from t where ssn = @x")]
    [DataRow("select id from f_inline(@ssn)")]
    [DataRow("select id from f_filled(@ssn)")]
    [DataRow("select f.id from t cross apply f_inline(@ssn) f")]
    [DataRow("exec p_find @ssn")]
    public async Task ParameterIsEncrypted_WhereverItsValueGoes(string sql)
    {
        await using var listener = await ListenAsync(this.TestContext.CancellationToken);
        await using var connection = await OpenEncryptingAsync(listener, this.TestContext.CancellationToken);
        _ = await this.RowsAsync(Command(connection, "p_add", ("@id", SqlDbType.Int, 0, 1), SsnParameter(), ("@pay", SqlDbType.Money, 0, 1m)));
        foreach (var function in new[] { "f_inline (@s char(11)) returns table as return select id from t where ssn = @s", "f_filled (@s char(11)) returns @r table (id int) as begin insert @r select id from t where ssn = @s; return end" })
            _ = await this.RowsAsync(new SqlCommand("create function " + function, connection));
        var rows = await this.RowsAsync(Command(connection, sql, SsnParameter()));
        if (sql.Contains("insert t", StringComparison.Ordinal))
            rows = await this.RowsAsync(Command(connection, "select min(id) from t where ssn = @ssn and id > 1 having min(id) = 2", SsnParameter())) == "2" ? "1" : "not found";
        StartsWith("1", rows);
    }

    [TestMethod]
    public async Task ColumnRecreatedUnderAnotherKey_ClientFindsOut()
    {
        await using var listener = await ListenAsync(this.TestContext.CancellationToken);
        await using var connection = await OpenEncryptingAsync(listener, this.TestContext.CancellationToken);
        const string insert = "insert t (id, ssn) values (@id, @ssn)";
        (string, SqlDbType, int, object?) id = ("@id", SqlDbType.Int, 0, 1);
        _ = await this.RowsAsync(Command(connection, insert, id, SsnParameter()));
        _ = await this.RowsAsync(Command(connection, "p_find", SsnParameter()));
        foreach (var column in new[] { "", "encrypted with (column_encryption_key = cek, encryption_type = randomized, algorithm = 'AEAD_AES_256_CBC_HMAC_SHA_256')", "" })
        {
            _ = await this.RowsAsync(new SqlCommand($"drop table t; create table t (id int primary key, ssn char(11) collate Latin1_General_BIN2 {column} null, pay money null)", connection));
            // The run that recompiles the plan fails, and the next is told
            // to ask for the parameter's encryption again, which SqlClient does.
            var error = await ThrowsAsync<SqlException>(() => this.RowsAsync(Command(connection, insert, id, SsnParameter())));
            AreEqual("206", string.Join(' ', error.Errors.Cast<SqlError>().Select(static e => e.Number)));
            _ = await this.RowsAsync(Command(connection, insert, id, SsnParameter()));
            AreEqual(Ssn, await this.RowsAsync(Command(connection, "select ssn from t")));
        }
        AreEqual($"1 {Ssn} null", await this.RowsAsync(Command(connection, "p_find", SsnParameter())));
    }

    [TestMethod]
    public async Task OutputParameter_ComesBackDecrypted()
    {
        await using var listener = await ListenAsync(this.TestContext.CancellationToken);
        await using var connection = await OpenEncryptingAsync(listener, this.TestContext.CancellationToken);
        _ = await this.RowsAsync(Command(connection, "p_add", ("@id", SqlDbType.Int, 0, 1), SsnParameter(), ("@pay", SqlDbType.Money, 0, 1m)));
        await using var command = Command(connection, "p_out", ("@id", SqlDbType.Int, 0, 1), SsnParameter(null), ("@n", SqlDbType.Int, 0, null));
        command.Parameters[1].Direction = command.Parameters[2].Direction = ParameterDirection.Output;
        _ = await command.ExecuteNonQueryAsync(this.TestContext.CancellationToken);
        AreEqual(Ssn, command.Parameters[1].Value);
        AreEqual(5, command.Parameters[2].Value);
    }

    [TestMethod]
    public async Task ClientWithoutColumnEncryption_ReadsCiphertextAndSendsNone()
    {
        await using var listener = await ListenAsync(this.TestContext.CancellationToken);
        await using var encrypting = await OpenEncryptingAsync(listener, this.TestContext.CancellationToken);
        _ = await this.RowsAsync(Command(encrypting, "p_add", ("@id", SqlDbType.Int, 0, 1), SsnParameter(), ("@pay", SqlDbType.Money, 0, 1m)));
        const string find = "select id from t where ssn = @ssn";
        AreEqual("1", await this.RowsAsync(Command(encrypting, find, SsnParameter())));

        await using var plain = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        await using (var command = new SqlCommand("select ssn, pay from t", plain))
        await using (var reader = await command.ExecuteReaderAsync(this.TestContext.CancellationToken))
        {
            IsTrue(await reader.ReadAsync(this.TestContext.CancellationToken));
            AreEqual("varbinary varbinary", $"{reader.GetDataTypeName(0)} {reader.GetDataTypeName(1)}");
            HasCount(65, reader.GetFieldValue<byte[]>(0));
        }
        // Not by the plan the encrypted parameter's run left.
        var error = await ThrowsAsync<SqlException>(() => this.RowsAsync(Command(plain, find, SsnParameter())));
        AreEqual("206 33514", string.Join(' ', error.Errors.Cast<SqlError>().Select(static e => e.Number)));
    }

    [TestMethod]
    public async Task BulkCopy_EncryptsOrCopiesTheCiphertext()
    {
        await using var listener = await ListenAsync(this.TestContext.CancellationToken);
        await using var encrypting = await OpenEncryptingAsync(listener, this.TestContext.CancellationToken);
        using var rows = new DataTable { Columns = { { "id", typeof(int) }, { "ssn", typeof(string) }, { "pay", typeof(decimal) } } };
        _ = rows.Rows.Add(1, Ssn, 3m);
        _ = rows.Rows.Add(2, DBNull.Value, DBNull.Value);
        using (var copy = new SqlBulkCopy(encrypting) { DestinationTableName = "t" })
        {
            foreach (DataColumn column in rows.Columns)
                _ = copy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            await copy.WriteToServerAsync(rows, this.TestContext.CancellationToken);
        }

        await using var source = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        await using var target = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        await using (var command = new SqlCommand("select id + 10 id, ssn, pay from t", source))
        await using (var reader = await command.ExecuteReaderAsync(this.TestContext.CancellationToken))
        using (var copy = new SqlBulkCopy(target, SqlBulkCopyOptions.AllowEncryptedValueModifications, null) { DestinationTableName = "t" })
        {
            foreach (var column in new[] { "id", "ssn", "pay" })
                _ = copy.ColumnMappings.Add(column, column);
            await copy.WriteToServerAsync(reader, this.TestContext.CancellationToken);
        }

        // Only where it says that is what it does.
        await using (var command = new SqlCommand("select id + 20 id, ssn from t", source))
        await using (var reader = await command.ExecuteReaderAsync(this.TestContext.CancellationToken))
        using (var copy = new SqlBulkCopy(target) { DestinationTableName = "t" })
        {
            foreach (var column in new[] { "id", "ssn" })
                _ = copy.ColumnMappings.Add(column, column);
            AreEqual(4816, (await ThrowsAsync<SqlException>(() => copy.WriteToServerAsync(reader, this.TestContext.CancellationToken))).Number);
        }

        AreEqual($"1 {Ssn} 3.0000|2 null null|11 {Ssn} 3.0000|12 null null", await this.RowsAsync(Command(encrypting, "select id, ssn, pay from t order by id")));
        AreEqual("1|11", await this.RowsAsync(Command(encrypting, "select id from t where ssn = @ssn order by id", SsnParameter())));
    }

    [TestMethod]
    public async Task PreparedCommand_EncryptsEachValue()
    {
        await using var listener = await ListenAsync(this.TestContext.CancellationToken);
        await using var connection = await OpenEncryptingAsync(listener, this.TestContext.CancellationToken);
        foreach (var (id, ssn) in new[] { (1, Ssn), (2, "999-99-9999") })
            _ = await this.RowsAsync(Command(connection, "p_add", ("@id", SqlDbType.Int, 0, id), SsnParameter(ssn), ("@pay", SqlDbType.Money, 0, null)));
        await using var command = Command(connection, "select id from t where ssn = @ssn", SsnParameter());
        await command.PrepareAsync(this.TestContext.CancellationToken);
        AreEqual(1, await command.ExecuteScalarAsync(this.TestContext.CancellationToken));
        command.Parameters[0].Value = "999-99-9999";
        AreEqual(2, await command.ExecuteScalarAsync(this.TestContext.CancellationToken));
    }
}
