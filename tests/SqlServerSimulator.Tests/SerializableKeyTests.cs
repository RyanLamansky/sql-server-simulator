using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a SERIALIZABLE statement holds once it has looked for a key while
/// another transaction was changing it: the key itself, found or not, or the
/// gap it would land in, so that nobody else puts a row there until it ends
/// (each probed 2026-12-25 against SQL Server 2025; <c>tools/concurrency</c>
/// holds the captured answers).
/// </summary>
[TestClass]
public sealed class SerializableKeyTests
{
    public TestContext TestContext { get; set; } = null!;

    private static Simulation Rows()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int not null primary key, v int not null, index iv (v)); insert t values (1, 1), (5, 5), (9, 9), (12, 12)");
        return sim;
    }

    [TestMethod]
    [DataRow("select id from t where id = 5")]
    [DataRow("select id from t with (updlock) where id = 5")]
    [DataRow("select id from t with (updlock) where id = 5 and v = 77")]
    [DataRow("select id from t where id between 4 and 6")]
    [DataRow("update t set v = 6 where id = 5")]
    [DataRow("update t set v = 6 where id = 5 and v = 77")]
    [DataRow("delete t where id = 5")]
    [DataRow("merge t using (values (5)) s (id) on t.id = s.id when matched then update set v = 6;")]
    public async Task KeyGoneAsItsRowWasWaitedFor_StaysLocked(string find)
    {
        foreach (var gone in (string[])["delete t where id = 5", "update t set id = 6 where id = 5"])
        {
            var sim = Rows();
            using var writer = sim.CreateOpenConnection();
            using var finder = sim.CreateOpenConnection();
            _ = writer.CreateCommand("begin tran; update t set v = 50 where id = 5").ExecuteNonQuery();
            var blocked = await sim.StartBlocked(finder, $"set transaction isolation level serializable; begin tran; {find}", TestContext.CancellationToken);
            _ = writer.CreateCommand($"{gone}; commit").ExecuteNonQuery();
            _ = await blocked;
            _ = sim.AssertSqlError("set lock_timeout 0; insert t values (5, 55)", 1222);
            _ = finder.CreateCommand("rollback").ExecuteNonQuery();
            AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (5, 55)"), gone);
        }
    }

    [TestMethod]
    [DataRow("where id = 7")]
    [DataRow("with (updlock) where id = 7")]
    [DataRow("where id between 6 and 8")]
    [DataRow("where id between 6 and 8 order by id desc")]
    [DataRow("where v = 7")]
    public async Task GapBelowAKeyInFlight_IsHeldWhicheverWayItsWriteEnds(string seek)
    {
        foreach (var above in (string[])["delete t where id = 9", "update t set id = 30, v = 30 where id = 9", "insert t values (8, 8)"])
        {
            foreach (var end in (string[])["commit", "rollback"])
            {
                if (above.StartsWith("insert", StringComparison.Ordinal) && seek.Contains("between", StringComparison.Ordinal))
                    continue;
                var sim = Rows();
                using var writer = sim.CreateOpenConnection();
                using var reader = sim.CreateOpenConnection();
                _ = writer.CreateCommand($"begin tran; {above}").ExecuteNonQuery();
                var blocked = await sim.StartBlocked(reader, $"set transaction isolation level serializable; begin tran; select id from t {seek}", TestContext.CancellationToken);
                _ = writer.CreateCommand(end).ExecuteNonQuery();
                IsEmpty(await blocked);
                _ = sim.AssertSqlError("set lock_timeout 0; insert t values (7, 7)", 1222);
            }
        }
    }

    /// <summary>
    /// A READ COMMITTED read passes a row locked in X that nothing has been
    /// written to, as real's locks no row of an unchanged page; a SERIALIZABLE
    /// one always locks, and waiting for the row holds nothing its holder's
    /// write would then wait for.
    /// </summary>
    [TestMethod]
    [DataRow("where id = 5", "6")]
    [DataRow("where id between 4 and 6", "6")]
    [DataRow("where v + 0 > 0 order by id", "1,6,9,12")]
    public async Task RowLockedButUnwritten_IsWaitedForAtSerializableAlone(string seek, string expected)
    {
        var sim = Rows();
        using var holder = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; select id from t with (xlock, rowlock) where id = 5").ExecuteScalar();
        AreEqual(5, sim.ExecuteScalar("set lock_timeout 0; select v from t where id = 5"));
        var blocked = await sim.StartBlocked(reader, $"set transaction isolation level serializable; select v from t {seek}", TestContext.CancellationToken);
        AreEqual(1, holder.CreateCommand("update t set v = 6 where id = 5; commit").ExecuteNonQuery());
        AreEqual(expected, string.Join(',', await blocked));
    }

    /// <summary>
    /// A key that is there is locked alone, so an open write of a key past it is
    /// nothing to it.
    /// </summary>
    [TestMethod]
    [DataRow("select v from t where id = 5")]
    [DataRow("select v from t with (updlock) where id = 5")]
    [DataRow("select v from t where id in (1, 5)")]
    [DataRow("update t set v = 6 where id = 5")]
    [DataRow("delete t where id = 5")]
    public void KeyFound_WaitsForNothingPastIt(string find)
    {
        foreach (var past in (string[])["delete t where id = 9", "update t set id = 30 where id = 12", "insert t values (7, 7)"])
        {
            var sim = Rows();
            using var writer = sim.CreateOpenConnection();
            _ = writer.CreateCommand($"begin tran; {past}").ExecuteNonQuery();
            _ = sim.ExecuteNonQuery($"set lock_timeout 0; set transaction isolation level serializable; {find}");
        }
    }

    /// <summary>
    /// A NULL among the values looked for matches no row, so it locks nothing
    /// (probed 2026-12-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("id in (4, @p)", 1222)]
    [DataRow("id in (@p, @p)", 0)]
    [DataRow("id = @p", 0)]
    [DataRow("id between @p and 5", 0)]
    public void NullLookedFor_LocksNothing(string where, int insertOfFour)
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        AreEqual(0, reader.CreateCommand($"set transaction isolation level serializable; begin tran; declare @p int; select count(*) from t where {where}").ExecuteScalar());
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (10, 10)"));
        if (insertOfFour == 0)
            AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert t values (4, 4)"));
        else
            _ = sim.AssertSqlError("set lock_timeout 0; insert t values (4, 4)", insertOfFour);
    }

    /// <summary>
    /// A duplicate a nonclustered <c>IGNORE_DUP_KEY</c> key drops is found
    /// reading that index under U, which a reader's lock is no obstacle to, and
    /// before any other key is asked (probed 2026-12-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("id int not null, u int not null, primary key nonclustered (id) with (ignore_dup_key = on)")]
    [DataRow("id int not null primary key, u int not null, index iu unique (u) with (ignore_dup_key = on)")]
    public void DuplicateDropped_WaitsForNoReader(string columns)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table d ({columns}); insert d values (1, 1), (5, 5), (9, 9)");
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select u from d where id = 5").ExecuteScalar();
        AreEqual(0, sim.ExecuteNonQuery("set lock_timeout 0; insert d values (5, 5)"));
    }

    [TestMethod]
    public void DuplicateOfAKeyAnotherSessionHolds_WaitsBeforeItIsReported()
    {
        var sim = Rows();
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select id from t where id = 5").ExecuteScalar();
        _ = sim.AssertSqlError("set lock_timeout 0; insert t values (5, 55)", 1222);
        _ = reader.CreateCommand("rollback").ExecuteNonQuery();
        _ = sim.AssertSqlError("set lock_timeout 0; insert t values (5, 55)", 2627);
    }

    /// <summary>
    /// A range lock whose comparison several keys satisfy guards each of them:
    /// 16777217 is 16777216 to a <c>real</c>, so it can't be inserted beside a
    /// read that looked for that value.
    /// </summary>
    [TestMethod]
    [DataRow("k = @k")]
    [DataRow("k between @k and @k")]
    public void SerializableRead_InALossyType_LocksEveryKeyThatWouldMatch(string where)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (k int not null primary key); insert t values (1), (16777216), (20000000)");
        using var reader = sim.CreateOpenConnection();
        AreEqual(1, reader.CreateCommand($"set transaction isolation level serializable; begin tran; declare @k real = 16777216; select count(*) from t where {where}").ExecuteScalar());
        _ = sim.AssertSqlError("set lock_timeout 0; insert t values (16777217)", 1222);
    }
}
