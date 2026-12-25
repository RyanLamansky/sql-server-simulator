using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// WRITETEXT, UPDATETEXT and READTEXT meeting a row another session writes:
/// each reads the row as that session leaves it (<c>tools/concurrency</c> holds
/// what SQL Server 2025 answers, whose lock is the text's alone).
/// </summary>
[TestClass]
public sealed class TextStatementConcurrencyTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Rows = "select string_agg(concat(id, ':', a, ':', cast(doc as varchar(20))), ',') within group (order by id) from t";
    private const string Pointer = "declare @p varbinary(16) = (select textptr(doc) from t with (nolock) where id = 1); ";

    private static Simulation Documents()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            alter database current set allow_snapshot_isolation on;
            create table t (id int not null primary key, a int not null, doc text null); insert t values (1, 0, 'hello'), (2, 0, 'world')
            """);
        return sim;
    }

    [TestMethod]
    [DataRow("writetext t.doc @p 'NEW'", "update t set a = 5 where id = 1", "1:5:NEW", "1:0:NEW")]
    [DataRow("writetext t.doc @p 'NEW'", "update t set doc = 'theirs' where id = 1", "1:0:NEW", "1:0:NEW")]
    [DataRow("updatetext t.doc @p 0 1 'J'", "update t set a = 5 where id = 1", "1:5:Jello", "1:0:Jello")]
    [DataRow("updatetext t.doc @p 0 1 'J'", "update t set doc = 'theirs' where id = 1", "1:0:Jheirs", "1:0:Jello")]
    public async Task TextWrittenOverAnOpenWrite_KeepsWhatThatLeft(string text, string write, string committed, string rolledBack)
    {
        foreach (var (end, expected) in ((string, string)[])[("commit", committed), ("rollback", rolledBack)])
        {
            foreach (var before in (bool[])[true, false])
            {
                var sim = Documents();
                using var writer = sim.CreateOpenConnection();
                using var texts = sim.CreateOpenConnection();
                _ = writer.CreateCommand($"begin tran; {(before ? write : "select id from t with (xlock) where id = 1")}").ExecuteNonQuery();
                var blocked = await sim.StartBlocked(texts, Pointer + text, TestContext.CancellationToken);
                _ = writer.CreateCommand($"{(before ? "" : write + "; ")}{end}").ExecuteNonQuery();
                _ = await blocked;
                AreEqual($"{expected},2:0:world", sim.ExecuteScalar(Rows));
            }
        }
    }

    [TestMethod]
    [DataRow("writetext t.doc @p 'NEW'")]
    [DataRow("updatetext t.doc @p 0 1 'J'")]
    [DataRow("readtext t.doc @p 0 0")]
    public async Task RowDeletedWhileItsTextIsWaitedFor_LeavesThePointerInvalid(string text)
    {
        var sim = Documents();
        using var writer = sim.CreateOpenConnection();
        using var texts = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set a = 5 where id = 1").ExecuteNonQuery();
        var blocked = await sim.StartBlocked(texts, Pointer + text, TestContext.CancellationToken);
        _ = writer.CreateCommand("delete t where id = 1; commit").ExecuteNonQuery();
        AreEqual(7123, (await ThrowsExactlyAsync<SimulatedSqlException>(() => blocked)).Number);
        AreEqual("2:0:world", sim.ExecuteScalar(Rows));
    }

    [TestMethod]
    [DataRow("commit", "theirs")]
    [DataRow("rollback", "hello")]
    public async Task TextReadWhileItIsWritten_IsWhatTheWriteLeaves(string end, string expected)
    {
        var sim = Documents();
        using var writer = sim.CreateOpenConnection();
        using var reader = sim.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set doc = 'theirs' where id = 1").ExecuteNonQuery();
        AreEqual("theirs", sim.ExecuteScalar("set transaction isolation level read uncommitted; " + Pointer + "readtext t.doc @p 0 0"));
        AreEqual("hello", sim.ExecuteScalar("set transaction isolation level snapshot; " + Pointer + "readtext t.doc @p 0 0"));
        var blocked = await sim.StartBlocked(reader, Pointer + "readtext t.doc @p 0 0", TestContext.CancellationToken);
        _ = writer.CreateCommand(end).ExecuteNonQuery();
        AreEqual(expected, (await blocked).Single());
    }

    [TestMethod]
    [DataRow("set transaction isolation level repeatable read; ", "")]
    [DataRow("set transaction isolation level serializable; ", "")]
    [DataRow("", " holdlock")]
    public void TextReadToBeRepeated_StaysLocked(string level, string hint)
    {
        var sim = Documents();
        using var reader = sim.CreateOpenConnection();
        AreEqual("hello", reader.CreateCommand($"{level}begin tran; {Pointer}readtext t.doc @p 0 0{hint}").ExecuteScalar());
        _ = sim.AssertSqlError("set lock_timeout 0; update t set doc = 'x' where id = 1", 1222);
        AreEqual(1, sim.ExecuteNonQuery("set lock_timeout 0; update t set doc = 'x' where id = 2"));
    }

    [TestMethod]
    [DataRow("writetext t.doc @p 'NEW'")]
    [DataRow("updatetext t.doc @p 0 1 'J'")]
    public void TextChangedSinceTheSnapshot_IsAnUpdateConflict(string text)
    {
        var sim = Documents();
        using var snapshot = sim.CreateOpenConnection();
        _ = snapshot.CreateCommand("set transaction isolation level snapshot; begin tran; select id from t where id = 2").ExecuteScalar();
        _ = sim.ExecuteNonQuery("update t set doc = 'theirs' where id = 1");
        AreEqual(3960, ThrowsExactly<SimulatedSqlException>(() => snapshot.CreateCommand(Pointer + text).ExecuteNonQuery()).Number);
        AreEqual("1:0:theirs,2:0:world", sim.ExecuteScalar(Rows));
    }
}
