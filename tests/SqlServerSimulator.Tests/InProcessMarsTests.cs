using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The MARS rules real SQL Server applies to the requests of one session,
/// which the in-process connection — a MARS one — applies with an open
/// reader as a pending request until it has read past its batch's end
/// (probed 2026-10-06 against SQL Server 2025 over a MARS SqlClient
/// connection). See <c>docs/data-reader.md#in-process-mars-overlapping-readers</c>.
/// </summary>
[TestClass]
public sealed class InProcessMarsTests
{
    private static DbConnection Seeded()
    {
        var connection = new Simulation().CreateOpenConnection();
        using var seed = connection.CreateCommand("create table big (id int primary key, v int not null, pad char(2000) not null default 'x'); insert big (id, v) select value, 0 from generate_series(1, 200)");
        _ = seed.ExecuteNonQuery();
        return connection;
    }

    private static object? Scalar(DbConnection connection, string commandText, DbTransaction? transaction = null)
    {
        using var command = connection.CreateCommand(commandText);
        command.Transaction = transaction;
        return command.ExecuteScalar();
    }

    private static SimulatedSqlException Refused(Action action) => ThrowsExactly<SimulatedSqlException>(action);

    /// <summary>Reads the rest of a reader's batch, returning the error its end raised, if any.</summary>
    private static SimulatedSqlException? Drain(DbDataReader reader)
    {
        try
        {
            do
            {
                while (reader.Read())
                {
                }
            }
            while (reader.NextResult());
            return null;
        }
        catch (SimulatedSqlException error)
        {
            return error;
        }
    }

    [TestMethod]
    public void ConnectionString_AnnouncesMars()
    {
        using var connection = new Simulation().CreateDbConnection();
        AreEqual("MultipleActiveResultSets=True", connection.ConnectionString);
    }

    /// <summary>
    /// A begin while a reader is pending is Msg 3988 at line 1; once the
    /// reader has read past the end of a single-statement batch it no longer
    /// counts.
    /// </summary>
    [TestMethod]
    public void BeginTransaction_WhileAReaderIsPending_IsMsg3988()
    {
        using var connection = Seeded();
        using var command = connection.CreateCommand("select id, pad from big order by id");
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());

        var refused = Refused(() => connection.BeginTransaction());
        AreEqual(3988, refused.Number);
        AreEqual(1, refused.LineNumber);

