using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// One connection several threads run commands on, which a MARS connection —
/// the in-process one is — serves on real: their commands take turns (probed
/// 2026-12-28 against SQL Server 2025 over a MARS SqlClient connection). See
/// <c>docs/data-reader.md#in-process-mars-overlapping-readers</c>.
/// </summary>
[TestClass]
public sealed class SharedConnectionTests
{
    private const int Rows = 400;

    public TestContext TestContext { get; set; } = null!;

    private static object? Scalar(DbConnection connection, string commandText)
    {
        using var command = connection.CreateCommand(commandText);
        return command.ExecuteScalar();
    }

    private static Simulation Seeded()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery($"create table big (id int primary key, v int not null, pad char(2000) not null default 'x'); insert big (id, v) select value, value from generate_series(1, {Rows})");
        return simulation;
    }

    /// <summary>Runs <paramref name="body"/> on a thread of its own, answering what it threw.</summary>
    private static Func<Exception?> Start(Action body)
    {
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                body();
            }
#pragma warning disable CA1031 // What a thread threw is the test's to look at.
            catch (Exception raised)
#pragma warning restore CA1031
            {
                thrown = raised;
            }
        })
        {
            IsBackground = true,
        };
        thread.Start();
        return () => thread.Join(TimeSpan.FromSeconds(60)) ? thrown : new TimeoutException("The thread is stuck.");
    }

    /// <summary>Waits until <paramref name="session"/> waits for a lock, as another sees it.</summary>
    private static void AwaitLockWait(Simulation simulation, object? session)
    {
        using var watcher = simulation.CreateOpenConnection();
        IsTrue(SpinWait.SpinUntil(() => (int)Scalar(watcher, $"select count(*) from sys.dm_os_waiting_tasks where session_id = {session}")! != 0, TimeSpan.FromSeconds(30)));
    }

    /// <summary>
    /// Every command of every thread answers as it would alone, whether it
    /// reads one row, a result it reads in windows, or writes, and none leaves
    /// a lock behind.
    /// </summary>
    [TestMethod]
    public void CommandsOfSeveralThreads_EachAnswerAsAlone()
    {
        var simulation = Seeded();
        using var shared = simulation.CreateOpenConnection();
        var joins = Enumerable.Range(0, 6).Select(seed => Start(() =>
        {
            for (var round = 0; round < 60; round++)
            {
                var id = (((seed * 61) + (round * 37)) % Rows) + 1;
                switch ((seed + round) % 4)
                {
                    case 0:
                        AreEqual(id, Scalar(shared, $"select v from big where id = {id}"));
                        break;
                    case 1:
                        using (var command = shared.CreateCommand($"select id, pad from big where id <= {id % 40} order by id"))
                        using (var reader = command.ExecuteReader())
                        {
                            for (var expected = 1; expected <= id % 40; expected++)
                            {
                                IsTrue(reader.Read());
                                AreEqual(expected, reader.GetInt32(0));
                            }
                            IsFalse(reader.Read());
                        }
                        break;
                    case 2:
                        using (var command = shared.CreateCommand($"update big set v = v where id = {id}"))
                            AreEqual(1, command.ExecuteNonQuery());
                        break;
                    default:
                        AreEqual(2600 + id, Scalar(shared, $"declare @t table (a int); insert @t values ({id}), (2600); select sum(a) from @t"));
                        break;
                }
            }
        })).ToArray();
        foreach (var join in joins)
            IsNull(join());
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
    }

    /// <summary>A command waiting for its turn answers to its own <c>CommandTimeout</c>, and leaves the one it waited for alone.</summary>
    [TestMethod]
    public void WaitForATurn_EndsWithTheCommandsTimeout()
    {
        var simulation = Seeded();
        using var blocker = simulation.CreateOpenConnection();
        using var transaction = blocker.BeginTransaction();
        using (var hold = blocker.CreateCommand("update big set v = 0 where id = 5"))
        {
            hold.Transaction = transaction;
            _ = hold.ExecuteNonQuery();
        }
        using var shared = simulation.CreateOpenConnection();
        var session = Scalar(shared, "select @@spid");
        var waiting = Start(() => Scalar(shared, "update big set v = 6 where id = 5"));
        AwaitLockWait(simulation, session);

        using var second = shared.CreateCommand("select 1");
        second.CommandTimeout = 1;
        AreEqual(-2, Throws<SimulatedSqlException>(second.ExecuteScalar).Number);

        transaction.Rollback();
        IsNull(waiting());
        AreEqual(6, Scalar(shared, "select v from big where id = 5"));
    }

    [TestMethod]
    public void WaitForATurn_EndsWithTheCommandsCancel()
    {
        var simulation = Seeded();
        using var blocker = simulation.CreateOpenConnection();
        using var transaction = blocker.BeginTransaction();
        using (var hold = blocker.CreateCommand("update big set v = 0 where id = 5"))
        {
            hold.Transaction = transaction;
            _ = hold.ExecuteNonQuery();
        }
        using var shared = simulation.CreateOpenConnection();
        var session = Scalar(shared, "select @@spid");
        var waiting = Start(() => Scalar(shared, "update big set v = 6 where id = 5"));
        AwaitLockWait(simulation, session);

        using var second = shared.CreateCommand("select 1");
        using var ended = new ManualResetEventSlim();
        var cancelling = Start(() =>
        {
            while (!ended.Wait(20, TestContext.CancellationToken))
                second.Cancel();
        });
        AreEqual(0, Throws<SimulatedSqlException>(second.ExecuteScalar).Number);
        ended.Set();
        IsNull(cancelling());

        transaction.Rollback();
        IsNull(waiting());
    }

    /// <summary>
    /// An update waiting for the row another thread's reader stands on lets
    /// the reader read on, and goes on once it has let go of the row.
    /// </summary>
    [TestMethod]
    [DataRow("read committed")]
    [DataRow("repeatable read")]
    public void UpdateOfARowAnothersReaderStandsOn_WaitsForTheReaderToReadOn(string isolation)
    {
        var simulation = Seeded();
        using var shared = simulation.CreateOpenConnection();
        var session = Scalar(shared, "select @@spid");
        using var stands = new ManualResetEventSlim();
        using var readOn = new ManualResetEventSlim();
        var read = 0;
        var reading = Start(() =>
        {
            using var command = shared.CreateCommand($"set transaction isolation level {isolation}; select id, pad from big order by id");
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (++read != 10)
                    continue;
                stands.Set();
                readOn.Wait(TestContext.CancellationToken);
            }
        });
        stands.Wait(TestContext.CancellationToken);
        var updating = Start(() =>
        {
            using var update = shared.CreateCommand("update big set v = 0");
            AreEqual(Rows, update.ExecuteNonQuery());
        });
        AwaitLockWait(simulation, session);
        readOn.Set();
        IsNull(updating());
        IsNull(reading());
        AreEqual(Rows, read);
    }

    /// <summary>
    /// Nor does a redefinition of the table, or a write that locks it whole,
    /// take the lock the reader holds for its own while the reader reads on:
    /// every row comes. Which of them goes on first is the threads' affair,
    /// and real ends a TRUNCATE or ALTER TABLE there with Msg 1205 (run
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("truncate table big", "")]
    [DataRow("truncate table big", "with (repeatableread)")]
    [DataRow("alter table big drop column v", "with (holdlock)")]
    [DataRow("alter table big add w int null", "")]
    [DataRow("insert big with (tablockx) (id, v) values (1000, 1)", "with (holdlock)")]
    public void RedefinitionBesideAnothersReader_WaitsForItsLastRow(string statement, string hint)
    {
        var simulation = Seeded();
        using var shared = simulation.CreateOpenConnection();
        var session = Scalar(shared, "select @@spid");
        using var stands = new ManualResetEventSlim();
        using var readOn = new ManualResetEventSlim();
        var read = 0;
        var reading = Start(() =>
        {
            using var command = shared.CreateCommand($"select id, pad from big {hint}");
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (++read != 10)
                    continue;
                stands.Set();
                readOn.Wait(TestContext.CancellationToken);
            }
        });
        stands.Wait(TestContext.CancellationToken);
        var redefining = Start(() =>
        {
            using var command = shared.CreateCommand(statement);
            _ = command.ExecuteNonQuery();
        });
        AwaitLockWait(simulation, session);
        readOn.Set();
        if (redefining() is { } error)
            AreEqual(1205, IsInstanceOfType<SimulatedSqlException>(error).Number);
        IsNull(reading());
        AreEqual(Rows, read);
    }

    /// <summary>A reader closed in the same moment as its connection, by another thread, leaves no lock behind.</summary>
    [TestMethod]
    public void ReaderAndConnectionClosedAtOnce_LeaveNoLock()
    {
        var simulation = Seeded();
        for (var round = 0; round < 100; round++)
        {
            using var shared = simulation.CreateOpenConnection();
            using var command = shared.CreateCommand("select id, pad from big");
            var reader = command.ExecuteReader();
            IsTrue(reader.Read());
            using var both = new Barrier(2);
            var closing = Start(() =>
            {
                both.SignalAndWait(TestContext.CancellationToken);
                shared.Close();
            });
            both.SignalAndWait(TestContext.CancellationToken);
            reader.Dispose();
            IsNull(closing());
        }
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.dm_tran_locks where resource_type <> 'DATABASE'"));
    }

    /// <summary>A command beside another thread's reader of a write's <c>OUTPUT</c> rows waits for it without keeping it from reading on.</summary>
    [TestMethod]
    public void CommandBesideAnothersOutputReader_LetsItReadOn()
    {
        var simulation = Seeded();
        using var shared = simulation.CreateOpenConnection();
        using var stands = new ManualResetEventSlim();
        using var asked = new ManualResetEventSlim();
        var read = 0;
        var reading = Start(() =>
        {
            using var command = shared.CreateCommand("update big set v = v + 1 output inserted.id, inserted.pad");
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (++read != 10)
                    continue;
                stands.Set();
                asked.Wait(TestContext.CancellationToken);
                Thread.Sleep(50);
            }
        });
        stands.Wait(TestContext.CancellationToken);
        asked.Set();
        AreEqual(5, Scalar(shared, "select 5"));
        IsNull(reading());
        AreEqual(Rows, read);
    }

    /// <summary>A message handler may wait for a command another thread runs on the connection.</summary>
    [TestMethod]
    public void HandlerMayWaitForAnothersCommand()
    {
        using var shared = (SimulatedDbConnection)new Simulation().CreateOpenConnection();
        object? answer = null;
        shared.InfoMessage += (_, _) => IsNull(Start(() => answer = Scalar(shared, "select 4"))());
        using var command = shared.CreateCommand("print 'a' select 1");
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(4, answer);
    }

    /// <summary>So may it run one itself.</summary>
    [TestMethod]
    public void HandlerMayRunACommandOfItsOwn()
    {
        using var shared = (SimulatedDbConnection)new Simulation().CreateOpenConnection();
        var answers = new System.Collections.Concurrent.ConcurrentQueue<object?>();
        shared.InfoMessage += (_, _) => answers.Enqueue(Scalar(shared, "select 4"));
        var joins = Enumerable.Range(0, 3).Select(_ => Start(() =>
        {
            for (var round = 0; round < 10; round++)
                AreEqual(1, Scalar(shared, "print 'a' select 1"));
        })).ToArray();
        foreach (var join in joins)
            IsNull(join());
        HasCount(30, answers);
        IsTrue(answers.All(static answer => answer is 4));
    }
}
