using System.Buffers.Binary;
using System.Text;
using SqlServerSimulator.Network;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The tokens a server cursor's failing open and fetch answer with, captured
/// 2027-01-01 from SQL Server 2025: R2DBC's driver waits for the DONE that says
/// an error ended the rows, and hung without it.
/// </summary>
[TestClass]
public sealed class CursorFetchFailureRawTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Table = "create table #t (id int primary key, v int); insert #t values (1, 2), (2, 1), (3, 0), (4, 5)";

    [TestMethod]
    [DataRow("select id, 10 / v y from #t", "off", 1, "open: COLMETADATA DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ROW ROW DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ERROR(8134) DONEINPROC(0003) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ERROR(8134) DONEINPROC(0003) RETURNSTATUS(0) DONEPROC(0000)")]
    [DataRow("select id, 10 / v y from #t order by v desc", "off", 1, "open: COLMETADATA DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ROW ROW DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ROW ERROR(8134) DONEINPROC(0003) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ROW ERROR(8134) DONEINPROC(0003) RETURNSTATUS(0) DONEPROC(0000)")]
    [DataRow("select id, 10 / v y from #t", "on", 1, "open: COLMETADATA DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ROW ROW DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ERROR(8134) DONEPROC(0002); fetch: COLMETADATA ERROR(8134) DONEPROC(0002)")]
    [DataRow("select sqrt(v - 1) y from #t", "off", 16, "open: COLMETADATA DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ROW ROW DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ERROR(3623) DONEPROC(0002); fetch: COLMETADATA ERROR(3623) DONEPROC(0002)")]
    [DataRow("select sqrt(-100) y", "off", 16, "open: COLMETADATA DONEINPROC(0011) RETURNSTATUS(0) DONEPROC(0000); fetch: COLMETADATA ERROR(3623) DONEPROC(0002); fetch: COLMETADATA ERROR(3623) DONEPROC(0002); fetch: COLMETADATA ERROR(3623) DONEPROC(0002)")]
    [DataRow("select id, 10 / v y from #t", "off", 8, "open: COLMETADATA ERROR(8134) DONEINPROC(0003) ERROR(16945) RETURNSTATUS(8134) DONEPROC(0002)")]
    [DataRow("select id, 10 / v y from #t", "on", 8, "open: COLMETADATA ERROR(8134) DONEPROC(0002)")]
    [DataRow("select sqrt(v - 1) y from #t", "off", 8, "open: COLMETADATA ERROR(3623) DONEPROC(0002)")]
    [DataRow("select nosuch y from #t", "off", 1, "open: ERROR(207) ERROR(16945) RETURNSTATUS(207) DONEPROC(0002)")]
    [DataRow("select nosuch y from #t", "on", 1, "open: ERROR(207) DONEPROC(0002)")]
    public async Task Tokens(string statement, string xactAbort, int scrollopt, string expected)
    {
        var token = TestContext.CancellationToken;
        await using var listener = await new Simulation().ListenLocalAsync(0, token);
        var (client, _, _) = await RawTdsClient.ConnectWithoutTlsAsync(listener, "master", Tds.EncryptNotSupported, token);
        await using (client)
        {
            _ = await client.BatchAsync($"set xact_abort {xactAbort}; {Table}", token);
            var open = Read(await client.RpcAsync(Rpc(Tds.ProcIdCursorOpen, Int(0, output: true), Text(statement), Int(scrollopt), Int(1)), token));
            var said = $"open: {open.Tokens}";
            for (var fetch = 0; open.Handle != 0 && fetch < 3; fetch++)
                said += $"; fetch: {Read(await client.RpcAsync(Rpc(Tds.ProcIdCursorFetch, Int(open.Handle), Int(2), Int(0), Int(2)), token)).Tokens}";
            AreEqual(expected, said);
        }
    }

    private static byte[] Rpc(ushort procedure, params byte[][] parameters) => [0xFF, 0xFF, (byte)procedure, 0, 0, 0, .. parameters.SelectMany(static parameter => parameter)];

    private static byte[] Int(int value, bool output = false)
    {
        var parameter = new byte[] { 0, output ? (byte)1 : (byte)0, 0x26, 4, 4, 0, 0, 0, 0 };
        BinaryPrimitives.WriteInt32LittleEndian(parameter.AsSpan(5), value);
        return parameter;
    }

    private static byte[] Text(string value) => [0, 0, 0xE7, 0x40, 0x1F, 0x09, 0x04, 0xD0, 0x00, 0x34, (byte)(value.Length * 2), (byte)((value.Length * 2) >> 8), .. Encoding.Unicode.GetBytes(value)];

    /// <summary>The names of an answer's tokens, output parameters left out, and the cursor's handle where it opened.</summary>
    private static (string Tokens, int Handle) Read(byte[] answer)
    {
        var (tokens, handle) = (new List<string>(), 0);
        for (var at = 0; at < answer.Length;)
        {
            var body = answer.AsSpan(at + 1);
            switch (answer[at])
            {
                case Tds.TokenColMetadata:
                    // The COLINFO comes last of what describes the rows.
                    tokens.Add("COLMETADATA");
                    var colInfo = answer.AsSpan(at).IndexOf([Tds.TokenColInfo, (byte)(3 * BinaryPrimitives.ReadUInt16LittleEndian(body)), (byte)0]) + at;
                    at = colInfo + 3 + BinaryPrimitives.ReadUInt16LittleEndian(answer.AsSpan(colInfo + 1));
                    break;
                case Tds.TokenOrder:
                    at += 3 + BinaryPrimitives.ReadUInt16LittleEndian(body);
                    break;
                case Tds.TokenRow:
                    // Small numbers, whose bytes are none of these tokens.
                    tokens.Add("ROW");
                    at += 1 + body.IndexOfAny(Tds.TokenRow, Tds.TokenError, Tds.TokenDoneInProc);
                    break;
                case Tds.TokenError:
                    tokens.Add($"ERROR({BinaryPrimitives.ReadInt32LittleEndian(body[2..])})");
                    at += 3 + BinaryPrimitives.ReadUInt16LittleEndian(body);
                    break;
                case Tds.TokenReturnStatus:
                    tokens.Add($"RETURNSTATUS({BinaryPrimitives.ReadInt32LittleEndian(body)})");
                    at += 5;
                    break;
                case Tds.TokenReturnValue:
                    handle = BinaryPrimitives.ReadInt32LittleEndian(answer.AsSpan(at + 4 + (2 * body[2]) + 10));
                    at += 4 + (2 * body[2]) + 14;
                    break;
                case Tds.TokenDoneInProc or Tds.TokenDoneProc:
                    tokens.Add($"{(answer[at] == Tds.TokenDoneProc ? "DONEPROC" : "DONEINPROC")}({BinaryPrimitives.ReadUInt16LittleEndian(body):X4})");
                    at += 13;
                    break;
                default:
                    Fail($"token {answer[at]:X2} at {at} of {Convert.ToHexString(answer)}");
                    break;
            }
        }
        return (string.Join(' ', tokens), handle);
    }
}