        while (reader.Read())
        {
        }
        connection.BeginTransaction().Rollback();
    }

    /// <summary>
    /// A reader counts as outstanding until it has read past its end, however
    /// small its result: SqlClient tells real so in each request's header.
    /// </summary>
    [TestMethod]
    public void BeginTransaction_WhileASmallReaderIsUnread_IsMsg3988()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select 1");
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(3988, Refused(() => connection.BeginTransaction()).Number);
        IsFalse(reader.Read());
        connection.BeginTransaction().Rollback();
    }

    /// <summary>
    /// A commit under a small reader in the transaction is refused with
    /// Msg 3981 though its response has all gone out — which also means its
    /// batch had already run on, and the rollback the refusal makes leaves
    /// it alone: no Msg 3989, no Msg 3998.
    /// </summary>
    [TestMethod]
    public void Commit_UnderASmallReaderInTheTransaction_IsMsg3981_AndLeavesTheReaderAlone()
    {
        using var connection = Seeded();
        var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand("select 1; select concat(@@trancount, ',', xact_state())");
        command.Transaction = transaction;
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());

        AreEqual(3981, Refused(transaction.Commit).Number);
        AreEqual(1, Scalar(connection, "select 1"));
        IsFalse(reader.Read());
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual("1,1", reader.GetString(0));
        IsNull(Drain(reader));
    }

    /// <summary>
    /// A reader that began outside any transaction doesn't stop another
    /// command beginning, saving and committing its own.
    /// </summary>
    [TestMethod]
    public void AutocommitReader_LeavesAnotherCommandFreeToCommit()
    {
        using var connection = Seeded();
        using var command = connection.CreateCommand("select id, pad from big order by id");
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());

        AreEqual(0, Scalar(connection, "begin tran; save tran s; update big set v = 5 where id = 1; commit; select @@trancount"));
        AreEqual("0,5", Scalar(connection, "select concat(@@trancount, ',', (select v from big where id = 1))"));
        IsNull(Drain(reader));
    }

    /// <summary>
    /// A commit or save point under a pending reader working in the
    /// transaction, or a rollback to a save point it has, is Msg 3981 at line 1
    /// — through the API (state 1, 2 or 3) or by SQL text — and rolls the transaction back; until the reader has
    /// finished every command is Msg 3989, and its batch carries on doomed
    /// and ends with Msg 3998.
    /// </summary>
    [TestMethod]
    [DataRow("api commit", 1)]
    [DataRow("api save", 2)]
    [DataRow("commit", 1)]
    [DataRow("save tran s", 2)]
    [DataRow("api rollback", 3)]
    [DataRow("rollback tran earlier", 3)]
    public void TransactionOperation_UnderAPendingReaderInTheTransaction_IsMsg3981(string operation, int state)
    {
        using var connection = Seeded();
        var transaction = connection.BeginTransaction();
        transaction.Save("earlier");
        AreEqual(1, Scalar(connection, "update big set v = 5 where id = 1; select @@rowcount", transaction));
        using var command = connection.CreateCommand("select id, pad from big order by id; select concat(@@trancount, ',', xact_state())");
        command.Transaction = transaction;
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());

        AreEqual(6401, Refused(() => transaction.Rollback("nosuch")).Number);
        var refused = Refused(() =>
        {
            switch (operation)
            {
                case "api commit":
                    transaction.Commit();
                    break;
                case "api save":
                    transaction.Save("s");
                    break;
                case "api rollback":
                    transaction.Rollback("earlier");
                    break;
                default:
                    _ = Scalar(connection, operation, transaction);
                    break;
            }
        });
        AreEqual(3981, refused.Number);
        AreEqual(state, refused.State);
        AreEqual(1, refused.LineNumber);
        AreEqual(3989, Refused(() => Scalar(connection, "select 1")).Number);

        while (reader.Read())
        {
        }
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual("1,-1", reader.GetString(0));
        var end = Drain(reader);
        IsNotNull(end);
        AreEqual(3998, end.Number);
        AreEqual("0,0", Scalar(connection, "select concat(@@trancount, ',', (select v from big where id = 1))"));
    }

    /// <summary>
    /// A rollback under a pending reader working in the transaction goes
    /// ahead, but the reader's batch then refuses a write with Msg 3930.
    /// </summary>
    [TestMethod]
    public void Rollback_UnderAPendingReader_LeavesItsBatchDoomed()
    {
        using var connection = Seeded();
        var transaction = connection.BeginTransaction();
        using (var command = connection.CreateCommand("select id, pad from big order by id; update big set v = 9 where id = 2"))
        {
            command.Transaction = transaction;
            using var reader = command.ExecuteReader();
            IsTrue(reader.Read());

            transaction.Rollback();
            AreEqual(3989, Refused(() => Scalar(connection, "select 1")).Number);
            var refused = Drain(reader);
            IsNotNull(refused);
            AreEqual(3930, refused.Number);
        }
        AreEqual("0,0", Scalar(connection, "select concat(@@trancount, ',', (select v from big where id = 2))"));
    }

    /// <summary>
    /// A transaction a batch begins and leaves open while a reader is pending
    /// is rolled back with Msg 3997, as a MARS batch's; with nothing else
    /// pending the batch leaves it open, as a batch on a connection without
    /// MARS does.
    /// </summary>
    [TestMethod]
    public void BatchTransactionLeftOpen_WhileAReaderIsPending_IsMsg3997()
    {
        using var connection = Seeded();
        using (var command = connection.CreateCommand("select id, pad from big order by id"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            var stillActive = Refused(() => Scalar(connection, "begin tran; update big set v = 5 where id = 1"));
            AreEqual(3997, stillActive.Number);
            AreEqual(1, stillActive.LineNumber);
            AreEqual("0,0", Scalar(connection, "select concat(@@trancount, ',', (select v from big where id = 1))"));
        }

        AreEqual(1, Scalar(connection, "begin tran; select @@trancount"));
        AreEqual(1, Scalar(connection, "select @@trancount"));
    }

    /// <summary>
    /// While a reader is parked on a DML statement's <c>OUTPUT</c> rows larger
    /// than what real gets ahead of its client, every other command is
    /// Msg 3980; smaller rows hold nothing.
    /// </summary>
    // One refusal a case, each taking the seconds real's does.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DmlOutputRowsBeingRead_RefuseOtherCommandsWithMsg3980(bool begins)
    {
        using var connection = Seeded();
        using (var command = connection.CreateCommand("update big set v = v + 1 output inserted.id, inserted.pad"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            var busy = begins ? Refused(() => connection.BeginTransaction()) : Refused(() => Scalar(connection, "select 1"));
            AreEqual(3980, busy.Number);
            if (!begins)
                AreEqual(1, busy.LineNumber);
            IsNull(Drain(reader));
        }
        AreEqual(1, Scalar(connection, "select 1"));

        using (var command = connection.CreateCommand("update big set v = v + 1 output inserted.id where id <= 10"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual(1, Scalar(connection, "select 1"));
        }
    }

    /// <summary>
    /// A command meeting a DML statement's <c>OUTPUT</c> rows still going out
    /// waits before Msg 3980 refuses it, as real's does until its deadlock
    /// monitor's next pass, so a shorter <c>CommandTimeout</c> expires first
    /// (probed 2026-10-09 against SQL Server 2025: refused after 3.8 to 5.0
    /// seconds, timed out after 2).
    /// </summary>
    [TestMethod]
    public void DmlOutputRowsBeingRead_AShortTimeoutExpiresBeforeMsg3980()
    {
        using var connection = Seeded();
        using var command = connection.CreateCommand("update big set v = v + 1 output inserted.id, inserted.pad");
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        using var probe = connection.CreateCommand("select 1");
        probe.CommandTimeout = 1;
        AreEqual(-2, Refused(() => probe.ExecuteScalar()).Number);
        IsNull(Drain(reader));
    }

    /// <summary>
    /// A batch runs on as far as its output fits what real gets ahead of its
    /// client: past a small result set at once, past a large one once the
    /// reader has read its last row. What a statement run ahead reported
    /// waits for the advance onto it.
    /// </summary>
    [TestMethod]
    public void Batch_RunsAheadOfTheReader_AsFarAsItsOutputFits()
    {
        using var connection = Seeded();
        using (var command = connection.CreateCommand("select 1; update big set v = 6 where id = 1; select 2"))
        using (var reader = command.ExecuteReader())
        {
            AreEqual(6, Scalar(connection, "select v from big where id = 1"));
            AreEqual(-1, reader.RecordsAffected);
            IsTrue(reader.NextResult());
            AreEqual(1, reader.RecordsAffected);
        }

        using (var command = connection.CreateCommand("select id, pad from big order by id; update big set v = 7 where id = 1; select 2"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual(6, Scalar(connection, "select v from big where id = 1"));
            while (reader.Read())
            {
            }
            AreEqual(7, Scalar(connection, "select v from big where id = 1"));
            IsTrue(reader.NextResult());
            IsTrue(reader.Read());
            AreEqual(2, reader.GetInt32(0));
        }
    }

    /// <summary>
    /// Each command works on its own copy of the session's settings,
    /// <c>@@ROWCOUNT</c>, <c>@@ERROR</c> and identity values: a reader's
    /// later statements read its own whatever another command did meanwhile,
    /// that command starts from what the last finished one left, and the
    /// last to finish publishes its own (probed 2026-10-06 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    public void SettingsRowCountErrorAndIdentity_AreEachCommandsOwn()
    {
        using var connection = Seeded();
        using (var seed = connection.CreateCommand("create table ident (id int identity, x int)"))
            _ = seed.ExecuteNonQuery();
        const string Read = "select concat(@@rowcount, ',', @@error, ',', scope_identity(), ',', @@identity, ',', isdate('13/01/2020'), ',', @@options & 512)";

        using (var command = connection.CreateCommand("set nocount on; insert ident (x) values (1); select id, pad from big order by id; " + Read))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual(8134, Refused(() => Scalar(connection, "set dateformat dmy; insert ident (x) values (2), (3); select 1/0")).Number);
            AreEqual("8134,3,3,1,0", Scalar(connection, "select concat(@@error, ',', scope_identity(), ',', @@identity, ',', isdate('13/01/2020'), ',', @@options & 512)"));
            while (reader.Read())
            {
            }
            IsTrue(reader.NextResult());
            IsTrue(reader.Read());
            AreEqual("200,0,1,1,0,512", reader.GetString(0));
        }

        AreEqual("1,0,1,1,0,512", Scalar(connection, Read));
    }

    /// <summary>
    /// A transaction a reader's batch began is that batch's own: other
    /// commands see no transaction and can't commit it while the reader is
    /// still reading, and the batch commits it once it carries on (probed
    /// 2026-10-06 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void TransactionAReadersBatchBegan_IsInvisibleToOtherCommands()
    {
        using var connection = Seeded();
        using (var command = connection.CreateCommand("begin tran; update big set v = 1 where id = 1; select id, pad from big order by id; select @@trancount; commit"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual(0, Scalar(connection, "select @@trancount"));
            AreEqual(3902, Refused(() => Scalar(connection, "commit")).Number);
            while (reader.Read())
            {
            }
            IsTrue(reader.NextResult());
            IsTrue(reader.Read());
            AreEqual(1, reader.GetInt32(0));
            IsNull(Drain(reader));
        }

        AreEqual("0,1", Scalar(connection, "select concat(@@trancount, ',', (select v from big where id = 1))"));
    }

    /// <summary>
    /// A cancel while a reader is still reading a <c>SELECT</c> ends its batch
    /// there: the statements after it never run (probed 2026-10-06 against
    /// SQL Server 2025).
    /// </summary>
    /// <summary>
    /// A batch pauses inside a block, a <c>TRY</c>, a <c>CATCH</c>, an
    /// <c>IF</c> or a <c>WHILE</c> as it does between its own statements: the
    /// statement after a large result set there runs once the reader has read
    /// it, and another command run meanwhile sees neither that statement's
    /// write nor the open blocks' error (probed 2026-10-07 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin select id, pad from big order by id; update big set v = 7 where id = 1 end")]
    [DataRow("if 1 = 0 select 1 else begin select id, pad from big order by id; update big set v = 7 where id = 1 end")]
    [DataRow("declare @i int = 0; while @i < 1 begin select id, pad from big order by id; update big set v = 7 where id = 1; set @i += 1 end")]
    [DataRow("begin try select id, pad from big order by id; update big set v = 7 where id = 1 end try begin catch end catch")]
    [DataRow("begin try declare @z int = 1 / 0 end try begin catch select id, pad from big order by id; update big set v = 7 where id = 1 end catch")]
    public void LaterStatementInACompoundStatement_RunsOnceTheReaderHasReadTheSelectBeforeIt(string batch)
    {
        using var connection = Seeded();
        using var command = connection.CreateCommand(batch);
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(0, Scalar(connection, "select v from big where id = 1"));
        AreEqual(-1, Scalar(connection, "select isnull(error_number(), -1)"));
        while (reader.Read())
        {
        }
        AreEqual(7, Scalar(connection, "select v from big where id = 1"));
        IsNull(Drain(reader));
    }

    /// <summary>
    /// A batch pauses inside a procedure or dynamic-SQL call too, and another
    /// command run meanwhile runs outside the call: at nesting level 0, as
    /// the session's own identity rather than the module's <c>EXECUTE AS</c>,
    /// with the module's settings and <c>#temp</c> tables out of its sight
    /// (probed 2026-10-07 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec pbig")]
    [DataRow("exec ('select id, pad from big order by id; update big set v = 7 where id = 1')")]
    [DataRow("exec sp_executesql N'select id, pad from big order by id; update big set v = 7 where id = 1'")]
    public void LaterStatementInACall_RunsOnceTheReaderHasReadTheSelectBeforeIt(string batch)
    {
        using var connection = Seeded();
        using (var create = connection.CreateCommand("create user u1 without login; grant select, update on big to u1"))
            _ = create.ExecuteNonQuery();
        using (var create = connection.CreateCommand("create proc pbig with execute as 'u1' as set dateformat dmy; create table #inproc (x int); select id, pad from big order by id; update big set v = 7 where id = 1"))
            _ = create.ExecuteNonQuery();
        using var command = connection.CreateCommand(batch);
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("0|0|dbo|mdy|-1", Scalar(connection, "select concat((select v from big where id = 1), '|', @@nestlevel, '|', user_name(), '|', (select date_format from sys.dm_exec_requests where session_id = @@spid and request_id = current_request_id()), '|', isnull(object_id('tempdb..#inproc'), -1))"));
        while (reader.Read())
        {
        }
        AreEqual(7, Scalar(connection, "select v from big where id = 1"));
        IsNull(Drain(reader));
    }

    /// <summary>
    /// While a reader is open no other command changes the session's context,
    /// though one may do so inside a module or dynamic SQL, and carries on
    /// after the refusal (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ExecuteAsBesideAnOpenReader_IsRefused()
    {
        using var connection = Seeded();
        using (var create = connection.CreateCommand("create user u1 without login; create application role ar with password = 'App!Pass123'; create table went (what varchar(20))"))
            _ = create.ExecuteNonQuery();
        using (var command = connection.CreateCommand("select id, pad from big order by id"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            foreach (var change in (string[])["execute as user = 'u1'", "setuser 'u1'", "exec sp_setapprole 'ar', 'App!Pass123'", "exec sp_executesql N'execute as user = ''u1'''"])
            {
                var refused = Refused(() => Scalar(connection, change + "; insert went values ('on')"));
                AreEqual(15408, refused.Number);
                AreEqual("\"Impersonate Session Security Context\" cannot be called in this batch because a simultaneous batch has called it.", refused.Message);
            }
            AreEqual("dbo 4", Scalar(connection, "select concat(user_name(), ' ', count(*)) from went"));
            AreEqual("u1", Scalar(connection, "exec('execute as user = ''u1''; select user_name(); revert')"));
            AreEqual("dbo", Scalar(connection, "revert; select user_name()"));
            IsNull(Drain(reader));
        }

        AreEqual("u1", Scalar(connection, "execute as user = 'u1'; select user_name()"));
        using (var command = connection.CreateCommand("select value from generate_series(1, 100000)"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual("\"Revert Session Security Context\" cannot be called in this batch because a simultaneous batch has called it.", Refused(() => Scalar(connection, "revert")).Message);
            AreEqual("u1", Scalar(connection, "select user_name()"));
        }

        AreEqual("dbo", Scalar(connection, "revert; select user_name()"));
    }

    /// <summary>
    /// A batch's own <c>EXECUTE AS</c> or <c>REVERT</c> changes the session's
    /// context: the next command to begin while the batch still runs is
    /// refused with Msg 15386, and the one after runs in the changed context
    /// (probed 2026-10-07 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ExecuteAsInARunningBatch_RefusesTheNextCommandOnce()
    {
        using var connection = Seeded();
        using (var create = connection.CreateCommand("create user u1 without login; grant select on big to u1"))
            _ = create.ExecuteNonQuery();
        using (var command = connection.CreateCommand("execute as user = 'u1'; select id, pad from big order by id; revert; select id, pad from big order by id"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            var refused = Refused(() => Scalar(connection, "select user_name()"));
            AreEqual(15386, refused.Number);
            AreEqual("Another batch in the session is changing security context, new batch is not allowed to start.", refused.Message);
            AreEqual("u1", Scalar(connection, "select user_name()"));
            IsTrue(reader.NextResult());
            IsTrue(reader.Read());
            AreEqual(15386, Refused(() => Scalar(connection, "select user_name()")).Number);
            AreEqual("dbo", Scalar(connection, "select user_name()"));
            IsNull(Drain(reader));
        }

        using (var command = connection.CreateCommand("if 1 = 0 execute as user = 'u1'; select id, pad from big order by id"))
        using (var reader = command.ExecuteReader())
        {
            IsTrue(reader.Read());
            AreEqual("dbo", Scalar(connection, "select user_name()"));
        }
    }

    [TestMethod]
    public void CancelWhileReadingASelect_TheStatementsAfterItNeverRun()
    {
        using var connection = Seeded();
        using (var command = connection.CreateCommand("select id, pad from big order by id; update big set v = 9 where id = 1"))
        {
            var reader = command.ExecuteReader();
            IsTrue(reader.Read());
            AreEqual(0, Scalar(connection, "select v from big where id = 1"));
            command.Cancel();
            reader.Dispose();
        }

        AreEqual(0, Scalar(connection, "select v from big where id = 1"));
    }

    /// <summary>
    /// A command takes the lowest request id no unread reader holds, from 2,
    /// as SqlClient's MARS logical sessions number them, and
    /// <c>sys.dm_exec_requests</c> lists a reader whose batch is still
    /// running as suspended on <c>ASYNC_NETWORK_IO</c>, with its own text
    /// (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Requests_AreNumbered_AndARunningReaderIsListedSuspended()
    {
        using var connection = Seeded();
        const string List = "select string_agg(concat(r.request_id, ':', r.status, ':', r.command, ':', isnull(r.wait_type, '-'), ':', left(t.text, 5)), ',') within group (order by r.request_id) from sys.dm_exec_requests r cross apply sys.dm_exec_sql_text(r.sql_handle) t where r.session_id = @@spid";

        AreEqual(2, Scalar(connection, "select current_request_id()"));
        using var first = connection.CreateCommand("/*A*/select id, pad from big order by id");
        using var firstReader = first.ExecuteReader();
        IsTrue(firstReader.Read());
        using (var second = connection.CreateCommand("/*B*/select id, pad from big order by id"))
        using (var secondReader = second.ExecuteReader())
        {
            IsTrue(secondReader.Read());
            AreEqual("2:suspended:SELECT:ASYNC_NETWORK_IO:/*A*/,3:suspended:SELECT:ASYNC_NETWORK_IO:/*B*/,4:running:SELECT:-:selec", Scalar(connection, List));
        }
        AreEqual("2:suspended:SELECT:ASYNC_NETWORK_IO:/*A*/,3:running:SELECT:-:selec", Scalar(connection, List));
        IsNull(Drain(firstReader));
    }
}
