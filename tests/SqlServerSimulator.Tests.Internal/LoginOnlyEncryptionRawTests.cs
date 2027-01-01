using System.Text;
using SqlServerSimulator.Network;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Which packets of a client that asks for no encryption are encrypted, byte
/// for byte, where SqlClient's own login never fills a packet.
/// </summary>
[TestClass]
public sealed class LoginOnlyEncryptionRawTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(0)]
    [DataRow(6000)]
    [DataRow(20000)]
    public async Task OnlyTheLoginsFirstPacketIsEncrypted(int loginPadding)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        var (client, encryption, response) = await RawTdsClient.ConnectInTheClearAsync(listener, "master", loginPadding, TestContext.CancellationToken);
        await using (client)
        {
            AreEqual(Tds.EncryptOff, encryption);
            Contains(Tds.TokenLoginAck, response);
            var answer = await client.BatchAsync("select encrypt_option from sys.dm_exec_connections where session_id = @@spid", TestContext.CancellationToken);
            Contains("FALSE", Encoding.Unicode.GetString(answer) + Encoding.Unicode.GetString(answer.AsSpan(1)));
        }
    }

    /// <summary>A client that can't encrypt, as tedious under <c>encrypt: false</c> says, or that says nothing is served in the clear (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow(Tds.EncryptNotSupported)]
    [DataRow(null)]
    public async Task AClientWithoutTls_IsServedInTheClear(byte? encryption)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        var (client, answered, response) = await RawTdsClient.ConnectWithoutTlsAsync(listener, "master", encryption, TestContext.CancellationToken);
        await using (client)
        {
            AreEqual(encryption, answered);
            Contains(Tds.TokenLoginAck, response);
            var answer = await client.BatchAsync("select encrypt_option from sys.dm_exec_connections where session_id = @@spid", TestContext.CancellationToken);
            Contains("FALSE", Encoding.Unicode.GetString(answer) + Encoding.Unicode.GetString(answer.AsSpan(1)));
        }
    }

    /// <summary>A login that doesn't insist on its database goes on in its default one, after Msg 4063 (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task AMissingDatabase_IsSurvivedWhereTheClientSaysSo(bool optional)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        var (client, _, response) = await RawTdsClient.ConnectWithoutTlsAsync(listener, "nosuch", Tds.EncryptNotSupported, TestContext.CancellationToken, optional);
        await using (client)
        {
            var text = Encoding.Unicode.GetString(response) + Encoding.Unicode.GetString(response.AsSpan(1));
            Contains(optional ? "Using the user default database \"simulated\" instead." : "requested by the login. The login failed.", text);
            AreEqual(optional, response.AsSpan().Contains(Tds.TokenLoginAck) && !text.Contains("Login failed for user", StringComparison.Ordinal));
            if (optional)
                Contains(Tds.TokenRow, await client.BatchAsync("select db_name()", TestContext.CancellationToken));
        }
    }

    /// <summary>A connection refused between the login's first packet and its last is closed, its socket with it.</summary>
    [TestMethod]
    public async Task ALoginThatIsNone_ClosesTheConnection()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        var (client, _) = await RawTdsClient.HandshakeInTheClearAsync(listener, TestContext.CancellationToken);
        await using (client)
        {
            var answer = client.SendAsync(Tds.PacketSqlBatch, new byte[20], TestContext.CancellationToken);
            IsEmpty(await answer.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken));
        }
    }

    /// <summary>A batch without a statement, or without a character, answers a plain DONE (captured 2027-01-01 from SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("-- nothing")]
    [DataRow(";")]
    public async Task ABatchOfNothing_Succeeds(string batch)
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        var (client, _, _) = await RawTdsClient.ConnectWithoutTlsAsync(listener, "master", Tds.EncryptNotSupported, TestContext.CancellationToken);
        await using (client)
            AreEqual("FD0000FD000000000000000000", Convert.ToHexString(await client.BatchAsync(batch, TestContext.CancellationToken)));
    }
}
