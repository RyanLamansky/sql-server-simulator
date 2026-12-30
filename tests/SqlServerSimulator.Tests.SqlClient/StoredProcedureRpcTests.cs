using System.Data;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <see cref="CommandType.StoredProcedure"/> invocations arrive as name-form
/// RPC requests: result sets stream back, OUTPUT parameters and the RETURN code
/// surface in trailing tokens, RAISERROR becomes a <see cref="SqlException"/>,
/// PRINT reaches <see cref="SqlConnection.InfoMessage"/>, and a missing required
/// parameter raises the same Msg 201 the in-process engine does. Procedures are
/// created through the in-process DDL surface, then called over the wire.
/// </summary>
[TestClass]
public sealed class StoredProcedureRpcTests
{
    public TestContext TestContext { get; set; } = null!;

    private static SqlCommand ProcCommand(string name, SqlConnection connection)
    {
        var command = new SqlCommand(name, connection) { CommandType = CommandType.StoredProcedure };
        return command;
    }

    [TestMethod]
    public async Task ResultSet_WithInputParameters()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.p @a int, @b int as select @a as sum1, @a + @b as sum2");

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        await using var command = ProcCommand("dbo.p", connection);
        _ = command.Parameters.AddWithValue("@a", 10);
        _ = command.Parameters.AddWithValue("@b", 5);
        await using var reader = await command.ExecuteReaderAsync(TestContext.CancellationToken);

        IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
        AreEqual(10, reader.GetInt32(0));
        AreEqual(15, reader.GetInt32(1));
        IsFalse(await reader.ReadAsync(TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task OutputParameter()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.p @x int, @out int output as set @out = @x * 10");

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        await using var command = ProcCommand("dbo.p", connection);
        _ = command.Parameters.AddWithValue("@x", 7);
        var output = command.Parameters.Add("@out", SqlDbType.Int);
        output.Direction = ParameterDirection.Output;
        _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);

        AreEqual(70, output.Value);
    }

    [TestMethod]
    public async Task ReturnCode_ReadViaReturnValueParameter()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.p as return 7");

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        await using var command = ProcCommand("dbo.p", connection);
        var returnValue = command.Parameters.Add("@rc", SqlDbType.Int);
        returnValue.Direction = ParameterDirection.ReturnValue;
        _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);

        AreEqual(7, returnValue.Value);
    }

    [TestMethod]
    public async Task OutputAndReturnCode_Together()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.p @x int, @out int output as set @out = @x * 10; return @x + 1");

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        await using var command = ProcCommand("dbo.p", connection);
        _ = command.Parameters.AddWithValue("@x", 7);
        var output = command.Parameters.Add("@out", SqlDbType.Int);
        output.Direction = ParameterDirection.Output;
        var returnValue = command.Parameters.Add("@rc", SqlDbType.Int);
        returnValue.Direction = ParameterDirection.ReturnValue;
        _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);

        AreEqual(70, output.Value);
        AreEqual(8, returnValue.Value);
    }

    [TestMethod]
    public async Task Raiserror_Severity16_ThrowsSqlException()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.p as raiserror('boom from proc', 16, 1)");

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        var ex = await Assert.ThrowsAsync<SqlException>(async () =>
        {
            await using var command = ProcCommand("dbo.p", connection);
            _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);
        });

        AreEqual(50000, ex.Number);
        AreEqual((byte)16, ex.Class);
        Contains("boom from proc", ex.Message);
    }

    // A PRINT inside a procedure body reaches the client, as a top-level one
    // does (TopLevelPrint_ViaSpExecuteSql_ReachesInfoMessage).
    [TestMethod]
    public async Task ProcBodyPrint_ReachesInfoMessage()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.p as print 'hello from proc'");

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        var messages = new List<string>();
        connection.InfoMessage += (_, e) =>
        {
            foreach (SqlError error in e.Errors)
                messages.Add(error.Message);
        };

        await using var command = ProcCommand("dbo.p", connection);
        _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);

        Contains("hello from proc", messages);
    }

    [TestMethod]
    public async Task TopLevelPrint_ViaSpExecuteSql_ReachesInfoMessage()
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        var messages = new List<string>();
        connection.InfoMessage += (_, e) =>
        {
            foreach (SqlError error in e.Errors)
                messages.Add(error.Message);
        };

        // Parameterized => sp_executesql RPC path; the PRINT is top-level.
        await using var command = new SqlCommand("print @msg", connection);
        _ = command.Parameters.AddWithValue("@msg", "hello over rpc");
        _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);

        Contains("hello over rpc", messages);
    }

    [TestMethod]
    public async Task MissingRequiredParameter_RaisesMsg201()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.p @x int as select @x");

        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        var ex = await Assert.ThrowsAsync<SqlException>(async () =>
        {
            await using var command = ProcCommand("dbo.p", connection);
            _ = await command.ExecuteReaderAsync(TestContext.CancellationToken);
        });

        AreEqual(201, ex.Number);
    }

    /// <summary>
    /// A scalar function answers with its value, typed as it returns it and
    /// NULL behind an error, where a procedure answers with a status
    /// (captured 2026-12-30 from SQL Server 2025).
    /// </summary>
    [TestMethod]
    public async Task ScalarFunction_ReturnsItsValue()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create function dbo.f(@a varchar(9)) returns varchar(20) as begin return @a + '!' end");
        Wire.ExecInProc(simulation, "create function dbo.d(@a int) returns decimal(9, 2) as begin return 1.5 / @a end");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);

        async Task<(object?, int)> Call(string name, object argument)
        {
            await using var command = ProcCommand(name, connection);
            _ = command.Parameters.AddWithValue("@a", argument);
            var returned = command.Parameters.Add(new SqlParameter("@r", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue });
            try
            {
                _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);
                return (returned.Value, 0);
            }
            catch (SqlException error)
            {
                return (returned.Value, error.Number);
            }
        }

        AreEqual<(object?, int)>(("hey!", 0), await Call("dbo.f", "hey"));
        AreEqual<(object?, int)>((0.75m, 0), await Call("d", 2));
        AreEqual<(object?, int)>((DBNull.Value, 8134), await Call("d", 0));
    }

    /// <summary>A call that ends in Msg 266 returned, and sends what it returns (captured 2026-12-30 from SQL Server 2025).</summary>
    [TestMethod]
    public async Task LeavingATransactionOpen_StillReturns()
    {
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create procedure dbo.p @o int output as set @o = @o + 1; begin tran; return 3");
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var command = ProcCommand("dbo.p", connection);
        var output = command.Parameters.Add(new SqlParameter("@o", 1) { Direction = ParameterDirection.InputOutput });
        var returned = command.Parameters.Add(new SqlParameter("@r", SqlDbType.Int) { Direction = ParameterDirection.ReturnValue });
        AreEqual(266, (await Assert.ThrowsAsync<SqlException>(() => command.ExecuteNonQueryAsync(TestContext.CancellationToken))).Number);
        AreEqual<(object?, object?)>((2, 3), (output.Value, returned.Value));
    }
}
