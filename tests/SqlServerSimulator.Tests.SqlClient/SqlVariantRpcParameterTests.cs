using System.Data;
using System.Data.SqlTypes;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>sql_variant</c> RPC parameters (TDS type token 0x62): the value is a
/// 4-byte total length (0 = NULL) then the MS-TDS §2.2.5.5.3 body — a base-type
/// token, a property-byte count, the property bytes, then the inner value —
/// decoded into the matching inner <see cref="Storage.SqlValue"/> and wrapped so
/// <c>SQL_VARIANT_PROPERTY(@p,'BaseType')</c> reports the base type SqlClient
/// chose. Per-base-type layouts + the base-type SqlClient assigns each CLR value
/// probe-confirmed against SQL Server 2025 + SqlClient 7.0.2 (2026-07-19):
/// strings (both <c>string</c> and <c>SqlString</c>) promote to <c>nvarchar</c>.
/// </summary>
[TestClass]
public sealed class SqlVariantRpcParameterTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>
    /// SqlClient 8.0.0 sends a long string cut to its Size with the rest of it
    /// behind, or shorter than it announces: the request is refused, its
    /// transaction rolled back, and the connection goes on (probed 2026-12-30
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow(10, 8009)]
    [DataRow(4000, 4002)]
    public async Task VariantParameter_SentMalformed_LeavesTheConnectionOpen(int size, int number)
    {
        var token = TestContext.CancellationToken;
        await using var listener = await new Simulation().ListenLocalAsync(0, token);
        await using var connection = await Wire.OpenAsync(listener, token);
        await using (var transaction = connection.BeginTransaction())
        {
            await using var command = new SqlCommand("select @p", connection, transaction);
            command.Parameters.Add("@p", SqlDbType.Variant, size).Value = new string('x', 4001);
            var refused = await ThrowsAsync<SqlException>(() => command.ExecuteScalarAsync(token));
            AreEqual(number, refused.Number);
            AreEqual(1, refused.LineNumber);
        }
        await using var after = new SqlCommand("select concat(@@trancount, ' ', @@error)", connection);
        AreEqual($"0 {number}", await after.ExecuteScalarAsync(token));
    }

    [TestMethod]
    public async Task VariantParameter_PerBaseType_RoundTripsWithBaseType()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        await RoundTrip(connection, 42, "int", 42);
        await RoundTrip(connection, 42L, "bigint", 42L);
        await RoundTrip(connection, (short)42, "smallint", (short)42);
        await RoundTrip(connection, (byte)42, "tinyint", (byte)42);
        await RoundTrip(connection, true, "bit", true);
        await RoundTrip(connection, 123.45m, "numeric", 123.45m);
        await RoundTrip(connection, 3.14d, "float", 3.14d);
        await RoundTrip(connection, 3.5f, "real", 3.5f);
        await RoundTrip(connection, "hello", "nvarchar", "hello");
        await RoundTrip(connection, new SqlString("ansi"), "nvarchar", "ansi");
        await RoundTrip(connection, new DateTime(2020, 1, 2, 3, 4, 5, 123), "datetime", new DateTime(2020, 1, 2, 3, 4, 5, 123));
        await RoundTrip(connection, Guid.Parse("11111111-2222-3333-4444-555555555555"), "uniqueidentifier", Guid.Parse("11111111-2222-3333-4444-555555555555"));
        await RoundTrip(connection, new SqlMoney(12.34m), "money", 12.34m);
        await RoundTrip(
            connection,
            new DateTimeOffset(new DateTime(2024, 3, 15, 13, 45, 12), TimeSpan.FromMinutes(330)),
            "datetimeoffset",
            new DateTimeOffset(new DateTime(2024, 3, 15, 13, 45, 12), TimeSpan.FromMinutes(330)));
        await RoundTrip(connection, new byte[] { 1, 2, 3, 4 }, "varbinary", new byte[] { 1, 2, 3, 4 });
        await RoundTrip(connection, new TimeSpan(1, 2, 3), "time", new TimeSpan(1, 2, 3));
    }

    [TestMethod]
    public async Task VariantParameter_Null_ReadsAsNull()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var command = new SqlCommand("select @p, SQL_VARIANT_PROPERTY(@p, 'BaseType')", connection);
        _ = command.Parameters.Add(new SqlParameter("@p", SqlDbType.Variant) { Value = DBNull.Value });

        await using var reader = await command.ExecuteReaderAsync(TestContext.CancellationToken);
        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        IsTrue(await reader.IsDBNullAsync(0, TestContext.CancellationToken));
        IsTrue(await reader.IsDBNullAsync(1, TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task VariantParameter_DecimalPrecisionScale_SurfaceViaProperty()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var command = new SqlCommand(
            "select SQL_VARIANT_PROPERTY(@p, 'Precision'), SQL_VARIANT_PROPERTY(@p, 'Scale')", connection);
        _ = command.Parameters.Add(new SqlParameter("@p", SqlDbType.Variant) { Value = 123.45m });

        await using var reader = await command.ExecuteReaderAsync(TestContext.CancellationToken);
        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        // SqlClient sends a variant decimal as numeric(38, 2).
        AreEqual(38, Convert.ToInt32(reader.GetValue(0)));
        AreEqual(2, Convert.ToInt32(reader.GetValue(1)));
    }

    [TestMethod]
    public async Task VariantParameter_DirectProcedureCall_Binds()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.EchoVariantType @v sql_variant as select SQL_VARIANT_PROPERTY(@v, 'BaseType')");

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var command = new SqlCommand("dbo.EchoVariantType", connection) { CommandType = CommandType.StoredProcedure };
        _ = command.Parameters.Add(new SqlParameter("@v", SqlDbType.Variant) { Value = 99 });

        AreEqual("int", await command.ExecuteScalarAsync(TestContext.CancellationToken));
    }

    // Output-direction sql_variant / UDT parameters ship: RETURNVALUE coverage
    // lives in SqlVariantWireTests / UdtRpcParameterTests.

    private async Task RoundTrip(SqlConnection connection, object value, string expectedBaseType, object expectedValue)
    {
        await using var command = new SqlCommand("select @p, SQL_VARIANT_PROPERTY(@p, 'BaseType')", connection);
        _ = command.Parameters.Add(new SqlParameter("@p", SqlDbType.Variant) { Value = value });

        await using var reader = await command.ExecuteReaderAsync(TestContext.CancellationToken);
        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        Wire.AssertValueEqual(expectedValue, reader.GetValue(0));
        AreEqual(expectedBaseType, reader.GetString(1));
    }
}
