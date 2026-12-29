using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A key an open transaction deletes, or moves its row off, stays in real's
/// index as a ghost under that transaction's X, however many times the
/// transaction moves the row on: whatever reaches the key waits there, and
/// finds the row back under it when the transaction rolls back (probed
/// 2026-12-24 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class UncommittedKeyMoveTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Simulation Rows()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null, w int not null, index ix (w)); insert t values (1, 1, 1), (5, 5, 5), (9, 9, 9), (12, 12, 12)");
        return sim;
    }

    private const string List = "select string_agg(concat(k, ':', v), ',') within group (order by k) from t";

    [TestMethod]
    [DataRow("update t set k = 50 where k = 1; update t set k = 60 where k = 50", "update t set v = 100 where k = 1; select @@rowcount")]
    [DataRow("update t set k = 50 where k = 1; update t set k = 60 where k = 50", "update t set v = 100 from t join (values (1)) s (k) on s.k = t.k; select @@rowcount")]
    [DataRow("update t set k = 50 where k = 1; delete t where k = 50", "update t set v = 100 where k = 1; select @@rowcount")]
    [DataRow("update t set w = 50 where k = 1; update t set w = 60 where k = 1", "update t set v = 100 where w = 1; select @@rowcount")]
    [DataRow("update t set w = 50 where k = 1; update t set w = 60 where k = 1", "merge t using (values (1)) s (w) on t.w = s.w when matched then update set v = 100; select @@rowcount")]
    [DataRow("update t set v = 50 where k = 1; update t set v = 60 where k = 1", "update t set v = 100 from t join (values (1)) s (k) on s.k = t.k where t.v = 1; select @@rowcount")]
    [DataRow("update t set v = 50 where k = 1; delete t where k = 1", "update t set v = 100 where v = 1; select @@rowcount")]
    public async Task WriteOfARowWrittenTwice_WaitsAndLands(string twice, string write)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; " + twice).ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, write, TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(1, (await blocked).Single());
        AreEqual("1:100,5:5,9:9,12:12", sim.ExecuteScalar(List));
    }

    /// <summary>The insert let through here left two rows with one primary key once the move rolled back.</summary>
    [TestMethod]
    [DataRow("update t set k = 50 where k = 1; update t set k = 60 where k = 50", "rollback", 1)]
    [DataRow("update t set k = 50 where k = 1; delete t where k = 50", "rollback", 1)]
    [DataRow("update t set k = 50 where k = 1; save tran s; update t set k = 60 where k = 50", "rollback tran s; commit", 50)]
    public async Task InsertOfAKeyMovedTwice_WaitsAndFindsItTaken(string twice, string end, int key)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; " + twice).ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, $"insert t values ({key}, 0, 0)", TestContext.CancellationToken);
        _ = holder.CreateCommand(end).ExecuteNonQuery();
        AreEqual(2627, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual(4, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public async Task ReferenceToAKeyMovedTwice_WaitsForIt()
    {
        var sim = Rows();
        _ = sim.ExecuteNonQuery("create table c (k int not null references t (k))");
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set k = 50 where k = 1; update t set k = 60 where k = 50").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, "insert c values (1); select @@rowcount", TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(1, (await blocked).Single());
    }

    /// <summary>
    /// A key over a computed column that isn't stored stands in no image of the
    /// row, and a rollback of its row's writes undoes them all the same.
    /// </summary>
    [TestMethod]
    [DataRow("create index ic on t (c)")]
    [DataRow("alter table t add constraint uc unique (c)")]
    public void RollbackUnderAKeyOnAnUnstoredColumn_UndoesEveryWrite(string key)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (k int not null primary key, a int not null, c as (a * 2)); insert t values (1, 1), (2, 2), (3, 3)", key);
        AreEqual("1:1,2:2,3:3 0", sim.ExecuteScalar("begin tran; update t set a = a + 100; update t set a = a + 100 where k = 1; delete t where k = 2; rollback; select concat(string_agg(concat(k, ':', a), ',') within group (order by k), ' ', @@trancount) from t"));
        AreEqual("1:5,2:2,3:3", sim.ExecuteScalar("begin tran; update t set a = 5 where k = 1; save tran s; update t set a = 6 where k = 1; rollback tran s; commit; select string_agg(concat(k, ':', a), ',') within group (order by k) from t"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
    }

    /// <summary>
    /// A rollback to a savepoint brings back the row as an earlier write of the
    /// same transaction left it, which a write judging that value waits for.
    /// </summary>
    [TestMethod]
    [DataRow("delete t where k = 1", "delete t where v = 7; select @@rowcount", "5:5,9:9,12:12")]
    [DataRow("delete t where k = 1", "update t set v = 70 where v = 7; select @@rowcount", "1:70,5:5,9:9,12:12")]
    [DataRow("update t set v = 8 where k = 1; delete t where k = 1", "delete t where v = 7; select @@rowcount", "5:5,9:9,12:12")]
    [DataRow("update t set v = 8 where k = 1; update t set v = 9 where k = 1; delete t where k = 1", "update t set v = 70 where v = 7; select @@rowcount", "1:70,5:5,9:9,12:12")]
    public async Task WriteOfAValueASavepointRestores_WaitsForIt(string past, string write, string expected)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = 7 where k = 1; save tran s; " + past).ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, write, TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback tran s; commit").ExecuteNonQuery();
        AreEqual(1, (await blocked).Single());
        AreEqual(expected, sim.ExecuteScalar(List));
    }

    /// <summary>
    /// A read in key order waits at the key's place in the order, and returns
    /// its rows sorted whichever way the write ends.
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    [DataRow("delete t where k = 1", "k", "rollback", "1,5,9,12")]
    [DataRow("delete t where k = 1", "k", "commit", "5,9,12")]
    [DataRow("delete t where k = 12", "k", "rollback", "1,5,9,12")]
    [DataRow("delete t where k = 5", "k desc", "rollback", "12,9,5,1")]
    [DataRow("delete t where k = 5", "w", "rollback", "1,5,9,12")]
    [DataRow("delete t where k = 5; insert t values (5, 50, 5)", "k", "rollback", "1,5,9,12")]
    [DataRow("delete t where k = 5; insert t values (5, 50, 5)", "k", "commit", "1,5,9,12")]
    [DataRow("update t set k = 6 where k = 1", "k", "rollback", "1,5,9,12")]
    [DataRow("update t set k = 6 where k = 1", "k", "commit", "5,6,9,12")]
    [DataRow("update t set k = 6 where k = 1", "k", "update t set k = 20 where k = 6; commit", "5,9,12,20")]
    [DataRow("update t set k = 2 where k = 9", "k", "rollback", "1,5,9,12")]
    [DataRow("update t set k = 90 where k = 5", "k desc", "rollback", "12,9,5,1")]
    [DataRow("update t set w = 2 where k = 9", "w", "rollback", "1,5,9,12")]
    public async Task OrderedRead_WaitsAtTheKeyAndStaysSorted(string write, string orderBy, string end, string expected)
    {
        foreach (var isolation in (string[])["read committed", "repeatable read", "serializable"])
        {
            var sim = Rows();
            using var holder = sim.CreateOpenConnection();
            using var reader = sim.CreateOpenConnection();
            _ = holder.CreateCommand("begin tran; " + write).ExecuteNonQuery();
            var blocked = await sim.StartBlocked(reader, $"set transaction isolation level {isolation}; select k from t order by {orderBy}", TestContext.CancellationToken);
            _ = holder.CreateCommand(end).ExecuteNonQuery();
            AreEqual(expected, string.Join(',', await blocked), isolation);
        }
    }

    /// <summary>
    /// A row another session moves while a scan runs, committing before the
    /// scan is past it, is returned where it stands then: moved nearer, it is
    /// read before the key it left, moved further, after, and moved ahead from
    /// behind the scan, a second time (probed 2026-12-24 against SQL Server
    /// 2025). The scan is held up at 5 by a lock its <c>WHERE</c> waits on.
    /// </summary>
    [TestMethod]
    [DataRow("k", "update t set k = 6 where k = 12", "1,5,6,9")]
    [DataRow("k", "update t set k = 10 where k = 1", "1,5,9,10,12")]
    [DataRow("k", "update t set k = 6 where k = 1; update t set k = 11 where k = 6", "1,5,9,11,12")]
    [DataRow("k", "update t set k = 0 where k = 9", "1,5,12")]
    [DataRow("k", "update t set k = 20 where k = 12; update t set k = 12 where k = 20", "1,5,9,12")]
    [DataRow("k", "update t set k = 10 where k = 9", "1,5,10,12")]
    [DataRow("k", "update t set k = 6 where k = 12; update t set k = 20 where k = 6", "1,5,9,20")]
    [DataRow("k desc", "update t set k = 3 where k = 12", "12,9,5,3,1")]
    [DataRow("k desc", "update t set k = 4 where k = 1", "12,9,5,4")]
    [DataRow("w", "update t set w = 6 where k = 12", "1,5,6,9")]
    [DataRow("w desc", "update t set w = 13 where k = 1; update t set w = 4 where k = 1", "12,9,5,4")]
    public async Task OrderedRead_ReturnsARowMovedAheadOfIt(string orderBy, string move, string expected)
    {
        var sim = Rows();
        _ = sim.ExecuteNonQuery("create table gate (id int not null primary key); insert gate values (1)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update gate set id = 1").ExecuteNonQuery();
        var column = orderBy.Split(' ')[0];
        var blocked = await sim.StartBlocked(reader, $"select {column} from t where case when v = 5 then (select count(*) from gate where id <= t.v) else 1 end = 1 order by {orderBy}", TestContext.CancellationToken);
        _ = sim.ExecuteNonQuery(move);
        _ = holder.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(expected, string.Join(',', await blocked));
    }

    // A read of n's rows, 1, 5, 9, 11, 12 and 20, stopped at 5 and then at 9 (or
    // the other way round), `first` and `second` running while it waits.
    private async Task<string> ReadStoppedTwice(string select, string order, string stopAtFive, string stopAtNine, string first, string second)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table n (k int not null primary key, p char(10) not null default 'x'); insert n (k) values (1), (5), (9), (11), (12), (20);
            create table five (id int not null primary key); insert five values (1);
            create table nine (id int not null primary key); insert nine values (1)
            """);
        using var five = sim.CreateOpenConnection();
        using var nine = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = five.CreateCommand("begin tran; " + stopAtFive).ExecuteNonQuery();
        _ = nine.CreateCommand("begin tran; " + stopAtNine).ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, $"{select} order by {order}", TestContext.CancellationToken);
        var (firstStop, secondStop) = order.StartsWith("k desc", StringComparison.Ordinal) ? (nine, five) : (five, nine);
        _ = sim.ExecuteNonQuery(first);
        _ = firstStop.CreateCommand("commit").ExecuteNonQuery();
        await sim.AwaitRequest(blocked, $"blocking_session_id = {secondStop.CreateCommand("select @@spid").ExecuteScalar()}", TestContext.CancellationToken);
        _ = sim.ExecuteNonQuery(second);
        _ = secondStop.CreateCommand("commit").ExecuteNonQuery();
        return string.Join(',', await blocked);
    }

    /// <summary>
    /// A read in key order returns what stands next past its place in the
    /// index each time it goes on, however often the table changed meanwhile:
    /// a key inserted or put back ahead of it, and none at a key it has passed
    /// (probed 2026-12-24 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("k", "update n set k = 10 where k = 1", "begin tran; update n set k = 40 where k = 10; rollback", "1,5,9,10,11,12,20")]
    [DataRow("k", "update n set k = 10 where k = 1", "update n set k = 40 where k = 10; update n set k = 10 where k = 40", "1,5,9,10,11,12,20")]
    [DataRow("k", "update n set k = 10 where k = 1", "update n set k = 8 where k = 10", "1,5,9,11,12,20")]
    [DataRow("k", "update n set k = 6 where k = 12", "delete n where k = 5; update n set k = 5 where k = 20", "1,5,6,9,11")]
    [DataRow("k", "insert n (k) values (7)", "delete n where k = 11; insert n (k) values (11)", "1,5,7,9,11,12,20")]
    [DataRow("k", "insert n (k) values (7)", "insert n (k) values (13), (3)", "1,5,7,9,11,12,13,20")]
    [DataRow("k desc", "insert n (k) values (7)", "insert n (k) values (13), (3)", "20,12,11,9,7,5,3,1")]
    [DataRow("k desc", "update n set k = 8 where k = 1", "delete n where k = 9; update n set k = 9 where k = 12", "20,12,11,9,8,5")]
    public async Task OrderedReadStoppedTwice_ReadsOnFromItsPlace(string order, string first, string second, string expected) =>
        AreEqual(expected, await this.ReadStoppedTwice(
            "select k from n where case k when 5 then (select count(*) from five where id <= n.k) when 9 then (select count(*) from nine where id <= n.k) else 1 end = 1",
            order, "update five set id = 1", "update nine set id = 1", first, second));

    /// <summary>
    /// An <c>OFFSET</c> counts the rows it skips where they stand as the scan
    /// passes them, one it skipped that was deleted since included (probed
    /// 2026-12-24 against SQL Server 2025). The scan waits at the rows
    /// themselves.
    /// </summary>
    [TestMethod]
    [DataRow("k offset 2 rows", "delete n where k = 1; update n set k = 0 where k = 12", "select 1", "9,11,20")]
    [DataRow("k offset 1 rows", "update n set k = 10 where k = 1", "insert n (k) values (13)", "5,9,10,11,12,13,20")]
    [DataRow("k offset 3 rows", "insert n (k) values (3), (10)", "select 1", "9,10,11,12,20")]
    [DataRow("k desc offset 3 rows", "insert n (k) values (3), (10)", "delete n where k = 1", "10,9,5,3")]
    [DataRow("k desc offset 4 rows", "delete n where k = 11; update n set k = 30 where k = 1", "begin tran; update n set k = 2 where k = 30; rollback", "5")]
    public async Task OffsetStoppedTwice_CountsRowsWhereTheyStand(string order, string first, string second, string expected) =>
        AreEqual(expected, await this.ReadStoppedTwice("select k from n", order, "update n set p = 'y' where k = 5", "update n set p = 'y' where k = 9", first, second));

    /// <summary>
    /// Among rows an index doesn't tell apart by its key the read goes by their
    /// row locator, the clustered key or on a heap the address, so one that
    /// comes to share the key it stands at is read when its locator is further
    /// along (probed 2026-12-24 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("k int not null primary key, v int not null, index iv (v)", "v", "update e set v = 5 where k = 4", "0,1,2,3,4")]
    [DataRow("k int not null primary key, v int not null, index iv (v)", "v", "update e set v = 5 where k = 0", "0,1,2,3,4")]
    [DataRow("k int not null primary key, v int not null, index iv (v)", "v desc", "update e set v = 5 where k = 0", "4,3,2,1,0")]
    [DataRow("k int not null, v int not null, index iv (v) include (k)", "v", "update e set v = 5 where k = 4", "0,1,2,3,4")]
    [DataRow("k int not null, v int not null, index iv (v) include (k)", "v", "insert e values (6, 5)", "0,1,2,3,6,4")]
    [DataRow("k int not null, v int not null, index iv (v) include (k)", "v desc", "insert e values (6, 5)", "4,3,2,1,0")]
    public async Task OrderedRead_AmongEqualKeys_GoesByTheRowLocator(string columns, string order, string change, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table e ({columns}); insert e values (0, 1), (1, 5), (2, 5), (3, 5), (4, 9); create table gate (id int not null primary key); insert gate values (1)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update gate set id = 1").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, $"select k from e where case k when 2 then (select count(*) from gate where id <= e.k) else 1 end = 1 order by {order}", TestContext.CancellationToken);
        _ = sim.ExecuteNonQuery(change);
        _ = holder.CreateCommand("commit").ExecuteNonQuery();
        AreEqual(expected, string.Join(',', await blocked));
    }

    /// <summary>
    /// A row read already that an open transaction moves ahead of the scan is
    /// waited on there, and not returned again when the move rolls back.
    /// </summary>
    [TestMethod]
    [DataRow("rollback", "1,5,9,12")]
    [DataRow("commit", "1,5,9,10,12")]
    public async Task OrderedRead_WaitsOnARowItReadThatMovedAhead(string end, string expected)
    {
        var sim = Rows();
        _ = sim.ExecuteNonQuery("create table gate (id int not null primary key); insert gate values (1)");
        using var holder = sim.CreateOpenConnection();
        using var mover = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update gate set id = 1").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "select k from t where case when v = 5 then (select count(*) from gate where id <= t.v) else 1 end = 1 order by k", TestContext.CancellationToken);
        _ = mover.CreateCommand("begin tran; update t set k = 10 where k = 1").ExecuteNonQuery();
        _ = holder.CreateCommand("commit").ExecuteNonQuery();
        // Past the gate, the scan goes on to the moved row's lock.
        await sim.AwaitRequest(blocked, $"blocking_session_id = {mover.CreateCommand("select @@spid").ExecuteScalar()}", TestContext.CancellationToken);
        _ = mover.CreateCommand(end).ExecuteNonQuery();
        AreEqual(expected, string.Join(',', await blocked));
    }

    /// <summary>
    /// The rows an <c>OFFSET</c> skips are counted where they stand as the scan
    /// passes them (probed 2026-12-24 against SQL Server 2025): the scan waits
    /// at the deleted 6 while another row moves, and then finds it back.
    /// </summary>
    [TestMethod]
    [DataRow("update n set k = 1 where k = 18", "10,12,14", DisplayName = "From ahead to behind")]
    [DataRow("update n set k = 11 where k = 2", "10,11,12", DisplayName = "Skipped, then ahead")]
    [DataRow("update n set k = 9 where k = 18", "9,10,12", DisplayName = "Nearer")]
    public async Task OffsetOverMovingRows_CountsThemWhereTheyStand(string move, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table n (k int not null primary key); insert n select value * 2 from generate_series(1, 10)");
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; delete n where k = 6").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "select k from n order by k offset 4 rows fetch next 3 rows only", TestContext.CancellationToken);
        _ = sim.ExecuteNonQuery(move);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(expected, string.Join(',', await blocked));
    }

    /// <summary>
    /// A <c>SERIALIZABLE</c> read in an index's order holds the keys that
    /// arrived while it waited for one ahead of them too: no row lands beside
    /// them until it ends.
    /// </summary>
    [TestMethod]
    [DataRow("select k from t with (index (ix)) where v >= 0 order by w")]
    [DataRow("select k from t with (updlock, index (ix)) where v >= 0 order by w")]
    public async Task SerializableRead_HoldsAKeyThatArrivedAsItLockedItsRange(string read)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = 0 where k = 1").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, $"set transaction isolation level serializable; begin tran; {read}", TestContext.CancellationToken);
        _ = sim.ExecuteNonQuery("insert t values (11, 11, 11)");
        _ = holder.CreateCommand("commit").ExecuteNonQuery();
        HasCount(5, await blocked);
        _ = sim.AssertSqlError("set lock_timeout 0; insert t values (10, 10, 10)", 1222);
        _ = reader.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (10, 10, 10)"));
    }

    /// <summary>
    /// A <c>SERIALIZABLE</c> read down an index holds what it has read while it
    /// waits for a row further on, and one the index answers alone doesn't wait
    /// for a write of another column.
    /// </summary>
    [TestMethod]
    public async Task SerializableRead_DownAnIndex_HoldsWhatItHasRead()
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update t set v = 0 where k = 1").ExecuteNonQuery();
        _ = reader.CreateCommand("set lock_timeout 0; set transaction isolation level serializable; begin tran").ExecuteNonQuery();
        CollectionAssert.AreEqual(new[] { 12, 9, 5, 1 }, Extensions.FirstColumn(reader, "select k from t order by w desc"));
        _ = reader.CreateCommand("rollback; set lock_timeout -1; begin tran").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(reader, "select k from t with (index (ix)) where v >= 0 order by w desc", TestContext.CancellationToken);
        _ = sim.AssertSqlError("set lock_timeout 0; insert t values (11, 11, 11)", 1222);
        _ = holder.CreateCommand("commit").ExecuteNonQuery();
        CollectionAssert.AreEqual(new[] { 12, 9, 5, 1 }, await blocked);
    }

    /// <summary>
    /// A read in key order gets on while other sessions insert faster than the
    /// index can be put in order.
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    public void OrderedReadBesideSteadyInserts_Finishes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table logged (id int not null, v int not null, index ix (v)); insert logged select value, value from generate_series(1, 30000)");
        var reading = true;
        void Insert()
        {
            using var connection = sim.CreateOpenConnection();
            while (Volatile.Read(ref reading))
                _ = connection.CreateCommand("insert logged values (0, 1000000)").ExecuteNonQuery();
        }
        Parallel.Invoke(
            new ParallelOptions { CancellationToken = TestContext.CancellationToken, MaxDegreeOfParallelism = 3 },
            Insert,
            Insert,
            () =>
            {
                using var connection = sim.CreateOpenConnection();
                try
                {
                    for (var read = 0; read < 3; read++)
                        HasCount(30000, Extensions.FirstColumn(connection, "select id from logged where v <= 30000 order by v"));
                }
                finally
                {
                    Volatile.Write(ref reading, false);
                }
            });
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" with (updlock)")]
    [DataRow(" with (repeatableread)")]
    public void OrderedTop_PassesADeleteItNeverReaches(string hint)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; delete t where k = 9").ExecuteNonQuery();
        AreEqual("1,5", sim.ExecuteScalar($"set lock_timeout 0; select string_agg(k, ',') from (select top 2 k from t{hint} order by k) x"));
    }

    /// <summary>
    /// Writers that only roll back leave every read the whole table to return,
    /// and every key taken, at whatever moment it looks: a scan of the heap or
    /// in key order, a seek, a write's own read of its target, a uniqueness
    /// check.
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    public void RolledBackWrites_NeverShow()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key, v int not null, n int not null, p char(1500) not null default 'x', index ix (v)); insert t (k, v, n) select value * 10, value * 10, 0 from generate_series(1, 20)");
        string[] writes =
        [
            "delete t where k = {0}", "delete t where k <= 60", "update t set k = k + 5 where k = {0}; update t set k = k + 26 where k = {0} + 5",
            "update t set v = v + 5 where k = {0}; update t set v = v - 95 where k = {0}", "delete t where k = {0}; insert t (k, v, n) values ({0}, {0}, 0)",
            "update t set k = 1 where k = {0}; delete t where k = 1",
        ];
        string[] reads =
        [
            "select k from t", "select k from t order by k", "select v from t order by v", "select k from t where v > 0 order by k", "select k from t with (updlock) where v % 10 = 0",
            "select k from t with (repeatableread) order by k", "set transaction isolation level serializable; select k from t where k > 0 order by k",
        ];
        string[] increments =
        [
            "update t set n = n + 1 where k = {0}", "update t set n = n + 1 where v = {0}", "merge t using (values ({0})) s (v) on t.v = s.v when matched then update set n = n + 1;",
        ];
        const string whole = "10,20,30,40,50,60,70,80,90,100,110,120,130,140,150,160,170,180,190,200";
        var (writing, landed) = (2, 0);
        var wrong = new System.Collections.Concurrent.ConcurrentQueue<string>();

        void Run(int seed, Action<System.Data.Common.DbConnection, Random> step, Func<bool> more)
        {
            var random = new Random(seed);
            using var connection = sim.CreateOpenConnection();
            while (more() && wrong.IsEmpty)
            {
                try
                {
                    step(connection, random);
                }
                catch (SimulatedSqlException deadlock) when (deadlock.Number == 1205)
                {
                }
            }
        }

        Action Writer(int seed) => () =>
        {
            var left = 250;
            try
            {
                Run(seed, (connection, random) => connection.CreateCommand($"begin tran; {string.Format(System.Globalization.CultureInfo.InvariantCulture, writes[random.Next(writes.Length)], random.Next(1, 21) * 10)}; rollback").ExecuteNonQuery(), () => left-- > 0);
            }
            finally
            {
                _ = Interlocked.Decrement(ref writing);
            }
        };
        Action Reader(int seed) => () => Run(seed, (connection, random) =>
        {
            var read = reads[random.Next(reads.Length)];
            var keys = new List<int>();
            using (var reader = connection.CreateCommand(read).ExecuteReader())
            {
                while (reader.Read())
                    keys.Add(reader.GetInt32(0));
            }
            if (!read.Contains("order by", StringComparison.Ordinal))
                keys.Sort();
            if (string.Join(',', keys) is var got && got != whole)
                wrong.Enqueue($"{read}: {got}");
        }, () => Volatile.Read(ref writing) != 0);

        Parallel.Invoke(
            new ParallelOptions { CancellationToken = TestContext.CancellationToken, MaxDegreeOfParallelism = 6 },
            Writer(1), Writer(2), Reader(3), Reader(4),
            () => Run(5, (connection, random) =>
            {
                _ = connection.CreateCommand(string.Format(System.Globalization.CultureInfo.InvariantCulture, increments[random.Next(increments.Length)], random.Next(1, 21) * 10)).ExecuteNonQuery();
                landed++;
            }, () => Volatile.Read(ref writing) != 0),
            () => Run(6, (connection, random) =>
            {
                try
                {
                    _ = connection.CreateCommand($"insert t (k, v, n) values ({random.Next(1, 21) * 10}, 0, 0)").ExecuteNonQuery();
                    wrong.Enqueue("a taken key was inserted");
                }
                catch (SimulatedSqlException taken) when (taken.Number == 2627)
                {
                }
            }, () => Volatile.Read(ref writing) != 0));

        IsEmpty(wrong);
        AreEqual($"{whole} {landed}", sim.ExecuteScalar("select concat(string_agg(k, ',') within group (order by k), ' ', sum(n)) from t"));
    }

    /// <summary>
    /// A key no seek finds, over a computed column that isn't stored or with a
    /// NULL in it, is waited for like any other (probed 2026-12-26 against SQL
    /// Server 2025): let through, the insert left two rows with one unique key
    /// once the other transaction rolled back.
    /// </summary>
    [TestMethod]
    [DataRow("a int null, b as a + 1, unique (b)", "delete u where a = 10", "insert u (k, a) values (3, 10)", 2627)]
    [DataRow("a int null, b as a + 1, index ub unique (b)", "update u set a = 50 where a = 10", "insert u (k, a) values (3, 10)", 2601)]
    [DataRow("a int null, b as a + 1, unique (b)", "delete u where a = 10", "update u set a = 10 where k = 2", 2627)]
    [DataRow("a int null, unique (a)", "delete u where a is null", "insert u (k, a) values (3, null)", 2627)]
    [DataRow("a int null, unique (a)", "update u set a = 50 where a is null", "update u set a = null where k = 2", 2627)]
    public async Task WriteOfAKeyNoSeekFinds_WaitsAndFindsItTaken(string columns, string takes, string write, int refusal)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table u (k int not null primary key, {columns}); insert u (k, a) values (1, {(takes.Contains("null", StringComparison.Ordinal) ? "null" : "10")}), (2, 20)");
        using var holder = sim.CreateOpenConnection();
        using var writer = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; " + takes).ExecuteNonQuery();
        var blocked = await sim.StartBlocked(writer, write, TestContext.CancellationToken);
        _ = holder.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(refusal, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual(2, sim.ExecuteScalar("select count(*) from u"));
    }
}
