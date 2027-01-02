using System.Data;
using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What client code sees of the ADO.NET classes themselves — states, events,
/// refusals and their wording, what each <see cref="CommandBehavior"/> does —
/// as SqlClient has it, each answer probed 2026-12-27 with SqlClient 8.0.0
/// against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class ClientContractTests
{
    public TestContext TestContext { get; set; } = null!;

    private static SimulatedDbConnection Open(string setup = "create table t (a int not null primary key, b varchar(10) null); insert t values (1, 'one'), (2, 'two')")
    {
        var connection = (SimulatedDbConnection)new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand(setup).ExecuteNonQuery();
        return connection;
    }

    private static string Message<T>(Action action)
        where T : Exception => ThrowsExactly<T>(action).Message;

    // ---- the connection ----

    [TestMethod]
    public void Connection_TellsItsStates()
    {
        var states = "";
        using var connection = new Simulation().CreateDbConnection();
        connection.StateChange += (_, e) => states += $"{e.OriginalState}>{e.CurrentState} ";
        connection.Open();
        AreEqual("The connection was not closed. The connection's current state is open.", Message<InvalidOperationException>(connection.Open));
        connection.Close();
        connection.Close();
        connection.Open();
        connection.Dispose();
        connection.Dispose();
        AreEqual("Closed>Open Open>Closed Closed>Open Open>Closed ", states);
        AreEqual(ConnectionState.Closed, connection.State);
        AreEqual("", connection.ConnectionString);
        AreEqual("The ConnectionString property has not been initialized.", Message<InvalidOperationException>(connection.Open));
    }

    [TestMethod]
    public void ClosedConnection_DoesNothing()
    {
        using var connection = new Simulation().CreateDbConnection();
        const string Closed = "Invalid operation. The connection is closed.";
        AreEqual(Closed, Message<InvalidOperationException>(() => connection.BeginTransaction()));
        AreEqual(Closed, Message<InvalidOperationException>(() => connection.ChangeDatabase("master")));
        AreEqual(Closed, Message<InvalidOperationException>(() => _ = connection.ServerVersion));
    }

    /// <summary>An open after a close begins a session with nothing of the last, its isolation level apart, as the pool's reset leaves it.</summary>
    [TestMethod]
    public void ReopenedConnection_BeginsAfresh()
    {
        using var connection = Open();
        _ = connection.CreateCommand("""
            create table #mine (a int); create table ##all (a int); declare c cursor global for select 1; open c;
            exec sp_getapplock 'lock', 'exclusive', 'session'; exec sp_set_session_context 'k', 1; set context_info 0x01;
            set nocount on; set xact_abort on; set lock_timeout 5; set textsize 5; set rowcount 1; set dateformat ymd; set language french;
            set transaction isolation level serializable; use tempdb; begin tran; insert simulated.dbo.t values (3, 'three')
            """).ExecuteNonQuery();
        connection.Close();
        connection.Open();
        AreEqual("0 0 -3 NoLock . . 0 -1 -1 0 0 mdy 4 simulated 2", connection.CreateCommand("""
            select concat(isnull(object_id('tempdb..#mine'), 0), ' ', isnull(object_id('tempdb..##all'), 0), ' ', cursor_status('global', 'c'), ' ', applock_mode('public', 'lock', 'session'),
                ' ', isnull(cast(session_context(N'k') as varchar(9)), '.'), ' ', isnull(convert(varchar(9), context_info(), 1), '.'), ' ', @@options & 16896, ' ', @@lock_timeout, ' ', @@textsize, ' ', @@langid, ' ', @@trancount,
                ' ', (select concat(date_format, ' ', transaction_isolation_level) from sys.dm_exec_sessions where session_id = @@spid), ' ', db_name(), ' ', (select count(*) from t))
            """).ExecuteScalar());
    }

    [TestMethod]
    public void ClosingAReadersConnection_ClosesTheReader()
    {
        using var connection = Open();
        var reader = connection.CreateCommand("select a from t; insert t values (3, 'three')").ExecuteReader();
        IsTrue(reader.Read());
        connection.Close();
        IsTrue(reader.IsClosed);
        AreEqual("Invalid attempt to call Read when reader is closed.", Message<InvalidOperationException>(() => reader.Read()));
        connection.Open();
        AreEqual(3, connection.CreateCommand("select count(*) from t").ExecuteScalar());
    }

    // ---- command behaviors ----

    [TestMethod]
    [DataRow(CommandBehavior.Default, "[1][2] | [3] | ")]
    [DataRow(CommandBehavior.SequentialAccess, "[1][2] | [3] | ")]
    [DataRow(CommandBehavior.CloseConnection, "[1][2] | [3] | ")]
    [DataRow(CommandBehavior.SingleResult, "[1][2] | ")]
    [DataRow(CommandBehavior.SingleRow, "[1] | ")]
    [DataRow(CommandBehavior.SingleRow | CommandBehavior.SingleResult | CommandBehavior.CloseConnection, "[1] | ")]
    public void Behavior_DecidesWhatIsRead_NotWhatRuns(CommandBehavior behavior, string expected)
    {
        using var connection = Open();
        var read = "";
        using (var reader = connection.CreateCommand("select a from t order by a; insert t values (3, 'three'); select 3").ExecuteReader(behavior))
        {
            do
            {
                while (reader.Read())
                    read += $"[{reader.GetInt32(0)}]";
                read += " | ";
            }
            while (reader.NextResult());
            reader.Close();
            AreEqual(1, reader.RecordsAffected);
        }
        AreEqual(expected, read);
        AreEqual(behavior.HasFlag(CommandBehavior.CloseConnection) ? ConnectionState.Closed : ConnectionState.Open, connection.State);
        if (connection.State == ConnectionState.Closed)
            connection.Open();
        AreEqual(3, connection.CreateCommand("select count(*) from t").ExecuteScalar());
    }

    [TestMethod]
    [DataRow("select 1 / 0")]
    [DataRow("selec 1 1")]
    public void CloseConnection_ClosesItAfterAnErrorToo(string text)
    {
        using var connection = Open();
        _ = Throws<SimulatedSqlException>(() =>
        {
            using var reader = connection.CreateCommand(text).ExecuteReader(CommandBehavior.CloseConnection);
            _ = reader.Read();
        });
        AreEqual(ConnectionState.Closed, connection.State);
    }

    /// <summary>Nothing runs, the columns are described, and a described key is one a <c>DbDataAdapter</c> finds.</summary>
    [TestMethod]
    public void SchemaOnly_DescribesWithoutRunning()
    {
        using var connection = Open();
        using (var reader = connection.CreateCommand("select a, b from t; insert t values (3, 'three'); select 1 / 0 c").ExecuteReader(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo))
        {
            IsFalse(reader.Read());
            var schema = reader.GetSchemaTable()!;
            AreEqual("a True t, b False t", string.Join(", ", schema.Rows.Cast<DataRow>().Select(static row => $"{row["ColumnName"]} {row["IsKey"]} {row["BaseTableName"]}")));
            IsTrue(reader.NextResult());
            AreEqual("c", reader.GetName(0));
        }
        AreEqual(2, connection.CreateCommand("select count(*) from t").ExecuteScalar());
    }

    [TestMethod]
    public void ColumnSchema_LeavesOutWhereAColumnComesFrom()
    {
        using var connection = Open();
        using var reader = connection.CreateCommand("select a, b, a + 1 c from t").ExecuteReader();
        AreEqual("a int 10 255 False , b varchar 255 255 False , c int 10 255 True ", string.Join(", ", reader.GetColumnSchema().Select(static column =>
            $"{column.ColumnName} {column.DataTypeName} {column.NumericPrecision} {column.NumericScale} {column.IsReadOnly} {column.BaseColumnName}{column.IsKey}{column.IsExpression}")));
    }

    /// <summary>A reader with no result set has no columns, as SqlClient's (compared 2026-12-29).</summary>
    [TestMethod]
    public void ColumnSchema_WithoutAResultSet_IsEmpty()
    {
        using var connection = Open();
        using var reader = connection.CreateCommand("create table #none (a int)").ExecuteReader();
        IsEmpty(reader.GetColumnSchema());
        IsNull(reader.GetSchemaTable());
    }

    // ---- the reader ----

    [TestMethod]
    public void Reader_RefusesWhatItHasNot()
    {
        using var connection = Open();
        const string NoData = "Invalid attempt to read when no data is present.";
        using (var reader = connection.CreateCommand("select 1 a").ExecuteReader())
        {
            AreEqual(NoData, Message<InvalidOperationException>(() => reader.GetValue(0)));
            IsTrue(reader.Read());
            _ = ThrowsExactly<IndexOutOfRangeException>(() => reader.GetValue(1));
            _ = ThrowsExactly<IndexOutOfRangeException>(() => reader.GetName(1));
            _ = ThrowsExactly<IndexOutOfRangeException>(() => reader.GetFieldType(-1));
            AreEqual("b", Message<IndexOutOfRangeException>(() => reader.GetOrdinal("b")));
            IsFalse(reader.NextResult());
            AreEqual(NoData, Message<InvalidOperationException>(() => reader.GetName(0)));
            AreEqual(NoData, Message<InvalidOperationException>(() => reader.GetOrdinal("a")));
        }
        var closed = connection.CreateCommand("select 1 a").ExecuteReader();
        closed.Close();
        AreEqual("Invalid attempt to call MetaData when reader is closed.", Message<InvalidOperationException>(() => closed.GetSchemaTable()));
        AreEqual("Invalid attempt to call IsDBNull when reader is closed.", Message<InvalidOperationException>(() => closed.IsDBNull(0)));
        AreEqual("Invalid attempt to call VisibleFieldCount when reader is closed.", Message<InvalidOperationException>(() => _ = closed.VisibleFieldCount));
    }

    /// <summary>An output parameter reads as it was until the reader is past the last result.</summary>
    [TestMethod]
    public void OutputParameters_ComeLast()
    {
        using var connection = Open("create procedure p @x int, @o int = null output as begin set @o = @x * 2; select @x; return 4 end");
        using var command = connection.CreateCommand();
        (command.CommandText, command.CommandType) = ("p", CommandType.StoredProcedure);
        _ = command.Parameters.Add(new SimulatedDbParameterBuilder(command) { Name = "@x", Value = 3 }.Build());
        var output = command.Parameters.Add(new SimulatedDbParameterBuilder(command) { Name = "@o", Direction = ParameterDirection.Output }.Build());
        var status = command.Parameters.Add(new SimulatedDbParameterBuilder(command) { Name = "@r", Direction = ParameterDirection.ReturnValue }.Build());
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
            }
            IsNull(output.Value);
            IsFalse(reader.NextResult());
            AreEqual(6, output.Value);
            AreEqual(4, status.Value);
            output.Value = null;
        }
        using (command.ExecuteReader())
            IsNull(output.Value);
        AreEqual(6, output.Value);
    }

    private sealed class SimulatedDbParameterBuilder(SimulatedDbCommand command)
    {
        public string Name = "";
        public object? Value;
        public ParameterDirection Direction = ParameterDirection.Input;

        public SimulatedDbParameter Build()
        {
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value, parameter.Direction, parameter.DbType) = (this.Name, this.Value, this.Direction, DbType.Int32);
            return parameter;
        }
    }

    // ---- the command ----

    [TestMethod]
    public void Command_NeedsAConnectionATextAndItsTransaction()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        AreEqual("ExecuteScalar: CommandText property has not been initialized", Message<InvalidOperationException>(() => command.ExecuteScalar()));
        AreEqual("ExecuteNonQuery: CommandText property has not been initialized", Message<InvalidOperationException>(() => command.ExecuteNonQuery()));
        command.CommandText = "select @@trancount";
        command.Connection = null;
        AreEqual("ExecuteReader: Connection property has not been initialized.", Message<InvalidOperationException>(() => command.ExecuteReader()));
        using var other = Open("select 1");
        command.Connection = other;
        AreEqual(0, command.ExecuteScalar());
        command.Connection = connection;
        var transaction = connection.BeginTransaction();
        command.Transaction = transaction;
        AreEqual(1, command.ExecuteScalar());
        transaction.Commit();
        IsNull(command.Transaction);
        AreEqual(0, command.ExecuteScalar());
        AreEqual("This SqlTransaction has completed; it is no longer usable.", Message<InvalidOperationException>(() => _ = transaction.IsolationLevel));
    }

    [TestMethod]
    public void Enumerations_AreChecked()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        var parameter = command.CreateParameter();
        AreEqual("The CommandType enumeration value, 3, is invalid. (Parameter 'CommandType')", Message<ArgumentOutOfRangeException>(() => command.CommandType = (CommandType)3));
        AreEqual("The CommandType enumeration value, 512, is not supported by the .NET Framework SqlClient Data Provider. (Parameter 'CommandType')", Message<ArgumentOutOfRangeException>(() => command.CommandType = CommandType.TableDirect));
        AreEqual("The UpdateRowSource enumeration value, 9, is invalid. (Parameter 'UpdateRowSource')", Message<ArgumentOutOfRangeException>(() => command.UpdatedRowSource = (UpdateRowSource)9));
        AreEqual("The ParameterDirection enumeration value, 9, is invalid. (Parameter 'ParameterDirection')", Message<ArgumentOutOfRangeException>(() => parameter.Direction = (ParameterDirection)9));
        AreEqual("The DataRowVersion enumeration value, 3, is invalid. (Parameter 'DataRowVersion')", Message<ArgumentOutOfRangeException>(() => parameter.SourceVersion = (DataRowVersion)3));
        AreEqual("The IsolationLevel enumeration value, 16, is not supported by the .NET Framework SqlClient Data Provider. (Parameter 'IsolationLevel')", Message<ArgumentOutOfRangeException>(() => connection.BeginTransaction(IsolationLevel.Chaos)));
    }

    [TestMethod]
    [DataRow(null, 0, "SqlCommand.Prepare method requires all parameters to have an explicitly set type.")]
    [DataRow(DbType.String, 0, "SqlCommand.Prepare method requires all variable length parameters to have an explicitly set non-zero Size.")]
    [DataRow(DbType.String, 5, null)]
    [DataRow(DbType.Int32, 0, null)]
    public void Prepare_NeedsDeclaredParameters(DbType? type, int size, string? refusal)
    {
        using var connection = Open();
        using var command = connection.CreateCommand("select @a");
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Value) = ("@a", 7);
        if (type is { } declared)
            parameter.DbType = declared;
        if (size != 0)
            parameter.Size = size;
        _ = command.Parameters.Add(parameter);
        if (refusal is not null)
            AreEqual(refusal, Message<InvalidOperationException>(command.Prepare));
        else
            command.Prepare();
    }

    [TestMethod]
    public void AParametersClone_HasACopyOfItsArray()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select @a");
        byte[] bytes = [1, 2];
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Value) = ("@a", bytes);
        _ = command.Parameters.Add(parameter);
        using var copy = (SimulatedDbCommand)((ICloneable)command).Clone();
        var alone = (SimulatedDbParameter)((ICloneable)parameter).Clone();
        bytes[0] = 9;
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, (byte[])copy.ExecuteScalar()!);
        CollectionAssert.AreEqual(new byte[] { 1, 2 }, (byte[])alone.Value!);
        CollectionAssert.AreEqual(new byte[] { 9, 2 }, (byte[])command.ExecuteScalar()!);
    }

    [TestMethod]
    public void Clones_AreTheirOwn()
    {
        using var connection = Open();
        using var command = connection.CreateCommand("select @a");
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Value) = ("@a", 5);
        _ = command.Parameters.Add(parameter);
        using var copy = (SimulatedDbCommand)((ICloneable)command).Clone();
        copy.Parameters[0].Value = 6;
        AreEqual(5, command.ExecuteScalar());
        AreEqual(6, copy.ExecuteScalar());
        using var another = (DbConnection)((ICloneable)connection).Clone();
        AreEqual(ConnectionState.Closed, another.State);
    }

    // ---- parameters ----

    [TestMethod]
    public void Parameter_IsInOneCollection()
    {
        using var connection = Open();
        using var command = connection.CreateCommand("select @a");
        using var other = connection.CreateCommand("select @a");
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Value) = ("@a", 5);
        _ = command.Parameters.Add(parameter);
        const string Contained = "The SqlParameter is already contained by another SqlParameterCollection.";
        AreEqual(Contained, Message<ArgumentException>(() => command.Parameters.Add(parameter)));
        AreEqual(Contained, Message<ArgumentException>(() => other.Parameters.Add(parameter)));
        command.Parameters[0] = parameter;
        command.Parameters.Clear();
        _ = other.Parameters.Add(parameter);
        AreEqual(5, other.ExecuteScalar());
        other.Parameters.Remove(parameter);
        AreEqual("Attempted to remove an SqlParameter that is not contained by this SqlParameterCollection.", Message<ArgumentException>(() => other.Parameters.Remove(parameter)));
        AreEqual("Invalid index 0 for this SqlParameterCollection with Count=0.", Message<IndexOutOfRangeException>(() => _ = other.Parameters[0]));
        AreEqual("A SqlParameter with ParameterName '@a' is not contained by this SqlParameterCollection.", Message<IndexOutOfRangeException>(() => other.Parameters.RemoveAt("@a")));
        _ = ThrowsExactly<ArgumentNullException>(() => other.Parameters.Add(null!));
        _ = ThrowsExactly<InvalidCastException>(() => other.Parameters.Add(5));
    }

    [TestMethod]
    public void ParameterNamedTwice_IsMsg134()
    {
        using var connection = Open();
        using var command = connection.CreateCommand("select @a");
        foreach (var name in new[] { "@a", "A" })
        {
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value) = (name, 5);
            _ = command.Parameters.Add(parameter);
        }
        AreEqual(134, Throws<SimulatedSqlException>(command.ExecuteScalar).Number);
    }

    /// <summary>Dapper sets a parameter through the interface, which the base class implements by ignoring its precision and scale.</summary>
    [TestMethod]
    public void PrecisionAndScale_TakeThroughTheInterface()
    {
        using var connection = Open();
        using var command = connection.CreateCommand("set @d = 11.884");
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.DbType, parameter.Direction) = ("@d", DbType.Decimal, ParameterDirection.Output);
        ((IDbDataParameter)parameter).Precision = 10;
        ((IDbDataParameter)parameter).Scale = 5;
        _ = command.Parameters.Add(parameter);
        _ = command.ExecuteNonQuery();
        AreEqual("11.88400", ((decimal)parameter.Value!).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void Parameter_TellsTheSizeOfItsValue()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        var parameter = command.CreateParameter();
        AreEqual(" 0 Current", $"{parameter} {parameter.Size} {parameter.SourceVersion}");
        (parameter.ParameterName, parameter.Value) = ("@a", "abc");
        AreEqual("@a 3", $"{parameter} {parameter.Size}");
        parameter.Size = -1;
        AreEqual(-1, parameter.Size);
        AreEqual("Invalid parameter Size value '-2'. The value must be greater than or equal to 0.", Message<ArgumentException>(() => parameter.Size = -2));
    }

    /// <summary>
    /// What a batch leaves in its parameters arrives with its end. One that
    /// doesn't compile returns them as they were sent, and one a run-time error
    /// ends returns none, leaving an output parameter empty, as the call left
    /// it (compared 2026-12-27 with SqlClient 8.0 over SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("set @o = 3; set @io = 4", false, "3 4")]
    [DataRow("set @o = 3; set @io = 4; raiserror('x', 16, 1)", true, "3 4")]
    [DataRow("set @o = 3; set @io = 4; throw 50000, 'x', 1", true, "null 98")]
    [DataRow("set @o = 3; set @io = 4; set xact_abort on; declare @d int = 1/0", true, "null 98")]
    [DataRow("set @o = 3; set @io = 4; declare @d int = 1/0", true, "3 4")]
    [DataRow("selec 1 (", true, "DBNull 98")]
    [DataRow("set @o = 3; set @io = 4; select * from nosuch", true, "DBNull 98")]
    [DataRow("set @o = 3; set @io = 4; waitfor delay '00:00:20'", true, "null 98")]
    public void Outputs_AfterTheBatchEnds(string text, bool fails, string left)
    {
        foreach (var run in (Action<DbCommand>[])[static c => c.ExecuteNonQuery(), static c => c.ExecuteScalar(), static c => c.ExecuteReader().Dispose()])
        {
            using var connection = new Simulation().CreateOpenConnection();
            using var command = connection.CreateCommand(text);
            command.CommandTimeout = 1;
            var returned = Output(command, "@r", ParameterDirection.ReturnValue, 97);
            var (output, both) = (Output(command, "@o", ParameterDirection.Output, 99), Output(command, "@io", ParameterDirection.InputOutput, 98));
            if (fails)
                _ = Throws<DbException>(() => run(command));
            else
                run(command);
            AreEqual(left switch { "null 98" => 97, "DBNull 98" => text[..3] == "sel" ? 102 : 208, _ => text.Contains("16, 1") ? 50000 : text.Contains("1/0") ? 8134 : 0 }, returned.Value);
            AreEqual(left, $"{(output.Value is DBNull ? "DBNull" : output.Value ?? "null")} {both.Value}");
        }
    }

    [TestMethod]
    [DataRow(CommandBehavior.Default)]
    [DataRow(CommandBehavior.SingleRow)]
    [DataRow(CommandBehavior.SingleResult)]
    public void Outputs_ArriveOnceTheReaderIsPastTheLastResult(CommandBehavior behavior)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select 1; set @o = 3");
        var output = Output(command, "@o", ParameterDirection.Output, 99);
        using var reader = command.ExecuteReader(behavior);
        IsNull(output.Value);
        IsTrue(reader.Read());
        IsNull(output.Value);
        IsFalse(reader.NextResult());
        AreEqual(3, output.Value);
        AreEqual(0, reader.FieldCount);
    }

    private static DbParameter Output(DbCommand command, string name, ParameterDirection direction, object value)
    {
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Direction, parameter.Value) = (name, direction, value);
        _ = command.Parameters.Add(parameter);
        return parameter;
    }

    [TestMethod]
    public void SingleRow_HasNoNextResult_ReadOrNot()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var reader = connection.CreateCommand("select 1; select 2").ExecuteReader(CommandBehavior.SingleRow);
        IsFalse(reader.NextResult());
        IsFalse(reader.Read());
    }

    /// <summary>What a handler throws stays with it, whatever was going on.</summary>
    [TestMethod]
    public void InfoMessageHandler_ThatThrows_DisturbsNothing()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.InfoMessage += static (_, _) => throw new InvalidOperationException("mine");
        connection.Open();
        AreEqual(-1, connection.CreateCommand("print 'a'").ExecuteNonQuery());
        AreEqual(1, connection.CreateCommand("print 'a'; select 1").ExecuteScalar());
        connection.CreateCommand("select 1; print 'a'").ExecuteReader(CommandBehavior.SchemaOnly).Close();
        AreEqual(1, connection.CreateCommand("select 1").ExecuteScalar());
        connection.CreateCommand("select 1; print 'a'").ExecuteReader(CommandBehavior.CloseConnection).Close();
        AreEqual(ConnectionState.Closed, connection.State);
    }

    [TestMethod]
    public void Close_BeforeTheFirstOpen_LeavesTheNextToEndItsSession()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Close();
        connection.Open();
        _ = connection.CreateCommand("create table #t (i int); set nocount on").ExecuteNonQuery();
        connection.Close();
        connection.Open();
        AreEqual(DBNull.Value, connection.CreateCommand("select object_id('tempdb..#t')").ExecuteScalar());
    }

    [TestMethod]
    public void Close_WithAReaderThatClosesItToo_ChangesStateOnce()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        var changes = new List<ConnectionState>();
        connection.StateChange += (_, e) => changes.Add(e.CurrentState);
        _ = connection.CreateCommand("select 1").ExecuteReader(CommandBehavior.CloseConnection);
        connection.Close();
        CollectionAssert.AreEqual(new[] { ConnectionState.Closed }, changes);
    }

    /// <summary>
    /// The command another thread is running ends with the session. Its
    /// transaction once rolled back under it, and the statements it had left
    /// went on to commit each on its own.
    /// </summary>
    [TestMethod]
    [DataRow("begin tran; insert t values (1); waitfor delay '00:00:20'; insert t values (2); commit")]
    [DataRow("begin tran; declare @i int = 0; while @i < 100000000 begin insert t values (@i); set @i += 1 end; commit")]
    public async Task Close_WhileAnotherThreadRunsACommand_KeepsNothingOfIt(string text)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (i int)");
        foreach (var dispose in (bool[])[false, true])
        {
            using var connection = simulation.CreateOpenConnection();
            var running = Task.Run(() => connection.CreateCommand(text).ExecuteNonQuery(), TestContext.CancellationToken);
            await simulation.AwaitRequest(running, "session_id <> @@spid", TestContext.CancellationToken);
            if (dispose)
                connection.Dispose();
            else
                connection.Close();
            _ = await ThrowsAsync<DbException>(() => running);
            AreEqual(0, simulation.ExecuteScalar("select count(*) from t with (nolock)"));
        }
    }

    /// <summary>Of commands that overlap, on a connection that allows it, each ends with the session, and none is waited for that has ended.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Close_WhileSeveralThreadsRunCommands_EndsThemAll(bool byReader)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (i int)");
        for (var round = 0; round < 6; round++)
        {
            using var connection = simulation.CreateOpenConnection();
            Task[] running = [.. Enumerable.Range(0, 3).Select(id => Task.Run(
                () =>
                {
                    var command = connection.CreateCommand($"insert t values ({id}); waitfor delay '00:00:00.{(id + 1) * 30:000}'; waitfor delay '00:00:20'; insert t values ({id + 100})");
                    if (byReader)
                        command.ExecuteReader().Dispose();
                    else
                        _ = command.ExecuteNonQuery();
                },
                TestContext.CancellationToken))];
            await Task.Delay(round * 25, TestContext.CancellationToken);
            var closing = System.Diagnostics.Stopwatch.StartNew();
            connection.Close();
            foreach (var command in running)
            {
                // Refused or cancelled, not timed out.
                var ended = await ThrowsAsync<Exception>(() => command);
                IsFalse(ended is SimulatedSqlException { Number: -2 });
            }
            connection.Open();
            await Task.Run(connection.Close, TestContext.CancellationToken);
            IsLessThan(5_000, closing.ElapsedMilliseconds);
            AreEqual(0, simulation.ExecuteScalar("select count(*) from t where i >= 100"));
        }
    }

    /// <summary>
    /// A command cancelled, or out of time, beside another on its connection,
    /// begun since and still going or over already, stops waiting and runs
    /// none of the rest of its batch; the other is let be.
    /// </summary>
    [TestMethod]
    [DataRow("waitfor delay '00:00:20'", "waitfor delay '00:00:02'; select 5", true)]
    [DataRow("waitfor delay '00:00:20'", "select 5", true)]
    [DataRow("waitfor delay '00:00:20'", "select 5", false)]
    [DataRow("select * from t", "waitfor delay '00:00:02'; select 5", true)]
    [DataRow("select * from t", "select 5", false)]
    public async Task Cancel_BesideACommandBegunSince_EndsItsOwn(string wait, string other, bool cancel)
    {
        foreach (var byReader in (bool[])[false, true])
            await this.CancelBesideAnother(wait, other, cancel, byReader);
    }

    private async Task CancelBesideAnother(string wait, string other, bool cancel, bool byReader)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (i int); create table marks (i int)");
        using var blocker = simulation.CreateOpenConnection();
        _ = blocker.CreateCommand("begin tran; insert t values (1)").ExecuteNonQuery();
        using var connection = simulation.CreateOpenConnection();
        var ended = connection.CreateCommand($"waitfor delay '00:00:00.200'; {wait}; insert marks values (1)");
        ended.CommandTimeout = cancel ? 0 : 1;
        var first = Task.Run(
            () =>
            {
                if (byReader)
                    ended.ExecuteReader().Dispose();
                else
                    _ = ended.ExecuteNonQuery();
            },
            TestContext.CancellationToken);
        await simulation.AwaitRequest(first, "session_id <> @@spid", TestContext.CancellationToken);
        var second = Task.Run(() => connection.CreateCommand(other).ExecuteScalar(), TestContext.CancellationToken);
        await Task.Delay(600, TestContext.CancellationToken);
        var stopping = System.Diagnostics.Stopwatch.StartNew();
        if (cancel)
            ended.Cancel();
        AreEqual(cancel ? 0 : -2, ((SimulatedSqlException)await ThrowsAsync<DbException>(() => first)).Number);
        IsLessThan(5_000, stopping.ElapsedMilliseconds);
        AreEqual(5, await second);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from marks"));
    }

    /// <summary>A command answering another's message, from its handler, takes nothing of the other's cancellation or time.</summary>
    [TestMethod]
    [DataRow("waitfor delay '00:00:20'", true)]
    [DataRow("waitfor delay '00:00:20'", false)]
    [DataRow("select * from t", true)]
    [DataRow("select * from t", false)]
    public async Task Cancel_AfterACommandFromItsMessageHandler_StillEndsIt(string wait, bool cancel)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (i int)");
        using var blocker = simulation.CreateOpenConnection();
        _ = blocker.CreateCommand("begin tran; insert t values (1)").ExecuteNonQuery();
        using var connection = simulation.CreateDbConnection();
        object? answered = null;
        connection.InfoMessage += (_, _) => answered = connection.CreateCommand("select 5").ExecuteScalar();
        connection.Open();
        var command = connection.CreateCommand($"raiserror('x', 1, 1) with nowait; {wait}; select 2");
        command.CommandTimeout = cancel ? 0 : 1;
        var running = Task.Run(command.ExecuteScalar, TestContext.CancellationToken);
        await Task.Delay(500, TestContext.CancellationToken);
        var stopping = System.Diagnostics.Stopwatch.StartNew();
        if (cancel)
            command.Cancel();
        AreEqual(cancel ? 0 : -2, ((SimulatedSqlException)await ThrowsAsync<DbException>(() => running)).Number);
        IsLessThan(5_000, stopping.ElapsedMilliseconds);
        AreEqual(5, answered);
    }

    /// <summary>However commands of several threads fall beside one another, a cancelled one says so, and no other ends early.</summary>
    [TestMethod]
    public async Task Cancel_AmongManyThreads_ReachesWhatItMeans()
    {
        using var connection = new Simulation().CreateOpenConnection();
        var until = System.Diagnostics.Stopwatch.StartNew();
        await Task.WhenAll(Enumerable.Range(0, 6).Select(thread => Task.Run(
            () =>
            {
                var random = new Random(thread);
                while (until.ElapsedMilliseconds < 1500)
                {
                    var cancelled = random.Next(3) == 0;
                    var command = connection.CreateCommand(cancelled ? "waitfor delay '00:00:20'; select 1" : "waitfor delay '00:00:00.005'; select 1");
                    command.CommandTimeout = 10;
                    using var timer = cancelled ? new Timer(static state => ((DbCommand)state!).Cancel(), command, random.Next(1, 20), 5) : null;
                    object? Run()
                    {
                        if (random.Next(2) == 0)
                            return command.ExecuteScalar();
                        using var reader = command.ExecuteReader();
                        return reader.Read() ? reader[0] : null;
                    }
                    if (cancelled)
                        AreEqual(0, ((SimulatedSqlException)Throws<DbException>(() => Run())).Number);
                    else
                        AreEqual(1, Run());
                }
            },
            TestContext.CancellationToken)));
    }

    /// <summary>
    /// A command that is cancelled or times out behind rows its reader has read
    /// raises it from the <c>Read</c> past the last of them, rather than ending
    /// there as if the batch were over (probed 2026-12-27 with SqlClient 8.0.0).
    /// </summary>
    [TestMethod]
    [DataRow("waitfor delay '00:00:20'", false)]
    [DataRow("waitfor delay '00:00:20'; select 7", true)]
    [DataRow("declare @i int = 0; while @i < 2000000000 set @i += 1; select 7", true)]
    [DataRow("declare @i int = 0; while @i < 2000000000 set @i += 1", false)]
    public void ReadingOn_ACancelOrTimeout_IsRaised(string rest, bool cancel)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand($"select value from generate_series(1, 100000); {rest}");
        command.CommandTimeout = cancel ? 0 : 1;
        using var reader = command.ExecuteReader();
        using var cancelling = cancel ? new Timer(_ => command.Cancel(), null, 500, Timeout.Infinite) : null;
        var rows = 0;
        var raised = Throws<SimulatedSqlException>(() =>
        {
            while (reader.Read())
                rows++;
        });
        AreEqual(cancel ? 0 : -2, raised.Number);
        AreEqual(100_000, rows);
        IsFalse(reader.NextResult());
        reader.Close();
        AreEqual("ok", connection.CreateCommand("select 'ok'").ExecuteScalar());
    }

    /// <summary>A cancel is raised once, by the call that meets it, a <c>SingleRow</c> reader's second <c>Read</c> included.</summary>
    [TestMethod]
    [DataRow(CommandBehavior.Default)]
    [DataRow(CommandBehavior.SingleRow)]
    public void ReadingOn_ACancel_IsRaisedOnce(CommandBehavior behavior)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select value from generate_series(1, 100000)");
        using var reader = command.ExecuteReader(behavior);
        IsTrue(reader.Read());
        command.Cancel();
        AreEqual(0, Throws<SimulatedSqlException>(() =>
        {
            while (reader.Read())
            {
            }
        }).Number);
        IsFalse(reader.Read());
        IsFalse(reader.NextResult());
        reader.Close();
    }

    /// <summary>
    /// <c>Close</c> reads past the rest of the batch and raises its timeout,
    /// the reader closed all the same, where <c>Dispose</c> and closing the
    /// connection keep it to themselves (probed 2026-12-27 with SqlClient
    /// 8.0.0).
    /// </summary>
    [TestMethod]
    public void ClosingAReader_WhoseBatchTimesOut()
    {
        using var connection = new Simulation().CreateOpenConnection();
        DbDataReader Begin()
        {
            var command = connection.CreateCommand("select value from generate_series(1, 100000); waitfor delay '00:00:20'");
            command.CommandTimeout = 1;
            var reader = command.ExecuteReader();
            IsTrue(reader.Read());
            return reader;
        }

        var closed = Begin();
        AreEqual(-2, Throws<SimulatedSqlException>(closed.Close).Number);
        IsTrue(closed.IsClosed);
        Begin().Dispose();
        _ = Begin();
        connection.Close();
    }

    /// <summary>
    /// A token that fires while <c>ReadAsync</c> or <c>NextResultAsync</c> runs
    /// the batch on ends it: the first as a cancelled task, the second with the
    /// command's own error (probed 2026-12-27 with SqlClient 8.0.0).
    /// </summary>
    [TestMethod]
    public async Task ReadingOnAsynchronously_ATokenThatFires()
    {
        using var connection = new Simulation().CreateOpenConnection();
        const string text = "select value from generate_series(1, 100000); waitfor delay '00:00:20'; select 1";
        using (var token = new CancellationTokenSource(TimeSpan.FromMilliseconds(500)))
        using (var reader = connection.CreateCommand(text).ExecuteReader())
        {
            _ = await ThrowsAsync<OperationCanceledException>(async () =>
            {
                while (await reader.ReadAsync(token.Token))
                {
                }
            });
        }

        using (var token = new CancellationTokenSource(TimeSpan.FromMilliseconds(500)))
        using (var reader = connection.CreateCommand(text).ExecuteReader())
        {
            AreEqual(0, (await ThrowsAsync<SimulatedSqlException>(() => reader.NextResultAsync(token.Token))).Number);
            _ = await ThrowsAsync<OperationCanceledException>(() => reader.ReadAsync(token.Token));
        }

        AreEqual("ok", connection.CreateCommand("select 'ok'").ExecuteScalar());
    }

    /// <summary>A transaction begun and ended beside a close either happens or is refused as SqlClient's is.</summary>
    [TestMethod]
    public void Close_AsATransactionBeginsAndEnds_LeavesNothing()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (i int)");
        using var connection = simulation.CreateOpenConnection();
        var failures = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var done = false;
        var other = new Thread(() =>
        {
            while (!Volatile.Read(ref done))
            {
                try
                {
                    using var transaction = connection.BeginTransaction();
                    if (Environment.TickCount % 2 == 0)
                        transaction.Commit();
                    else
                        transaction.Rollback();
                }
                catch (InvalidOperationException refused) when (refused.Message is "Invalid operation. The connection is closed." or "This SqlTransaction has completed; it is no longer usable.")
                {
                }
                catch (Exception failure)
                {
                    failures.Enqueue(failure);
                }
            }
        });
        other.Start();
        for (var i = 0; i < 2000; i++)
        {
            connection.Close();
            connection.Open();
        }
        Volatile.Write(ref done, true);
        other.Join();
        IsEmpty(failures, failures.FirstOrDefault()?.ToString());
        connection.Close();
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.dm_tran_locks where request_session_id <> @@spid"));
    }

    /// <summary>A command is cancelled however little of it had begun: the cancel once met the source of the one before.</summary>
    [TestMethod]
    public async Task Close_AsACommandBegins_StillEndsIt()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (i int)");
        for (var round = 0; round < 40; round++)
        {
            using var connection = simulation.CreateOpenConnection();
            using var started = new ManualResetEventSlim();
            var running = Task.Run(() =>
            {
                started.Set();
                _ = connection.CreateCommand("waitfor delay '00:00:20'; insert t values (1)").ExecuteNonQuery();
            }, TestContext.CancellationToken);
            started.Wait(TestContext.CancellationToken);
            Thread.SpinWait(round * 50);
            connection.Close();
            _ = await ThrowsAsync<Exception>(() => running);
        }
        AreEqual(0, simulation.ExecuteScalar("select count(*) from t"));
    }

    /// <summary>A parameter whose type came from its value keeps it once the batch has left NULL there, until it is given another.</summary>
    [TestMethod]
    public void Output_LeftNull_KeepsTheTypeItsValueGave()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("set @p = null");
        var parameter = Output(command, "@p", ParameterDirection.InputOutput, 5);
        for (var run = 0; run < 3; run++)
        {
            _ = command.ExecuteNonQuery();
            AreEqual(DBNull.Value, parameter.Value);
            AreEqual(DbType.Int32, parameter.DbType);
        }
        parameter.Value = "x";
        AreEqual(DbType.String, parameter.DbType);
    }

    /// <summary>
    /// SqlClient declares a parameter without a size by the value it was given,
    /// and asks it back at the length of what it sends, one character of an
    /// output parameter (probed 2026-12-30 with SqlClient 8.0.0).
    /// </summary>
    [TestMethod]
    [DataRow(ParameterDirection.Output, "xy", 0, "ab|a")]
    [DataRow(ParameterDirection.InputOutput, "xy", 0, "ab|ab")]
    [DataRow(ParameterDirection.Output, "xy", 4, "abcd|abcd")]
    [DataRow(ParameterDirection.Output, "", 0, "abcdef|a")]
    [DataRow(ParameterDirection.InputOutput, 7L, 0, "abcdef|a")]
    public void Output_WithoutASize_IsReturnedAtTheLengthSent(ParameterDirection direction, object value, int size, string expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("set @p = 'abcdef'; select @p");
        var parameter = Output(command, "@p", direction, value);
        parameter.DbType = DbType.String;
        parameter.Size = size;
        AreEqual(expected, $"{command.ExecuteScalar()}|{parameter.Value}");
    }

    [TestMethod]
    public void Output_OfACommandNeverSent_StaysAsItWas()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("set @o = 3");
        var output = Output(command, "@o", ParameterDirection.Output, 99);
        var bad = Output(command, "@b", ParameterDirection.Input, "x");
        bad.DbType = DbType.Int32;
        _ = Throws<Exception>(() => command.ExecuteNonQuery());
        AreEqual(99, output.Value);
    }

    [TestMethod]
    public void AddRange_OfAnotherTypeAmongThem_AddsNone()
    {
        using var command = new Simulation().CreateDbConnection().CreateCommand();
        var parameter = command.CreateParameter();
        _ = Throws<InvalidCastException>(() => command.Parameters.AddRange(new object[] { parameter, "x" }));
        AreEqual(0, command.Parameters.Count);
        _ = command.Parameters.Add(parameter);
    }

    /// <summary>Whether another command may run beside a reader not yet closed is the connection string's to say, a string never set asking for it.</summary>
    [TestMethod]
    [DataRow(null, false)]
    [DataRow("Server=x;MultipleActiveResultSets=true", false)]
    [DataRow("Server=x;Multiple Active Result Sets='Yes'", false)]
    [DataRow("Server=x;Database=simulated", true)]
    [DataRow("Server=x;MultipleActiveResultSets=False", true)]
    public void OpenReader_RefusesTheRest_UnlessTheConnectionAsksForMars(string? connectionString, bool refuses)
    {
        using var connection = new Simulation().CreateDbConnection();
        if (connectionString is not null)
            connection.ConnectionString = connectionString;
        connection.Open();
        foreach (var beside in (Action[])
        [
            () => connection.CreateCommand("select 2").ExecuteScalar(),
            () => connection.CreateCommand("select 2").ExecuteReader().Dispose(),
            () => connection.CreateCommand("print 'x'").ExecuteNonQuery(),
            () => connection.ChangeDatabase("simulated"),
        ])
        {
            using (var reader = connection.CreateCommand("select 1").ExecuteReader())
            {
                while (reader.Read())
                {
                }
                AreEqual(refuses ? "There is already an open DataReader associated with this Connection which must be closed first." : "", Refusal(beside));
            }
            beside();
        }
        using var own = connection.CreateCommand("select 1");
        using (own.ExecuteReader())
            AreEqual($"There is already an open DataReader associated with this {(refuses ? "Connection" : "Command")} which must be closed first.", Refusal(() => own.ExecuteScalar()));
        AreEqual(1, own.ExecuteScalar());
    }

    [TestMethod]
    public void OpenReader_WithoutMars_RefusesTheTransactionsRequests()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.ConnectionString = "Server=x";
        connection.Open();
        const string refused = "There is already an open DataReader associated with this Connection which must be closed first.";
        using (connection.CreateCommand("select 1").ExecuteReader())
            AreEqual(refused, Refusal(() => connection.BeginTransaction()));
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand("select 1");
        command.Transaction = transaction;
        using (command.ExecuteReader())
        {
            AreEqual(refused, Refusal(transaction.Commit));
            AreEqual(refused, Refusal(transaction.Rollback));
            AreEqual(refused, Refusal(() => transaction.Save("s")));
            AreEqual(refused, Refusal(transaction.Dispose));
        }
        transaction.Commit();
    }

    private static string Refusal(Action action)
    {
        try
        {
            action();
            return "";
        }
        catch (InvalidOperationException refused)
        {
            return refused.Message;
        }
    }

    // ---- messages and errors among results ----

    /// <summary>
    /// Which of a batch's messages a caller hears of, and what an exception
    /// carries, by how far it reads: <c>one</c> row, every row and the
    /// <c>next</c> result, or a scalar.
    /// </summary>
    [TestMethod]
    [DataRow("one", "print 'a'; select 1; print 'b'; select 2; print 'c'", "a")]
    [DataRow("next", "print 'a'; select 1; print 'b'; select 2; print 'c'", "a b")]
    [DataRow("scalar", "print 'a'; select 1; print 'b'; select 2; print 'c'", "a b c =1")]
    [DataRow("one", "print 'a'; raiserror('e', 16, 1); print 'c'; select 1", "a !e+c")]
    [DataRow("scalar", "print 'a'; raiserror('e', 16, 1); print 'c'; select 1", "a !e+c")]
    [DataRow("one", "select 1; print 'a'; raiserror('e', 16, 1); print 'c'", "")]
    [DataRow("next", "select 1; print 'a'; raiserror('e', 16, 1); print 'c'", "a !e")]
    [DataRow("scalar", "select 1; print 'a'; raiserror('e', 16, 1); print 'c'; raiserror('f', 16, 1)", "a !e")]
    [DataRow("scalar", "select 1 where 1 = 0; raiserror('e', 16, 1)", "!e")]
    public void Messages_ByHowFarTheCallerReads(string how, string batch, string expected)
    {
        using var connection = Open();
        var heard = new List<string>();
        connection.InfoMessage += (_, e) => heard.Add(e.Message);
        using var command = connection.CreateCommand(batch);
        try
        {
            if (how == "scalar")
            {
                heard.Add("=" + command.ExecuteScalar());
            }
            else
            {
                using var reader = command.ExecuteReader();
                _ = reader.Read();
                if (how == "next")
                {
                    while (reader.Read())
                    {
                    }
                    _ = reader.NextResult();
                }
            }
        }
        catch (SimulatedSqlException raised)
        {
            heard.Add("!" + string.Join('+', raised.Errors.Select(static error => error.Message)));
        }
        AreEqual(expected, string.Join(' ', heard));
    }

    /// <summary>A <c>RAISERROR … WITH NOWAIT</c> hands the client what ran before it while the batch goes on.</summary>
    [TestMethod]
    [DataRow("select 1; raiserror('a', 0, 1) with nowait; waitfor delay '0:1:0'")]
    [DataRow("exec('select 1; raiserror(''a'', 0, 1) with nowait; waitfor delay ''0:1:0''')")]
    public void NoWait_DeliversWhatRanBeforeIt(string batch)
    {
        using var connection = Open();
        using var command = connection.CreateCommand(batch);
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        command.Cancel();
    }

    [TestMethod]
    public void NoWait_ReachesAScalarsCallerAtOnce()
    {
        using var connection = Open();
        using var command = connection.CreateCommand("raiserror('a', 0, 1) with nowait; waitfor delay '0:1:0'");
        connection.InfoMessage += (_, _) => command.Cancel();
        _ = Throws<SimulatedSqlException>(command.ExecuteScalar);
    }

    /// <summary>KeyInfo and SchemaOnly put their SET statements around the command's text, as SqlClient does (compared 2026-12-29 with SqlClient 8.0.0).</summary>
    [TestMethod]
    [DataRow(CommandBehavior.KeyInfo, "create procedure p as select 1", 111)]
    [DataRow(CommandBehavior.SchemaOnly, "create procedure p as select 1", 111)]
    [DataRow(CommandBehavior.KeyInfo, "sp_who", 102)]
    [DataRow(CommandBehavior.SchemaOnly, "selec 1", 102)]
    [DataRow(CommandBehavior.KeyInfo, "select 1 a union", 156)]
    public void KeyInfoAndSchemaOnly_WrapTheText(CommandBehavior behavior, string text, int number)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand(text);
        AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => command.ExecuteReader(behavior)).Number);
        AreEqual(text, command.CommandText);
    }

    /// <summary>A SchemaOnly batch that doesn't reach its end leaves the session under FMTONLY (compared 2026-12-29 with SqlClient 8.0.0).</summary>
    [TestMethod]
    [DataRow("select 1 a", false, 5)]
    [DataRow("select 1 a -- x", false, null)]
    [DataRow("select 1 a -- x", true, 5)]
    [DataRow("declare @i int; select @i = convert(int, 'x')", false, null)]
    [DataRow("declare @i int; select @i = convert(int, 'x')", true, 5)]
    public void SchemaOnly_TakesItsOptionBackAtTheBatchsEnd(string text, bool parameterized, int? after)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand(text);
        if (parameterized)
            _ = command.Parameters.Add(new SimulatedDbParameter { ParameterName = "@p", Value = 1 });
        try
        {
            using var reader = command.ExecuteReader(CommandBehavior.SchemaOnly);
            IsFalse(reader.Read());
        }
        catch (SimulatedSqlException error)
        {
            AreEqual(245, error.Number);
        }
        using var next = connection.CreateCommand("select 5");
        AreEqual(after, next.ExecuteScalar());
    }

    /// <summary>The text may change under an open reader, whose batch goes on as it was sent.</summary>
    [TestMethod]
    public void CommandText_ChangedUnderAnOpenReader()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select value from generate_series(1, 20000)\n\n\nselect 1 / 0");
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        command.CommandText = "x";
        while (reader.Read())
        {
        }
        IsTrue(reader.NextResult());
        AreEqual(4, ThrowsExactly<SimulatedSqlException>(() => reader.Read()).LineNumber);
    }

    /// <summary>SingleRow reads past the rest of its result set, but for an error that ends it (compared 2026-12-29 with SqlClient 8.0.0).</summary>
    [TestMethod]
    public void SingleRow_StillThrowsItsResultSetsError()
    {
        using var reader = new Simulation().CreateOpenConnection().CreateCommand("select 1 / (value - 3) a from generate_series(1, 5); select 1 / 0").ExecuteReader(CommandBehavior.SingleRow);
        IsTrue(reader.Read());
        _ = ThrowsExactly<SimulatedSqlException>(() => reader.Read());
        AreEqual(1, reader.FieldCount);
        IsFalse(reader.Read());
        IsFalse(reader.NextResult());
    }
}
