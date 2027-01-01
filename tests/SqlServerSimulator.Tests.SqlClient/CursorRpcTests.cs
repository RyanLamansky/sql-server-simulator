using System.Data;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The API-server-cursor RPC family (<c>sp_cursoropen</c> / <c>sp_cursorfetch</c>
/// / <c>sp_cursor</c> / <c>sp_cursorclose</c> / the prepexec family), invoked as
/// named RPCs over the loopback endpoint the way legacy ODBC/OLE DB server-cursor
/// apps and SSMS's grid editor drive them. Each test mirrors a probe run against
/// SQL Server 2025: same parameters, asserting the same return statuses, output
/// parameters, and result-set shapes (a trailing ROWSTAT column).
/// </summary>
[TestClass]
public sealed class CursorRpcTests
{
    public TestContext TestContext { get; set; } = null!;

    private CancellationToken Token => TestContext.CancellationToken;

    private static async Task<SqlConnection> OpenWithTableAsync(SimulatedNetworkListener listener, CancellationToken token)
    {
        var connection = await Wire.OpenAsync(listener, token);
        await using var setup = new SqlCommand(
            "CREATE TABLE dbo.curp (id int PRIMARY KEY, name nvarchar(50), qty int);" +
            "INSERT INTO dbo.curp VALUES (1,N'alpha',10),(2,N'beta',20),(3,N'gamma',30),(4,N'delta',40),(5,N'eps',50);",
            connection);
        _ = await setup.ExecuteNonQueryAsync(token);
        return connection;
    }

    private static SqlCommand Proc(string name, SqlConnection connection) =>
        new(name, connection) { CommandType = CommandType.StoredProcedure };

    private static SqlParameter Out(string name) =>
        new(name, SqlDbType.Int) { Direction = ParameterDirection.Output };

    private static SqlParameter InOut(string name, int value) =>
        new(name, SqlDbType.Int) { Direction = ParameterDirection.InputOutput, Value = value };

    private static async Task<(int Handle, int Scroll, int Cc, int RowCount)> OpenAsync(
        SqlConnection connection, string stmt, int scrollopt, int ccopt, CancellationToken token)
    {
        await using var cmd = Proc("sp_cursoropen", connection);
        var handle = Out("@cursor");
        var scroll = InOut("@scrollopt", scrollopt);
        var cc = InOut("@ccopt", ccopt);
        var rowcount = Out("@rowcount");
        _ = cmd.Parameters.Add(handle);
        _ = cmd.Parameters.Add(new SqlParameter("@stmt", SqlDbType.NVarChar, 4000) { Value = stmt });
        _ = cmd.Parameters.Add(scroll);
        _ = cmd.Parameters.Add(cc);
        _ = cmd.Parameters.Add(rowcount);
        _ = await cmd.ExecuteNonQueryAsync(token);
        return ((int)handle.Value, (int)scroll.Value, (int)cc.Value, (int)rowcount.Value);
    }

    private static async Task<List<object?[]>> FetchAsync(
        SqlConnection connection, int handle, int fetchType, int rownum, int nrows, CancellationToken token)
    {
        await using var cmd = Proc("sp_cursorfetch", connection);
        _ = cmd.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
        _ = cmd.Parameters.Add(new SqlParameter("@fetchtype", SqlDbType.Int) { Value = fetchType });
        _ = cmd.Parameters.Add(new SqlParameter("@rownum", SqlDbType.Int) { Value = rownum });
        _ = cmd.Parameters.Add(new SqlParameter("@nrows", SqlDbType.Int) { Value = nrows });
        await using var reader = await cmd.ExecuteReaderAsync(token);
        var rows = new List<object?[]>();
        while (await reader.ReadAsync(token))
        {
            var row = new object?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
                row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }

        return rows;
    }

    private static async Task<int> CloseAsync(SqlConnection connection, int handle, CancellationToken token)
    {
        await using var cmd = Proc("sp_cursorclose", connection);
        var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        _ = cmd.Parameters.Add(ret);
        _ = cmd.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
        _ = await cmd.ExecuteNonQueryAsync(token);
        return (int)ret.Value;
    }

    [TestMethod]
    public async Task OpenFetchClose_KeysetLifecycle()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        var (handle, scroll, cc, rowcount) = await OpenAsync(connection, "SELECT id, name, qty FROM dbo.curp ORDER BY id", 0x1, 0x1, Token);
        AreNotEqual(0, handle);
        AreEqual(0x1, scroll);
        AreEqual(0x1, cc);
        AreEqual(5, rowcount);

        var first = await FetchAsync(connection, handle, 0x1, 1, 2, Token);
        HasCount(2, first);
        AreEqual(1, first[0][0]);
        AreEqual("alpha", first[0][1]);
        AreEqual(1, first[0][3]); // ROWSTAT

        var next = await FetchAsync(connection, handle, 0x2, 0, 2, Token);
        HasCount(2, next);
        AreEqual(3, next[0][0]);

        var tail = await FetchAsync(connection, handle, 0x2, 0, 2, Token);
        HasCount(1, tail);
        AreEqual(5, tail[0][0]);

        var pastEnd = await FetchAsync(connection, handle, 0x2, 0, 2, Token);
        IsEmpty(pastEnd);

        AreEqual(0, await CloseAsync(connection, handle, Token));
    }

    [TestMethod]
    public async Task Open_ColumnMetadata_HasRowStatAndZeroRows()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        await using var cmd = Proc("sp_cursoropen", connection);
        _ = cmd.Parameters.Add(Out("@cursor"));
        _ = cmd.Parameters.Add(new SqlParameter("@stmt", SqlDbType.NVarChar, 4000) { Value = "SELECT id, name, qty FROM dbo.curp ORDER BY id" });
        _ = cmd.Parameters.Add(InOut("@scrollopt", 0x1));
        _ = cmd.Parameters.Add(InOut("@ccopt", 0x1));
        _ = cmd.Parameters.Add(Out("@rowcount"));
        await using var reader = await cmd.ExecuteReaderAsync(Token);

        AreEqual(4, reader.FieldCount);
        AreEqual("id", reader.GetName(0));
        AreEqual("ROWSTAT", reader.GetName(3));
        IsFalse(await reader.ReadAsync(Token));
    }

    [TestMethod]
    public async Task Open_ScrollOptDowngrade_NonUpdatableForcedStatic()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        // Keyset over a GROUP BY is forced STATIC (0x8) / READ_ONLY (0x1); rowcount is the count.
        var (_, scroll, cc, rowcount) = await OpenAsync(connection, "SELECT qty, COUNT(*) c FROM dbo.curp GROUP BY qty", 0x1, 0x1, Token);
        AreEqual(0x8, scroll);
        AreEqual(0x1, cc);
        AreEqual(5, rowcount);

        // Optimistic over a non-updatable shape downgrades ccopt to READ_ONLY too.
        var (_, scroll2, cc2, _) = await OpenAsync(connection, "SELECT DISTINCT qty FROM dbo.curp", 0x1, 0x4, Token);
        AreEqual(0x8, scroll2);
        AreEqual(0x1, cc2);
    }

    [TestMethod]
    public async Task Open_DynamicAndForwardOnly_ReportNegativeRowCount()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        var (_, dScroll, _, dRows) = await OpenAsync(connection, "SELECT id, name, qty FROM dbo.curp ORDER BY id", 0x2, 0x1, Token);
        AreEqual(0x2, dScroll);
        AreEqual(-1, dRows);

        var (_, fScroll, _, fRows) = await OpenAsync(connection, "SELECT id, name, qty FROM dbo.curp ORDER BY id", 0x4, 0x1, Token);
        AreEqual(0x4, fScroll);
        AreEqual(-1, fRows);
    }

    /// <summary>
    /// An API server cursor keeps KEYSET over a table with no unique index or
    /// clustered key, where the T-SQL <c>DECLARE … CURSOR KEYSET</c> form
    /// converts to a read-only snapshot. Probe-confirmed against SQL Server
    /// 2025: <c>sys.dm_exec_cursors</c> reports <c>API | Keyset</c>,
    /// <c>sp_cursoropen</c> echoes the requested scrollopt rather than STATIC's
    /// <c>0x8</c>, and the positioned <c>sp_cursor</c> UPDATE writes through —
    /// the row address is identity enough on this path.
    /// </summary>
    [TestMethod]
    public async Task ApiKeysetOverKeylessTable_StaysKeysetAndUpdatable()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await Wire.OpenAsync(listener, Token);
        await using (var setup = new SqlCommand(
            "CREATE TABLE dbo.curh (id int NOT NULL, qty int NOT NULL);" +
            "INSERT INTO dbo.curh VALUES (1,10),(2,20);",
            connection))
        {
            _ = await setup.ExecuteNonQueryAsync(Token);
        }

        var (handle, scroll, _, rowcount) = await OpenAsync(connection, "SELECT id, qty FROM dbo.curh ORDER BY id", 0x1, 0x2, Token);
        AreEqual(0x1, scroll);
        AreEqual(2, rowcount);
        _ = await FetchAsync(connection, handle, 0x1, 1, 2, Token);

        await using (var upd = Proc("sp_cursor", connection))
        {
            var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
            _ = upd.Parameters.Add(ret);
            _ = upd.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
            _ = upd.Parameters.Add(new SqlParameter("@optype", SqlDbType.Int) { Value = 0x1 });
            _ = upd.Parameters.Add(new SqlParameter("@rownum", SqlDbType.Int) { Value = 1 });
            _ = upd.Parameters.Add(new SqlParameter("@table", SqlDbType.NVarChar, 128) { Value = "dbo.curh" });
            _ = upd.Parameters.Add(new SqlParameter("@qty", SqlDbType.Int) { Value = 999 });
            _ = await upd.ExecuteNonQueryAsync(Token);
            AreEqual(0, ret.Value);
        }

        AreEqual(0, await CloseAsync(connection, handle, Token));
        await using var verify = new SqlCommand("SELECT qty FROM dbo.curh WHERE id = 1", connection);
        AreEqual(999, await verify.ExecuteScalarAsync(Token));
    }

    [TestMethod]
    public async Task PositionedUpdateAndDelete_ViaSpCursor()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        var (handle, _, _, _) = await OpenAsync(connection, "SELECT id, name, qty FROM dbo.curp ORDER BY id", 0x1, 0x2, Token);
        _ = await FetchAsync(connection, handle, 0x1, 1, 3, Token); // buffer rows 1,2,3

        // UPDATE buffer row 1 (id 1): set qty.
        await using (var upd = Proc("sp_cursor", connection))
        {
            var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
            _ = upd.Parameters.Add(ret);
            _ = upd.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
            _ = upd.Parameters.Add(new SqlParameter("@optype", SqlDbType.Int) { Value = 0x1 });
            _ = upd.Parameters.Add(new SqlParameter("@rownum", SqlDbType.Int) { Value = 1 });
            _ = upd.Parameters.Add(new SqlParameter("@table", SqlDbType.NVarChar, 128) { Value = "dbo.curp" });
            _ = upd.Parameters.Add(new SqlParameter("@qty", SqlDbType.Int) { Value = 999 });
            _ = await upd.ExecuteNonQueryAsync(Token);
            AreEqual(0, ret.Value);
        }

        // DELETE buffer row 3 (id 3).
        await using (var del = Proc("sp_cursor", connection))
        {
            var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
            _ = del.Parameters.Add(ret);
            _ = del.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
            _ = del.Parameters.Add(new SqlParameter("@optype", SqlDbType.Int) { Value = 0x2 });
            _ = del.Parameters.Add(new SqlParameter("@rownum", SqlDbType.Int) { Value = 3 });
            _ = del.Parameters.Add(new SqlParameter("@table", SqlDbType.NVarChar, 128) { Value = "dbo.curp" });
            _ = await del.ExecuteNonQueryAsync(Token);
            AreEqual(0, ret.Value);
        }

        _ = await CloseAsync(connection, handle, Token);

        await using var verify = new SqlCommand("SELECT id, qty FROM dbo.curp ORDER BY id", connection);
        await using var reader = await verify.ExecuteReaderAsync(Token);
        var rows = Wire.Drain(reader);
        HasCount(4, rows);
        AreEqual(1, rows[0][0]);
        AreEqual(999, rows[0][1]);
        CollectionAssert.AreEqual(new object?[] { 2, 4, 5 }, rows.Skip(1).Select(r => r[0]).ToArray());
    }

    /// <summary>
    /// A join cursor stays updatable over the wire: the fetch buffer holds each
    /// row's per-source addresses, so <c>sp_cursor</c> reaches whichever
    /// participating table the <c>@table</c> parameter names.
    /// </summary>
    [TestMethod]
    public async Task PositionedUpdate_ViaSpCursor_OverAJoinCursor()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);
        await using (var extra = new SqlCommand(
            "CREATE TABLE dbo.curc (id int PRIMARY KEY, p_id int NOT NULL, note nvarchar(50));" +
            "INSERT INTO dbo.curc VALUES (10,1,N'one'),(20,2,N'two');",
            connection))
        {
            _ = await extra.ExecuteNonQueryAsync(Token);
        }

        var (handle, _, _, rowcount) = await OpenAsync(
            connection,
            "SELECT p.id, c.id, c.note FROM dbo.curp p JOIN dbo.curc c ON c.p_id = p.id ORDER BY p.id",
            0x2,
            0x2,
            Token);
        AreEqual(-1, rowcount);
        _ = await FetchAsync(connection, handle, 0x1, 1, 2, Token);

        await using (var upd = Proc("sp_cursor", connection))
        {
            var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
            _ = upd.Parameters.Add(ret);
            _ = upd.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
            _ = upd.Parameters.Add(new SqlParameter("@optype", SqlDbType.Int) { Value = 0x1 });
            _ = upd.Parameters.Add(new SqlParameter("@rownum", SqlDbType.Int) { Value = 2 });
            _ = upd.Parameters.Add(new SqlParameter("@table", SqlDbType.NVarChar, 128) { Value = "dbo.curc" });
            _ = upd.Parameters.Add(new SqlParameter("@note", SqlDbType.NVarChar, 50) { Value = "edited" });
            _ = await upd.ExecuteNonQueryAsync(Token);
            AreEqual(0, ret.Value);
        }

        _ = await CloseAsync(connection, handle, Token);

        await using var verify = new SqlCommand("SELECT id, note FROM dbo.curc ORDER BY id", connection);
        await using var reader = await verify.ExecuteReaderAsync(Token);
        var rows = Wire.Drain(reader);
        AreEqual("one", rows[0][1]);
        AreEqual("edited", rows[1][1]);
    }

    [TestMethod]
    public async Task PositionedUpdate_PastFetchBuffer_Msg16930()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        var (handle, _, _, _) = await OpenAsync(connection, "SELECT id, name, qty FROM dbo.curp ORDER BY id", 0x1, 0x2, Token);
        _ = await FetchAsync(connection, handle, 0x1, 1, 2, Token); // buffer of 2

        await using var upd = Proc("sp_cursor", connection);
        var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        _ = upd.Parameters.Add(ret);
        _ = upd.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
        _ = upd.Parameters.Add(new SqlParameter("@optype", SqlDbType.Int) { Value = 0x1 });
        _ = upd.Parameters.Add(new SqlParameter("@rownum", SqlDbType.Int) { Value = 5 });
        _ = upd.Parameters.Add(new SqlParameter("@table", SqlDbType.NVarChar, 128) { Value = "dbo.curp" });
        _ = upd.Parameters.Add(new SqlParameter("@qty", SqlDbType.Int) { Value = 1 });

        var ex = await ThrowsExactlyAsync<SqlException>(async () => _ = await upd.ExecuteNonQueryAsync(Token));
        AreEqual(16930, ex.Number);
        AreEqual(16930, ret.Value);
    }

    [TestMethod]
    public async Task PrepExecAndExecute_ReuseHandle()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        int prepHandle, cursorHandle;
        await using (var cmd = Proc("sp_cursorprepexec", connection))
        {
            var prep = Out("@prep");
            var cursor = Out("@cursor");
            var rowcount = Out("@rowcount");
            _ = cmd.Parameters.Add(prep);
            _ = cmd.Parameters.Add(cursor);
            _ = cmd.Parameters.Add(new SqlParameter("@paramdef", SqlDbType.NVarChar, 4000) { Value = "@minqty int" });
            _ = cmd.Parameters.Add(new SqlParameter("@stmt", SqlDbType.NVarChar, 4000) { Value = "SELECT id, name, qty FROM dbo.curp WHERE qty >= @minqty ORDER BY id" });
            _ = cmd.Parameters.Add(InOut("@scrollopt", 0x1001));
            _ = cmd.Parameters.Add(InOut("@ccopt", 0x1));
            _ = cmd.Parameters.Add(rowcount);
            _ = cmd.Parameters.Add(new SqlParameter("@minqty", SqlDbType.Int) { Value = 30 });
            _ = await cmd.ExecuteNonQueryAsync(Token);
            prepHandle = (int)prep.Value;
            cursorHandle = (int)cursor.Value;
            AreEqual(3, (int)rowcount.Value);
        }

        var prepRows = await FetchAsync(connection, cursorHandle, 0x1, 1, 5, Token);
        HasCount(3, prepRows);
        AreEqual(3, prepRows[0][0]);
        _ = await CloseAsync(connection, cursorHandle, Token);

        await using (var exec = Proc("sp_cursorexecute", connection))
        {
            var cursor = Out("@cursor");
            var rowcount = Out("@rowcount");
            _ = exec.Parameters.Add(new SqlParameter("@prep", SqlDbType.Int) { Value = prepHandle });
            _ = exec.Parameters.Add(cursor);
            _ = exec.Parameters.Add(InOut("@scrollopt", 0x1));
            _ = exec.Parameters.Add(InOut("@ccopt", 0x1));
            _ = exec.Parameters.Add(rowcount);
            _ = exec.Parameters.Add(new SqlParameter("@minqty", SqlDbType.Int) { Value = 45 });
            _ = await exec.ExecuteNonQueryAsync(Token);
            cursorHandle = (int)cursor.Value;
            AreEqual(1, (int)rowcount.Value);
        }

        var execRows = await FetchAsync(connection, cursorHandle, 0x1, 1, 5, Token);
        HasCount(1, execRows);
        AreEqual(5, execRows[0][0]);
        _ = await CloseAsync(connection, cursorHandle, Token);

        await using var unprepare = Proc("sp_cursorunprepare", connection);
        var unprepRet = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        _ = unprepare.Parameters.Add(unprepRet);
        _ = unprepare.Parameters.Add(new SqlParameter("@prep", SqlDbType.Int) { Value = prepHandle });
        _ = await unprepare.ExecuteNonQueryAsync(Token);
        AreEqual(0, unprepRet.Value);
    }

    /// <summary>
    /// <c>sp_cursorprepare</c> takes the handle, the parameter definition, the
    /// statement and its options, echoing scroll and concurrency options sent
    /// for output; <c>sp_cursorexecute</c> then opens the prepared statement
    /// (probed 2026-10-07 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task Prepare_ThenExecute()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);
        int prepHandle;
        await using (var prepare = Proc("sp_cursorprepare", connection))
        {
            var prep = Out("@prep");
            var scroll = InOut("@scrollopt", 0x8);
            var cc = InOut("@ccopt", 0x1);
            _ = prepare.Parameters.Add(prep);
            _ = prepare.Parameters.Add(new SqlParameter("@params", SqlDbType.NVarChar, 4000) { Value = "@p int" });
            _ = prepare.Parameters.Add(new SqlParameter("@stmt", SqlDbType.NVarChar, 4000) { Value = "select @p as v union all select @p + 1" });
            _ = prepare.Parameters.Add(new SqlParameter("@options", SqlDbType.Int) { Value = 1 });
            _ = prepare.Parameters.Add(scroll);
            _ = prepare.Parameters.Add(cc);
            _ = await prepare.ExecuteNonQueryAsync(Token);
            prepHandle = (int)prep.Value;
            AreEqual(0x8, scroll.Value);
            AreEqual(0x1, cc.Value);
        }

        await using var exec = Proc("sp_cursorexecute", connection);
        var cursor = Out("@cursor");
        var rowcount = Out("@rowcount");
        _ = exec.Parameters.Add(new SqlParameter("@prep", SqlDbType.Int) { Value = prepHandle });
        _ = exec.Parameters.Add(cursor);
        _ = exec.Parameters.Add(InOut("@scrollopt", 0x8));
        _ = exec.Parameters.Add(InOut("@ccopt", 0x1));
        _ = exec.Parameters.Add(rowcount);
        _ = exec.Parameters.Add(new SqlParameter("@p", SqlDbType.Int) { Value = 5 });
        _ = await exec.ExecuteNonQueryAsync(Token);
        AreEqual(2, rowcount.Value);

        // INFO reports the position and the row count through its ByRef pair.
        await using (var info = Proc("sp_cursorfetch", connection))
        {
            var rownum = InOut("@rownum", 0);
            var nrows = InOut("@nrows", 1);
            _ = info.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = cursor.Value });
            _ = info.Parameters.Add(new SqlParameter("@fetchtype", SqlDbType.Int) { Value = 0x100 });
            _ = info.Parameters.Add(rownum);
            _ = info.Parameters.Add(nrows);
            _ = await info.ExecuteNonQueryAsync(Token);
            AreEqual(0, rownum.Value);
            AreEqual(2, nrows.Value);
        }

        var rows = await FetchAsync(connection, (int)cursor.Value, 0x2, 0, 2, Token);
        AreEqual("5,6", string.Join(",", rows.Select(row => row[0])));
    }

    /// <summary>
    /// Only an INFO fetch reports through <c>rownum</c> and <c>nrows</c>:
    /// another fetch sending either for output is Msg 16902, rownum's state 5
    /// ahead of nrows' 6, with return status 1.
    /// </summary>
    [TestMethod]
    [DataRow(true, false, 5, "rownum")]
    [DataRow(false, true, 6, "nrows")]
    [DataRow(true, true, 5, "rownum")]
    public async Task Fetch_OutputRownumOrNrows_Msg16902(bool rownumOutput, bool nrowsOutput, int state, string named)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);
        var (handle, _, _, _) = await OpenAsync(connection, "SELECT id FROM dbo.curp", 0x1, 0x1, Token);
        await using var fetch = Proc("sp_cursorfetch", connection);
        var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        _ = fetch.Parameters.Add(ret);
        _ = fetch.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
        _ = fetch.Parameters.Add(new SqlParameter("@fetchtype", SqlDbType.Int) { Value = 0x2 });
        _ = fetch.Parameters.Add(rownumOutput ? InOut("@rownum", 1) : new SqlParameter("@rownum", SqlDbType.Int) { Value = 1 });
        _ = fetch.Parameters.Add(nrowsOutput ? InOut("@nrows", 1) : new SqlParameter("@nrows", SqlDbType.Int) { Value = 1 });
        var ex = await ThrowsExactlyAsync<SqlException>(async () => _ = await fetch.ExecuteNonQueryAsync(Token));
        AreEqual(16902, ex.Number);
        AreEqual(state, ex.State);
        AreEqual("sp_cursorfetch", ex.Procedure);
        AreEqual($"sp_cursorfetch: The value of the parameter '{named}' is invalid.", ex.Message);
        AreEqual(1, ret.Value);
    }

    [TestMethod]
    public async Task Close_DoubleClose_And_InvalidHandle_Msg16909()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        var (handle, _, _, _) = await OpenAsync(connection, "SELECT id FROM dbo.curp", 0x1, 0x1, Token);
        AreEqual(0, await CloseAsync(connection, handle, Token));

        await using var doubleClose = Proc("sp_cursorclose", connection);
        var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        _ = doubleClose.Parameters.Add(ret);
        _ = doubleClose.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
        var ex = await ThrowsExactlyAsync<SqlException>(async () => _ = await doubleClose.ExecuteNonQueryAsync(Token));
        AreEqual(16909, ex.Number);
        AreEqual("sp_cursorclose", ex.Procedure);
        AreEqual(1, ret.Value);
    }

    [TestMethod]
    public async Task Open_InvalidStatement_Msg16945_ReturnsErrorNumber()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        await using var cmd = Proc("sp_cursoropen", connection);
        var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        var handle = Out("@cursor");
        _ = cmd.Parameters.Add(ret);
        _ = cmd.Parameters.Add(handle);
        _ = cmd.Parameters.Add(new SqlParameter("@stmt", SqlDbType.NVarChar, 4000) { Value = "SELECT * FROM dbo.nonexistent_zzz" });
        _ = cmd.Parameters.Add(InOut("@scrollopt", 0x1));
        _ = cmd.Parameters.Add(InOut("@ccopt", 0x1));
        _ = cmd.Parameters.Add(Out("@rowcount"));

        var ex = await ThrowsExactlyAsync<SqlException>(async () => _ = await cmd.ExecuteNonQueryAsync(Token));
        // The engine's object-name error (208) plus the "cursor was not declared" 16945.
        var numbers = ex.Errors.Cast<SqlError>().Select(e => e.Number).ToList();
        Contains(208, numbers);
        Contains(16945, numbers);
        AreEqual(208, ret.Value);
        AreEqual(0, handle.Value);
    }

    [TestMethod]
    public async Task CursorOption_CursorName_NamesTheCursor()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        var (handle, _, _, _) = await OpenAsync(connection, "SELECT id FROM dbo.curp", 0x1, 0x1, Token);

        await using var option = Proc("sp_cursoroption", connection);
        var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        _ = option.Parameters.Add(ret);
        _ = option.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
        _ = option.Parameters.Add(new SqlParameter("@code", SqlDbType.Int) { Value = 2 });
        _ = option.Parameters.Add(new SqlParameter("@value", SqlDbType.NVarChar, 128) { Value = "apicur" });
        _ = await option.ExecuteNonQueryAsync(Token);
        AreEqual(0, ret.Value);

        // CURSOR_NAME names the cursor for T-SQL, and the handle still fetches.
        await using (var status = new SqlCommand("select cursor_status('global', 'apicur')", connection))
            AreEqual((short)1, await status.ExecuteScalarAsync(Token));
        var rows = await FetchAsync(connection, handle, 0x1, 1, 1, Token);
        HasCount(1, rows);
        _ = await CloseAsync(connection, handle, Token);
    }

    [TestMethod]
    public async Task TSqlFetch_RowStatIsHiddenOnTheWire()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await Wire.OpenAsync(listener, Token);
        await using var cmd = new SqlCommand("declare c cursor local static for select 1 a; open c; fetch next from c; fetch next from c", connection);
        await using var reader = await cmd.ExecuteReaderAsync(Token);

        AreEqual(2, reader.FieldCount);
        AreEqual(1, reader.VisibleFieldCount);
        var rowStat = reader.GetSchemaTable()!.Rows[1];
        AreEqual("ROWSTAT", rowStat["ColumnName"]);
        IsTrue((bool)rowStat["IsHidden"]);
        IsFalse((bool)rowStat["AllowDBNull"]);
        IsTrue((bool)rowStat["IsReadOnly"]);
        IsTrue(await reader.ReadAsync(Token));
        AreEqual(1, reader.GetInt32(1));
        IsTrue(await reader.NextResultAsync(Token));
        AreEqual(1, reader.VisibleFieldCount);
        IsFalse(await reader.ReadAsync(Token));
    }

    [TestMethod]
    public async Task CursorFetch_RowStatIsHidden()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);
        var (handle, _, _, _) = await OpenAsync(connection, "SELECT id FROM dbo.curp", 0x8, 0x1, Token);
        await using var cmd = Proc("sp_cursorfetch", connection);
        _ = cmd.Parameters.Add(new SqlParameter("@cursor", SqlDbType.Int) { Value = handle });
        _ = cmd.Parameters.Add(new SqlParameter("@fetchtype", SqlDbType.Int) { Value = 2 });
        _ = cmd.Parameters.Add(new SqlParameter("@rownum", SqlDbType.Int) { Value = 1 });
        _ = cmd.Parameters.Add(new SqlParameter("@nrows", SqlDbType.Int) { Value = 1 });
        await using var reader = await cmd.ExecuteReaderAsync(Token);

        AreEqual(2, reader.FieldCount);
        AreEqual(1, reader.VisibleFieldCount);
    }

    /// <summary>
    /// A keyset member whose non-unique clustered key an UPDATE moved still
    /// fills its buffer row, marked ROWSTAT 2 with its NOT NULL column zeroed,
    /// and the fetch carries on past it (probed 2026-09-29 against SQL Server
    /// 2025, one row per <c>sp_cursorfetch</c>).
    /// </summary>
    [TestMethod]
    public async Task Fetch_KeysetHoleFillsItsRowWithRowStat2()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await Wire.OpenAsync(listener, Token);
        await using (var setup = new SqlCommand("create table t (a int not null, b int); create clustered index ix on t (a); insert t values (1, 10), (2, 20), (3, 30);", connection))
            _ = await setup.ExecuteNonQueryAsync(Token);

        var (handle, _, _, rowcount) = await OpenAsync(connection, "select a, b from t", 0x1, 0x4, Token);
        AreEqual(3, rowcount);
        HasCount(1, await FetchAsync(connection, handle, 0x2, 0, 1, Token));
        await using (var move = new SqlCommand("update t set a = a where a = 2", connection))
            _ = await move.ExecuteNonQueryAsync(Token);

        var rest = await FetchAsync(connection, handle, 0x2, 0, 2, Token);
        HasCount(2, rest);
        CollectionAssert.AreEqual(new object?[] { 0, null, 2 }, rest[0]);
        CollectionAssert.AreEqual(new object?[] { 3, 30, 1 }, rest[1]);
        AreEqual(0, await CloseAsync(connection, handle, Token));
    }

    /// <summary>
    /// A STATIC or FAST_FORWARD request takes only READ_ONLY concurrency —
    /// anything else is Msg 16966 with return status 1 and no handle — and a
    /// DYNAMIC or FORWARD_ONLY request over a sort comes back as KEYSET with
    /// its row count (probed 2026-09-29 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task Open_NegotiatesTheCursorTypeAsReal()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        var ex = await ThrowsExactlyAsync<SqlException>(() => OpenAsync(connection, "SELECT id FROM dbo.curp", 0x8, 0x4, Token));
        AreEqual(16966, ex.Number);
        Contains("option 4 (OPTIMISTIC) is incompatible with static or fast forward only cursors", ex.Message);

        var (_, scroll, cc, rowcount) = await OpenAsync(connection, "SELECT id FROM dbo.curp ORDER BY name", 0x2, 0x4, Token);
        AreEqual(0x1, scroll);
        AreEqual(0x4, cc);
        AreEqual(5, rowcount);

        (_, scroll, cc, rowcount) = await OpenAsync(connection, "SELECT DISTINCT qty FROM dbo.curp", 0x10, 0x1, Token);
        AreEqual(0x10, scroll);
        AreEqual(0x1, cc);
        AreEqual(-1, rowcount);
    }

    private static async Task<(int Handle, int Scroll, int Cc, object RowCount, int Status, int Rows, int? Error)> OpenRawAsync(
        SqlConnection connection, string stmt, int scrollopt, int ccopt, object? rowcount, CancellationToken token)
    {
        await using var cmd = Proc("sp_cursoropen", connection);
        var ret = new SqlParameter("@RETURN_VALUE", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue };
        var handle = Out("@cursor");
        var scroll = InOut("@scrollopt", scrollopt);
        var cc = InOut("@ccopt", ccopt);
        var count = new SqlParameter("@rowcount", SqlDbType.Int) { Direction = ParameterDirection.InputOutput, Value = rowcount ?? DBNull.Value };
        _ = cmd.Parameters.Add(ret);
        _ = cmd.Parameters.Add(handle);
        _ = cmd.Parameters.Add(new SqlParameter("@stmt", SqlDbType.NVarChar, 4000) { Value = stmt });
        _ = cmd.Parameters.Add(scroll);
        _ = cmd.Parameters.Add(cc);
        _ = cmd.Parameters.Add(count);
        var rows = 0;
        int? error = null;
        try
        {
            await using var reader = await cmd.ExecuteReaderAsync(token);
            do
            {
                while (await reader.ReadAsync(token))
                    rows++;
            }
            while (await reader.NextResultAsync(token));
        }
        catch (SqlException e)
        {
            error = e.Number;
        }
        return ((int)handle.Value, (int)scroll.Value, (int)cc.Value, count.Value, (int)ret.Value, rows, error);
    }

    /// <summary>
    /// The scrollopt flags past the cursor type (probed 2026-10-06 against SQL
    /// Server 2025): PARAMETERIZED_STMT without a parameter definition is Msg
    /// 16902; AUTO_FETCH returns the first rows with the open and reports how
    /// many; CHECK_ACCEPTED_TYPES refuses a cursor whose type no *_ACCEPTABLE
    /// bit names, with Msg 16955.
    /// </summary>
    [TestMethod]
    public async Task OpenFlags_ParameterizedAutoFetchAndAcceptedTypes()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);

        var (handle, scroll, cc, rowCount, status, _, error) = await OpenRawAsync(connection, "SELECT id FROM dbo.curp", 0x1001, 1, 7, Token);
        AreEqual(0, handle);
        AreEqual(0x1001, scroll);
        AreEqual(1, cc);
        AreEqual(7, rowCount);
        AreEqual(1, status);
        AreEqual(16902, error);

        (_, scroll, _, rowCount, _, var rows, _) = await OpenRawAsync(connection, "SELECT id FROM dbo.curp", 0x2002, 1, 3, Token);
        AreEqual(0x2, scroll);
        AreEqual(3, rowCount);
        AreEqual(3, rows);
        (_, scroll, _, rowCount, _, rows, _) = await OpenRawAsync(connection, "SELECT id FROM dbo.curp", 0x2004, 1, null, Token);
        AreEqual(0x4, scroll);
        AreEqual(5, rowCount);
        AreEqual(5, rows);

        (handle, scroll, _, rowCount, status, _, error) = await OpenRawAsync(connection, "SELECT id FROM dbo.curp", 0x28001, 1, null, Token);
        AreEqual(0, handle);
        AreEqual(0x28001, scroll);
        AreEqual(0, rowCount);
        AreEqual(16955, status);
        AreEqual(16955, error);
        (_, scroll, _, _, status, _, _) = await OpenRawAsync(connection, "SELECT DISTINCT qty FROM dbo.curp", 0x98001, 1, null, Token);
        AreEqual(0x8, scroll);
        AreEqual(0, status);
    }

    /// <summary>An API cursor is listed with no name and an <c>API</c> source (probed 2026-10-06 against SQL Server 2025).</summary>
    [TestMethod]
    public async Task ExecCursors_ListsAnApiCursor()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);
        _ = await OpenRawAsync(connection, "SELECT id FROM dbo.curp", 0x2001, 1, 2, Token);
        await using var cmd = new SqlCommand("SELECT name, properties, fetch_status, fetch_buffer_size, fetch_buffer_start FROM sys.dm_exec_cursors(@@SPID)", connection);
        await using var reader = await cmd.ExecuteReaderAsync(Token);
        IsTrue(await reader.ReadAsync(Token));
        IsTrue(reader.IsDBNull(0));
        AreEqual("API | Keyset | Read Only | Global (0)", reader.GetString(1));
        AreEqual(0, reader.GetInt32(2));
        AreEqual(2, reader.GetInt32(3));
        AreEqual(1, reader.GetInt32(4));
    }

    [TestMethod]
    public async Task CursorOpen_WithoutItsLastParameters_Opens()
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);
        await using var cmd = Proc("sp_cursoropen", connection);
        var handle = Out("@cursor");
        _ = cmd.Parameters.Add(handle);
        _ = cmd.Parameters.Add(new SqlParameter("@stmt", SqlDbType.NVarChar, 4000) { Value = "SELECT id FROM dbo.curp" });
        _ = await cmd.ExecuteNonQueryAsync(Token);
        HasCount(2, await FetchAsync(connection, (int)handle.Value, 2, 0, 2, Token));
    }

    /// <summary>
    /// An error computing a fetched row ends the open transaction where it ends
    /// the batch it would stand in — a conversion's, a domain error's, any
    /// under XACT_ABORT — and the rows ahead of it arrive; the next fetch
    /// starts from where this one did (probed 2027-01-01 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("SELECT id, 60 / (qty - 30) FROM dbo.curp", "OFF", 1, 8134, 1)]
    [DataRow("SELECT id, 60 / (qty - 30) FROM dbo.curp", "ON", 1, 8134, 0)]
    [DataRow("SELECT id, SQRT(20 - qty) FROM dbo.curp", "OFF", 1, 3623, 0)]
    [DataRow("SELECT id, CAST(LEFT(name, 1 + 4 * (id / 3)) AS int) FROM dbo.curp WHERE id > 2", "OFF", 1, 245, 0)]
    [DataRow("SELECT id, 60 / (qty - 30) FROM dbo.curp", "OFF", 2, 8134, 1)]
    [DataRow("SELECT id, 60 / (qty - 30) FROM dbo.curp", "OFF", 16, 8134, 1)]
    [DataRow("SELECT id, SQRT(20 - qty) FROM dbo.curp", "OFF", 16, 3623, 0)]
    public async Task Fetch_AFailingRow_SettlesTheTransaction(string query, string xactAbort, int scrollopt, int number, int expectedCount)
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, Token);
        await using var connection = await OpenWithTableAsync(listener, Token);
        await using (var begin = new SqlCommand($"SET XACT_ABORT {xactAbort}; BEGIN TRANSACTION", connection))
            _ = await begin.ExecuteNonQueryAsync(Token);
        var (handle, _, _, _) = await OpenAsync(connection, query, scrollopt, 1, Token);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var failure = await ThrowsExactlyAsync<SqlException>(() => FetchAsync(connection, handle, 2, 0, 10, Token));
            AreEqual(number, failure.Number);
        }
        await using var count = new SqlCommand("SELECT @@TRANCOUNT", connection);
        AreEqual(expectedCount, await count.ExecuteScalarAsync(Token));
    }
}
