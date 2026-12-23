using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What building a statistic reads off its table's rows, which no public
/// surface reports: the simulator builds one while a query parses, outside the
/// statement whose <c>STATISTICS IO</c> would count it.
/// </summary>
[TestClass]
public sealed class StatisticsBuildTests
{
    [TestMethod]
    public void CreateStatistics_ReadsNoLobPageOfAColumnItDoesNotCover()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        Execute(connection, """
            create table t (k int not null, v varchar(max));
            insert t values (1, replicate(cast('x' as varchar(max)), 9000)), (2, replicate(cast('y' as varchar(max)), 9000)), (1, 'z')
            """);
        var heap = connection.CurrentDatabase.Schemas["dbo"].HeapTables["t"].Heap;
        var before = heap.LobPagesRead;

        Execute(connection, "create statistics s on t (k)");

        AreEqual(before, heap.LobPagesRead);
    }

    private static void Execute(SimulatedDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
    }
}
