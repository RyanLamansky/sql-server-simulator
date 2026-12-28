using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Always Encrypted as Transact-SQL sees it: the keys, the columns, what an
/// encrypted value may meet, and which parameters and variables take one
/// (probed 2026-12-28 against SQL Server 2025). <c>ColumnEncryptionWireTests</c>
/// drives it through SqlClient, which does the encrypting.
/// </summary>
[TestClass]
public sealed class ColumnEncryptionTests
{
    private const string Bin2 = "collate Latin1_General_BIN2";

    private static string Encrypted(string type = "deterministic", string key = "cek") =>
        $"encrypted with (column_encryption_key = {key}, encryption_type = {type}, algorithm = 'AEAD_AES_256_CBC_HMAC_SHA_256')";

    private static Simulation Keyed()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create column master key cmk with (key_store_provider_name = 'P', key_path = 'path/one')",
            "create column encryption key cek with values (column_master_key = cmk, algorithm = 'RSA_OAEP', encrypted_value = 0x0102)",
            "create column encryption key cek2 with values (column_master_key = cmk, algorithm = 'RSA_OAEP', encrypted_value = 0x03)");
        return simulation;
    }

    private static Simulation Seeded()
    {
        var simulation = Keyed();
        simulation.ExecuteBatches(
            $"create table t (id int primary key, ssn char(11) {Bin2} {Encrypted()} null, pay money {Encrypted("randomized")} null, name nvarchar(20) {Bin2} {Encrypted(key: "cek2")} null, n int {Encrypted()} null, note varchar(5) null)",
            "insert t (id, note) values (1, 'a'), (2, 'b')");
        return simulation;
    }

    private static DbCommand WithParameter(DbConnection connection, string sql, string name = "@s", object? value = null)
    {
        var command = connection.CreateCommand(sql);
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Value) = (name, value ?? "123-45-6789");
        _ = command.Parameters.Add(parameter);
        return command;
    }

    [TestMethod]
    [DataRow("select id from t where ssn = @s")]
    [DataRow("insert t (id, ssn) values (9, @s)")]
    [DataRow("update t set ssn = @s")]
    [DataRow("declare @x char(11) = @s; select id from t where ssn = @x")]
    [DataRow("merge t using (select 1 i, @s s) q on t.id = q.i when matched then update set ssn = q.s;")]
    public void PlainParameter_WhereCiphertextGoes_RaisesMsg206(string sql)
    {
        using var connection = Seeded().CreateOpenConnection();
        for (var run = 0; run < 2; run++)
        {
            using var command = WithParameter(connection, sql);
            AreEqual(206, Throws<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        }
    }

    [TestMethod]
    [DataRow("select id from t where ssn is null and id = 1", 1)]
    [DataRow("select count(ssn) from t", 0)]
    [DataRow("select count(distinct ssn) from t", 0)]
    [DataRow("select count(*) from (select distinct ssn from t) q", 1)]
    [DataRow("select count(*) from t group by ssn", 2)]
    [DataRow("select count(*) from t a join t b on a.ssn = b.ssn", 0)]
    [DataRow("select count(*) from t where ssn in (select ssn from t)", 0)]
    [DataRow("select datalength(ssn) from t where id = 1", null)]
    [DataRow("select cast(ssn as varchar(20)) from t where id = 1", null)]
    [DataRow("select convert(bigint, n) from t where id = 1", null)]
    [DataRow("select coalesce(ssn, ssn) from t where id = 1", null)]
    [DataRow("select case id when 1 then ssn end from t where id = 1", null)]
    [DataRow("select lag(ssn) over (order by id) from t", null)]
    [DataRow("select row_number() over (partition by ssn order by id) from t where id = 1", 1L)]
    [DataRow("select sum(id) from (select id, ssn from t union all select id, ssn from t) q", 6)]
    [DataRow("declare @x char(11); select @x = ssn from t where id = 1; select count(*) from t where ssn = @x or @x is null", 2)]
    public void WhatCiphertextTakes(string sql, object? expected) =>
        AreEqual(expected ?? DBNull.Value, Seeded().ExecuteScalar(sql));

    [TestMethod]
    // Ordered, or grouped by a value that encrypts differently each time.
    [DataRow("select id from t order by ssn", 33277)]
    [DataRow("select top 1 id from t order by pay", 33277)]
    [DataRow("select count(*) from t group by pay", 33277)]
    [DataRow("select max(ssn) from t", 33277)]
    [DataRow("select row_number() over (order by n) from t", 33277)]
    [DataRow("select max(id) over (partition by pay) from t", 33277)]
    [DataRow("select greatest(n, n) from t", 33277)]
    [DataRow("select id from t where ssn > ssn", 33277)]
    [DataRow("select id from t where ssn between ssn and ssn", 33277)]
    [DataRow("select id from t where pay = pay", 33277)]
    [DataRow("select distinct pay from t", 421)]
    [DataRow("select count(distinct pay) from t", 8117)]
    // Computed with.
    [DataRow("select n + 1 from t", 206)]
    [DataRow("select n + n from t", 33277)]
    [DataRow("select -n from t", 8117)]
    [DataRow("select sum(n) from t", 8117)]
    [DataRow("select len(ssn) from t", 206)]
    [DataRow("select upper(name) from t", 206)]
    [DataRow("select substring(ssn, 1, 3) from t", 33277)]
    [DataRow("select checksum(ssn) from t", 33277)]
    [DataRow("select ssn + 'a' from t", 402)]
    [DataRow("select id from t where ssn like 'x%'", 402)]
    [DataRow("select isnull(ssn, 'x') from t", 206)]
    [DataRow("select cast(ssn as varchar(5)) from t", 529)]
    [DataRow("select try_cast(n as smallint) from t", 529)]
    [DataRow("select convert(varbinary(100), ssn) from t", 529)]
    // Met by another encryption, or a plain value.
    [DataRow("select id from t where ssn = name", 402)]
    [DataRow("insert t (id, ssn) values (3, 'x')", 206)]
    [DataRow("insert t (id, ssn) values (3, 0x01)", 206)]
    [DataRow("update t set note = ssn", 206)]
    [DataRow("declare @t table (s char(11)); insert @t select ssn from t", 206)]
    [DataRow("select ssn into #x from t", 33296)]
    [DataRow("select approx_count_distinct(ssn) from t", 33277)]
    [DataRow("select n collate Latin1_General_BIN2 from t", 447)]
    [DataRow("declare @x int; select @x = n from t; print @x", 206)]
    [DataRow("declare @x int; select @x = n from t; exec sp_executesql N'select 1', N'@y int', @x", 33277)]
    [DataRow("exec sp_executesql N'select id from t where ssn = @y', N'@y char(11)', 'x'", 206)]
    [DataRow("select ssn from t for json path", 33283)]
    [DataRow("select ssn from t for xml auto", 33283)]
    public void WhatCiphertextRefuses(string sql, int number) => _ = Seeded().AssertSqlError(sql, number);

    [TestMethod]
    [DataRow("create table x (a varchar(10) {D})", 33289)]
    [DataRow("create table x (a xml {R})", 33280)]
    [DataRow("create table x (a sql_variant {R})", 33280)]
    [DataRow("create table x (a int {D} default 5)", 33285)]
    [DataRow("create table x (a int {R} primary key)", 33573)]
    [DataRow("create table x (a int {D}, b as len(a))", 206)]
    [DataRow("create table x (a int encrypted with (column_encryption_key = nope, encryption_type = deterministic, algorithm = 'AEAD_AES_256_CBC_HMAC_SHA_256'))", 33293)]
    [DataRow("create table x (a int encrypted with (column_encryption_key = cek, encryption_type = deterministic, algorithm = 'AES'))", 33292)]
    [DataRow("create table #x (a int {D})", 33293)]
    [DataRow("create type x as table (a int {D})", 102)]
    [DataRow("create index i on t (pay)", 33573)]
    [DataRow("create statistics s on t (pay)", 33573)]
    [DataRow("alter table t add constraint u unique (pay)", 33573)]
    [DataRow("alter table t add constraint d default 5 for n", 33285)]
    [DataRow("alter table t add constraint c check (n > 5)", 402)]
    [DataRow("alter table t alter column ssn char(11)", 33543)]
    [DataRow("alter table t alter column ssn char(12)", 33544)]
    [DataRow("alter table t alter column n int", 33543)]
    [DataRow("alter table t alter column id int {D}", 33543)]
    [DataRow("alter table t alter column n smallint {D}", 206)]
    [DataRow("alter table t alter column n add masked with (function = 'default()')", 16008)]
    [DataRow("create procedure p @s char(11) = 'x' as select id from t where ssn = @s", 206)]
    [DataRow("create function f (@s char(11) = 'x') returns int as begin return (select count(*) from t where ssn = @s) end", 206)]
    [DataRow("create function f (@s char(11) = 'x') returns table as return select id from t where ssn = @s", 206)]
    [DataRow("alter column encryption key cek add value (column_master_key = cmk, algorithm = 'RSA_OAEP', encrypted_value = 0x05)", 33291)]
    [DataRow("drop column master key cmk", 15580)]
    [DataRow("drop column encryption key cek", 33287)]
    public void Definitions_Refused(string sql, int number) =>
        _ = Seeded().AssertSqlError(sql.Replace("{D}", Encrypted(), StringComparison.Ordinal).Replace("{R}", Encrypted("randomized"), StringComparison.Ordinal), number);

    [TestMethod]
    public void AlterColumn_KeepsTheEncryptionAndHoldsMore()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "create index i on t (ssn)",
            $"alter table t alter column ssn varchar(20) {Bin2} {Encrypted()}",
            $"alter table t alter column n bigint {Encrypted()}",
            $"alter table t add q int {Encrypted("randomized")} null");
        AreEqual(
            "ssn varchar 20 DETERMINISTIC|pay money 8 RANDOMIZED|name nvarchar 40 DETERMINISTIC|n bigint 8 DETERMINISTIC|q int 4 RANDOMIZED",
            simulation.ExecuteScalar("select string_agg(concat(name, ' ', type_name(system_type_id), ' ', max_length, ' ', encryption_type_desc) collate database_default, '|') within group (order by column_id) from sys.columns where object_id = object_id('t') and encryption_type is not null"));
    }

    [TestMethod]
    public void ForeignKey_NeedsOneEncryptionOnBothSides()
    {
        var simulation = Keyed();
        _ = simulation.ExecuteNonQuery($"create table p (n bigint {Encrypted()} primary key)");
        _ = simulation.ExecuteNonQuery($"create table c (n bigint {Encrypted()} references p (n))");
        _ = simulation.AssertSqlError("create table d (n bigint references p (n))", 33281);
        _ = simulation.AssertSqlError($"create table d (n bigint {Encrypted(key: "cek2")} references p (n))", 33281);
    }

    [TestMethod]
    public void ModulesParameters_TakeTheirColumnsEncryption()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "create procedure p @id int, @s char(11), @m money as begin declare @local char(11) = @s; update t set ssn = @local, pay = @m where id = @id end",
            "create procedure outer_p @x char(11) as exec p 1, @x, null",
            "create function inline_f (@s char(11)) returns table as return select id from t where ssn = @s",
            "create function filled_f (@s char(11)) returns @r table (id int) as begin insert @r select id from t where ssn = @s; return end",
            "create function scalar_f (@s char(11)) returns int as begin declare @n int; select @n = count(*) from t where ssn = @s; return @n end");
        AreEqual(
            "filled_f.@s DETERMINISTIC|inline_f.@s DETERMINISTIC|outer_p.@x DETERMINISTIC|p.@m RANDOMIZED|p.@s DETERMINISTIC|scalar_f.@s DETERMINISTIC",
            simulation.ExecuteScalar("select string_agg(concat(object_name(object_id), '.', name, ' ', encryption_type_desc) collate database_default, '|') within group (order by object_name(object_id), name) from sys.parameters where encryption_type is not null"));
        _ = simulation.AssertSqlError("exec p 1, 'x', null", 206);
        _ = simulation.AssertSqlError("select dbo.scalar_f('x')", 206);
        _ = simulation.AssertSqlError("select * from filled_f('x')", 206);
        _ = simulation.AssertSqlError("select * from inline_f('x')", 206);
        _ = simulation.AssertSqlError("create view v as select * from inline_f('x')", 206);
        _ = simulation.ExecuteNonQuery("create view v as select * from inline_f(null)");
        AreEqual(0, simulation.ExecuteScalar("exec outer_p null; select dbo.scalar_f(ssn) from t where id = 1"));
        AreEqual(0, simulation.ExecuteScalar("select count(*) from t cross apply filled_f(t.ssn) a cross apply inline_f(t.ssn) b"));
    }

    [TestMethod]
    public void Trigger_CopiesCiphertextThroughItsVariables()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            $"create table audit (ssn char(11) {Bin2} {Encrypted()} null, id int)",
            "create trigger tr on t after update as begin declare @s char(11), @id int; select @s = ssn, @id = id from inserted; insert audit (ssn, id) values (@s, @id) end",
            "update t set note = 'c' where id = 2");
        AreEqual(2, simulation.ExecuteScalar("select id from audit where ssn is null"));
        _ = simulation.AssertSqlError("create trigger tr2 on t after update as begin declare @s char(11); select @s = ssn from inserted; update t set note = @s end", 206);
    }

    [TestMethod]
    public void DescribeParameterEncryption_NamesTheKeysAndTheParameters()
    {
        using var connection = Seeded().CreateOpenConnection();
        using var command = connection.CreateCommand("exec sp_describe_parameter_encryption N'insert t (id, ssn, pay, name) values (@i, @s, @p, @n)', N'@i int, @s char(11), @p money, @n nvarchar(20)'");
        using var reader = command.ExecuteReader();
        var keys = new List<string>();
        while (reader.Read())
            keys.Add($"{reader.GetInt32(0)} {reader["column_master_key_store_provider_name"]} {reader["column_master_key_path"]} {reader["column_encryption_key_encryption_algorithm_name"]} {Convert.ToHexString((byte[])reader["column_encryption_key_encrypted_value"])}");
        CollectionAssert.AreEqual(new[] { "1 P path/one RSA_OAEP 0102", "2 P path/one RSA_OAEP 03" }, keys);
        IsTrue(reader.NextResult());
        var parameters = new List<string>();
        while (reader.Read())
            parameters.Add($"{reader["parameter_name"]} {reader["column_encryption_type"]} {reader["column_encryption_key_ordinal"]}");
        CollectionAssert.AreEquivalent(new[] { "@i 0 0", "@s 1 1", "@p 2 1", "@n 1 2" }, parameters);
    }

    [TestMethod]
    [DataRow("select id from t where n in (select x from (select @b x) q) and id in (select x from (select @a x) q)")]
    [DataRow("select id from t where id in (select x from (select @a x) q) and n in (select x from (select @b x) q)")]
    [DataRow("select (select x from (select @a x) q), id from t where n = (select x from (select @b x) q)")]
    [DataRow("update t set n = (select v from (values (@b)) q (v)), id = (select v from (values (@a)) q (v)) where 1 = 0")]
    [DataRow("with c as (select @b v) select id from t where n in (select v from c) and id in (select v from (select @a v) c)")]
    [DataRow("select id from t cross apply (select @b v) q where n = q.v and id in (select v from (select @a v) q)")]
    [DataRow("merge t using (select @b c, 1 i) s on t.id = s.i and t.id in (select c from (select @a c) s) when matched then update set n = s.c;")]
    [DataRow("select x from (select @a x) q; select id from t join (select @b x) q on q.x = t.n")]
    public void DescribeParameterEncryption_TellsSourcesOfOneNameApart(string sql)
    {
        using var connection = Seeded().CreateOpenConnection();
        using var command = connection.CreateCommand($"exec sp_describe_parameter_encryption N'{sql}', N'@a int, @b int'");
        using var reader = command.ExecuteReader();
        IsTrue(reader.NextResult());
        var encrypted = new List<string>();
        while (reader.Read())
        {
            if ((byte)reader["column_encryption_type"] != 0)
                encrypted.Add((string)reader["parameter_name"]);
        }
        AreEqual("@b", string.Join(' ', encrypted));
    }

    [TestMethod]
    public void RefreshParameterEncryption_NamesAModule()
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery("create procedure p @s char(11) as select id from t where ssn = @s");
        _ = simulation.ExecuteNonQuery("exec sp_refresh_parameter_encryption 'p'");
        _ = simulation.AssertSqlError("exec sp_refresh_parameter_encryption 't'", 15165);
    }

    [TestMethod]
    public void BackupAndRestore_CarryTheKeysAndTheColumns()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "backup database simulated to disk = 'ae.bak'",
            "restore database copied from disk = 'ae.bak' with move 'simulated' to 'c.mdf', move 'simulated_log' to 'c.ldf'");
        const string columns = "select string_agg(concat(c.name, ' ', type_name(c.system_type_id), ' ', c.encryption_type_desc, ' ', k.name) collate database_default, '|') within group (order by c.column_id) from sys.columns c join sys.column_encryption_keys k on k.column_encryption_key_id = c.column_encryption_key_id where c.object_id = object_id('t')";
        AreEqual("ssn char DETERMINISTIC cek|pay money RANDOMIZED cek|name nvarchar DETERMINISTIC cek2|n int DETERMINISTIC cek", simulation.ExecuteScalar("use copied; " + columns));
        AreEqual("cek 0x0102 P|cek2 0x03 P", simulation.ExecuteScalar("use copied; select string_agg(concat(k.name, ' ', convert(varchar(20), v.encrypted_value, 1), ' ', m.key_store_provider_name) collate database_default, '|') within group (order by k.name) from sys.column_encryption_keys k join sys.column_encryption_key_values v on v.column_encryption_key_id = k.column_encryption_key_id join sys.column_master_keys m on m.column_master_key_id = v.column_master_key_id"));
        // In place, over the database it was taken from.
        simulation.ExecuteBatches("use copied; backup database copied to disk = 'ae2.bak'; delete t", "use master; restore database copied from disk = 'ae2.bak' with replace");
        AreEqual(2, simulation.ExecuteScalar("use copied; select count(*) from t a where a.ssn is null and not exists (select 1 from t b where b.ssn = a.ssn)"));
    }

    [TestMethod]
    public void KeyRotation_HoldsTwoValuesAtMost()
    {
        var simulation = Keyed();
        simulation.ExecuteBatches(
            "create column master key cmk2 with (key_store_provider_name = 'P', key_path = 'path/two')",
            "create column master key cmk3 with (key_store_provider_name = 'P', key_path = 'path/three')",
            "alter column encryption key cek add value (column_master_key = cmk2, algorithm = 'RSA_OAEP', encrypted_value = 0x04)");
        _ = simulation.AssertSqlError("alter column encryption key cek add value (column_master_key = cmk3, algorithm = 'RSA_OAEP', encrypted_value = 0x05)", 33288);
        _ = simulation.ExecuteNonQuery("alter column encryption key cek drop value (column_master_key = cmk)");
        AreEqual("cmk2", simulation.ExecuteScalar("select m.name from sys.column_encryption_key_values v join sys.column_master_keys m on m.column_master_key_id = v.column_master_key_id join sys.column_encryption_keys k on k.column_encryption_key_id = v.column_encryption_key_id where k.name = 'cek'"));
        _ = simulation.AssertSqlError("alter column encryption key cek drop value (column_master_key = cmk2)", 33275);
    }
}
