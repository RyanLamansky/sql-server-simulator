using System.Data;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <see cref="SqlBulkCopy"/> over the TDS endpoint: the metadata pre-batch
/// (FMTONLY + <c>sp_tablecollations_100</c>), the <c>INSERT BULK</c> statement,
/// and the <c>BulkLoadBCP</c> data stream. Semantics (constraint trust, trigger
/// firing, KeepIdentity / KeepNulls, transaction scope) were probed against
/// SQL Server 2025 (2026-07-18) and are asserted here to those probed facts.
/// </summary>
[TestClass]
public sealed class BulkCopyTests
{
    public TestContext TestContext { get; set; } = null!;

    private static async Task<(Simulation Simulation, SimulatedNetworkListener Listener, SqlConnection Connection)> SetUpAsync(string ddl, CancellationToken token)
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, ddl);
        var listener = await simulation.ListenLocalAsync(0, token);
        var connection = await Wire.OpenAsync(listener, token);
        return (simulation, listener, connection);
    }

    private static object? Scalar(SqlConnection connection, string sql)
    {
        using var command = new SqlCommand(sql, connection);
        return command.ExecuteScalar();
    }

    private static void Exec(SqlConnection connection, string sql)
    {
        using var command = new SqlCommand(sql, connection);
        _ = command.ExecuteNonQuery();
    }

    private static void Map(SqlBulkCopy bulk, string source, string destination) =>
        _ = bulk.ColumnMappings.Add(source, destination);

    private static DataTable Table(params (string Name, Type Type)[] columns)
    {
        var table = new DataTable();
        foreach (var (name, type) in columns)
            _ = table.Columns.Add(name, type);
        return table;
    }

    /// <summary>A bulk copy is one transaction's inserts to change data capture, and its jobs' notices reach the client as messages.</summary>
    [TestMethod]
    public async Task CapturedTable_HasEachRow()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int primary key, a varchar(20)); exec sys.sp_cdc_enable_db", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        var notices = 0;
        connection.InfoMessage += (_, e) => notices += e.Errors.Count;
        Exec(connection, "exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null");
        AreEqual(4, notices);
        var data = Table(("id", typeof(int)), ("a", typeof(string)));
        for (var i = 0; i < 300; i++)
            _ = data.Rows.Add(i, "x");
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
        AreEqual("300,1,300", Scalar(connection, "select concat(count(*), ',', count(distinct __$start_lsn), ',', count(distinct __$seqval)) from cdc.dbo_t_CT where __$operation = 2"));
    }

    /// <summary>SqlClient sends a <c>json</c> column's text as a <c>varchar(max)</c> of no collation, in UTF-8.</summary>
    [TestMethod]
    public async Task Json_IsReadAsUtf8()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int, d json, v varchar(20))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        var data = Table(("id", typeof(int)), ("d", typeof(string)), ("v", typeof(string)));
        _ = data.Rows.Add(1, /*lang=json*/ """{"a":"漢é𩸽"}""", "é");
        _ = data.Rows.Add(2, DBNull.Value, "x");
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);

        AreEqual(/*lang=json*/ """{"a":"漢é𩸽"}""", Scalar(connection, "select cast(d as nvarchar(max)) from t where id = 1"));
        AreEqual(DBNull.Value, Scalar(connection, "select d from t where id = 2"));
        AreEqual("é", Scalar(connection, "select v from t where id = 1"));
    }

    /// <summary>A period column takes no value of a load's, Msg 13536, and nothing of it is written.</summary>
    [TestMethod]
    public async Task PeriodColumns_AreRefused()
    {
        var (_, listener, connection) = await SetUpAsync("""
            create table t (id int primary key, f datetime2 generated always as row start hidden not null, u datetime2 generated always as row end hidden not null, period for system_time (f, u))
            """, TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        var data = Table(("id", typeof(int)), ("f", typeof(DateTime)), ("u", typeof(DateTime)));
        _ = data.Rows.Add(1, new DateTime(2020, 1, 1), new DateTime(2021, 1, 1));
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
        {
            Map(bulk, "id", "id");
            Map(bulk, "f", "f");
            Map(bulk, "u", "u");
            AreEqual(13536, (await ThrowsAsync<SqlException>(() => bulk.WriteToServerAsync(data, TestContext.CancellationToken))).Number);
        }

        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
        {
            Map(bulk, "id", "id");
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
        }
        AreEqual(1, Scalar(connection, "select count(*) from t"));
    }

    /// <summary>A load's end is no INSERT's: SqlClient's statistics count neither a statement nor its rows (captured 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    public async Task Statistics_CountNoInsert()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        connection.StatisticsEnabled = true;
        var data = Table(("id", typeof(int)));
        _ = data.Rows.Add(1);
        _ = data.Rows.Add(2);
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
        var statistics = connection.RetrieveStatistics();
        AreEqual(0L, statistics["IduCount"]);
        AreEqual(0L, statistics["IduRows"]);
    }

    /// <summary>A load lets its locks go as an INSERT does, done or failed: other sessions read the table and change it, the loading one open or closed.</summary>
    [TestMethod]
    [DataRow(SqlBulkCopyOptions.Default, false)]
    [DataRow(SqlBulkCopyOptions.TableLock, false)]
    [DataRow(SqlBulkCopyOptions.UseInternalTransaction, false)]
    [DataRow(SqlBulkCopyOptions.Default, true)]
    public async Task Load_LeavesNoLock(SqlBulkCopyOptions options, bool external)
    {
        var (simulation, listener, connection) = await SetUpAsync("create table t (id int not null primary key); insert t values (1)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        const string Locks = "select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE' and request_session_id <> @@spid";

        var data = Table(("id", typeof(int)));
        _ = data.Rows.Add(2);
        using (var transaction = external ? connection.BeginTransaction() : null)
        {
            using (var bulk = new SqlBulkCopy(connection, options, transaction) { DestinationTableName = "t" })
                await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
            transaction?.Commit();
        }
        using var other = simulation.CreateDbConnection();
        other.Open();
        AreEqual(0, Ask(Locks));
        AreEqual(2, Ask("set lock_timeout 0; select count(*) from t"));

        // The second time its key is there.
        using (var bulk = new SqlBulkCopy(connection, options & ~SqlBulkCopyOptions.UseInternalTransaction, null) { DestinationTableName = "t" })
            _ = await ThrowsAsync<SqlException>(async () => await bulk.WriteToServerAsync(data, TestContext.CancellationToken));
        AreEqual(0, Ask(Locks));
        _ = Ask("alter table t add n int; drop table t");

        object? Ask(string sql)
        {
            using var command = other.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }
    }

    [TestMethod]
    public async Task NodeTable_AllocatesGraphIdsLikeInsert()
    {
        var (_, listener, connection) = await SetUpAsync("create table P (id int, name varchar(10)) as node; insert P values (1, 'a')", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("id", typeof(int)), ("name", typeof(string)));
        _ = data.Rows.Add(2, "b");
        _ = data.Rows.Add(3, "c");
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "P" })
        {
            Map(bulk, "id", "id");
            Map(bulk, "name", "name");
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
        }

        AreEqual("0,1,2", Scalar(connection, "select string_agg(cast(graph_id_from_node_id($node_id) as varchar), ',') within group (order by id) from P"));
    }

    [TestMethod]
    public async Task DataTableSource_Async_InsertsRowsAndGeneratesServerSideColumns()
    {
        var (_, listener, connection) = await SetUpAsync(
            "create table t (id int identity(1,1) primary key, name nvarchar(50) null, qty int not null default(7), payload varbinary(max) null, amount money null, computed_col as (qty*2), rv rowversion)",
            TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("name", typeof(string)), ("qty", typeof(int)), ("payload", typeof(byte[])), ("amount", typeof(decimal)));
        _ = data.Rows.Add("alpha", 10, new byte[] { 1, 2, 3 }, 12.34m);
        _ = data.Rows.Add("beta", 20, DBNull.Value, DBNull.Value);

        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "dbo.t" })
        {
            Map(bulk, "name", "name");
            Map(bulk, "qty", "qty");
            Map(bulk, "payload", "payload");
            Map(bulk, "amount", "amount");
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
        }

        await using var read = new SqlCommand("select id, name, qty, computed_col, datalength(payload), amount, convert(bigint, rv) from dbo.t order by id", connection);
        await using var reader = await read.ExecuteReaderAsync(TestContext.CancellationToken);

        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual(1, reader.GetInt32(0));
        AreEqual("alpha", reader.GetString(1));
        AreEqual(10, reader.GetInt32(2));
        AreEqual(20, reader.GetInt32(3)); // computed server-side
        AreEqual(3L, reader.GetInt64(4));
        AreEqual(12.34m, reader.GetDecimal(5));
        AreEqual(2001L, reader.GetInt64(6)); // rowversion stamped server-side, a new database counting from 2000

        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual(2, reader.GetInt32(0));
        AreEqual(40, reader.GetInt32(3)); // qty 20 * 2
        IsTrue(reader.IsDBNull(4));
        IsTrue(reader.IsDBNull(5));
        AreEqual(2002L, reader.GetInt64(6));
        IsFalse(await reader.ReadAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task DataTableSource_Sync_InsertsRows()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int, name nvarchar(20))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("id", typeof(int)), ("name", typeof(string)));
        _ = data.Rows.Add(1, "one");
        _ = data.Rows.Add(2, "two");
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            bulk.WriteToServer(data);

        AreEqual(2, Scalar(connection, "select count(*) from t"));
        AreEqual("one", Scalar(connection, "select name from t where id = 1"));
    }

    [TestMethod]
    public async Task DataReaderSource_InsertsRows()
    {
        var (simulation, listener, connection) = await SetUpAsync("create table dest (id int, name nvarchar(20))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        Wire.ExecInProc(simulation, "create table src (id int, name nvarchar(20)); insert src values (1,'a'),(2,'b'),(3,'c')");

        await using var sourceConnection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var sourceCommand = new SqlCommand("select id, name from src order by id", sourceConnection);
        await using var sourceReader = await sourceCommand.ExecuteReaderAsync(TestContext.CancellationToken);

        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "dest" })
            await bulk.WriteToServerAsync(sourceReader, TestContext.CancellationToken);

        AreEqual(3, Scalar(connection, "select count(*) from dest"));
        AreEqual("b", Scalar(connection, "select name from dest where id = 2"));
    }

    [TestMethod]
    public async Task DataRowArraySource_InsertsRows()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int, name nvarchar(20))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("id", typeof(int)), ("name", typeof(string)));
        _ = data.Rows.Add(1, "x");
        _ = data.Rows.Add(2, "y");
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            bulk.WriteToServer([data.Rows[0], data.Rows[1]]);

        AreEqual(2, Scalar(connection, "select count(*) from t"));
    }

    [TestMethod]
    public async Task ColumnMappings_ByOrdinal_InsertsRows()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (a int, b nvarchar(10))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("first", typeof(int)), ("second", typeof(string)));
        _ = data.Rows.Add(7, "hi");
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
        {
            _ = bulk.ColumnMappings.Add(0, 0);
            _ = bulk.ColumnMappings.Add(1, 1);
            bulk.WriteToServer(data);
        }

        AreEqual("7/hi", Scalar(connection, "select concat(a, '/', b) from t"));
    }

    [TestMethod]
    public async Task ColumnMappings_Reordered_LandInNamedDestinationColumns()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (a int, b nvarchar(10))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("bcol", typeof(string)), ("acol", typeof(int)));
        _ = data.Rows.Add("hi", 42);
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
        {
            Map(bulk, "acol", "a");
            Map(bulk, "bcol", "b");
            bulk.WriteToServer(data);
        }

        AreEqual("42/hi", Scalar(connection, "select concat(a, '/', b) from t"));
    }

    [TestMethod]
    public async Task KeepIdentity_On_KeepsSuppliedValuesAndAdvancesSeed()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int identity(1,1), v int)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("id", typeof(int)), ("v", typeof(int)));
        _ = data.Rows.Add(50, 500);
        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.KeepIdentity, null) { DestinationTableName = "t" })
        {
            Map(bulk, "id", "id");
            Map(bulk, "v", "v");
            bulk.WriteToServer(data);
        }

        AreEqual(50, Scalar(connection, "select id from t"));
        AreEqual(50m, Scalar(connection, "select ident_current('t')"));

        Exec(connection, "insert t(v) values (999)");
        AreEqual(51, Scalar(connection, "select id from t where v = 999"));
    }

    [TestMethod]
    public async Task KeepIdentity_Off_GeneratesServerSideValues()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int identity(10,5), v int)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("v", typeof(int)));
        _ = data.Rows.Add(7);
        _ = data.Rows.Add(8);
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
        {
            Map(bulk, "v", "v");
            bulk.WriteToServer(data);
        }

        AreEqual("10:7,15:8", Scalar(connection, "select string_agg(concat(id, ':', v), ',') within group (order by id) from t"));
    }

    [TestMethod]
    public async Task CheckConstraints_Off_SkipsAndUntrusts()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int primary key, v int check (v > 0))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("id", typeof(int)), ("v", typeof(int)));
        _ = data.Rows.Add(1, -5); // violates the CHECK, but default bulk does not enforce it
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            bulk.WriteToServer(data);

        AreEqual(1, Scalar(connection, "select count(*) from t where v = -5"));
        IsTrue((bool)Scalar(connection, "select is_not_trusted from sys.check_constraints where parent_object_id = object_id('t')")!);
    }

    [TestMethod]
    public async Task CheckConstraints_On_EnforcesAndStaysTrusted()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int primary key, v int check (v > 0))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var good = Table(("id", typeof(int)), ("v", typeof(int)));
        _ = good.Rows.Add(1, 5);
        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints, null) { DestinationTableName = "t" })
            bulk.WriteToServer(good);

        IsFalse((bool)Scalar(connection, "select is_not_trusted from sys.check_constraints where parent_object_id = object_id('t')")!);

        var bad = Table(("id", typeof(int)), ("v", typeof(int)));
        _ = bad.Rows.Add(2, -1);
        using var violating = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints, null) { DestinationTableName = "t" };
        var error = Throws<SqlException>(() => violating.WriteToServer(bad));
        AreEqual(547, error.Number);
    }

    [TestMethod]
    public async Task FireTriggers_Off_DoesNotFire_On_Fires()
    {
        var (simulation, listener, connection) = await SetUpAsync("create table t (id int)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        Wire.ExecInProc(simulation, "create table trg_log (n int)");
        Wire.ExecInProc(simulation, "create trigger t_ai on t after insert as insert trg_log select count(*) from inserted");

        static DataTable Two()
        {
            var d = Table(("id", typeof(int)));
            _ = d.Rows.Add(1);
            _ = d.Rows.Add(2);
            return d;
        }

        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            bulk.WriteToServer(Two());
        AreEqual(0, Scalar(connection, "select count(*) from trg_log"));

        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.FireTriggers, null) { DestinationTableName = "t" })
            bulk.WriteToServer(Two());
        AreEqual(1, Scalar(connection, "select count(*) from trg_log"));
        AreEqual(2, Scalar(connection, "select max(n) from trg_log"));
    }

    [TestMethod]
    public async Task KeepNulls_Off_AppliesDefault_On_KeepsNull()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int, v int not null default(77), w int null default(5))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        static DataTable Row(int id)
        {
            var d = Table(("id", typeof(int)), ("w", typeof(int)));
            _ = d.Rows.Add(id, DBNull.Value);
            return d;
        }

        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
        {
            Map(bulk, "id", "id");
            Map(bulk, "w", "w");
            bulk.WriteToServer(Row(1));
        }

        // Default off: the omitted v and the NULL-sent w both take their DEFAULT.
        AreEqual(77, Scalar(connection, "select v from t where id = 1"));
        AreEqual(5, Scalar(connection, "select w from t where id = 1"));

        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.KeepNulls, null) { DestinationTableName = "t" })
        {
            Map(bulk, "id", "id");
            Map(bulk, "w", "w");
            bulk.WriteToServer(Row(2));
        }

        // KeepNulls: the omitted v still takes its DEFAULT; the NULL-sent w stays NULL.
        AreEqual(77, Scalar(connection, "select v from t where id = 2"));
        AreEqual(DBNull.Value, Scalar(connection, "select w from t where id = 2"));
    }

    [TestMethod]
    public async Task ExternalTransaction_RollbackUndoesRows_CommitPersists()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        static DataTable Two()
        {
            var d = Table(("id", typeof(int)));
            _ = d.Rows.Add(1);
            _ = d.Rows.Add(2);
            return d;
        }

        var rollbackTx = connection.BeginTransaction();
        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, rollbackTx) { DestinationTableName = "t" })
            bulk.WriteToServer(Two());
        rollbackTx.Rollback();
        AreEqual(0, Scalar(connection, "select count(*) from t"));

        var commitTx = connection.BeginTransaction();
        using (var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, commitTx) { DestinationTableName = "t" })
            bulk.WriteToServer(Two());
        commitTx.Commit();
        AreEqual(2, Scalar(connection, "select count(*) from t"));
    }

    [TestMethod]
    public async Task BatchSize_MultipleRounds_InsertsAllRows()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("id", typeof(int)));
        for (var i = 1; i <= 5; i++)
            _ = data.Rows.Add(i);
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t", BatchSize = 2 })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);

        AreEqual(5, Scalar(connection, "select count(*) from t"));
        AreEqual(15, Scalar(connection, "select sum(id) from t"));
    }

    [TestMethod]
    public async Task PrimaryKeyViolation_DuringBulk_RaisesMsg2627()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int primary key)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        Exec(connection, "insert t values (1)");

        var data = Table(("id", typeof(int)));
        _ = data.Rows.Add(1);
        using var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" };
        var error = Throws<SqlException>(() => bulk.WriteToServer(data));
        AreEqual(2627, error.Number);
        AreEqual(1, Scalar(connection, "select count(*) from t"));
    }

    [TestMethod]
    public async Task LobPayload_LargerThan8000_RoundTrips()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int, big nvarchar(max))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var big = new string('x', 20000);
        var data = Table(("id", typeof(int)), ("big", typeof(string)));
        _ = data.Rows.Add(1, big);
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);

        AreEqual(20000L, Scalar(connection, "select len(big) from t"));
    }

    [TestMethod]
    public async Task EmptySource_WritesNoRows()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("id", typeof(int)));
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);

        AreEqual(0, Scalar(connection, "select count(*) from t"));
    }

    [TestMethod]
    public async Task LegacyLobColumns_TextNtextImage_InsertAndRoundTrip()
    {
        // SqlClient sends legacy text / ntext / image destination columns in the
        // BCP stream with their LONGLEN TYPE_INFO (a 4-byte max size, the 5-byte
        // collation for the string pair, and a zero-part TableName field) and the
        // in-band text-pointer ROW value form — the same value form results carry,
        // now decoded by the shared column decoder. Probe-captured against
        // SqlClient 7.0.2 (2026-07-19).
        var (_, listener, connection) = await SetUpAsync(
            "create table t (id int, t_col text null, n_col ntext null, i_col image null)",
            TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var big = new string('Z', 20000);
        var image = new byte[300];
        for (var i = 0; i < image.Length; i++)
            image[i] = (byte)(i & 0xFF);

        var data = Table(("id", typeof(int)), ("t_col", typeof(string)), ("n_col", typeof(string)), ("i_col", typeof(byte[])));
        _ = data.Rows.Add(1, "hello text", "wörld ntext", new byte[] { 1, 2, 3, 254 });
        _ = data.Rows.Add(2, DBNull.Value, DBNull.Value, DBNull.Value);
        _ = data.Rows.Add(3, big, big, image);
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
        {
            Map(bulk, "id", "id");
            Map(bulk, "t_col", "t_col");
            Map(bulk, "n_col", "n_col");
            Map(bulk, "i_col", "i_col");
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
        }

        await using var read = new SqlCommand("select t_col, n_col, i_col from t order by id", connection);
        await using var reader = await read.ExecuteReaderAsync(TestContext.CancellationToken);

        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual("hello text", reader.GetString(0));
        AreEqual("wörld ntext", reader.GetString(1));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 254 }, (byte[])reader.GetValue(2));

        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        IsTrue(reader.IsDBNull(0));
        IsTrue(reader.IsDBNull(1));
        IsTrue(reader.IsDBNull(2));

        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual(big, reader.GetString(0));
        AreEqual(big, reader.GetString(1));
        CollectionAssert.AreEqual(image, (byte[])reader.GetValue(2));
        IsFalse(await reader.ReadAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task MixedScalarTypes_RoundTripOverTheWire()
    {
        var (_, listener, connection) = await SetUpAsync(
            "create table t (i bigint, s smallint, ti tinyint, b bit, f float, r real, m money, d decimal(12,3), g uniqueidentifier, dt datetime, d2 datetime2(3), da date)",
            TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var guid = Guid.NewGuid();
        var data = Table(
            ("i", typeof(long)), ("s", typeof(short)), ("ti", typeof(byte)), ("b", typeof(bool)),
            ("f", typeof(double)), ("r", typeof(float)), ("m", typeof(decimal)), ("d", typeof(decimal)),
            ("g", typeof(Guid)), ("dt", typeof(DateTime)), ("d2", typeof(DateTime)), ("da", typeof(DateTime)));
        _ = data.Rows.Add(9_000_000_000L, (short)-42, (byte)255, true, 3.5, 1.25f, 19.99m, 123.456m,
            guid, new DateTime(2021, 6, 15, 13, 30, 0), new DateTime(2022, 1, 2, 3, 4, 5, 678), new DateTime(2020, 12, 31));
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);

        await using var read = new SqlCommand("select i, s, ti, b, f, r, m, d, g, da from t", connection);
        await using var reader = await read.ExecuteReaderAsync(TestContext.CancellationToken);
        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual(9_000_000_000L, reader.GetInt64(0));
        AreEqual((short)-42, reader.GetInt16(1));
        AreEqual((byte)255, reader.GetByte(2));
        IsTrue(reader.GetBoolean(3));
        AreEqual(3.5, reader.GetDouble(4));
        AreEqual(1.25f, reader.GetFloat(5));
        AreEqual(19.99m, reader.GetDecimal(6));
        AreEqual(123.456m, reader.GetDecimal(7));
        AreEqual(guid, reader.GetGuid(8));
        AreEqual(new DateTime(2020, 12, 31), reader.GetDateTime(9));
    }

    /// <summary>
    /// The temporal, ANSI-string, xml and money families a client can send in
    /// a BulkLoadBCP stream. Every value here round-tripped identically
    /// through a real SQL Server 2025 bulk copy (2026-07-30).
    /// </summary>
    [TestMethod]
    public async Task VariablePrecisionAndAnsiTypes_RoundTripOverTheWire()
    {
        var (_, listener, connection) = await SetUpAsync(
            """
            create table t (
              id int, t0 time(0), t3 time(3), t7 time(7), sdt smalldatetime,
              o3 datetimeoffset(3), o7 datetimeoffset(7), x xml, vc varchar(40), ch char(6), sm smallmoney)
            """,
            TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var t0 = new TimeSpan(0, 13, 45, 12);
        var t3 = new TimeSpan(0, 13, 45, 12, 345);
        var t7 = t3.Add(TimeSpan.FromTicks(6789));
        var small = new DateTime(2024, 3, 15, 13, 45, 0);
        var o3 = new DateTimeOffset(new DateTime(2024, 3, 15, 13, 45, 12, 345), TimeSpan.FromMinutes(-480));
        var o7 = new DateTimeOffset(new DateTime(2024, 3, 15, 13, 45, 12, 345).AddTicks(6789), TimeSpan.FromMinutes(330));

        var data = Table(
            ("id", typeof(int)), ("t0", typeof(TimeSpan)), ("t3", typeof(TimeSpan)), ("t7", typeof(TimeSpan)),
            ("sdt", typeof(DateTime)), ("o3", typeof(DateTimeOffset)), ("o7", typeof(DateTimeOffset)),
            ("x", typeof(string)), ("vc", typeof(string)), ("ch", typeof(string)), ("sm", typeof(decimal)));
        _ = data.Rows.Add(1, t0, t3, t7, small, o3, o7, "<r a=\"1\"><c>x</c></r>", "café ansi", "abc", 1.25m);
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);

        await using var read = new SqlCommand("select t0, t3, t7, sdt, o3, o7, cast(x as nvarchar(max)), vc, ch, sm from t", connection);
        await using var reader = await read.ExecuteReaderAsync(TestContext.CancellationToken);
        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual(t0, reader.GetValue(0));
        AreEqual(t3, reader.GetValue(1));
        AreEqual(t7, reader.GetValue(2));
        AreEqual(small, reader.GetDateTime(3));
        AreEqual(o3, reader.GetValue(4));
        AreEqual(o7, reader.GetValue(5));
        AreEqual("<r a=\"1\"><c>x</c></r>", reader.GetString(6));
        AreEqual("café ansi", reader.GetString(7));
        AreEqual("abc   ", reader.GetString(8));
        AreEqual(1.25m, reader.GetDecimal(9));
    }

    /// <summary>
    /// A <c>NOT NULL</c> fixed-width destination column travels as the
    /// FIXEDLENTYPE token rather than its nullable N-variant, so the row value
    /// carries no length prefix and decodes at the declared width. The
    /// legacy-scaled families are the ones where the two forms disagree about
    /// more than framing — <c>money</c> is a split 8-byte 1/10000 fixed-point,
    /// <c>datetime</c> a day count plus 1/300-second ticks, <c>smalldatetime</c>
    /// a day count plus whole minutes — so each is asserted through its own
    /// column. The same table nullable is the sibling test above.
    /// </summary>
    [TestMethod]
    public async Task NotNullFixedWidthColumns_DecodeFromTheFixedLenForm()
    {
        var (_, listener, connection) = await SetUpAsync(
            "create table t (m money not null, dt datetime not null, sdt smalldatetime not null, f float not null, i int not null)",
            TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var stamp = new DateTime(2021, 6, 15, 13, 30, 45, 123);
        var small = new DateTime(2024, 3, 15, 13, 45, 0);
        var data = Table(
            ("m", typeof(decimal)), ("dt", typeof(DateTime)), ("sdt", typeof(DateTime)),
            ("f", typeof(double)), ("i", typeof(int)));
        _ = data.Rows.Add(19.99m, stamp, small, 3.5, 7);
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);

        await using var read = new SqlCommand("select m, dt, sdt, f, i from t", connection);
        await using var reader = await read.ExecuteReaderAsync(TestContext.CancellationToken);
        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual(19.99m, reader.GetDecimal(0));
        AreEqual(stamp, reader.GetDateTime(1));
        AreEqual(small, reader.GetDateTime(2));
        AreEqual(3.5, reader.GetDouble(3));
        AreEqual(7, reader.GetInt32(4));
    }

    /// <summary>
    /// A byte-order mark leading an <c>xml</c> value is dropped, matching real
    /// — while the same mark in an <c>nvarchar</c> column survives.
    /// Probe-confirmed for bulk copy alongside the literal, parameter and CAST
    /// paths (see <c>XmlTests</c>).
    /// </summary>
    [TestMethod]
    public async Task BomLeadingXml_IsStripped_WhereNVarcharKeepsIt()
    {
        var (_, listener, connection) = await SetUpAsync(
            "create table t (id int, x xml, nv nvarchar(max))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        var data = Table(("id", typeof(int)), ("x", typeof(string)), ("nv", typeof(string)));
        _ = data.Rows.Add(1, "\uFEFF<a/>", "\uFEFF<a/>");
        using (var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" })
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);

        AreEqual("<a/>", Scalar(connection, "select cast(x as nvarchar(max)) from t"));
        AreEqual("\uFEFF<a/>", Scalar(connection, "select nv from t"));
    }

    /// <summary>
    /// SqlClient sends a <c>vector</c> column's rows as vectors and a
    /// <c>json</c> one's as JSON, from a <c>SqlVector</c> or text alike, and
    /// the columns judge them as real's do (compared 2026-12-27 with SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    public async Task VectorAndJsonColumns()
    {
        var (_, listener, connection) = await SetUpAsync("create table t (id int, v vector(3), j json)", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;

        async Task Load(DataTable data)
        {
            using var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" };
            foreach (DataColumn column in data.Columns)
                _ = bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
        }

        var vectors = Table(("id", typeof(int)), ("v", typeof(Microsoft.Data.SqlTypes.SqlVector<float>)));
        _ = vectors.Rows.Add(1, new Microsoft.Data.SqlTypes.SqlVector<float>(new[] { 1f, 2.5f, -3f }));
        _ = vectors.Rows.Add(2, DBNull.Value);
        await Load(vectors);
        var text = Table(("id", typeof(int)), ("v", typeof(string)), ("j", typeof(string)));
        _ = text.Rows.Add(3, "[4,5,6]", "{\"a\": [1, 2]}");
        _ = text.Rows.Add(4, DBNull.Value, DBNull.Value);
        await Load(text);
        AreEqual(
            "1 [1.0000000e+000,2.5000000e+000,-3.0000000e+000] |2  |3 [4.0000000e+000,5.0000000e+000,6.0000000e+000] {\"a\":[1,2]}|4  ",
            Scalar(connection, "select string_agg(concat(id, ' ', cast(v as varchar(100)), ' ', cast(j as varchar(100))), '|') within group (order by id) from t"));

        var wrong = Table(("id", typeof(int)), ("v", typeof(Microsoft.Data.SqlTypes.SqlVector<float>)));
        _ = wrong.Rows.Add(5, new Microsoft.Data.SqlTypes.SqlVector<float>(new[] { 1f, 2f }));
        AreEqual(42204, (await ThrowsAsync<SqlException>(() => Load(wrong))).Number);
    }

    /// <summary>
    /// A value longer than its column, trailing spaces included, is refused as
    /// real refuses it, and ends the transaction (probed 2026-12-27 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("varchar(3)", "abcd")]
    [DataRow("varchar(3)", "abc ")]
    [DataRow("char(3)", "abcd")]
    [DataRow("varbinary(3)", null)]
    [DataRow("sql_variant", "long")]
    public async Task ValueLongerThanItsColumn_IsMsg4815(string type, string? value)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var create = new SqlCommand($"create table t (a int, v {type})", connection);
        _ = await create.ExecuteNonQueryAsync(TestContext.CancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(TestContext.CancellationToken);

        using var rows = new DataTable();
        _ = rows.Columns.Add("a", typeof(int));
        _ = rows.Columns.Add("v", value is null ? typeof(byte[]) : typeof(string));
        _ = rows.Rows.Add(1, DBNull.Value);
        _ = rows.Rows.Add(2, value switch { null => new byte[4], "long" => new string('x', 9000), _ => value });
        using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = "t" };
        var refused = await ThrowsExactlyAsync<SqlException>(() => bulk.WriteToServerAsync(rows, TestContext.CancellationToken));
        AreEqual(4815, refused.Number);
        AreEqual("Received an invalid column length from the bcp client for colid 2.", refused.Message);
        await using var after = new SqlCommand("select concat(@@trancount, ' ', @@error, ' ', (select count(*) from t))", connection);
        AreEqual("0 4815 0", await after.ExecuteScalarAsync(TestContext.CancellationToken));
    }

    /// <summary>
    /// A view takes a load as it takes an INSERT of the columns mapped, its
    /// CHECK OPTION holding, and under FIRE_TRIGGERS its INSTEAD OF trigger
    /// takes the rows whatever the view (probed 2026-12-28 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("plain", "a,b", false, "1x,2y|")]
    [DataRow("nested", "b,c", false, "1x,2y|")]
    [DataRow("joined", "id,s", false, "1x,2y|")]
    [DataRow("joined", "id,s", true, "|1x;2y")]
    [DataRow("joined", "id,other", true, "|1;2")]
    [DataRow("joined", "id,other", false, "4405")]
    [DataRow("grouped", "id,s", true, "|1x;2y")]
    [DataRow("grouped", "id,s", false, "4406")]
    [DataRow("checked", "id,s", false, "550")]
    [DataRow("derived", "id,s", false, "1x,2y|")]
    [DataRow("derived", "id,big", false, "4406")]
    [DataRow("t", "id,c", false, "271")]
    public async Task Views_TakeALoad(string target, string mapped, bool fireTriggers, string expected)
    {
        var (simulation, listener, connection) = await SetUpAsync("create table t (id int primary key, s varchar(10), c as cast(id as varchar(10))); create table t2 (id int primary key, s varchar(10)); create table log (what varchar(99))", TestContext.CancellationToken);
        await using var listenerScope = listener;
        await using var connectionScope = connection;
        foreach (var definition in new[]
        {
            "create view plain as select id a, s b from t",
            "create view nested as select a b, b c from plain",
            "create view joined as select t.id, t.s, t2.s other from t left join t2 on t2.id = t.id",
            "create view grouped as select max(id) id, s from t group by s",
            "create view checked as select id, s from t where id < 2 with check option",
            "create view derived as select id, s, upper(s) big from t",
            "create trigger tj on joined instead of insert as insert log select string_agg(concat(id, s), ';') from inserted",
            "create trigger tg on grouped instead of insert as insert log select string_agg(concat(id, s), ';') from inserted",
        })
        {
            Wire.ExecInProc(simulation, definition);
        }

        var data = Table(("id", typeof(int)), ("s", typeof(string)));
        _ = data.Rows.Add(1, "x");
        _ = data.Rows.Add(2, "y");
        using var bulk = new SqlBulkCopy(connection, fireTriggers ? SqlBulkCopyOptions.FireTriggers : SqlBulkCopyOptions.Default, null) { DestinationTableName = target };
        var columns = mapped.Split(',');
        Map(bulk, "id", columns[0]);
        Map(bulk, "s", columns[1]);
        if (int.TryParse(expected, out var error))
            AreEqual(error, (await ThrowsExactlyAsync<SqlException>(() => bulk.WriteToServerAsync(data, TestContext.CancellationToken))).Number);
        else
            await bulk.WriteToServerAsync(data, TestContext.CancellationToken);
        AreEqual(error == 0 ? expected : "|", Scalar(connection, "select concat((select string_agg(concat(id, s), ',') within group (order by id) from t), '|', (select what from log))"));
    }
}
