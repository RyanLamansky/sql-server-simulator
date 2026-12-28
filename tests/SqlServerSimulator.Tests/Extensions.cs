using System.Globalization;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace SqlServerSimulator;

static class Extensions
{
    /// <summary>
    /// <paramref name="value"/> formatted invariantly, as a test compares
    /// server output: a bare <c>ToString()</c> or interpolation follows the
    /// pinned <see cref="HostileCulture"/>.
    /// </summary>
    public static string ToInvariantString(this object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

    public static DbCommand CreateCommand(this Simulation simulation, string? commandText)
        => simulation.CreateOpenConnection().CreateCommand(commandText);

    public static DbCommand CreateCommand(this DbConnection connection, string? commandText)
    {
        var command = connection.CreateCommand();
        command.CommandText = commandText;

        return command;
    }

    public static DbCommand CreateCommand(this DbConnection connection, string? commandText, params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = commandText;

        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            _ = command.Parameters.Add(parameter);
            parameter.ParameterName = name;
            parameter.Value = value;
        }

        return command;
    }

    public static DbConnection CreateOpenConnection(this Simulation simulation)
    {
        var connection = simulation.CreateDbConnection();
        connection.Open();
        return connection;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DbConnection, object> SessionIds = [];

    /// <summary>
    /// The connection's session id, asked for once: a connection whose command
    /// waits runs no other meanwhile, so it is asked before the wait, as
    /// <see cref="StartBlocked"/> does.
    /// </summary>
    public static short SessionId(this DbConnection connection) =>
        (short)SessionIds.GetValue(connection, static asked => asked.CreateCommand("select @@spid").ExecuteScalar()!);

    /// <summary>
    /// Starts <paramref name="sql"/> on <paramref name="connection"/> from a
    /// threadpool thread and returns once that session waits on a lock, read
    /// off <c>sys.dm_os_waiting_tasks</c> rather than assumed from elapsed
    /// time; the returned task carries the first column of every row the
    /// batch returns. Fails when the batch finishes, or ten seconds pass,
    /// without the session waiting.
    /// </summary>
    public static async Task<Task<List<object?>>> StartBlocked(this Simulation simulation, DbConnection connection, string sql, CancellationToken cancellationToken)
    {
        var spid = connection.SessionId();
        var running = Task.Run(() => FirstColumn(connection, sql), cancellationToken);
        using var observer = simulation.CreateOpenConnection();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while ((int)observer.CreateCommand($"select count(*) from sys.dm_os_waiting_tasks where session_id = {spid} and wait_type like 'LCK[_]%'").ExecuteScalar()! == 0)
        {
            if (running.IsCompleted)
                Assert.Fail($"expected `{sql}` to wait; it finished: {(running.IsFaulted ? running.Exception!.InnerException!.Message : "ok")}");
            Assert.IsLessThan(10_000, waited.ElapsedMilliseconds, $"`{sql}` never waited");
            await Task.Delay(5, cancellationToken);
        }
        return running;
    }

    /// <summary>
    /// Returns once <c>sys.dm_exec_requests</c>, read through a session of its
    /// own, lists a request matching <paramref name="where"/> — the other side
    /// seen reaching its wait rather than assumed to from elapsed time. Fails
    /// when <paramref name="running"/> finishes, or ten seconds pass, first.
    /// </summary>
    public static async Task AwaitRequest(this Simulation simulation, Task running, string where, CancellationToken cancellationToken)
    {
        using var observer = simulation.CreateOpenConnection();
        using var probe = observer.CreateCommand($"select count(*) from sys.dm_exec_requests where {where}");
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while ((int)probe.ExecuteScalar()! == 0)
        {
            if (running.IsCompleted)
                Assert.Fail($"expected a request where {where}; the batch finished: {(running.IsFaulted ? running.Exception!.InnerException!.Message : "ok")}");
            Assert.IsLessThan(10_000, waited.ElapsedMilliseconds, $"no request where {where}");
            await Task.Delay(5, cancellationToken);
        }
    }

    /// <summary>The first column of every row of every result set <paramref name="sql"/> returns.</summary>
    public static List<object?> FirstColumn(DbConnection connection, string sql)
    {
        var values = new List<object?>();
        using var reader = connection.CreateCommand(sql).ExecuteReader();
        do
        {
            while (reader.Read())
                values.Add(reader.GetValue(0));
        }
        while (reader.NextResult());
        return values;
    }

    public static int ExecuteNonQuery(this Simulation simulation, string commandText)
    {
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand(commandText);
        return command.ExecuteNonQuery();
    }

    /// <summary>
    /// Runs each <paramref name="batches"/> entry as its own ADO.NET command
    /// on a shared open connection. The split exists because CREATE/ALTER
    /// PROCEDURE / FUNCTION / VIEW / TRIGGER / SCHEMA must be the first
    /// statement in a query batch (Msg 111) — and a VIEW, FUNCTION or SCHEMA
    /// must be its batch's <em>only</em> statement (Msg 156 / 102 at
    /// whatever follows). Passing several such
    /// statements, or a trailing query, through a single CommandText fails
    /// fast, so tests use this helper to give each one its own batch.
    /// </summary>
    public static void ExecuteBatches(this Simulation simulation, params ReadOnlySpan<string> batches)
    {
        using var connection = simulation.CreateOpenConnection();
        foreach (var commandText in batches)
        {
            using var command = connection.CreateCommand(commandText);
            _ = command.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// Creates each schema in <paramref name="names"/> in a batch of its own —
    /// <c>CREATE SCHEMA</c> must be its batch's only statement — and returns
    /// <paramref name="simulation"/>, so the test goes on in one batch.
    /// </summary>
    public static Simulation WithSchemas(this Simulation simulation, params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
            _ = simulation.ExecuteNonQuery($"create schema {name}");
        return simulation;
    }

    /// <summary>
    /// <see cref="ExecuteBatches"/> whose <em>last</em> entry is the measured
    /// one: every earlier entry runs for its effect, and the last one's first
    /// column of its first row comes back. Keeps the one-expression test shape
    /// available when the setup contains a statement that has to own its batch.
    /// </summary>
    public static object? ExecuteBatchesScalar(this Simulation simulation, params ReadOnlySpan<string> batches)
    {
        using var connection = simulation.CreateOpenConnection();
        for (var i = 0; i < batches.Length - 1; i++)
        {
            using var setup = connection.CreateCommand(batches[i]);
            _ = setup.ExecuteNonQuery();
        }

        using var command = connection.CreateCommand(batches[^1]);
        return command.ExecuteScalar();
    }

    /// <summary>
    /// Reader-returning <see cref="ExecuteBatchesScalar"/>: the earlier entries
    /// run for their effect, the last one's rows come back. The connection
    /// outlives the call so the reader stays usable, matching
    /// <see cref="ExecuteReader"/>.
    /// </summary>
    public static DbDataReader ExecuteBatchesReader(this Simulation simulation, params ReadOnlySpan<string> batches)
    {
        var connection = simulation.CreateOpenConnection();
        for (var i = 0; i < batches.Length - 1; i++)
        {
            using var setup = connection.CreateCommand(batches[i]);
            _ = setup.ExecuteNonQuery();
        }

        return connection.CreateCommand(batches[^1]).ExecuteReader();
    }

    public static object? ExecuteScalar(this Simulation simulation, string commandText)
    {
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand(commandText);
        return command.ExecuteScalar();
    }

    public static T ExecuteScalar<T>(this Simulation simulation, string commandText)
        where T : struct
    {
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand(commandText);
        var result = command.ExecuteScalar();
        Assert.IsNotNull(result);
        return Assert.IsInstanceOfType<T>(result);
    }

    public static void ValidateSyntaxError(this Simulation simulation, string commandText, string nearSyntax)
    {
        var exception = Assert.Throws<SimulatedSqlException>(() => simulation.ExecuteScalar(commandText));

        Assert.AreEqual($"Incorrect syntax near '{nearSyntax}'.", exception.Errors[0].Message);

        // The following checks verify that the exception's DbException surface matches what Microsoft.Data.SqlClient produces.
        Assert.AreEqual(unchecked((int)0x80131904), exception.HResult);
        Assert.AreEqual(unchecked((int)0x80131904), exception.ErrorCode);
        Assert.AreEqual("Core Microsoft SqlClient Data Provider", exception.Source);
        Assert.IsFalse(exception.IsTransient);

        var data = exception.Data;
        Assert.HasCount(6, data);
        Assert.AreEqual("Microsoft SQL Server", data["HelpLink.ProdName"]);
        Assert.AreEqual("99.00.1000", data["HelpLink.ProdVer"]); // This should probably be a simulation property.
        Assert.AreEqual("MSSQLServer", data["HelpLink.EvtSrc"]);
        Assert.AreEqual("102", data["HelpLink.EvtID"]);
        Assert.AreEqual("https://go.microsoft.com/fwlink", data["HelpLink.BaseHelpUrl"]);
        Assert.AreEqual("20476", data["HelpLink.LinkId"]);
    }

    public static DbDataReader ExecuteReader(this Simulation simulation, string commandText)
        => simulation.CreateCommand(commandText).ExecuteReader();

    /// <summary>
    /// The <c>AllowDBNull</c> flag of each column of the first result set
    /// <paramref name="commandText"/> returns — the nullability the TDS
    /// COLMETADATA claims for it.
    /// </summary>
    public static bool[] ColumnNullability(this Simulation simulation, string commandText)
    {
        using var reader = simulation.ExecuteReader(commandText);
        return [.. reader.GetSchemaTable()!.Rows.Cast<System.Data.DataRow>().Select(static row => (bool)row["AllowDBNull"])];
    }

    public static IEnumerable<DbDataReader> EnumerateRecords(this DbDataReader reader)
    {
        while (reader.Read())
            yield return reader;
    }

    /// <summary>
    /// Verifies that <paramref name="commandText"/> against this simulation raises a
    /// <see cref="SimulatedSqlException"/> whose
    /// <see cref="SimulatedSqlException.Number"/> matches <paramref name="errorNumber"/>.
    /// Returns the exception for further assertions.
    /// </summary>
    public static SimulatedSqlException AssertSqlError(this Simulation simulation, string commandText, int errorNumber)
    {
        var ex = Assert.Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery(commandText));
        Assert.AreEqual(errorNumber, ex.Number);
        return ex;
    }

    /// <summary>
    /// Runs <paramref name="commandText"/> through a fresh simulation on a
    /// thread whose stack is <paramref name="maxStackSize"/> bytes — for a
    /// shape nested deep enough that the stack it runs on decides whether it
    /// reaches real's own limit first — returning its scalar or the
    /// <see cref="SimulatedSqlException"/> it raised. A stack overflow would
    /// end the process instead, so returning at all is part of the result.
    /// </summary>
    /// <remarks>
    /// glibc starts a new thread on a stack an ended thread left in its cache
    /// when that one is at most four times the size asked for, so a 256 KB
    /// thread started just after a 1 MB one ended has 1 MB, and a shape meant
    /// to run out of stack answers instead. The command runs as far down the
    /// stack as leaves it what a fresh thread of the size asked for has.
    /// </remarks>
    public static (object? Result, SimulatedSqlException? Failure) ExecuteScalarOnStack(string commandText, int maxStackSize)
    {
        object? result = null;
        SimulatedSqlException? failure = null;
        var thread = new Thread(() =>
        {
            byte top = 0;
            var spare = Descend(ref top, int.MaxValue, null) - (maxStackSize - StackCheckReserve);
            _ = Descend(ref top, spare, () =>
            {
                try
                {
                    result = new Simulation().ExecuteScalar(commandText);
                }
                catch (SimulatedSqlException raised)
                {
                    failure = raised;
                }
            });
        }, maxStackSize);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(60)), "the command did not complete on the sized-stack thread");
        return (result, failure);
    }

