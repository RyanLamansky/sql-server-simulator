using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The <c>GLOBAL</c> cursors a batch or body leaves behind when an error cuts
/// it short: real deallocates those it declared, and what it called declared,
/// and no other (probed 2026-12-27 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class CursorCutShortTests
{
    private const string Declare = "declare c cursor for select 1 a; open c; ";

    private static string StatusAfter(string batch, string before = "")
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a int primary key); insert t values (1); create table f (a int)",
            "create trigger tr on f after insert as throw 50002, 'y', 1",
            $"create procedure p as {Declare} throw 50001, 'x', 1",
            $"create procedure q as {Declare}");
        using var connection = simulation.CreateOpenConnection();
        if (before.Length != 0)
            _ = connection.CreateCommand(before).ExecuteNonQuery();
        try
        {
            _ = connection.CreateCommand(batch).ExecuteNonQuery();
        }
        catch (SimulatedSqlException)
        {
        }
        return (string)connection.CreateCommand("select cast(cursor_status('global', 'c') as varchar(9))").ExecuteScalar()!;
    }

    [TestMethod]
    [DataRow(Declare + "throw 50001, 'x', 1")]
    [DataRow(Declare + "declare @i int = cast('x' as int)")]
    [DataRow(Declare + "set xact_abort on; insert t values (1)")]
    [DataRow(Declare + "set xact_abort on; exec nosuch")]
    [DataRow(Declare + "insert f values (1)")]
    [DataRow(Declare + "exec('throw 50001, ''x'', 1')")]
    [DataRow("begin try " + Declare + "select 1 / 0 end try begin catch throw end catch")]
    [DataRow("declare c cursor for select 1 a; throw 50001, 'x', 1")]
    [DataRow(Declare + "declare @c cursor; set @c = c; throw 50001, 'x', 1")]
    [DataRow("exec p")]
    [DataRow("begin try exec p end try begin catch print 'c' end catch")]
    [DataRow("exec q; throw 50001, 'x', 1")]
    [DataRow("exec q; exec('throw 50001, ''x'', 1')")]
    public void DeclaredInWhatTheErrorCut_Goes(string batch) => AreEqual("-3", StatusAfter(batch));

    [TestMethod]
    [DataRow(Declare + "raiserror('x', 16, 1)")]
    [DataRow(Declare + "insert t values (1)")]
    [DataRow(Declare + "select * from nosuch")]
    [DataRow("exec('declare c cursor for select 1 a; open c; select * from nosuch')")]
    [DataRow("begin try " + Declare + "throw 50001, 'x', 1 end try begin catch print 'c' end catch")]
    [DataRow(Declare + "begin try exec('throw 50001, ''x'', 1') end try begin catch print 'c' end catch")]
    [DataRow(Declare + "begin try insert f values (1) end try begin catch print 'c' end catch")]
    [DataRow("exec q")]
    public void Otherwise_Stays(string batch) => AreEqual("1", StatusAfter(batch));

    [TestMethod]
    [DataRow("throw 50001, 'x', 1")]
    [DataRow("exec('throw 50001, ''x'', 1')")]
    public void DeclaredByAnEarlierBatch_Stays(string batch) => AreEqual("1", StatusAfter(batch, before: Declare));

    /// <summary>An API cursor goes as a T-SQL one does.</summary>
    [TestMethod]
    [DataRow("throw 50001, 'x', 1", 16909)]
    [DataRow("raiserror('x', 16, 1)", 0)]
    public void ApiCursor_GoesWithItsBatch(string end, int number)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table h (h int)").ExecuteNonQuery();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand($"declare @h int; exec sp_cursoropen @h output, N'select 1 a'; insert h values (@h); {end}").ExecuteNonQuery());
        var fetch = connection.CreateCommand("declare @h int = (select h from h); exec sp_cursorfetch @h, 2, 0, 1");
        if (number == 0)
            AreEqual(1, fetch.ExecuteScalar());
        else
            AreEqual(number, Throws<SimulatedSqlException>(fetch.ExecuteScalar).Number);
    }

    [TestMethod]
    public void SameBatch_RunsAgain()
    {
        using var connection = new Simulation().CreateOpenConnection();
        for (var i = 0; i < 2; i++)
            AreEqual(50001, Throws<SimulatedSqlException>(() => connection.CreateCommand(Declare + "throw 50001, 'x', 1").ExecuteNonQuery()).Number);
    }
}
