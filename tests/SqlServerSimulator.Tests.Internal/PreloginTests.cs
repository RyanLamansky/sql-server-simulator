using SqlServerSimulator.Network;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a PRELOGIN is answered, each row as SQL Server answers it (probed
/// 2027-01-01 against SQL Server 2025): the options sent and no other, in the
/// order of their tokens, or the connection closed. Options are written
/// <c>token=value in hex</c>.
/// </summary>
[TestClass]
public sealed class PreloginTests
{
    private const string Version = "0=000002030000";

    [TestMethod]
    [DataRow("", "0=110013D30000")]
    [DataRow("1=02 3=00001000 4=00 6=01", "0=110013D30000 1=02 3= 4=00 6=00")]
    [DataRow("6=01 3=00001000 4=01 1=02", "0=110013D30000 1=02 3= 4=01 6=00")]
    [DataRow("1=02 2=00", "0=110013D30000 1=02 2=00")]
    [DataRow("1=02 2=4D5353514C53657276657200", "0=110013D30000 1=02 2=00")]
    [DataRow("1=02 2=6D7373716C7365727665720000", "0=110013D30000 1=02 2=00")]
    [DataRow("1=02 2=6E6F706500", "0=110013D30000 1=02 2=01")]
    [DataRow("1=02 200=0102 8=", "0=110013D30000 1=02")]
    [DataRow("2=", null)]
    [DataRow("2=6E6F7065", null)]
    [DataRow("2=610062", null)]
    [DataRow("1=02 1=00", null)]
    [DataRow("1=", null)]
    [DataRow("1=0200", null)]
    [DataRow("3=", null)]
    [DataRow("3=0000", null)]
    [DataRow("4=02", null)]
    [DataRow("4=", null)]
    [DataRow("5=0000", null)]
    [DataRow("6=00", null)]
    [DataRow("7=00", null)]
    public void OptionsAreAnsweredInKind(string asked, string? expected)
        => AreEqual(expected, Written(Prelogin.Parse(Message($"{Version} {asked}"))?.Respond(Tds.EncryptNotSupported)));

    [TestMethod]
    [DataRow("")]
    [DataRow("1=02")]
    [DataRow("1=02 0=000002030000")]
    [DataRow("0=0000020300 1=02")]
    [DataRow("9=01 0=000002030000")]
    public void TheVersionOpensIt(string asked) => IsNull(Prelogin.Parse(Message(asked)));

    [TestMethod]
    public void ADescriptorPastTheMessage_ClosesTheConnection()
    {
        IsNull(Prelogin.Parse([]));
        IsNull(Prelogin.Parse([0, 0, 6, 0, 6, 0xFF, 0, 0, 0]));
        IsNull(Prelogin.Parse([0, 0, 11, 0, 6, 1, 0, 17, 0, 1, 0, 0, 2, 3, 0, 0, 2]));
        IsNull(Prelogin.Parse([0, 0, 5]));
    }

    [TestMethod]
    public void ANonceAndTheTraceIds()
    {
        var prelogin = Prelogin.Parse(Message($"{Version} 5={new string('1', 32)}{new string('2', 32)}00000000 7={new string('0', 64)}"))!;
        AreEqual((new Guid("11111111-1111-1111-1111-111111111111"), new Guid("22222222-2222-2222-2222-222222222222")), prelogin.TraceIds);
        var answers = (Written(prelogin.Respond(0))!, Written(prelogin.Respond(0))!);
        StartsWith("0=110013D30000 5= 7=", answers.Item1);
        HasCount(84, answers.Item1);
        AreNotEqual(answers.Item1, answers.Item2);
    }

    private static byte[] Message(string options)
    {
        var all = options.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static option => option.Split('=')).Select(static option => (Token: byte.Parse(option[0], null), Value: Convert.FromHexString(option[1]))).ToList();
        var offset = (all.Count * 5) + 1;
        var message = new List<byte>();
        foreach (var (token, value) in all)
        {
            message.AddRange([token, (byte)(offset >> 8), (byte)offset, 0, (byte)value.Length]);
            offset += value.Length;
        }
        message.Add(Tds.PreloginTerminator);
        all.ForEach(option => message.AddRange(option.Value));
        return [.. message];
    }

    private static string? Written(byte[]? answer)
    {
        if (answer is null)
            return null;
        var options = new List<string>();
        for (var i = 0; answer[i] != Tds.PreloginTerminator; i += 5)
            options.Add($"{answer[i]}={Convert.ToHexString(answer, (answer[i + 1] << 8) | answer[i + 2], (answer[i + 3] << 8) | answer[i + 4])}");
        return string.Join(' ', options);
    }
}
