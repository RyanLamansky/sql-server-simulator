using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Internal-only: a scan in key order reads its rows again when a key was put
/// back since it read them, though the heap stands as it did, and goes on. A
/// rollback counts the key it put back
/// (<see cref="Storage.HeapTable.KeysPutBack"/>) a moment after the heap's
/// generation moves, and a scan reading its rows between the two finds exactly
/// that, which no public call can bring about at will.
/// </summary>
[TestClass]
public sealed class KeyOrderScanTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(30000)]
    [DataRow("select k from t order by k")]
    [DataRow("select k from t order by k desc")]
    [DataRow("select k from t order by k offset 0 rows")]
    public void KeyPutBack_WithNoWriteSinceTheRowsWereRead_ReadsOn(string read)
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        using (var setup = connection.CreateCommand())
        {
            setup.CommandText = "create table t (k int not null primary key, p char(2000) not null default 'x'); insert t (k) select value from generate_series(1, 200)";
            _ = setup.ExecuteNonQuery();
        }
        var table = connection.CurrentDatabase.Schemas[Database.DefaultSchemaName].HeapTables["t"];
        using var command = connection.CreateCommand();
        command.CommandText = read;
        using var reader = command.ExecuteReader();
        var rows = 0;
        while (reader.Read())
        {
            if (rows++ % 20 == 0)
                _ = Interlocked.Increment(ref table.KeysPutBack);
        }
        AreEqual(200, rows);
    }

    /// <summary>
    /// A write notes the key it is about to take away before it does, so a scan
    /// can read the note while the row still stands and find it gone when it
    /// gets there: it waits for the key all the same. The count of notes set
    /// back stands for a note read that early.
    /// </summary>
    [TestMethod]
    [Timeout(30000)]
    public async Task KeyNotedBeforeItGoes_IsWaitedForWhereItStood()
    {
        var simulation = new Simulation();
        SimulatedDbConnection Open()
        {
            var connection = simulation.CreateDbConnection();
            connection.Open();
            return connection;
        }
        static object? Run(SimulatedDbConnection connection, string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return command.ExecuteScalar();
        }
        using var writer = Open();
        using var scanner = Open();
        _ = Run(writer, "create table t (k int not null primary key, p char(2000) not null default 'x'); insert t (k) select value from generate_series(1, 2000)");
        var table = writer.CurrentDatabase.Schemas[Database.DefaultSchemaName].HeapTables["t"];
        _ = Run(writer, "begin tran; update t set p = 'y' where k = 1500");
        using var command = scanner.CreateCommand();
        // Wide enough that it is sent as it is read.
        command.CommandText = "select k, p from t order by k";
        using var reader = command.ExecuteReader();
        for (var row = 0; row < 20; row++)
            IsTrue(reader.Read());
        var noted = table.RowsSuperseded;
        _ = Run(writer, "delete t where k = 1500");
        table.RowsSuperseded = noted;
        var rest = Task.Run(() =>
        {
            var rows = 0;
            while (reader.Read())
                rows++;
            return rows;
        }, this.TestContext.CancellationToken);
        using (var observer = Open())
        {
            while (!rest.IsCompleted && Run(observer, "select count(*) from sys.dm_os_waiting_tasks where wait_type like 'LCK[_]%'") is 0)
                await Task.Delay(5, this.TestContext.CancellationToken);
        }
        IsFalse(rest.IsCompleted);
        _ = Run(writer, "rollback");
        AreEqual(1980, await rest);
    }
}
