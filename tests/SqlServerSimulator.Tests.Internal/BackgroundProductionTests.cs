using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A statement producing its rows on a thread of its own, as one does whose
/// client reads them while another session holds a lock it may wait for.
/// </summary>
[TestClass]
public sealed class BackgroundProductionTests
{
    private static object? Scalar(SimulatedDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    /// <summary>
    /// A consumer that stops part way through, as the TDS endpoint does for a
    /// client's cancel or its loss, ends the statement with it: left waiting for
    /// a row, its thread took the row's lock when it came free, and kept it for
    /// good.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AbandonedCommand_EndsTheProduction(bool inTransaction)
    {
        var simulation = new Simulation();
        using var writer = simulation.CreateDbConnection();
        writer.Open();
        _ = Scalar(writer, "create table big (a int not null primary key, s char(400)); insert big select value, 'x' from generate_series(1, 3000)");
        _ = Scalar(writer, "begin tran; update big set s = 'y' where a = 2000");
        using var reader = simulation.CreateDbConnection();
        reader.Open();
        reader.FramesEveryStatement = true;
        if (inTransaction)
            _ = Scalar(reader, "set transaction isolation level repeatable read; begin tran");
        using var command = reader.CreateCommand();
        command.CommandText = "select * from big";
        command.CommandTimeout = 0;
        command.StreamsResultRows = true;
        using (var outcomes = simulation.CreateResultSetsForCommand(command).GetEnumerator())
        {
            IsTrue(outcomes.MoveNext());
            var result = (SimulatedSqlResultSet)outcomes.Current;
            result.Stream!.FramesPackets = true;
            result.Stream.Pull = () => _ = outcomes.MoveNext();
            var rows = result.CreateClientCursor();
            for (var row = 1; row < 2000; row++)
                IsTrue(rows.MoveNext());
            IsTrue(SpinWait.SpinUntil(() => reader.BackgroundProduction is not null && (int)Scalar(writer, "select count(*) from sys.dm_exec_requests where wait_type like 'LCK%'")! == 1, 10_000));
        }
        IsNull(reader.BackgroundProduction);
        if (inTransaction)
            _ = Scalar(reader, "rollback");
        _ = Scalar(writer, "commit");
        AreEqual(0, Scalar(writer, "select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
        AreEqual(3000, Scalar(writer, "set lock_timeout 0; update big set s = 'z'; select @@rowcount"));
    }

    /// <summary>
    /// Two results of one connection read in turn, each producing ahead of its
    /// reader, produce one at a time: side by side they let go of each other's
    /// locks, or kept them for good.
    /// </summary>
    [TestMethod]
    public void TwoReadersInTurn_ProduceOneAtATime()
    {
        var simulation = new Simulation();
        using var writer = simulation.CreateDbConnection();
        writer.Open();
        _ = Scalar(writer, "create table big (a int not null primary key, s char(400)); insert big select value, 'x' from generate_series(1, 3000); create table z (a int); insert z values (1)");
        _ = Scalar(writer, "begin tran; update z set a = 2");
        for (var round = 0; round < 20; round++)
        {
            using var connection = simulation.CreateDbConnection();
            connection.Open();
            using var first = connection.CreateCommand();
            using var second = connection.CreateCommand();
            first.CommandText = second.CommandText = "select a, s from big";
            using var one = first.ExecuteReader();
            using var other = second.ExecuteReader();
            var (oneRow, otherRow) = (0, 0);
            while (oneRow < 3000 || otherRow < 3000)
            {
                for (var i = 0; i < 40 && one.Read(); i++)
                    AreEqual(++oneRow, one.GetInt32(0));
                for (var i = 0; i < 40 && other.Read(); i++)
                    AreEqual(++otherRow, other.GetInt32(0));
            }
        }
        _ = Scalar(writer, "commit");
        AreEqual(0, Scalar(writer, "select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
    }
}