    /// <summary>
    /// The stack a 64-bit runtime holds back below the line its sufficient-stack
    /// check fails at: a fresh thread leaves a command its size less this, and
    /// less the few KB its start takes, before the engine's probes raise Msg 8631.
    /// </summary>
    private const int StackCheckReserve = 128 * 1024;

    /// <summary>
    /// Goes down the stack a frame at a time from <paramref name="top"/> until
    /// <paramref name="depth"/> bytes below it or the runtime's sufficient-stack
    /// check fails, runs <paramref name="action"/> there and returns how far
    /// down that is.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Descend(ref byte top, int depth, Action? action)
    {
        Span<byte> frame = stackalloc byte[1024];
        var here = (int)Unsafe.ByteOffset(ref frame[0], ref top);
        if (here >= depth || !RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            action?.Invoke();
            return here;
        }
        var bottom = Descend(ref top, depth, action);
        // Writing to the frame after the call keeps it under the callee's: a
        // call in tail position may become a jump that reuses the frame, and
        // the descent would go nowhere.
        frame[0] = 1;
        return bottom;
    }

    /// <summary>
    /// The number of the error an <see cref="ExecuteScalarOnStack"/> run
    /// raised, or null where it answered.
    /// </summary>
    public static int? ErrorNumber(this SimulatedSqlException? failure) => failure?.Number;

