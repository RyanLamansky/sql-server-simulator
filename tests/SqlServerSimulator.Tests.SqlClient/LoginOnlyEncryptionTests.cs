using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>Encrypt=False</c> encrypts the first packet of the login and nothing
/// after it, as against a real server that doesn't force encryption, so that
/// what a proxy or a packet capture reads of such a client is there to read.
/// </summary>
[TestClass]
public sealed class LoginOnlyEncryptionTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// Everything a client and the listener say to each other through it, as it
    /// passes: whole, or in the pieces a network might hand
    /// it on.
    /// </summary>
    private sealed class Tap : IDisposable
    {
        private readonly TcpListener entrance = new(IPAddress.Loopback, 0);
        private readonly StringBuilder heard = new();
        private readonly Random? pieces;

        public Tap(int port, CancellationToken cancellationToken, bool pieces = false)
        {
            this.pieces = pieces ? new(1) : null;
            this.entrance.Start();
            _ = Task.Run(async () =>
            {
                while (true)
                {
                    var client = await this.entrance.AcceptTcpClientAsync(cancellationToken);
                    var server = new TcpClient();
                    await server.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
                    _ = this.PassAsync(client, server, cancellationToken);
                    _ = this.PassAsync(server, client, cancellationToken);
                }
            }, cancellationToken);
        }

        public int Port => ((IPEndPoint)this.entrance.LocalEndpoint).Port;

        public bool Heard(string text)
        {
            lock (this.heard)
                return this.heard.ToString().Contains(text, StringComparison.Ordinal);
        }

        private async Task PassAsync(TcpClient from, TcpClient to, CancellationToken cancellationToken)
        {
            var buffer = new byte[65536];
            try
            {
                while (await from.GetStream().ReadAsync(buffer, cancellationToken) is > 0 and var read)
                {
                    lock (this.heard)
                        _ = this.heard.Append(Encoding.Unicode.GetString(buffer, 0, read)).Append(Encoding.Unicode.GetString(buffer, 1, read - 1));
                    for (var sent = 0; sent < read;)
                    {
                        var piece = Math.Min(read - sent, this.PieceLength());
                        await to.GetStream().WriteAsync(buffer.AsMemory(sent, piece), cancellationToken);
                        sent += piece;
                        if (sent < read)
                            await Task.Yield();
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
            {
                // Either end closed.
            }
            finally
            {
                to.Dispose();
            }
        }

        private int PieceLength()
        {
            if (this.pieces is not { } random)
                return int.MaxValue;
            lock (random)
                return random.Next(1, 3000);
        }

        public void Dispose() => this.entrance.Dispose();
    }

    [TestMethod]
    [DataRow("Encrypt=False", true)]
    [DataRow("Encrypt=False;MultipleActiveResultSets=True", true)]
    [DataRow("Encrypt=True", false)]
    public async Task WhatACaptureReads(string encryption, bool inTheClear)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        using var tap = new Tap(listener.Port, TestContext.CancellationToken);
        await using (var connection = new SqlConnection($"Server=127.0.0.1,{tap.Port};User ID=sa;Password=hidden-password;TrustServerCertificate=True;Pooling=False;{encryption}"))
        {
            await connection.OpenAsync(TestContext.CancellationToken);
            await using var command = new SqlCommand("select concat(N'spoken-', N'answer') from generate_series(1, 2000); select encrypt_option from sys.dm_exec_connections where session_id = @@spid", connection);
            await using var reader = await command.ExecuteReaderAsync(TestContext.CancellationToken);
            var rows = 0;
            while (await reader.ReadAsync(TestContext.CancellationToken))
                rows++;
            AreEqual(2000, rows);
            IsTrue(await reader.NextResultAsync(TestContext.CancellationToken));
            IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
            AreEqual(inTheClear ? "FALSE" : "TRUE", reader.GetString(0));
        }

        AreEqual(inTheClear, tap.Heard("select concat(N'spoken-', N'answer')"));
        AreEqual(inTheClear, tap.Heard("spoken-answer"));
        IsFalse(tap.Heard("hidden-password"));
    }

    /// <summary>
    /// SqlClient reads a long value right only where each of its chunks ends
    /// with a packet, once nothing hands it the packets whole.
    /// </summary>
    [TestMethod]
    [DataRow("nvarchar(max)", "N'aé漢'", "")]
    [DataRow("nvarchar(max)", "N'aé漢'", ";MultipleActiveResultSets=True")]
    [DataRow("nvarchar(max)", "N'aé漢'", ";Packet Size=512")]
    [DataRow("varchar(max)", "'abc'", "")]
    public async Task LongValues_ArriveWholeInPieces(string type, string text, string extra)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        using var tap = new Tap(listener.Port, TestContext.CancellationToken, pieces: true);
        await using var connection = new SqlConnection($"Server=127.0.0.1,{tap.Port};User ID=sa;Password=p;Encrypt=False;Pooling=False{extra}");
        await connection.OpenAsync(TestContext.CancellationToken);
        await using var command = new SqlCommand($"select value, replicate(convert({type}, {text}), value * 701) from generate_series(1, 30)", connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.CancellationToken);
        var unit = text.TrimStart('N').Trim('\'');
        for (var row = 1; row <= 30; row++)
        {
            IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
            AreEqual(string.Concat(Enumerable.Repeat(unit, row * 701)), reader.GetString(1));
        }
    }

    /// <summary>A client that hangs up mid-session or is refused leaves the listener serving the next.</summary>
    [TestMethod]
    public async Task ARefusedLogin_IsStillRefused()
    {
        var simulation = new Simulation();
        using (var admin = simulation.CreateDbConnection())
        {
            admin.Open();
            using var create = admin.CreateCommand();
            create.CommandText = "create login l with password = 'right-Passw0rd'";
            _ = create.ExecuteNonQuery();
        }

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        string Of(string password) => $"Server=127.0.0.1,{listener.Port};User ID=l;Password={password};Encrypt=False;Pooling=False;Initial Catalog=master";
        await using (var refused = new SqlConnection(Of("wrong")))
            AreEqual(18456, (await ThrowsAsync<SqlException>(() => refused.OpenAsync(TestContext.CancellationToken))).Number);
        await using var let = new SqlConnection(Of("right-Passw0rd"));
        await let.OpenAsync(TestContext.CancellationToken);
        AreEqual("l", await new SqlCommand("select suser_sname()", let).ExecuteScalarAsync(TestContext.CancellationToken));
    }
}
