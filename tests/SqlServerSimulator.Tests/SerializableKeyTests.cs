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

    /// <summary>
    /// A clustered key the scan can't read in order from the index, nullable or
    /// descending, is held whole all the same, its end and the rows whose key is
    /// NULL included.
    /// </summary>
    [TestMethod]
    [DataRow("k int not null, primary key clustered (k desc)", "")]
    [DataRow("k int not null, primary key clustered (k desc)", "(5), (1)")]
    [DataRow("k int not null, primary key clustered (k desc)", "(1), (5)")]
    [DataRow("k int null, index ix clustered (k)", "")]
    [DataRow("k int null, index ix clustered (k)", "(1), (5)")]
    [DataRow("k int null unique clustered", "(1), (5)")]
    [DataRow("k int null, index ix clustered (k)", "(null), (1), (5)")]
    [DataRow("k int null unique", "(1), (5)")]
    public void ScanOfAnyClusteredKey_HoldsAllOfIt(string key, string rows)
    {
        foreach (var read in (string[])["from t", "from t where v < 100", "from t with (updlock)", "from t where k is null or v = 0"])
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery($"create table t ({key}, v int not null default 0)" + (rows.Length == 0 ? "" : $"; insert t (k) values {rows}"));
            using var reader = sim.CreateOpenConnection();
            _ = reader.CreateCommand($"set transaction isolation level serializable; begin tran; select count(*) {read}").ExecuteScalar();
            foreach (var write in (string[])["insert t (k) values (0)", "insert t (k) values (3)", "insert t (k) values (7)", "insert t (k) values (null)", "update t set k = 9 where k is null", "delete t where k is null"])
            {
                var nulls = rows.Contains("null", StringComparison.Ordinal);
                if (write.Contains("null", StringComparison.Ordinal) && (key.Contains("not null", StringComparison.Ordinal) || (write[0] != 'i' && !nulls)))
                    continue;
                _ = sim.AssertSqlError($"set lock_timeout 0; {write}", 1222);
            }
        }
    }

    [TestMethod]
    [DataRow("where k is null")]
    [DataRow("where k = null")]
    [DataRow("where k = @p")]
    [DataRow("where k in (@p, 99)")]
    public void NullLookedForAsAValue_StaysMissing(string where)
    {
        foreach (var key in (string[])["k int null unique clustered", "k int null unique", "k int null index ix"])
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery($"create table t (id int identity not null primary key nonclustered, {key}); insert t (k) values (1), (5)");
            using var reader = sim.CreateOpenConnection();
            _ = reader.CreateCommand("set ansi_nulls off").ExecuteNonQuery();
            AreEqual(0, reader.CreateCommand($"set transaction isolation level serializable; begin tran; declare @p int; select count(*) from t {where}").ExecuteScalar());
            _ = sim.AssertSqlError("set lock_timeout 0; insert t (k) values (null)", 1222);
        }
    }

    [TestMethod]
    [DataRow("begin tran; select top (1) id from t; select count(*) from t")]
    [DataRow("begin tran; select count(*) from t; commit; begin tran; select count(*) from t")]
    [DataRow("begin tran; select count(*) from h; commit; begin tran; select count(*) from h")]
    [DataRow("declare @n int = 3; while @n > 0 begin begin tran; select count(*) from t; if @n > 1 commit; set @n -= 1 end")]
    public void EveryStatementOfABatch_HoldsWhatItScanned(string reads)
    {
        var sim = Rows();
        _ = sim.ExecuteNonQuery("create table h (id int not null, v int not null); insert h values (1, 1)");
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand($"set transaction isolation level serializable; {reads}").ExecuteNonQuery();
        _ = sim.AssertSqlError($"set lock_timeout 0; insert {(reads.EndsWith('h') ? 'h' : 't')} values (20, 20)", 1222);
    }

    /// <summary>A <c>WHILE</c>'s condition is parsed once and locks what it reads at each evaluation, whatever its body ended.</summary>
    [TestMethod]
    [DataRow("id int not null primary key")]
    [DataRow("id int not null primary key clustered (id desc)")]
    [DataRow("id int not null")]
    public void LastEvaluationOfACondition_HoldsWhatItScanned(string key)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table c ({key}); insert c values (1), (5)");
        using var reader = sim.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; declare @n int = 2; begin tran; while (select count(*) from c) = 2 and @n > 0 begin commit; begin tran; set @n -= 1 end").ExecuteNonQuery();
        _ = sim.AssertSqlError("set lock_timeout 0; insert c values (20)", 1222);
    }

    /// <summary>
    /// A hint naming a lower level on the table a write changes, or
    /// REPEATABLEREAD on one read, locks no range in a SERIALIZABLE
    /// transaction (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("delete q {0} where id >= 3", "X2")]
    [DataRow("delete q {0} where v = 3", "X1")]
    [DataRow("update q {0} set v = 8 where id = 7", "")]
    [DataRow("update q set v = 8 from q {0} join (values (3), (7)) x (k) on q.id = x.k", "X1")]
    [DataRow("merge q {0} using (values (3), (7)) x (k) on q.id = x.k when matched then update set v = 8;", "X1")]
    public void LevelHintOnAWrite_LocksNoRange(string statement, string locks)
    {
        foreach (var hint in new[] { "with (readcommitted)", "with (readcommittedlock)", "with (repeatableread)" })
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery("create table q (id int not null primary key, v int not null); insert q values (1, 1), (2, 2), (3, 3), (4, 4)");
            using var session = sim.CreateOpenConnection();
            _ = session.CreateCommand($"set transaction isolation level serializable; begin tran; {string.Format(System.Globalization.CultureInfo.InvariantCulture, statement, hint)}").ExecuteNonQuery();
            Assert.AreEqual(locks, session.CreateCommand("select isnull(string_agg(concat(m, n), ' ') within group (order by m), '') from (select request_mode m, count(*) n from sys.dm_tran_locks where request_session_id = @@spid and resource_type = 'KEY' group by request_mode) l").ExecuteScalar(), hint);
        }
    }

    /// <summary>The queue read a TransactionScope's default level asks for passes the rows others hold.</summary>
    [TestMethod]
    public void QueueUnderReadCommittedHint_PassesLockedRows()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table q (id int not null primary key, v int not null); insert q values (1, 1), (2, 2), (3, 3), (4, 4)");
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update q set v = 9 where id = 2").ExecuteNonQuery();
        using var taker = sim.CreateOpenConnection();
        using var command = taker.CreateCommand("set lock_timeout 0; set transaction isolation level serializable; begin tran; delete top (1) from q with (readcommitted, readpast) output deleted.id where id >= 2");
        Assert.AreEqual(3, command.ExecuteScalar());
    }

    /// <summary>READCOMMITTED in a SNAPSHOT transaction reads under locks, unless the database versions READ COMMITTED reads.</summary>
    [TestMethod]
    [DataRow("off", 1222)]
    [DataRow("on", 2)]
    public void ReadCommittedHintInASnapshot(string versions, int expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("alter database current set allow_snapshot_isolation on", $"alter database current set read_committed_snapshot {versions}", "create table q (id int not null primary key, v int not null); insert q values (2, 2)");
        using var holder = sim.CreateOpenConnection();
        _ = holder.CreateCommand("begin tran; update q set v = 9 where id = 2").ExecuteNonQuery();
        const string Read = "set lock_timeout 0; set transaction isolation level snapshot; begin tran; select v from q with (readcommitted) where id = 2";
        if (expected == 1222)
            _ = sim.AssertSqlError(Read, 1222);
        else
            Assert.AreEqual(expected, sim.ExecuteScalar(Read));
    }

    /// <summary>
    /// UPDLOCK beside READCOMMITTED voids it, and so does reading the target
    /// under another name: the range of a missing key is locked still, or two
    /// upserts would both insert it (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("update q with (updlock, readcommitted) set v = 8 where id = 4")]
    [DataRow("update q with (readcommittedlock, updlock) set v = 8 where id = 4")]
    [DataRow("select * from q with (updlock, readcommitted) where id = 4")]
    [DataRow("update a set v = 8 from q a with (readcommitted) join q b on b.id = a.id where a.id = 4")]
    public void LevelHintThatDoesNotHold_LocksTheRange(string statement)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table q (id int not null primary key, v int not null); insert q values (1, 1), (9, 9)");
        using var first = sim.CreateOpenConnection();
        _ = first.CreateCommand($"set transaction isolation level serializable; begin tran; {statement}").ExecuteNonQuery();
        _ = sim.AssertSqlError("set lock_timeout 0; insert q values (4, 4)", 1222);
    }

    /// <summary>
    /// The hints in the body of a view count beside those of a write through it
    /// (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("serializable", "updlock", "readcommitted", 1222)]
    [DataRow("serializable", "readcommitted, updlock", "readcommitted", 1222)]
    [DataRow("serializable", "readcommitted", "rowlock", 0)]
    [DataRow("serializable", "rowlock", "readcommitted", 0)]
    [DataRow("read committed", "serializable", "rowlock", 1222)]
    [DataRow("serializable", "repeatableread", "readcommitted", 4138)]
    public void LevelHintsOfAViewAndItsReference(string level, string body, string reference, int number)
    {
        foreach (var statement in new[] { "update w with ({0}) set v = 8 where id = 4", "delete w with ({0}) where id = 4", "merge w with ({0}) using (values (4)) x (k) on w.id = x.k when matched then update set v = 8;" })
        {
            var sim = new Simulation();
            sim.ExecuteBatches("create table q (id int not null primary key, v int not null); insert q values (1, 1), (9, 9)", $"create view w as select id, v from q with ({body})");
            using var first = sim.CreateOpenConnection();
            using var write = first.CreateCommand($"set transaction isolation level {level}; begin tran; {string.Format(System.Globalization.CultureInfo.InvariantCulture, statement, reference)}");
            if (number == 4138)
            {
                Assert.AreEqual(4138, Assert.ThrowsExactly<SimulatedSqlException>(() => write.ExecuteNonQuery()).Number, statement);
                continue;
            }
            _ = write.ExecuteNonQuery();
            if (number == 0)
                Assert.AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; insert q values (4, 4)"), statement);
            else
                _ = sim.AssertSqlError("set lock_timeout 0; insert q values (4, 4)", number);
        }
    }

    /// <summary>
    /// A hint naming a level takes a read out of a SNAPSHOT transaction's
    /// snapshot, neither at it nor fixing it (probed 2026-12-28 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("off", "readcommitted", "9|9|9")]
    [DataRow("off", "repeatableread", "9|9|9")]
    [DataRow("on", "readcommittedlock", "9|9|9")]
    [DataRow("on", "readcommitted", "2|9|2")]
    public void LevelHintInASnapshot_ReadsByItsLevel(string versions, string hint, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("alter database current set allow_snapshot_isolation on", $"alter database current set read_committed_snapshot {versions}", "create table o (id int not null primary key); insert o values (1)", "create table q (id int not null primary key, v int not null); insert q values (2, 2)");
        using var session = sim.CreateOpenConnection();
        _ = session.CreateCommand($"set transaction isolation level snapshot; begin tran; select id from o with ({hint})").ExecuteNonQuery();
        _ = sim.ExecuteNonQuery("update q set v = 9 where id = 2");
        var first = session.CreateCommand("select v from q where id = 2").ExecuteScalar();
        var hinted = session.CreateCommand($"select v from q with ({hint}) where id = 2").ExecuteScalar();
        var after = session.CreateCommand("select v from q where id = 2").ExecuteScalar();
        Assert.AreEqual(expected, $"{first}|{hinted}|{after}");
    }
}
