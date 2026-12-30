using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlClient.Server;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The parts of a table-valued parameter's wire form only some clients send: no
/// type name, no table at all, columns left to the server's default, and how
/// the rows are sorted. Answers probed 2026-12-27 against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class TvpSourceTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Types = """
        create type ints as table (n int not null primary key);
        create type numbered as table (id int identity(5, 5) primary key, v int null);
        create type mixed as table (a int not null default 7, b varchar(9) default 'dflt', c as a * 2)
        """;

    private async Task<object?> Call(string text, object? value, string? typeName)
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, Types);
        Wire.ExecInProc(simulation, "create proc total @t ints readonly, @x int = 3 as select concat(@x, ':', (select sum(n) from @t))");
        Wire.ExecInProc(simulation, "create proc number @t numbered readonly as select string_agg(concat(id, ':', v), ' ') from @t");
        Wire.ExecInProc(simulation, "create proc mix @t mixed readonly as select string_agg(concat(a, isnull(b, 'null'), c), ' ') from @t");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        object? answer;
        await using (var command = new SqlCommand(text, connection) { CommandType = text.Contains(' ') ? CommandType.Text : CommandType.StoredProcedure })
        {
            var parameter = new SqlParameter("@t", SqlDbType.Structured) { Value = value };
            if (typeName is not null)
                parameter.TypeName = typeName;
            _ = command.Parameters.Add(parameter);
            answer = await command.ExecuteScalarAsync(TestContext.CancellationToken);
        }
        // The connection is as it was, and nothing holds the type.
        Wire.ExecInProc(simulation, "drop proc total; set lock_timeout 0; drop type ints");
        await using var after = new SqlCommand("select 1", connection);
        AreEqual(1, await after.ExecuteScalarAsync(TestContext.CancellationToken));
        return answer;
    }

    private static IEnumerable<SqlDataRecord> Records(SqlMetaData[] columns, params object?[][] rows)
    {
        foreach (var row in rows)
        {
            var record = new SqlDataRecord(columns);
            for (var i = 0; i < row.Length; i++)
            {
                if (row[i] is { } value)
                    record.SetValue(i, value);
            }
            yield return record;
        }
    }

    private static SqlMetaData Int(string name, bool useServerDefault = false, bool isUnique = false, SortOrder order = SortOrder.Unspecified, int ordinal = -1) =>
        new(name, SqlDbType.Int, useServerDefault, isUnique, order, ordinal);

    [TestMethod]
    public async Task NoTypeName_IsTheProcedures()
    {
        AreEqual("3:3", await this.Call("total", Records([Int("n")], [1], [2]), null));
        var table = new DataTable { Columns = { { "n", typeof(int) } }, Rows = { { 4 }, { 5 } } };
        AreEqual("3:9", await this.Call("total", table, null));
        table.Rows.Clear();
        AreEqual("3:", await this.Call("total", table, null));
    }

    [TestMethod]
    [DataRow("total", null, "3:")]
    [DataRow("total", "ints", "3:")]
    [DataRow("select concat(count(*), '') from @t", "ints", "0")]
    public async Task NoTable_HasNoRows(string text, string? typeName, string expected)
        => AreEqual(expected, await this.Call(text, null, typeName));

    [TestMethod]
    public async Task ServerDefaults_AreSuppliedForEachRow()
    {
        AreEqual("5:10 10:20", await this.Call("number", Records([Int("id", useServerDefault: true), Int("v")], [null, 10], [null, 20]), null));
        var b = new SqlMetaData("b", SqlDbType.VarChar, 9);
        AreEqual("7x14 7null14", await this.Call("mix", Records([Int("a", useServerDefault: true), b, Int("c", useServerDefault: true)], [null, "x", null], [null, null, null]), null));
        // A value set all the same is never sent.
        AreEqual("7x14", await this.Call("mix", Records([Int("a", useServerDefault: true), b, Int("c", useServerDefault: true)], [99, "x", null]), null));
    }

    [TestMethod]
    public async Task SortOrderAndUniqueness_AreTakenOnTrust()
    {
        AreEqual("3:3", await this.Call("total", Records([Int("n", isUnique: true, order: SortOrder.Ascending, ordinal: 0)], [1], [2]), null));
        AreEqual("3:3", await this.Call("total", Records([Int("n", isUnique: true, order: SortOrder.Ascending, ordinal: 0)], [2], [1]), null));
    }

    [TestMethod]
    public async Task IdentityColumn_TakesNoValue()
    {
        var error = await Assert.ThrowsExactlyAsync<SqlException>(() => this.Call("number", Records([Int("id"), Int("v")], [null, 1]), null));
        CollectionAssert.AreEqual(new[] { 1077, 8061 }, error.Errors.Cast<SqlError>().Select(static each => each.Number).ToArray());
        AreEqual(0, error.Errors[0].LineNumber);
        AreEqual(1, error.Errors[1].LineNumber);
    }

    /// <summary>In process too, where the record's own metadata says which columns the server supplies.</summary>
    [TestMethod]
    public void InProcess_ServerDefaultsAreTheRecords()
    {
        var b = new SqlMetaData("b", SqlDbType.VarChar, 9, useServerDefault: true, isUniqueKey: false, SortOrder.Unspecified, -1);
        AreEqual("1dflt 2dflt", InProcess("select string_agg(concat(a, isnull(b, 'null')), ' ') from @t", "mixed", Records([Int("a"), b, Int("c", useServerDefault: true)], [1, null, null], [2, null, null])));
        AreEqual("7null", InProcess("select string_agg(concat(a, isnull(b, 'null')), ' ') from @t", "mixed", Records([Int("a", useServerDefault: true), new("b", SqlDbType.VarChar, 9), Int("c", useServerDefault: true)], [[null, null, null]])));
        AreEqual("5:1 10:2", InProcess("select string_agg(concat(id, ':', v), ' ') from @t", "numbered", Records([Int("id", useServerDefault: true), Int("v")], [null, 1], [null, 2])));
        AreEqual(1077, Assert.ThrowsExactly<SimulatedSqlException>(() => InProcess("select 1 from @t", "numbered", Records([Int("id"), Int("v")], [1, 1]))).Number);
    }

    /// <summary>A record's time keeps the digits its metadata gives it, cut rather than rounded (probed 2026-12-30).</summary>
    [TestMethod]
    [DataRow((byte)0, "03:04:05.0000000 2020-01-02 03:04:05.0000000 2020-01-02 03:04:05.0000000 +01:00")]
    [DataRow((byte)2, "03:04:05.5600000 2020-01-02 03:04:05.5600000 2020-01-02 03:04:05.5600000 +01:00")]
    public async Task ARecordsTimes_AreCutToItsScale(byte scale, string expected)
    {
        const string Read = "select concat(t, ' ', d, ' ', o) from @t";
        const string Type = "create type times as table (t time(7), d datetime2(7), o datetimeoffset(7))";
        var at = new DateTime(2020, 1, 2, 3, 4, 5).AddTicks(5678999);
        var records = Records([new("t", SqlDbType.Time, 0, scale), new("d", SqlDbType.DateTime2, 0, scale), new("o", SqlDbType.DateTimeOffset, 0, scale)], [at.TimeOfDay, at, new DateTimeOffset(at, TimeSpan.FromHours(1))]);

        var simulation = new Simulation();
        Wire.ExecInProc(simulation, Type);
        using (var connection = simulation.CreateDbConnection())
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = Read;
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.TypeName, parameter.Value) = ("@t", "times", records);
            _ = command.Parameters.Add(parameter);
            AreEqual(expected, command.ExecuteScalar());
        }

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var remote = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var sent = new SqlCommand(Read, remote);
        _ = sent.Parameters.Add(new SqlParameter("@t", SqlDbType.Structured) { TypeName = "times", Value = records });
        AreEqual(expected, await sent.ExecuteScalarAsync(TestContext.CancellationToken));
    }

    private static object? InProcess(string text, string typeName, IEnumerable<SqlDataRecord> records)
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, Types);
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // A test's own text.
        command.CommandText = text;
#pragma warning restore CA2100
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Value, parameter.TypeName) = ("@t", records, typeName);
        _ = command.Parameters.Add(parameter);
        return command.ExecuteScalar();
    }
}
