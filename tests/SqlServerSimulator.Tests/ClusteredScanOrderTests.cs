using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A scan of a table with a clustered index reads its rows in that index's key
/// order, so a query with no ORDER BY — and the rows a TOP without one keeps,
/// and the rows an UPDATE / DELETE walks — follows the key rather than the order
/// the rows were written in; a heap keeps write order. Every expectation
/// probed 2026-09-26 against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class ClusteredScanOrderTests
{
    private static string Column(Simulation simulation, string sql)
    {
        using var reader = simulation.ExecuteReader(sql);
        var values = new List<string>();
        while (reader.Read())
            values.Add($"{reader.GetValue(0)}");
        return string.Join(",", values);
    }

    [TestMethod]
    [DataRow("create table t (a int primary key); insert t values (2), (1), (3)", "select a from t", "1,2,3")]
    [DataRow("create table t (a int primary key nonclustered, b int); insert t values (2, 1), (1, 1), (3, 1)", "select a from t where b = 1", "2,1,3")]
    [DataRow("create table t (a int); insert t values (2), (1), (3)", "select a from t", "2,1,3")]
    [DataRow("create table t (a int primary key, b int); insert t values (5, 1), (3, 2), (9, 3)", "select top 1 a from t", "3")]
    [DataRow("create table t (a varchar(10) primary key); insert t values ('m'), ('b'), ('z'), ('a'); delete t where a = 'b'; insert t values ('c')", "select a from t", "a,c,m,z")]
    [DataRow("create table t (a int, b int, primary key (b, a)); insert t values (1, 2), (2, 1), (0, 2)", "select a from t", "2,0,1")]
    [DataRow("create table t (a int not null, b int); create clustered index cx on t (b); insert t values (1, 3), (2, null), (3, 1)", "select a from t", "2,3,1")]
    [DataRow("create table t (d int not null, n int, constraint pk primary key (d desc)); insert t values (1, 1), (2, 2), (3, 3)", "select n from t", "3,2,1")]
    [DataRow("create table t (s varchar(10) collate Latin1_General_CS_AS primary key, n int); insert t values ('b', 1), ('B', 2), ('a', 3), ('A', 4)", "select n from t", "3,4,1,2")]
    public void Scan_FollowsTheClusteredKey(string setup, string query, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(setup);
        AreEqual(expected, Column(simulation, query));
    }

    /// <summary>
    /// A read under row versioning follows the key too, a row another session
    /// has moved or deleted since where its version's key goes (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 1", "10,20,30,40,50")]
    [DataRow("update t set k = 45 where k = 10", "10,20,30,40,50")]
    [DataRow("update t set k = 100 - k", "10,20,30,40,50")]
    [DataRow("delete t where k = 30; insert t values (35, 'new')", "10,20,30,40,50")]
    public void VersionedScan_FollowsTheClusteredKey(string open, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("alter database current set read_committed_snapshot on");
        _ = simulation.ExecuteNonQuery("create table t (k int primary key, s varchar(9)); insert t values (50, 'a'), (20, 'b'), (40, 'c'); insert t values (10, 'd'), (30, 'e')");
        AreEqual(expected, Column(simulation, "select k from t"));
        using var writer = simulation.CreateOpenConnection();
        using var transaction = writer.BeginTransaction();
        using var writing = writer.CreateCommand(open);
        writing.Transaction = transaction;
        _ = writing.ExecuteNonQuery();
        AreEqual(expected, Column(simulation, "select k from t"));
        AreEqual(expected[..5], Column(simulation, "select top 2 k from t"));
    }

    /// <summary>A snapshot's rows follow the key where the rows standing since lie in its order and they didn't.</summary>
    [TestMethod]
    [DataRow("k int primary key", "(30), (10), (20)", "update t set k = 5 where k = 30", "10,20,30")]
    [DataRow("k int primary key", "(2), (1), (3)", "update t set k = case k when 1 then 2 when 2 then 1 else k end", "1,2,3")]
    [DataRow("k int not null, primary key (k desc)", "(10), (30), (20)", "update t set k = 40 where k = 10", "30,20,10")]
    [DataRow("k int null, index c clustered (k)", "(3), (null), (2)", "delete t where k = 3", "NULL,2,3")]
    public void SnapshotOfRowsMovedSince_FollowsTheClusteredKey(string columns, string rows, string since, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("alter database current set allow_snapshot_isolation on");
        _ = simulation.ExecuteNonQuery($"create table t ({columns}); insert t values {rows}");
        using var reader = simulation.CreateOpenConnection();
        using var command = reader.CreateCommand("set transaction isolation level snapshot; begin transaction; select count(*) from t");
        AreEqual(3, command.ExecuteScalar());
        _ = simulation.ExecuteNonQuery(since);
        command.CommandText = "select k from t";
        using var read = command.ExecuteReader();
        var keys = new List<string>();
        while (read.Read())
            keys.Add(read.IsDBNull(0) ? "NULL" : read.GetInt32(0).ToString(System.Globalization.CultureInfo.InvariantCulture));
        AreEqual(expected, string.Join(",", keys));
    }

    [TestMethod]
    public void TableVariable_ScansByItsKey()
        => AreEqual("1,2", Column(new Simulation(), "declare @t table (a int primary key); insert @t values (2), (1); select a from @t"));

    [TestMethod]
    public void DeleteTop_TakesTheLowestKey()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int primary key); insert t values (3); insert t values (1); delete top (1) from t");
        AreEqual("3", Column(simulation, "select a from t"));
    }

    [TestMethod]
    public void UpdateOutput_FollowsTheKey()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int primary key, b int); insert t values (2, 1), (1, 2)");
        AreEqual("1,2", Column(simulation, "update t set b = b + 10 output inserted.a"));
    }

    [TestMethod]
    public void KeyOrderHoldsAcrossWrites()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int primary key); insert t values (1), (2), (4)");
        AreEqual("1,2,4", Column(simulation, "select a from t"));
        _ = simulation.ExecuteNonQuery("insert t values (3)");
        AreEqual("1,2,3,4", Column(simulation, "select a from t"));
        _ = simulation.ExecuteNonQuery("update t set a = 0 where a = 4");
        AreEqual("0,1,2,3", Column(simulation, "select a from t"));
        _ = simulation.ExecuteNonQuery("delete t where a = 0; insert t values (9)");
        AreEqual("1,2,3,9", Column(simulation, "select a from t"));
    }

    // Rolling back a delete of more rows than the seek cache's journal keeps
    // sends the next scan to read the heap's order afresh rather than replay.
    [TestMethod]
    [DataRow("declare @i int = 1; while @i <= 600 begin insert t values (@i); set @i += 1 end")]
    [DataRow("declare @i int = 600; while @i >= 1 begin insert t values (@i); set @i -= 1 end")]
    [DataRow("declare @i int = 1; while @i <= 600 begin insert t values ((@i * 7) % 600 + 1); set @i += 1 end")]
    public void KeyOrderHoldsAcrossARolledBackBulkDelete(string fill)
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        _ = connection.CreateCommand($"create table t (a int primary key); set nocount on; {fill}").ExecuteNonQuery();
        var keyOrder = string.Join(",", Enumerable.Range(1, 600));
        AreEqual(keyOrder, Column(connection, "select a from t"));
        _ = connection.CreateCommand("begin tran; delete t; rollback").ExecuteNonQuery();
        AreEqual(keyOrder, Column(connection, "select a from t"));
    }

    private static string Column(System.Data.Common.DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand(sql);
        using var reader = command.ExecuteReader();
        var values = new List<string>();
        while (reader.Read())
            values.Add($"{reader.GetValue(0)}");
        return string.Join(",", values);
    }
}
