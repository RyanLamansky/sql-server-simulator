using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Wire coverage for varchar data under a non-CP1252 column collation: what
/// survives depends on which parameter type the client sends, and the endpoint
/// reproduces real SQL Server's split exactly.
/// </summary>
[TestClass]
public sealed class CollationCodePageWireTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string CreateTable =
        "create table t (tag varchar(10), tr varchar(40) collate Turkish_CI_AS, ja varchar(40) collate Japanese_XJIS_140_CI_AS)";

    private const string Turkish = "Ğğİış";

    private const string Japanese = "こんにちは";

    /// <summary>
    /// A Unicode parameter reaches the server intact, so the column stores its
    /// own code page's bytes — five CP1254 bytes for the Turkish column, ten
    /// CP932 bytes for the Japanese one.
    /// </summary>
    [TestMethod]
    public async Task UnicodeParameter_NonCp1252Column_RoundTripsThroughItsCodePage()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        await using (var create = new SqlCommand(CreateTable, connection))
            _ = await create.ExecuteNonQueryAsync(TestContext.CancellationToken);

        await using (var insert = new SqlCommand("insert t values ('u', @a, @b)", connection))
        {
            _ = insert.Parameters.AddWithValue("@a", Turkish);
            _ = insert.Parameters.AddWithValue("@b", Japanese);
            _ = await insert.ExecuteNonQueryAsync(TestContext.CancellationToken);
        }

        await using var read = new SqlCommand("select tr, ja, datalength(tr), datalength(ja) from t", connection);
        await using var reader = await read.ExecuteReaderAsync(TestContext.CancellationToken);
        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual(Turkish, reader.GetString(0));
        AreEqual(Japanese, reader.GetString(1));
        AreEqual(5, reader.GetInt32(2));
        AreEqual(10, reader.GetInt32(3));
    }

    /// <summary>
    /// An <c>AnsiString</c> parameter is encoded by the client in the
    /// <em>server</em> collation's code page before it reaches the wire, so
    /// text outside that code page is already lost on arrival regardless of
    /// the destination column's collation. Probe-confirmed byte-identical on
    /// SQL Server 2025 with a CP1252 server collation: the Turkish letters
    /// best-fit-fold to <c>GgIis</c> and the kana become <c>?????</c>.
    /// </summary>
    [TestMethod]
    public async Task AnsiStringParameter_EncodesInServerCollation_BeforeReachingTheColumn()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        await using (var create = new SqlCommand(CreateTable, connection))
            _ = await create.ExecuteNonQueryAsync(TestContext.CancellationToken);

        await using (var insert = new SqlCommand("insert t values ('a', @a, @b)", connection))
        {
            insert.Parameters.Add("@a", System.Data.SqlDbType.VarChar, 40).Value = Turkish;
            insert.Parameters.Add("@b", System.Data.SqlDbType.VarChar, 40).Value = Japanese;
            _ = await insert.ExecuteNonQueryAsync(TestContext.CancellationToken);
        }

        await using var read = new SqlCommand("select tr, ja, datalength(tr), datalength(ja) from t", connection);
        await using var reader = await read.ExecuteReaderAsync(TestContext.CancellationToken);
        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual("GgIis", reader.GetString(0));
        AreEqual("?????", reader.GetString(1));
        AreEqual(5, reader.GetInt32(2));
        AreEqual(5, reader.GetInt32(3));
    }

    /// <summary>A <c>text</c> column goes out under its own collation, which a client decodes it by, and takes a parameter's and a bulk load's text in it.</summary>
    [TestMethod]
    [DataRow("Cyrillic_General_CI_AS", "привет")]
    [DataRow("Polish_CI_AS", "zażółć")]
    public async Task TextColumn_TravelsInItsOwnCodePage(string collation, string text)
    {
        var token = TestContext.CancellationToken;
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, $"create table t (id int, t text collate {collation}, n ntext collate {collation}); insert t values (1, N'{text}', N'{text}')");
        await using var listener = await simulation.ListenLocalAsync(0, token);
        await using var connection = await Wire.OpenAsync(listener, token);
        await using (var insert = new SqlCommand("insert t values (2, @t, @n)", connection))
        {
            insert.Parameters.Add("@t", System.Data.SqlDbType.NText).Value = text;
            insert.Parameters.Add("@n", System.Data.SqlDbType.NText).Value = text;
            _ = await insert.ExecuteNonQueryAsync(token);
        }
        using (var data = new System.Data.DataTable { Columns = { { "id", typeof(int) }, { "t", typeof(string) }, { "n", typeof(string) } } })
        {
            _ = data.Rows.Add(3, text, text);
            using var bulk = new SqlBulkCopy(connection) { DestinationTableName = "t" };
            await bulk.WriteToServerAsync(data, token);
        }

        await using var select = new SqlCommand("select t, n, (select top 1 t from t where id = o.id) from t o order by id", connection);
        await using var reader = await select.ExecuteReaderAsync(token);
        for (var row = 1; row <= 3; row++)
        {
            IsTrue(await reader.ReadAsync(token));
            AreEqual($"{text} {text} {text}", $"{reader.GetString(0)} {reader.GetString(1)} {reader.GetString(2)}", $"row {row}");
        }
    }

    /// <summary>
    /// In a database of another code page a client encodes its
    /// <c>varchar</c> values in that, told of it as it logs in or by a
    /// <c>USE</c>, and they arrive whole: as a parameter, a table-valued
    /// one's and a bulk load's column, and back as an output (probed
    /// 2026-12-27 against SQL Server 2025, eleven collations).
    /// </summary>
    [TestMethod]
    [DataRow("Cyrillic_General_CI_AS", "привет", "0xEFF0E8E2E5F2")]
    [DataRow("SQL_Latin1_General_CP1251_CI_AS", "привет", "0xEFF0E8E2E5F2")]
    [DataRow("Polish_CI_AS", "zażółć", "0x7A61BFF3B3E6")]
    [DataRow("Japanese_CI_AS", "日本語", "0x93FA967B8CEA")]
    [DataRow("Latin1_General_100_CI_AS_SC_UTF8", "é日€", "0xC3A9E697A5E282AC")]
    public async Task VarcharValues_TravelInTheDatabasesCodePage(string collation, string text, string bytes)
    {
        var token = TestContext.CancellationToken;
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, token);
        await using (var first = await Wire.OpenAsync(listener, token))
        {
            foreach (var batch in new[]
            {
                $"create database d collate {collation}",
                "use d",
                "create table t (v varchar(30))",
                "create type ty as table (v varchar(30))",
                "create procedure p @v varchar(30), @t ty readonly, @o varchar(30) output as begin set @o = @v; select concat(convert(varchar(60), convert(varbinary(60), @v), 1), ' ', convert(varchar(60), convert(varbinary(60), (select v from @t)), 1)) end",
            })
            {
                await using var create = new SqlCommand(batch, first);
                _ = await create.ExecuteNonQueryAsync(token);
            }
            await CheckAsync(first);
        }
        await using var second = new SqlConnection(Wire.ConnectionString(listener) + ";Database=d");
        await second.OpenAsync(token);
        await CheckAsync(second);

        async Task CheckAsync(SqlConnection connection)
        {
            using var rows = new System.Data.DataTable();
            _ = rows.Columns.Add("v");
            _ = rows.Rows.Add(text);
            await using (var call = new SqlCommand("p", connection) { CommandType = System.Data.CommandType.StoredProcedure })
            {
                call.Parameters.Add("@v", System.Data.SqlDbType.VarChar, 30).Value = text;
                _ = call.Parameters.Add(new SqlParameter("@t", System.Data.SqlDbType.Structured) { TypeName = "ty", Value = rows });
                var output = call.Parameters.Add("@o", System.Data.SqlDbType.VarChar, 30);
                output.Direction = System.Data.ParameterDirection.Output;
                AreEqual($"{bytes} {bytes}", await call.ExecuteScalarAsync(token));
                AreEqual(text, output.Value);
            }
            using (var load = new SqlBulkCopy(connection) { DestinationTableName = "t" })
                await load.WriteToServerAsync(rows, token);
            await using var read = new SqlCommand("select concat(convert(varchar(60), convert(varbinary(60), max(v)), 1), ' ', count(*)) from t where v = @v; delete t", connection);
            read.Parameters.Add("@v", System.Data.SqlDbType.VarChar, 30).Value = text;
            AreEqual($"{bytes} 1", await read.ExecuteScalarAsync(token));
        }
    }
}
