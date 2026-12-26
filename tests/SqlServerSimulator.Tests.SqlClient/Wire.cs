using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Shared plumbing for the loopback wire tests: connection-string builders,
/// an in-process ADO oracle over the same <see cref="Simulation"/>, and value
/// comparison that understands the boxed shapes SqlClient hands back.
/// </summary>
internal static class Wire
{
    /// <remarks>
    /// <c>MultiSubnetFailover</c>, on by default since SqlClient 8.0, gives a
    /// login a twelfth of its timeout and begins again when it takes longer, so
    /// one a loaded machine is slow to answer, or a single-user database makes
    /// wait, is tried several times over.
    /// </remarks>
    public static string ConnectionString(SimulatedNetworkListener listener, string extra = "") =>
        $"Server=127.0.0.1,{listener.Port};User ID=sa;Password=anything;TrustServerCertificate=True;Pooling=False;Connect Timeout=15;MultiSubnetFailover=False{extra}";

    /// <summary>Pooling enabled with a single physical connection, so a close/reopen reuses it and exercises the reset-connection bit.</summary>
    public static string PooledConnectionString(SimulatedNetworkListener listener) =>
        $"Server=127.0.0.1,{listener.Port};User ID=sa;Password=anything;TrustServerCertificate=True;Max Pool Size=1;Connect Timeout=15;MultiSubnetFailover=False";

    public static async Task<SqlConnection> OpenAsync(SimulatedNetworkListener listener, CancellationToken cancellationToken, string extra = "")
    {
        var connection = new SqlConnection(ConnectionString(listener, extra));
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>Runs a batch through the in-process ADO surface of the same simulation (no wire involved).</summary>
    /// <summary>
    /// Waits for <paramref name="spid"/>'s request to be waiting on its client
    /// to read what it sent, read off <c>sys.dm_exec_requests</c>: from then
    /// until the client reads on, the statement produces nothing more.
    /// </summary>
    public static async Task AwaitSuspendedAsync(SqlConnection observer, short spid, CancellationToken cancellationToken)
    {
        await using var probe = new SqlCommand($"select count(*) from sys.dm_exec_requests where session_id = {spid} and status = 'suspended' and wait_type = 'ASYNC_NETWORK_IO'", observer);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while ((int)await probe.ExecuteScalarAsync(cancellationToken) == 0)
        {
            IsLessThan(10_000, waited.ElapsedMilliseconds, "the reader's request never waited on its client");
            await Task.Delay(10, cancellationToken);
        }
    }

    /// <summary>
    /// Waits for <paramref name="spid"/>'s request to be waiting with
    /// <paramref name="waitType"/>, read off <c>sys.dm_exec_requests</c>, so
    /// whatever the batch ran ahead of that wait has run.
    /// </summary>
    public static async Task AwaitWaitTypeAsync(SqlConnection observer, short spid, string waitType, CancellationToken cancellationToken)
    {
        await using var probe = new SqlCommand($"select count(*) from sys.dm_exec_requests where session_id = {spid} and wait_type = @w", observer);
        _ = probe.Parameters.AddWithValue("@w", waitType);
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while ((int)await probe.ExecuteScalarAsync(cancellationToken) == 0)
        {
            IsLessThan(10_000, waited.ElapsedMilliseconds, $"the request never waited on {waitType}");
            await Task.Delay(10, cancellationToken);
        }
    }

    /// <summary>
    /// Runs <paramref name="sql"/> through the in-process surface, untimed: a
    /// seeding statement is no test's subject, and a saturated machine running
    /// the whole suite can stretch one past the default 30 seconds.
    /// </summary>
    public static void ExecInProc(Simulation simulation, string sql)
    {
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 0;
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Inserts through the in-process surface with one bound parameter — a
    /// convenience for seeding large or binary payloads in-proc before reading
    /// them back over the wire (the wire path accepts RPC / parameterized
    /// commands too; this just keeps seeding terse).
    /// </summary>
    public static void ExecInProcParam(Simulation simulation, string sql, string parameterName, object value)
    {
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 0;
        var parameter = command.CreateParameter();
        parameter.ParameterName = parameterName;
        parameter.Value = value;
        _ = command.Parameters.Add(parameter);
        _ = command.ExecuteNonQuery();
    }

    /// <summary>Materializes a query's rows through the in-process surface; the dual-read oracle for values whose exact bytes are nontrivial.</summary>
    public static List<object?[]> ReadAllInProc(Simulation simulation, string sql)
    {
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        return Drain(reader);
    }

    public static List<object?[]> Drain(DbDataReader reader)
    {
        var rows = new List<object?[]>();
        while (reader.Read())
        {
            var row = new object?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
                row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Equality that unwraps byte arrays (reference-equal by default) so the oracle compares payloads.</summary>
    public static void AssertValueEqual(object expected, object actual)
    {
        if (expected is byte[] expectedBytes && actual is byte[] actualBytes)
            CollectionAssert.AreEqual(expectedBytes, actualBytes);
        else
            AreEqual(expected, actual);
    }

    /// <summary>
    /// Dual-reads a parameterized <c>select @p</c>: the configured parameter runs
    /// once through the in-process ADO surface (the oracle) and once over the wire
    /// against the same simulation, asserting the scalar results match. SqlClient
    /// infers the wire parameter type from <paramref name="configure"/>; the oracle
    /// mirrors the resulting <see cref="DbType"/>/value/size so any coercion (money
    /// scale, datetime rounding) happens identically on both sides. Returns the wire
    /// value for callers that want a further assertion (e.g. NULL checks).
    /// </summary>
    public static async Task<object?> AssertScalarParamRoundTrips(
        Simulation simulation,
        SqlConnection wireConnection,
        CancellationToken cancellationToken,
        Action<SqlParameter> configure)
    {
        var probe = new SqlParameter { ParameterName = "@p" };
        configure(probe);

        object? oracle;
        using (var connection = simulation.CreateDbConnection())
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "select @p";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@p";
            parameter.DbType = probe.DbType;
            parameter.Value = probe.Value;
            if (probe.Size != 0)
                parameter.Size = probe.Size;
            _ = command.Parameters.Add(parameter);
            oracle = command.ExecuteScalar();
        }

        await using var wire = new SqlCommand("select @p", wireConnection);
        var wireParameter = new SqlParameter { ParameterName = "@p" };
        configure(wireParameter);
        _ = wire.Parameters.Add(wireParameter);
        var actual = await wire.ExecuteScalarAsync(cancellationToken);

        AssertValueEqual(oracle ?? DBNull.Value, actual ?? DBNull.Value);
        return actual;
    }

    /// <summary>
    /// Runs a statement through the in-process ADO surface with one output (or
    /// InputOutput) parameter plus optional typed inputs, returning the
    /// parameter's post-execution value — the oracle for output-parameter
    /// writeback observed over the wire.
    /// </summary>
    public static object? OutputInProc(
        Simulation simulation,
        string sql,
        string outputName,
        DbType outputType,
        ParameterDirection direction,
        object? outputSeed,
        params (string Name, DbType Type, object Value)[] inputs)
    {
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, type, value) in inputs)
        {
            var input = command.CreateParameter();
            input.ParameterName = name;
            input.DbType = type;
            input.Value = value;
            _ = command.Parameters.Add(input);
        }

        var output = command.CreateParameter();
        output.ParameterName = outputName;
        output.DbType = outputType;
        output.Direction = direction;
        output.Value = outputSeed ?? DBNull.Value;
        _ = command.Parameters.Add(output);
        _ = command.ExecuteNonQuery();
        return output.Value;
    }
}
