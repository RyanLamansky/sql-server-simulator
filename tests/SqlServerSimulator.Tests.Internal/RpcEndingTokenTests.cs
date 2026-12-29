using System.Text;

namespace SqlServerSimulator;

/// <summary>
/// How a remote call ends once an error was raised in it: the return status,
/// the output parameters and the closing DONEPROC, each sequence as real SQL
/// Server 2025 sends it (captured 2026-12-27 through a proxy). A text that
/// didn't compile returns its error's number and its parameters as they were
/// sent, one that ran past its errors what they and <c>@@ERROR</c> hold, and
/// one a run-time error ended nothing.
/// </summary>
[TestClass]
public sealed class RpcEndingTokenTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Procedure = """
        create procedure q @o int output, @io int output, @how int as
        begin
            set nocount on; set @o = 3; set @io = 4;
            if @how = 0 select 1/0;
            if @how = 1 select cast('x' as int);
            if @how = 2 exec('select * from nosuch');
            if @how = 3 select * from nosuch;
            if @how = 4 throw 50000, 'y', 1;
            if @how = 5 begin set xact_abort on; select 1/0 end;
            if @how = 7 exec('selec 1 (');
            if @how = 9 raiserror('x', 16, 1)
        end
        """;

    [TestMethod]
    [DataRow("selec 1 (", "RET 102 / VALUE @o NULL / VALUE @io 98 / DONEPROC E0 ERROR 0")]
    [DataRow("select nosuch from sys.objects", "RET 207 / VALUE @o NULL / VALUE @io 98 / DONEPROC E0 ERROR 0")]
    [DataRow("set @o = 3; set @io = 4; select * from nosuch", "RET 208 / VALUE @o NULL / VALUE @io 98 / DONEPROC E0 ERROR 0")]
    [DataRow("set @o = 3; set @io = 4; exec('select * from nosuch')", "DONEINPROC E0 MORE|ERROR 0 / RET 208 / VALUE @o 3 / VALUE @io 4 / DONEPROC E0 FINAL 0")]
    [DataRow("set @o = 3; set @io = 4; select 1/0", "DONEINPROC C1 MORE|ERROR 0 / RET 8134 / VALUE @o 3 / VALUE @io 4 / DONEPROC E0 FINAL 0")]
    [DataRow("set xact_abort on; set @o = 3; select 1/0", "DONEPROC E0 ERROR 0")]
    [DataRow("set xact_abort on; set @o = 1/0", "DONEPROC E0 ERROR 0")]
    [DataRow("select nosuch from sys.objects", "DONEPROC E0 ERROR 0", "set xact_abort on")]
    [DataRow("select count(*) from sys.objects where count(*) > 1", "DONEPROC E0 ERROR 0", "set xact_abort on")]
    [DataRow("selec 1 (", "RET 102 / VALUE @o NULL / VALUE @io 98 / DONEPROC E0 ERROR 0", "set xact_abort on")]
    [DataRow("set @o = 3; select cast('x' as int)", "DONEPROC E0 ERROR 0")]
    [DataRow("set @o = 3; throw 50000, 'x', 1", "DONEPROC E0 ERROR 0")]
    [DataRow("set @o = 3; raiserror('x', 16, 1)", "DONEINPROC F6 MORE|ERROR 0 / RET 50000 / VALUE @o 3 / VALUE @io 98 / DONEPROC E0 FINAL 0")]
    [DataRow("set @o = 3; exec nosuch", "DONEINPROC E0 MORE|ERROR 0 / RET 2812 / VALUE @o 3 / VALUE @io 98 / DONEPROC E0 FINAL 0")]
    public async Task Text(string text, string tokens, string? ahead = null)
    {
        var body = new List<byte> { 0xFF, 0xFF, 10, 0, 0, 0 };
        AddText(body, text);
        AddText(body, "@o int output, @io int output");
        AddInt(body, "@o", null, output: true);
        AddInt(body, "@io", 98, output: true);
        await this.AssertEnds(body, tokens, ahead);
    }

    /// <summary>
    /// A value the server refuses to read ends the transaction, announced ahead
    /// of a batch's DONE: ODBC rolls back at the end of its own what it wasn't
    /// told had ended (captured 2026-12-29 from SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task RefusedValue_AnnouncesTheEndedTransaction()
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        await using var client = await RawTdsClient.ConnectAsync(listener, "simulated", TestContext.CancellationToken);
        _ = await client.BatchAsync("begin tran", TestContext.CancellationToken);
        var body = new List<byte> { 0xFF, 0xFF, 10, 0, 0, 0 };
        AddText(body, "select @x");
        AddText(body, "@x float");
        body.AddRange([2, .. Encoding.Unicode.GetBytes("@x"), 0, 0x6D, 8, 8, .. BitConverter.GetBytes(double.PositiveInfinity)]);
        var sent = TdsSessionFixture.Describe(await client.RpcAsync([.. body], TestContext.CancellationToken));
        Assert.HasCount(3, sent);
        Assert.StartsWith("ERR", sent[0]);
        Assert.StartsWith("ENV", sent[1]);
        Assert.AreEqual("DONE FD ERROR 0", sent[2]);
    }

    /// <summary>The calls ahead of the refused one in a message have run and answered (probed 2026-12-29 against SQL Server 2025).</summary>
    [TestMethod]
    public async Task RefusedValue_LeavesTheCallsAheadOfIt()
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        await using var client = await RawTdsClient.ConnectAsync(listener, "simulated", TestContext.CancellationToken);
        _ = await client.BatchAsync("create table t (x float)", TestContext.CancellationToken);
        List<byte> body = [];
        foreach (var value in (double[])[1, 2, double.NaN, 4])
        {
            if (body.Count > 0)
                body.Add(0xFF);
            body.AddRange([0xFF, 0xFF, 10, 0, 0, 0]);
            AddText(body, "insert t values (@x)");
            AddText(body, "@x float");
            body.AddRange([2, .. Encoding.Unicode.GetBytes("@x"), 0, 0x6D, 8, 8, .. BitConverter.GetBytes(value)]);
        }
        var sent = TdsSessionFixture.Describe(await client.RpcAsync([.. body], TestContext.CancellationToken));
        Assert.HasCount(2, sent.FindAll(static token => token == "DONEPROC E0 MORE 0"));
        Assert.HasCount(1, sent.FindAll(static token => token.StartsWith("ERR", StringComparison.Ordinal)));
        Assert.AreEqual("DONE FD ERROR 0", sent[^1]);
        body = [0xFF, 0xFF, 10, 0, 0, 0];
        AddText(body, "set @n = (select count(*) from t)");
        AddText(body, "@n int output");
        AddInt(body, "@n", null, output: true);
        Assert.Contains("VALUE @n 2", TdsSessionFixture.Describe(await client.RpcAsync([.. body], TestContext.CancellationToken)));
    }

    /// <summary>
    /// An output value goes back under its place among all the call's
    /// arguments, the procedure's own ahead of the text's (captured 2026-12-29
    /// from SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task OutputValues_CarryTheirPlaceInTheCall()
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        await using var client = await RawTdsClient.ConnectAsync(listener, "simulated", TestContext.CancellationToken);
        var body = new List<byte> { 0xFF, 0xFF, 10, 0, 0, 0 };
        AddText(body, "set @o = @a");
        AddText(body, "@a int, @o int output");
        AddInt(body, "@a", 7, output: false);
        AddInt(body, "@o", null, output: true);
        await AssertPlaces(3);
        body = [0xFF, 0xFF, 13, 0, 0, 0];
        AddInt(body, "", null, output: true);
        AddText(body, "@a int, @o int output");
        AddText(body, "set @o = @a");
        AddInt(body, "@a", 7, output: false);
        AddInt(body, "@o", null, output: true);
        await AssertPlaces(0, 4);
        body = [0xFF, 0xFF, 12, 0, 0, 0];
        AddInt(body, "", 1, output: false);
        AddInt(body, "@a", 7, output: false);
        AddInt(body, "@o", null, output: true);
        await AssertPlaces(2);

        async Task AssertPlaces(params int[] places)
        {
            var response = await client.RpcAsync([.. body], TestContext.CancellationToken);
            var name = Encoding.Unicode.GetBytes("@o");
            var found = new List<int>();
            for (var at = 0; at + 8 < response.Length; at++)
            {
                if (response[at] == 0xAC && (response[at + 3] == 0 || (response[at + 3] == 2 && response.AsSpan(at + 4, 4).SequenceEqual(name))))
                {
                    found.Add(BitConverter.ToUInt16(response, at + 1));
                    at += 3;
                }
            }
            Assert.AreSequenceEqual(places, found);
        }
    }

    [TestMethod]
    [DataRow(0, "DONEINPROC C1 MORE|ERROR 0 / RET -6 / VALUE @o 3 / VALUE @io 4 / DONEPROC E0 FINAL 0")]
    [DataRow(1, "DONEPROC E0 ERROR 0")]
    [DataRow(2, "DONEINPROC E0 MORE|ERROR 0 / RET 0 / VALUE @o 3 / VALUE @io 4 / DONEPROC E0 FINAL 0")]
    [DataRow(3, "DONEPROC E0 ERROR 0")]
    [DataRow(4, "DONEPROC E0 ERROR 0")]
    [DataRow(5, "DONEPROC E0 ERROR 0")]
    [DataRow(7, "DONEINPROC E0 MORE|ERROR 0 / RET 0 / VALUE @o 3 / VALUE @io 4 / DONEPROC E0 FINAL 0")]
    [DataRow(9, "DONEINPROC F6 MORE|ERROR 0 / RET -6 / VALUE @o 3 / VALUE @io 4 / DONEPROC E0 FINAL 0")]
    public async Task Call(int how, string tokens)
    {
        var body = new List<byte> { 1, 0, (byte)'q', 0, 0, 0 };
        AddInt(body, "@o", null, output: true);
        AddInt(body, "@io", 98, output: true);
        AddInt(body, "@how", how, output: false);
        await this.AssertEnds(body, tokens);
    }

    /// <summary>A call that prepares its text and runs it, then one by the handle it returned.</summary>
    [TestMethod]
    [DataRow("select 1/0", "DONEINPROC C1 MORE|ERROR 0 / RET 8134 / VALUE  1 / DONEPROC E0 FINAL 0", "DONEINPROC C1 MORE|ERROR 0 / RET -6 / DONEPROC E0 FINAL 0")]
    [DataRow("throw 50000, 'x', 1", "DONEPROC E0 ERROR 0", "DONEPROC E0 ERROR 0")]
    [DataRow("selec 1 (", "RET 8180 / VALUE  NULL / DONEPROC E0 ERROR 0", null)]
    [DataRow("select * from nosuch", "RET 8180 / VALUE  NULL / DONEPROC E0 ERROR 0", null)]
    public async Task Prepared(string text, string prepares, string? executes)
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        await using var client = await RawTdsClient.ConnectAsync(listener, "simulated", TestContext.CancellationToken);
        var body = new List<byte> { 0xFF, 0xFF, 13, 0, 0, 0 };
        AddInt(body, "", null, output: true);
        AddText(body, "");
        AddText(body, text);
        Assert.AreEqual(prepares, await this.Ending(client, body));
        if (executes is null)
            return;
        body = [0xFF, 0xFF, 12, 0, 0, 0];
        AddInt(body, "", 1, output: false);
        Assert.AreEqual(executes, await this.Ending(client, body));
    }

    // The tokens after the last error's, but for what a condition closes with.
    private async Task AssertEnds(List<byte> body, string tokens, string? ahead = null)
    {
        var simulation = new Simulation();
        using (var connection = simulation.CreateDbConnection())
        {
            connection.Open();
            using var create = connection.CreateCommand();
            create.CommandText = Procedure;
            _ = create.ExecuteNonQuery();
        }
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var client = await RawTdsClient.ConnectAsync(listener, "simulated", TestContext.CancellationToken);
        if (ahead is not null)
            _ = await client.BatchAsync(ahead, TestContext.CancellationToken);
        Assert.AreEqual(tokens, await this.Ending(client, body));
    }

    private async Task<string> Ending(RawTdsClient client, List<byte> body)
    {
        var sent = TdsSessionFixture.Describe(await client.RpcAsync([.. body], TestContext.CancellationToken));
        return string.Join(" / ", sent.Skip(sent.FindLastIndex(static token => token.StartsWith("ERR", StringComparison.Ordinal)) + 1)
            .Where(static token => !token.StartsWith("ENV", StringComparison.Ordinal) && token != "DONEINPROC C0 MORE 0"));
    }

    private static void AddText(List<byte> body, string text)
    {
        var bytes = Encoding.Unicode.GetBytes(text);
        body.AddRange([0, 0, 0xE7, 0x40, 0x1F, 9, 4, 0xD0, 0, 0x34, (byte)bytes.Length, (byte)(bytes.Length >> 8), .. bytes]);
    }

    private static void AddInt(List<byte> body, string name, int? value, bool output) =>
        body.AddRange([(byte)name.Length, .. Encoding.Unicode.GetBytes(name), (byte)(output ? 1 : 0), 0x26, 4, .. value is { } given ? (byte[])[4, .. BitConverter.GetBytes(given)] : [0]]);
}
