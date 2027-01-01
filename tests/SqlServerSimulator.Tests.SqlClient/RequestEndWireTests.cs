using System.Data;
using System.Net;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// How a request over the TDS endpoint ends when it isn't let finish: by its
/// client's timeout, by a <c>KILL</c>, by the client or the listener going away
/// — whatever the request is, a <c>SqlBulkCopy</c> or a cursor call included
/// (probed 2026-12-26 against SQL Server 2025 through SqlClient 7.1.1).
/// </summary>
[TestClass]
public sealed class RequestEndWireTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Table = "create table t (id int not null primary key, v int null)";

    private static async Task<(Simulation Simulation, SimulatedNetworkListener Listener)> StartAsync(string setup, CancellationToken cancellationToken)
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, setup);
        return (simulation, await simulation.ListenLocalAsync(0, cancellationToken));
    }

    private static async Task<object?> ScalarAsync(SqlConnection connection, string sql, CancellationToken cancellationToken, SqlTransaction? transaction = null)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        return await command.ExecuteScalarAsync(cancellationToken);
    }

    private static DataTable Rows(int from, int to)
    {
        var rows = new DataTable();
        _ = rows.Columns.Add("id", typeof(int));
        _ = rows.Columns.Add("v", typeof(int));
        for (var id = from; id <= to; id++)
            _ = rows.Rows.Add(id, id);
        return rows;
    }

    private static async Task LoadAsync(SqlConnection connection, DataTable rows, CancellationToken cancellationToken, SqlTransaction? transaction = null, int timeout = 30, SqlBulkCopyOptions options = SqlBulkCopyOptions.Default)
    {
        using var load = new SqlBulkCopy(connection, options, transaction) { DestinationTableName = "t", BulkCopyTimeout = timeout };
        await load.WriteToServerAsync(rows, cancellationToken);
    }

    private static object? InProc(Simulation simulation, string sql) => Wire.ReadAllInProc(simulation, sql)[0][0];

    private static async Task AwaitAsync(Simulation simulation, string sql, int expected, CancellationToken cancellationToken)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while ((int)InProc(simulation, sql)! != expected)
        {
            IsLessThan(10_000, waited.ElapsedMilliseconds, sql);
            await Task.Delay(10, cancellationToken);
        }
    }

    /// <summary>The first command after a pooled connection's reopen, which carries its reset, times out as any does.</summary>
    [TestMethod]
    public async Task PooledReopen_TheFirstCommandTimesOut()
    {
        var (_, listener) = await StartAsync(Table, TestContext.CancellationToken);
        await using var owned = listener;
        var pooled = Wire.PooledConnectionString(listener);
        await using (var first = new SqlConnection(pooled))
            await first.OpenAsync(TestContext.CancellationToken);
        await using var connection = new SqlConnection(pooled);
        await connection.OpenAsync(TestContext.CancellationToken);
        await using var command = new SqlCommand("waitfor delay '00:00:20'", connection) { CommandTimeout = 1 };
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        AreEqual(-2, (await ThrowsExactlyAsync<SqlException>(async () => await command.ExecuteNonQueryAsync(TestContext.CancellationToken))).Number);
        IsLessThan(6, elapsed.Elapsed.TotalSeconds);
        AreEqual(ConnectionState.Open, connection.State);
        SqlConnection.ClearPool(connection);
    }

    [TestMethod]
    public async Task PooledReopen_GoesBackToTheLoginsDatabase()
    {
        var (_, listener) = await StartAsync("create database other", TestContext.CancellationToken);
        await using var owned = listener;
        var pooled = Wire.PooledConnectionString(listener);
        string? login;
        await using (var first = new SqlConnection(pooled))
        {
            await first.OpenAsync(TestContext.CancellationToken);
            login = (string?)await ScalarAsync(first, "select db_name()", TestContext.CancellationToken);
            AreEqual("other", await ScalarAsync(first, "use other; select db_name()", TestContext.CancellationToken));
        }
        await using var connection = new SqlConnection(pooled);
        await connection.OpenAsync(TestContext.CancellationToken);
        AreEqual(login, await ScalarAsync(connection, "select db_name()", TestContext.CancellationToken));
        AreEqual(login, connection.Database);
        SqlConnection.ClearPool(connection);
    }

    /// <summary>A call that runs no statement, right after one timed out, isn't taken for cancelled too.</summary>
    [TestMethod]
    [DataRow("sp_unprepare")]
    [DataRow("sp_cursorclose")]
    [DataRow("sp_cursorunprepare")]
    public async Task CallAfterATimeout_IsItsOwn(string procedure)
    {
        var (_, listener) = await StartAsync(Table, TestContext.CancellationToken);
        await using var owned = listener;
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        _ = await ScalarAsync(connection, "begin tran; insert t values (1, 1)", TestContext.CancellationToken);
        await using (var slow = new SqlCommand("waitfor delay '00:00:20'", connection) { CommandTimeout = 1 })
            _ = await ThrowsExactlyAsync<SqlException>(async () => await slow.ExecuteNonQueryAsync(TestContext.CancellationToken));
        await using (var call = new SqlCommand(procedure, connection) { CommandType = CommandType.StoredProcedure })
        {
            _ = call.Parameters.AddWithValue("@handle", 77);
            try
            {
                _ = await call.ExecuteNonQueryAsync(TestContext.CancellationToken);
            }
            catch (SqlException refused)
            {
                // The handle is nobody's, which costs the call and no more.
                IsLessThan(20, refused.Class);
            }
        }
        AreEqual("1:1", await ScalarAsync(connection, "select concat(@@trancount, ':', count(*)) from t", TestContext.CancellationToken));
    }

    [TestMethod]
    [DataRow("off", 1)]
    [DataRow("on", 0)]
    public async Task CursorFetch_TimedOut_EndsTheTransactionUnderXactAbort(string xactAbort, int transactions)
    {
        var (_, listener) = await StartAsync($"{Table}; insert t values (1, 1), (2, 2)", TestContext.CancellationToken);
        await using var owned = listener;
        await using var writer = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var reader = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        _ = await ScalarAsync(reader, $"set xact_abort {xactAbort}; begin tran", TestContext.CancellationToken);
        int cursor;
        await using (var open = new SqlCommand("sp_cursoropen", reader) { CommandType = CommandType.StoredProcedure })
        {
            var handle = open.Parameters.Add("@cursor", SqlDbType.Int);
            handle.Direction = ParameterDirection.Output;
            _ = open.Parameters.AddWithValue("@stmt", "select id, v from t");
            open.Parameters.Add("@scrollopt", SqlDbType.Int).Value = 2;
            open.Parameters.Add("@ccopt", SqlDbType.Int).Value = 1;
            open.Parameters.Add("@rowcount", SqlDbType.Int).Direction = ParameterDirection.Output;
            _ = await open.ExecuteNonQueryAsync(TestContext.CancellationToken);
            cursor = (int)handle.Value;
        }
        _ = await ScalarAsync(writer, "begin tran; update t set v = 9 where id = 1", TestContext.CancellationToken);
        await using (var fetch = new SqlCommand("sp_cursorfetch", reader) { CommandType = CommandType.StoredProcedure, CommandTimeout = 1 })
        {
            _ = fetch.Parameters.AddWithValue("@cursor", cursor);
            _ = fetch.Parameters.AddWithValue("@fetchtype", 2);
            _ = fetch.Parameters.AddWithValue("@rownum", 0);
            _ = fetch.Parameters.AddWithValue("@nrows", 1);
            AreEqual(-2, (await ThrowsExactlyAsync<SqlException>(async () => await fetch.ExecuteNonQueryAsync(TestContext.CancellationToken))).Number);
        }
        AreEqual(transactions, await ScalarAsync(reader, "select @@trancount", TestContext.CancellationToken));
    }

    [TestMethod]
    [DoNotParallelize]
    [DataRow(false, "off", 0)]
    [DataRow(true, "off", 1)]
    [DataRow(true, "on", 0)]
    public async Task BulkCopy_TimedOut_LoadsNothingAndKeepsTheSession(bool external, string xactAbort, int transactions)
    {
        var (simulation, listener) = await StartAsync(Table, TestContext.CancellationToken);
        await using var owned = listener;
        await using var writer = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var loader = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        _ = await ScalarAsync(writer, "begin tran; insert t values (3, 3)", TestContext.CancellationToken);
        _ = await ScalarAsync(loader, $"set xact_abort {xactAbort}", TestContext.CancellationToken);
        await using var transaction = external ? (SqlTransaction)await loader.BeginTransactionAsync(TestContext.CancellationToken) : null;
        AreEqual(-2, (await ThrowsExactlyAsync<SqlException>(async () => await LoadAsync(loader, Rows(1, 5), TestContext.CancellationToken, transaction, timeout: 1))).Number);
        AreEqual(ConnectionState.Open, loader.State);
        _ = await ScalarAsync(writer, "commit", TestContext.CancellationToken);
        AreEqual(transactions, await ScalarAsync(loader, "select @@trancount", TestContext.CancellationToken, transactions == 0 ? null : transaction));
        AreEqual("3", InProc(simulation, "select string_agg(id, ',') from t"));
    }

    [TestMethod]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BulkCopy_Killed_LoadsNothing(bool external)
    {
        var (simulation, listener) = await StartAsync(Table, TestContext.CancellationToken);
        await using var owned = listener;
        await using var writer = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var loader = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        _ = await ScalarAsync(writer, "begin tran; insert t values (3, 3)", TestContext.CancellationToken);
        var spid = (short)loader.ServerProcessId;
        await using var transaction = external ? (SqlTransaction)await loader.BeginTransactionAsync(TestContext.CancellationToken) : null;
        // SqlClient's own asynchronous load waits for the answer on its caller's thread.
        var load = Task.Run(async () => await LoadAsync(loader, Rows(1, 5), TestContext.CancellationToken, transaction), TestContext.CancellationToken);
        await Wire.AwaitWaitTypeAsync(writer, spid, "LCK_M_X", TestContext.CancellationToken);
        AreEqual("BULK INSERT", await ScalarAsync(writer, $"select command from sys.dm_exec_requests where session_id = {spid}", TestContext.CancellationToken));
        Wire.ExecInProc(simulation, $"kill {spid}");
        AreEqual(596, (await ThrowsExactlyAsync<SqlException>(async () => await load)).Number);
        _ = await ScalarAsync(writer, "rollback", TestContext.CancellationToken);
        AreEqual(0, InProc(simulation, "select count(*) from t"));
        AreEqual(0, InProc(simulation, "select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
    }

    [TestMethod]
    [DataRow("off", 1)]
    [DataRow("on", 0)]
    public async Task BulkCopy_Failed_EndsTheTransactionUnderXactAbort(string xactAbort, int transactions)
    {
        var (_, listener) = await StartAsync($"{Table}; insert t values (3, 3)", TestContext.CancellationToken);
        await using var owned = listener;
        await using var loader = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        _ = await ScalarAsync(loader, $"set xact_abort {xactAbort}", TestContext.CancellationToken);
        await using var transaction = (SqlTransaction)await loader.BeginTransactionAsync(TestContext.CancellationToken);
        AreEqual(2627, (await ThrowsExactlyAsync<SqlException>(async () => await LoadAsync(loader, Rows(1, 5), TestContext.CancellationToken, transaction))).Number);
        AreEqual(transactions == 0, transaction.Connection is null);
        AreEqual(transactions, await ScalarAsync(loader, "select @@trancount", TestContext.CancellationToken, transactions == 0 ? null : transaction));
    }

    /// <summary>A client that gives a load up part way through its rows, here from the reader it takes them from, leaves none of them.</summary>
    [TestMethod]
    [DoNotParallelize]
    public async Task BulkCopy_CancelledBetweenItsRows_LoadsNothingAndKeepsTheSession()
    {
        var (simulation, listener) = await StartAsync("create table t (id int not null, v varchar(8000) not null)", TestContext.CancellationToken);
        await using var owned = listener;
        await using var loader = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var source = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var command = new SqlCommand("select value, replicate('x', 7000) from generate_series(1, 200); waitfor delay '00:00:02'; select 1, 'y'", source) { CommandTimeout = 0 };
        await using var rows = await command.ExecuteReaderAsync(TestContext.CancellationToken);
        using (var load = new SqlBulkCopy(loader) { DestinationTableName = "t", BulkCopyTimeout = 1, NotifyAfter = 150, EnableStreaming = true })
        {
            load.SqlRowsCopied += (_, _) => Thread.Sleep(1500);
            _ = Throws<SqlException>(() => load.WriteToServer(rows));
        }
        await command.DisposeAsync();
        if (loader.State != ConnectionState.Open)
            await AwaitAsync(simulation, $"select count(*) from sys.dm_exec_sessions where session_id = {loader.ServerProcessId}", 0, TestContext.CancellationToken);
        AreEqual(0, InProc(simulation, "select count(*) from t"));
        AreEqual(0, InProc(simulation, "select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
    }

    /// <summary>A load its client gives up before it sends a row, a value of its source not converting, leaves the session for the next command.</summary>
    [TestMethod]
    [DataRow("")]
    [DataRow(";MultipleActiveResultSets=True")]
    public async Task BulkCopy_FailingInItsClient_LeavesTheSession(string extra)
    {
        var (_, listener) = await StartAsync(Table, TestContext.CancellationToken);
        await using var owned = listener;
        await using var loader = await Wire.OpenAsync(listener, TestContext.CancellationToken, extra);
        using var rows = new DataTable();
        _ = rows.Columns.Add("id", typeof(string));
        _ = rows.Columns.Add("v", typeof(string));
        _ = rows.Rows.Add("not a number", "1");
        _ = await ThrowsAsync<InvalidOperationException>(async () => await LoadAsync(loader, rows, TestContext.CancellationToken));
        AreEqual(0, await ScalarAsync(loader, "select count(*) from t", TestContext.CancellationToken));
        await LoadAsync(loader, Rows(1, 3), TestContext.CancellationToken);
        AreEqual(3, await ScalarAsync(loader, "select count(*) from t", TestContext.CancellationToken));
    }

    /// <summary>That load ends the transaction under <c>XACT_ABORT</c>, as an interrupted statement does (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("", "on", 0)]
    [DataRow("", "off", 1)]
    [DataRow(";MultipleActiveResultSets=True", "on", 0)]
    [DataRow(";MultipleActiveResultSets=True", "off", 1)]
    public async Task BulkCopy_FailingInItsClient_EndsTheTransactionUnderXactAbort(string extra, string xactAbort, int transactions)
    {
        var (simulation, listener) = await StartAsync(Table, TestContext.CancellationToken);
        await using var owned = listener;
        await using var loader = await Wire.OpenAsync(listener, TestContext.CancellationToken, extra);
        _ = await ScalarAsync(loader, $"set xact_abort {xactAbort}", TestContext.CancellationToken);
        await using var transaction = (SqlTransaction)await loader.BeginTransactionAsync(TestContext.CancellationToken);
        using var rows = new DataTable();
        _ = rows.Columns.Add("id", typeof(string));
        _ = rows.Columns.Add("v", typeof(string));
        _ = rows.Rows.Add("not a number", "1");
        _ = await ThrowsAsync<InvalidOperationException>(async () => await LoadAsync(loader, rows, TestContext.CancellationToken, transaction));
        await AwaitAsync(simulation, "select count(*) from sys.dm_tran_session_transactions", transactions, TestContext.CancellationToken);
    }

    /// <summary>A batch in place of the rows an <c>INSERT BULK</c> announced is refused unread.</summary>
    [TestMethod]
    public async Task InsertBulk_WithoutItsRows_RefusesTheNextBatch()
    {
        var (_, listener) = await StartAsync(Table, TestContext.CancellationToken);
        await using var owned = listener;
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        IsNull(await ScalarAsync(connection, "insert bulk t (id int, v int)", TestContext.CancellationToken));
        AreEqual(4022, (await ThrowsExactlyAsync<SqlException>(async () => await ScalarAsync(connection, "insert t values (1, 1)", TestContext.CancellationToken))).Number);
        AreEqual(0, await ScalarAsync(connection, "select count(*) from t", TestContext.CancellationToken));
    }

    /// <summary>
    /// A request whose client, or listener, goes away is over: what it had open
    /// is rolled back, its locks let go, and nothing after it runs.
    /// </summary>
    [TestMethod]
    [DataRow("begin tran; insert t values (2, 2); while 1 = 1 set nocount on", true)]
    [DataRow("begin tran; insert t values (2, 2); while 1 = 1 set nocount on", false)]
    [DataRow("begin tran; insert t values (2, 2); insert t values (1, 2); commit; insert t values (4, 4)", true)]
    [DataRow("insert t values (1, 2); insert t values (4, 4)", true)]
    [DataRow("insert t values (1, 2); insert t values (4, 4)", false)]
    public async Task ClientGone_EndsItsRequest(string batch, bool client)
    {
        var (simulation, listener) = await StartAsync(Table, TestContext.CancellationToken);
        await using var owned = listener;
        using var writer = simulation.CreateDbConnection();
        writer.Open();
        using var write = writer.CreateCommand();
        write.CommandText = "begin tran; insert t values (1, 1)";
        _ = write.ExecuteNonQuery();
        using var relay = new Relay(listener.Port, TestContext.CancellationToken);
        var gone = new SqlConnection($"Server=127.0.0.1,{relay.Port};User ID=sa;Password=anything;TrustServerCertificate=True;Pooling=False;ConnectRetryCount=0;MultiSubnetFailover=False");
        await gone.OpenAsync(TestContext.CancellationToken);
        var spid = gone.ServerProcessId;
        await using var command = new SqlCommand(batch, gone) { CommandTimeout = 0 };
        var running = command.ExecuteNonQueryAsync(TestContext.CancellationToken);
        await AwaitAsync(simulation, batch.Contains("while", StringComparison.Ordinal)
            ? $"select count(distinct request_session_id) from sys.dm_tran_locks where request_session_id = {spid} and request_mode = 'X'"
            : $"select count(*) from sys.dm_exec_requests where session_id = {spid} and wait_type = 'LCK_M_X'", 1, TestContext.CancellationToken);

        if (client)
            relay.Drop();
        else
            await listener.DisposeAsync();
        await AwaitAsync(simulation, $"select count(*) from sys.dm_tran_locks where request_session_id = {spid}", 0, TestContext.CancellationToken);
        await AwaitAsync(simulation, $"select count(*) from sys.dm_exec_sessions where session_id = {spid}", 0, TestContext.CancellationToken);
        write.CommandText = "commit";
        _ = write.ExecuteNonQuery();
        AreEqual("1", InProc(simulation, "select string_agg(id, ',') from t"));
        _ = await ThrowsAsync<Exception>(async () => await running);
        await gone.DisposeAsync();
    }

    /// <summary>
    /// The lock a load has on its table to its transaction's end: IX, or with
    /// <c>TableLock</c> what the table's indexes and rows call for.
    /// </summary>
    [TestMethod]
    [DataRow(Table, SqlBulkCopyOptions.Default, "IX")]
    [DataRow(Table, SqlBulkCopyOptions.TableLock, "Sch-M")]
    [DataRow(Table + "; insert t values (100000, 1)", SqlBulkCopyOptions.TableLock, "X")]
    [DataRow("create table t (id int not null, v int null)", SqlBulkCopyOptions.Default, "IX")]
    [DataRow("create table t (id int not null, v int null)", SqlBulkCopyOptions.TableLock, "BU")]
    [DataRow("create table t (id int not null, v int null); insert t values (100, 100)", SqlBulkCopyOptions.TableLock, "BU")]
    [DataRow("create table t (id int not null, v int null); insert t values (100, 100); create index ix on t (v)", SqlBulkCopyOptions.TableLock, "Sch-M")]
    [DataRow("create table t (id int not null, v int null); create index ix on t (v); alter index ix on t disable", SqlBulkCopyOptions.TableLock, "X")]
    public async Task BulkCopy_LocksItsTable(string setup, SqlBulkCopyOptions options, string mode)
    {
        var (simulation, listener) = await StartAsync(setup, TestContext.CancellationToken);
        await using var owned = listener;
        await using var loader = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var transaction = (SqlTransaction)await loader.BeginTransactionAsync(TestContext.CancellationToken);
        await LoadAsync(loader, Rows(1, 6000), TestContext.CancellationToken, transaction, options: options);
        AreEqual(mode, InProc(simulation, "select request_mode from sys.dm_tran_locks where resource_type = 'OBJECT'"));
    }

    [TestMethod]
    public async Task BulkCopy_WaitsForATableLock_AndTwoShareAHeap()
    {
        var (simulation, listener) = await StartAsync("create table t (id int not null, v int null)", TestContext.CancellationToken);
        await using var owned = listener;
        await using var first = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var second = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        _ = await ScalarAsync(second, "set lock_timeout 0", TestContext.CancellationToken);
        await using (var transaction = (SqlTransaction)await first.BeginTransactionAsync(TestContext.CancellationToken))
        {
            await LoadAsync(first, Rows(1, 3), TestContext.CancellationToken, transaction, options: SqlBulkCopyOptions.TableLock);
            await LoadAsync(second, Rows(4, 5), TestContext.CancellationToken, options: SqlBulkCopyOptions.TableLock);
            AreEqual(1222, (await ThrowsExactlyAsync<SqlException>(async () => await LoadAsync(second, Rows(6, 7), TestContext.CancellationToken))).Number);
            AreEqual(1222, (await ThrowsExactlyAsync<SqlException>(async () => await ScalarAsync(second, "insert t values (8, 8)", TestContext.CancellationToken))).Number);
            await transaction.CommitAsync(TestContext.CancellationToken);
        }
        _ = await ScalarAsync(first, "begin tran; select count(*) from t with (tablockx)", TestContext.CancellationToken);
        AreEqual(1222, (await ThrowsExactlyAsync<SqlException>(async () => await LoadAsync(second, Rows(9, 9), TestContext.CancellationToken))).Number);
        _ = await ScalarAsync(first, "rollback", TestContext.CancellationToken);
        AreEqual("1,2,3,4,5", InProc(simulation, "select string_agg(id, ',') within group (order by id) from t"));
    }

    /// <summary>A load wants INSERT, and ALTER for what passes over the table's constraints or triggers or brings its identity values.</summary>
    [TestMethod]
    [DataRow("select", "id int not null, v int null", SqlBulkCopyOptions.Default, 229)]
    [DataRow("select, insert", "id int not null, v int null", SqlBulkCopyOptions.Default, 0)]
    [DataRow("select, insert", "id int not null check (id > 0), v int null", SqlBulkCopyOptions.Default, 1088)]
    [DataRow("select, insert", "id int not null check (id > 0), v int null", SqlBulkCopyOptions.CheckConstraints, 0)]
    [DataRow("select, insert, alter", "id int not null check (id > 0), v int null", SqlBulkCopyOptions.Default, 0)]
    [DataRow("select, insert", "id int identity not null, v int null", SqlBulkCopyOptions.KeepIdentity, 1088)]
    [DataRow("select, insert", "id int identity not null, v int null", SqlBulkCopyOptions.Default, 0)]
    public async Task BulkCopy_WantsPermission(string granted, string columns, SqlBulkCopyOptions options, int refused)
    {
        var (simulation, listener) = await StartAsync($"create table t ({columns}); create user bob without login; grant {granted} on t to bob", TestContext.CancellationToken);
        await using var owned = listener;
        await using var loader = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        _ = await ScalarAsync(loader, "execute as user = 'bob'", TestContext.CancellationToken);
        if (refused == 0)
            await LoadAsync(loader, Rows(1, 2), TestContext.CancellationToken, options: options);
        else
            AreEqual(refused, (await ThrowsExactlyAsync<SqlException>(async () => await LoadAsync(loader, Rows(1, 2), TestContext.CancellationToken, options: options))).Number);
        AreEqual(refused == 0 ? 2 : 0, InProc(simulation, "select count(*) from t"));
    }

    /// <summary>A TCP relay in front of a listener, whose connections can be cut without the client's leave.</summary>
    private sealed class Relay : IDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly List<Socket> sockets = [];

        public Relay(int target, CancellationToken cancellationToken)
        {
            this.listener.Start();
            this.Port = ((IPEndPoint)this.listener.LocalEndpoint).Port;
            _ = this.RunAsync(target, cancellationToken);
        }

        public int Port { get; }

        private async Task RunAsync(int target, CancellationToken cancellationToken)
        {
            try
            {
                var client = await this.listener.AcceptSocketAsync(cancellationToken);
                var server = new Socket(SocketType.Stream, ProtocolType.Tcp);
                lock (this.sockets)
                    this.sockets.AddRange([client, server]);
                await server.ConnectAsync(IPAddress.Loopback, target, cancellationToken);
                _ = await Task.WhenAny(PumpAsync(client, server, cancellationToken), PumpAsync(server, client, cancellationToken));
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or OperationCanceledException)
            {
            }
            this.Drop();
        }

        private static async Task PumpAsync(Socket from, Socket to, CancellationToken cancellationToken)
        {
            var buffer = new byte[65536];
            try
            {
                int read;
                while ((read = await from.ReceiveAsync(buffer.AsMemory(), cancellationToken)) > 0)
                    _ = await to.SendAsync(buffer.AsMemory(0, read), cancellationToken);
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or OperationCanceledException)
            {
            }
        }

        public void Drop()
        {
            lock (this.sockets)
            {
                foreach (var socket in this.sockets)
                    socket.Dispose();
                this.sockets.Clear();
            }
        }

        public void Dispose()
        {
            this.listener.Dispose();
            this.Drop();
        }
    }

    /// <summary>
    /// A deadlock's victim meets the error reading its rows, where a result
    /// that ended ahead of it reads as one of no rows (captured 2027-01-01 from
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ADeadlocksVictim_MeetsTheErrorReadingItsRows(bool parameterized)
    {
        var (simulation, listener) = await StartAsync("create table a (id int primary key, n int); create table b (id int primary key, n int); insert a values (1, 0); insert b values (1, 0)", TestContext.CancellationToken);
        await using var owned = listener;
        await using var victim = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var other = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        _ = await ScalarAsync(victim, "set deadlock_priority low; begin tran; update a set n = 1 where id = 1", TestContext.CancellationToken);
        _ = await ScalarAsync(other, "begin tran; update b set n = 1 where id = 1", TestContext.CancellationToken);

        await using var read = new SqlCommand($"select id, n from b with (updlock) where id = {(parameterized ? "@id" : "1")}", victim);
        if (parameterized)
            _ = read.Parameters.AddWithValue("@id", 1);
        var reading = Task.Run(async () =>
        {
            await using var reader = await read.ExecuteReaderAsync(TestContext.CancellationToken);
            return await reader.ReadAsync(TestContext.CancellationToken);
        }, TestContext.CancellationToken);
        await AwaitAsync(simulation, "select count(*) from sys.dm_exec_requests where wait_type like 'LCK%'", 1, TestContext.CancellationToken);
        AreEqual(1, await ScalarAsync(other, "select id from a with (updlock) where id = 1", TestContext.CancellationToken));
        AreEqual(1205, (await ThrowsExactlyAsync<SqlException>(() => reading)).Number);
        AreEqual(0, await ScalarAsync(victim, "select @@trancount", TestContext.CancellationToken));
    }
}
