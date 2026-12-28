using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The views describing sessions read what others are changing: whom a session
/// runs as, its cursors, what its transaction has written.
/// </summary>
[TestClass]
public sealed class SessionViewRaceTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow("execute as user = 'x'; revert", "select count(user_id) from sys.dm_exec_requests")]
    [DataRow("execute as user = 'x'; revert", "select count(login_name) from sys.dm_exec_sessions")]
    [DataRow("declare g cursor global for select 1; deallocate g", "select count(*) from sys.dm_exec_cursors(0)")]
    [DataRow("begin tran; insert t values (1); insert t values (2); rollback", "select count(*) from sys.dm_tran_database_transactions")]
    public async Task ASessionsChanges_AreReadWhole(string changes, string view)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user x without login; create table t (i int)");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.CancellationToken);
        stop.CancelAfter(400);
        var changing = Task.Run(() => Repeat($"declare @i int = 0; while @i < 50 begin {changes}; set @i += 1 end"), TestContext.CancellationToken);
        await Task.WhenAll(changing, Task.Run(() => Repeat(view), TestContext.CancellationToken), Task.Run(() => Repeat(view), TestContext.CancellationToken));

        void Repeat(string sql)
        {
            using var connection = sim.CreateOpenConnection();
            using var command = connection.CreateCommand(sql);
            var runs = 0;
            for (; !stop.IsCancellationRequested; runs++)
                _ = command.ExecuteScalar();
            IsGreaterThan(0, runs);
        }
    }
}