    /// <summary>
    /// Exact-message variant of <see cref="AssertSqlError(Simulation, string, int)"/>,
    /// comparing the text of the error <paramref name="errorNumber"/> names —
    /// <c>Errors[0]</c>. The exception's own <c>Message</c> joins every entry
    /// the batch sent after it too (Msg 3621, a following <c>PRINT</c>), as
    /// SqlClient's does; <c>MessageStreamTests</c> covers that composition.
    /// </summary>
    public static void AssertSqlError(this Simulation simulation, string commandText, int errorNumber, string expectedMessage)
    {
        var ex = simulation.AssertSqlError(commandText, errorNumber);
        Assert.AreEqual(expectedMessage, ex.Errors[0].Message);
    }

    /// <summary>
    /// Ceiling for "the state a concurrency test set up became observable".
    /// Only ever waited out on the failure path, where the assertion that
    /// follows reports the last sample.
    /// </summary>
    private const int PollTimeoutMs = 10_000;

    /// <summary>
    /// Samples <paramref name="probe"/> until <paramref name="settled"/>
    /// accepts the value or the deadline passes, then hands the last sample
    /// back for the caller to assert on. This is what a test observing
    /// another connection's blocked state needs instead of a fixed sleep:
    /// the background thread holding that statement reaches the lock whenever
    /// the machine schedules it, so any single wall-clock guess is a bet a
    /// loaded CI runner eventually loses. Returning the sample rather than
    /// asserting keeps the caller's own assertion — and its failure message —
    /// intact.
    /// </summary>
    public static async Task<T> PollUntil<T>(Func<T> probe, Func<T, bool> settled, CancellationToken cancellationToken)
    {
        var deadline = Environment.TickCount64 + PollTimeoutMs;
        while (true)
        {
            var sample = probe();
            if (settled(sample) || Environment.TickCount64 >= deadline)
                return sample;
            await Task.Delay(10, cancellationToken);
        }
    }
}
