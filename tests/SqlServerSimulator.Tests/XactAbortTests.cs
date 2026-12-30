using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>SET XACT_ABORT</c>'s error-promotion semantics, probed against SQL
/// Server 2025 (2026-08-06). The option turns the statement-terminating
/// run-time error family into a batch-aborting, transaction-rolling one; a
/// <c>TRY</c> frame still catches the error but the transaction is left doomed.
/// <c>RAISERROR</c> is the exemption. See
/// <c>docs/transactions.md#set-xact_abort</c>.
/// </summary>
[TestClass]
public sealed class XactAbortTests
{
    private const string Seed = """
        CREATE TABLE parent (id int PRIMARY KEY);
        CREATE TABLE child (id int PRIMARY KEY, pid int REFERENCES parent (id));
        CREATE TABLE t (id int PRIMARY KEY, v int NOT NULL, s varchar(3) NULL);
        INSERT INTO parent (id) VALUES (1);
        """;

    private static DbConnection Seeded()
    {
        var connection = new Simulation().CreateOpenConnection();
        using var seed = connection.CreateCommand(Seed);
        _ = seed.ExecuteNonQuery();
        return connection;
    }

    private static object? Scalar(DbConnection connection, string commandText)
    {
        using var command = connection.CreateCommand(commandText);
        return command.ExecuteScalar();
    }

    /// <summary>
    /// Runs a batch expected to fail and reports the error number it raised
    /// (<c>0</c> for a clean run), so the assertions that follow can read the
    /// session state the failure left behind.
    /// </summary>
    private static int RunReportingError(DbConnection connection, string commandText)
    {
        try
        {
            using var command = connection.CreateCommand(commandText);
            _ = command.ExecuteNonQuery();
            return 0;
        }
        catch (SimulatedSqlException ex)
        {
            return ex.Number;
        }
    }

    /// <summary>
    /// Each row is a run-time error real promotes: with the option OFF the
    /// transaction stands at 1 and the inserted row survives, with it ON the
    /// whole transaction rolls back. Msg numbers as probed — 547 FK, 2627
    /// duplicate key, 515 NOT NULL, 8134 divide by zero, 2628 truncation, 208
    /// deferred name resolution.
    /// </summary>
    [TestMethod]
    [DataRow("INSERT INTO child (id, pid) VALUES (1, 99);", 547)]
    [DataRow("INSERT INTO t (id, v) VALUES (100, 2);", 2627)]
    [DataRow("INSERT INTO t (id, v) VALUES (101, NULL);", 515)]
    [DataRow("SELECT 1 / 0;", 8134)]
    [DataRow("INSERT INTO t (id, v, s) VALUES (102, 1, 'abcd');", 2628)]
    [DataRow("SELECT * FROM no_such_table_zz;", 208)]
    public void PromotedErrorRollsBackWhereTheOptionOffLeavesItStanding(string failing, int expectedNumber)
    {
        using var off = Seeded();
        AreEqual(expectedNumber, RunReportingError(
            off, $"SET XACT_ABORT OFF; BEGIN TRAN; INSERT INTO t (id, v) VALUES (100, 1); {failing}"));
        AreEqual(1, Scalar(off, "SELECT @@TRANCOUNT"));
        AreEqual(1, Scalar(off, "SELECT COUNT(*) FROM t"));

        using var on = Seeded();
        AreEqual(expectedNumber, RunReportingError(
            on, $"SET XACT_ABORT ON; BEGIN TRAN; INSERT INTO t (id, v) VALUES (100, 1); {failing}"));
        AreEqual(0, Scalar(on, "SELECT @@TRANCOUNT"));
        AreEqual(0, Scalar(on, "SELECT COUNT(*) FROM t"));
    }

    /// <summary>
    /// Real's parser leaves a transaction as it is and its binder doesn't,
    /// whatever severity either raises at (probed 2026-12-29 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select id from t where sum(v) > 1", 147, 0)]
    [DataRow("select distinct id from t order by v", 145, 0)]
    [DataRow("select id from t group by 1", 164, 0)]
    [DataRow("select z.* from t", 107, 0)]
    [DataRow("select 1 into #z", 1038, 0)]
    [DataRow("insert t (id, v) values (1, 2, 3)", 110, 0)]
    [DataRow("select top (-1) id from t", 127, 0)]
    [DataRow("declare @n int = -1; select id from t order by id offset @n rows", 10742, 0)]
    [DataRow("select id from t where row_number() over (order by id) = 1", 4108, 0)]
    [DataRow("alter table t add constraint d default sum(1) for v", 147, 0)]
    [DataRow("declare @n int = 101; select top (@n) percent id from t", 1031, 0)]
    [DataRow("select top (101) percent id from t", 1031, 1)]
    [DataRow("select cast(1 as decimal(50, 1))", 2717, 1)]
    [DataRow("select len(1, 2)", 174, 1)]
    [DataRow("select id from t where id", 4145, 1)]
    [DataRow("insert t (id, v) select 1", 120, 1)]
    [DataRow("select parse('1' as nosuch)", 10761, 1)]
    [DataRow("select 1 +", 102, 1)]
    [DataRow("insert t (id, v) exec ('select id from t where sum(v) > 1')", 147, 0)]
    [DataRow("insert t (id, v) exec sp_executesql N'select nosuch from t'", 207, 0)]
    [DataRow("insert t (id, v) exec ('select 1 +')", 102, 1)]
    [DataRow("insert t (id, v) select id, v from (delete t output deleted.id, deleted.v) x where x.id = sum(1)", 5322, 0)]
    [DataRow("print count(*)", 147, 0)]
    public void ErrorRaisedParsingLeavesTheTransaction(string failing, int expectedNumber, int transactions)
    {
        using var connection = Seeded();
        AreEqual(0, RunReportingError(connection, "SET XACT_ABORT ON; BEGIN TRAN; INSERT INTO t (id, v) VALUES (100, 1);"));
        AreEqual(expectedNumber, RunReportingError(connection, failing));
        AreEqual(transactions, Scalar(connection, "SELECT @@TRANCOUNT"));
        AreEqual(transactions, Scalar(connection, "SELECT COUNT(*) FROM t"));
    }

    /// <summary>
    /// The promotion also ends the batch: an error real would let the batch run
    /// past (Msg 8134 with the option off) leaves the following statement unrun
    /// with it on.
    /// </summary>
    [TestMethod]
    public void PromotedErrorEndsTheBatch()
    {
        using var off = Seeded();
        AreEqual(8134, RunReportingError(off, "SET XACT_ABORT OFF; SELECT 1 / 0; INSERT INTO t (id, v) VALUES (7, 7);"));
        AreEqual(1, Scalar(off, "SELECT COUNT(*) FROM t"));

        using var on = Seeded();
        AreEqual(8134, RunReportingError(on, "SET XACT_ABORT ON; SELECT 1 / 0; INSERT INTO t (id, v) VALUES (7, 7);"));
        AreEqual(0, Scalar(on, "SELECT COUNT(*) FROM t"));
    }

    /// <summary>The whole stack, not one level: <c>@@TRANCOUNT</c> 2 reads 0.</summary>
    [TestMethod]
    public void PromotedErrorRollsBackTheWholeStack()
    {
        using var connection = Seeded();
        AreEqual(8134, RunReportingError(connection, "SET XACT_ABORT ON; BEGIN TRAN; BEGIN TRAN; SELECT 1 / 0;"));
        AreEqual(0, Scalar(connection, "SELECT @@TRANCOUNT"));
    }

    /// <summary>
    /// RAISERROR is exempt at every severity: the batch runs on and the
    /// transaction stays committable, in contrast with THROW.
    /// </summary>
    [TestMethod]
    public void RaiserrorIsExemptWhileThrowIsNot()
    {
        using var connection = Seeded();
        AreEqual(50000, RunReportingError(
            connection, "SET XACT_ABORT ON; BEGIN TRAN; RAISERROR('boom', 16, 1); INSERT INTO t (id, v) VALUES (5, 5);"));
        AreEqual(1, Scalar(connection, "SELECT @@TRANCOUNT"));
        AreEqual((short)1, Scalar(connection, "SELECT XACT_STATE()"));
        AreEqual(1, Scalar(connection, "SELECT COUNT(*) FROM t"));
        _ = RunReportingError(connection, "ROLLBACK");

        AreEqual(50000, RunReportingError(
            connection, "SET XACT_ABORT ON; BEGIN TRAN; THROW 50000, 'boom', 1; INSERT INTO t (id, v) VALUES (6, 6);"));
        AreEqual(0, Scalar(connection, "SELECT @@TRANCOUNT"));
        AreEqual(0, Scalar(connection, "SELECT COUNT(*) FROM t"));
    }

    /// <summary>
    /// Inside a TRY the CATCH runs, <c>@@TRANCOUNT</c> is untouched and
    /// <c>XACT_STATE()</c> reads -1. RAISERROR dooms the transaction here even
    /// though it doesn't when uncaught.
    /// </summary>
    [TestMethod]
    [DataRow("INSERT INTO child (id, pid) VALUES (1, 99);", 547)]
    [DataRow("RAISERROR('boom', 16, 1);", 50000)]
    [DataRow("THROW 50000, 'boom', 1;", 50000)]
    public void CaughtErrorDoomsTheTransaction(string failing, int expectedNumber)
    {
        using var connection = Seeded();
        using var command = connection.CreateCommand($"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            BEGIN TRY
                {failing}
            END TRY
            BEGIN CATCH
                SELECT ERROR_NUMBER() AS n, @@TRANCOUNT AS tc, XACT_STATE() AS xs;
            END CATCH
            ROLLBACK;
            """);
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(expectedNumber, reader.GetInt32(0));
        AreEqual(1, reader.GetInt32(1));
        AreEqual((short)-1, reader.GetInt16(2));
    }

    /// <summary>
    /// A statement that writes to the log inside a doomed transaction is
    /// Msg 3930; a read is not. COMMIT and SAVE TRANSACTION take the same
    /// refusal, and a nested TRY can catch it.
    /// </summary>
    [TestMethod]
    [DataRow("INSERT INTO t (id, v) VALUES (9, 1);")]
    [DataRow("CREATE TABLE zz (a int);")]
    [DataRow("COMMIT;")]
    [DataRow("SAVE TRAN s1;")]
    public void DoomedTransactionRefusesWrites(string write)
    {
        using var connection = Seeded();
        AreEqual(3930, Scalar(connection, $"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            BEGIN TRY
                DECLARE @z int = 1 / 0;
            END TRY
            BEGIN CATCH
                BEGIN TRY
                    {write}
                END TRY
                BEGIN CATCH
                    SELECT ERROR_NUMBER();
                END CATCH
            END CATCH
            ROLLBACK;
            """));
    }

    /// <summary>
    /// The catalog writers whose leading token is neither DML nor a
    /// <c>CREATE</c> / <c>ALTER</c> / <c>DROP</c> / <c>TRUNCATE</c> keyword take
    /// the same refusal — and take it <em>before</em> their own name
    /// resolution, so a missing target still reports Msg 3930 (probe-confirmed
    /// against SQL Server 2025, 2026-08-08).
    /// </summary>
    [TestMethod]
    [DataRow("GRANT SELECT ON t TO u1;")]
    [DataRow("REVOKE SELECT ON t FROM u1;")]
    [DataRow("DENY SELECT ON t TO u1;")]
    [DataRow("GRANT SELECT ON SCHEMA::dbo TO u1;")]
    [DataRow("GRANT SELECT ON dbo.nosuch TO u1;")]
    [DataRow("GRANT SELECT ON t TO nosuchuser;")]
    [DataRow("EXEC sp_rename 't', 'tt';")]
    [DataRow("EXEC sp_rename 't.v', 'vv', 'COLUMN';")]
    [DataRow("EXEC sp_rename 'dbo.nosuch', 'x';")]
    [DataRow("EXEC sp_addextendedproperty @name = N'X', @value = N'Y', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N't';")]
    [DataRow("EXEC sp_addextendedproperty @name = N'X', @value = N'Y', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'nosuch';")]
    [DataRow("EXEC sp_dropextendedproperty @name = N'X', @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N't';")]
    public void DoomedTransactionRefusesCatalogWrites(string write)
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("CREATE USER u1 WITHOUT LOGIN").ExecuteNonQuery();
        AreEqual(3930, Scalar(connection, $"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            BEGIN TRY
                DECLARE @z int = 1 / 0;
            END TRY
            BEGIN CATCH
                BEGIN TRY
                    {write}
                END TRY
                BEGIN CATCH
                    SELECT ERROR_NUMBER();
                END CATCH
            END CATCH
            ROLLBACK;
            """));
    }

    /// <summary>
    /// Msg 3930 outranks the read-only database's own Msg 3906 when both apply
    /// (probe-confirmed), which is why the doomed check runs first.
    /// </summary>
    [TestMethod]
    [DataRow("INSERT INTO t (id, v) VALUES (9, 1);")]
    [DataRow("GRANT SELECT ON t TO u1;")]
    public void DoomedTransaction_OutranksTheReadOnlyRefusal(string write)
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("CREATE USER u1 WITHOUT LOGIN").ExecuteNonQuery();
        _ = connection.CreateCommand("ALTER DATABASE CURRENT SET READ_ONLY").ExecuteNonQuery();
        AreEqual(3930, Scalar(connection, $"""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            BEGIN TRY
                DECLARE @z int = 1 / 0;
            END TRY
            BEGIN CATCH
                BEGIN TRY
                    {write}
                END TRY
                BEGIN CATCH
                    SELECT ERROR_NUMBER();
                END CATCH
            END CATCH
            ROLLBACK;
            """));
    }

    /// <summary>A read inside a doomed transaction answers normally.</summary>
    [TestMethod]
    public void DoomedTransactionStillReads()
    {
        using var connection = Seeded();
        AreEqual(1, Scalar(connection, """
            SET XACT_ABORT ON;
            BEGIN TRAN;
            BEGIN TRY
                DECLARE @z int = 1 / 0;
            END TRY
            BEGIN CATCH
                SELECT COUNT(*) FROM parent;
            END CATCH
            ROLLBACK;
            """));
    }

    /// <summary>
    /// A batch that ends with the transaction still doomed reports Msg 3998
    /// and rolls back.
    /// </summary>
    [TestMethod]
    public void DoomedTransactionAtEndOfBatchRaises3998()
    {
        using var connection = Seeded();
        using (var command = connection.CreateCommand("""
            SET XACT_ABORT ON;
            BEGIN TRAN;
            INSERT INTO t (id, v) VALUES (3, 1);
            BEGIN TRY
                DECLARE @z int = 1 / 0;
            END TRY
            BEGIN CATCH
            END CATCH
            """))
        {
            var ex = Throws<SimulatedSqlException>(() => command.ExecuteNonQuery());
            AreEqual(3998, ex.Number);
            AreEqual("Uncommittable transaction is detected at the end of the batch. The transaction is rolled back.", ex.Message);
        }

        AreEqual(0, Scalar(connection, "SELECT @@TRANCOUNT"));
        AreEqual(0, Scalar(connection, "SELECT COUNT(*) FROM t"));
    }

    /// <summary>ROLLBACK inside the CATCH clears the doom and the batch runs on.</summary>
    [TestMethod]
    public void RollbackInCatchClearsTheDoom()
    {
        using var connection = Seeded();
        AreEqual(1, Scalar(connection, """
            SET XACT_ABORT ON;
            BEGIN TRAN;
            BEGIN TRY
                DECLARE @z int = 1 / 0;
            END TRY
            BEGIN CATCH
                ROLLBACK;
                INSERT INTO t (id, v) VALUES (10, 1);
            END CATCH
            SELECT COUNT(*) FROM t;
            """));
    }

    /// <summary>
    /// An error raised inside a procedure with no TRY of its own, called from
    /// inside the caller's TRY, is caught by the caller and dooms the
    /// transaction rather than rolling it back — which is why the TRY question
    /// is asked of the whole session stack, not one batch frame.
    /// </summary>
    [TestMethod]
    public void ProcedureErrorInsideCallerTryDooms()
    {
        using var connection = Seeded();
        using (var create = connection.CreateCommand("CREATE PROC p AS INSERT INTO child (id, pid) VALUES (1, 99);"))
        {
            _ = create.ExecuteNonQuery();
        }

        AreEqual((short)-1, Scalar(connection, """
            SET XACT_ABORT ON;
            BEGIN TRAN;
            BEGIN TRY
                EXEC p;
            END TRY
            BEGIN CATCH
                SELECT XACT_STATE();
            END CATCH
            ROLLBACK;
            """));
    }

    /// <summary>
    /// An uncaught error inside a procedure body ends the whole calling batch,
    /// not just the body.
    /// </summary>
    [TestMethod]
    public void ProcedureErrorEndsTheCallingBatch()
    {
        using var connection = Seeded();
        using (var create = connection.CreateCommand("CREATE PROC p AS INSERT INTO child (id, pid) VALUES (1, 99);"))
        {
            _ = create.ExecuteNonQuery();
        }

        AreEqual(547, RunReportingError(
            connection, "SET XACT_ABORT ON; BEGIN TRAN; EXEC p; INSERT INTO t (id, v) VALUES (11, 1);"));
        AreEqual(0, Scalar(connection, "SELECT @@TRANCOUNT"));
        AreEqual(0, Scalar(connection, "SELECT COUNT(*) FROM t"));
    }

    /// <summary>
    /// A body's own <c>SET XACT_ABORT</c> binds while it runs and reverts when
    /// it returns — for a procedure and for dynamic SQL alike.
    /// </summary>
    [TestMethod]
    public void ModuleScopedSetReverts()
    {
        using var connection = Seeded();
        using (var create = connection.CreateCommand("CREATE PROC p AS SET XACT_ABORT ON;"))
        {
            _ = create.ExecuteNonQuery();
        }

        AreEqual(0, Scalar(connection, "SET XACT_ABORT OFF; EXEC p; SELECT @@OPTIONS & 16384"));
        AreEqual(16384, Scalar(connection, "EXEC ('SET XACT_ABORT ON; SELECT @@OPTIONS & 16384');"));
        AreEqual(0, Scalar(connection, "SELECT @@OPTIONS & 16384"));
    }

    /// <summary>
    /// A body inherits the caller's setting: with the caller ON, the procedure
    /// reads the bit set.
    /// </summary>
    [TestMethod]
    public void BodyInheritsCallerSetting()
    {
        using var connection = Seeded();
        using (var create = connection.CreateCommand("CREATE PROC p AS SELECT @@OPTIONS & 16384;"))
        {
            _ = create.ExecuteNonQuery();
        }

        AreEqual(16384, Scalar(connection, "SET XACT_ABORT ON; EXEC p;"));
    }

    /// <summary><c>@@OPTIONS</c> bit 16384 tracks the option; a fresh session has it clear.</summary>
    [TestMethod]
    public void OptionsBitTracksTheSetting()
    {
        AreEqual(5432, new Simulation().ExecuteScalar("SELECT @@OPTIONS"));
        AreEqual(0, new Simulation().ExecuteScalar("SELECT @@OPTIONS & 16384"));
        AreEqual(16384, new Simulation().ExecuteScalar("SET XACT_ABORT ON; SELECT @@OPTIONS & 16384"));
        AreEqual(0, new Simulation().ExecuteScalar("SET XACT_ABORT ON; SET XACT_ABORT OFF; SELECT @@OPTIONS & 16384"));
    }

    /// <summary>
    /// <c>XACT_STATE()</c> keeps its 0 / 1 readings while nothing is doomed.
    /// </summary>
    [TestMethod]
    public void XactStateReadsZeroAndOneWithoutDoom()
    {
        AreEqual((short)0, new Simulation().ExecuteScalar("SELECT XACT_STATE()"));
        AreEqual((short)1, new Simulation().ExecuteScalar("BEGIN TRAN; SELECT XACT_STATE()"));
    }
    // ---- probed 2026-10-02 against SQL Server 2025 ----

    [TestMethod]
    public void Severity11Error_Uncaught_LeavesTheBatchAndTransactionStanding()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        var ex = sim.AssertSqlError("set xact_abort on; begin tran; insert t values (1); drop table nosuch; insert t values (2); commit", 3701);
        AreEqual(1, ex.Errors.Count);
        AreEqual(2, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public void Severity11Error_Caught_DoomsTheTransaction()
        => AreEqual((short)-1, new Simulation().ExecuteScalar(
            "set xact_abort on; begin tran; begin try drop table nosuch end try begin catch select xact_state() end catch rollback"));

    [TestMethod]
    public void DeferredNameError_InTheTrysOwnScope_RollsBackWithoutDooming()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        var ex = sim.AssertSqlError("set xact_abort on; begin tran; begin try insert t values (1); select * from nosuch; end try begin catch select 'c' end catch", 208);
        AreEqual(1, ex.Errors.Count);
        AreEqual(0, sim.ExecuteScalar("select @@trancount + (select count(*) from t)"));
    }

    [TestMethod]
    public void CalledBatchSyntaxError_Caught_DoomsTheTransaction()
        => AreEqual((short)-1, new Simulation().ExecuteScalar(
            "set xact_abort on; begin tran; begin try exec ('select from') end try begin catch select xact_state() end catch rollback"));

    [TestMethod]
    public void CalledBatchSyntaxError_Uncaught_LeavesTheTransactionStanding()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        _ = sim.AssertSqlError("set xact_abort on; begin tran; exec ('select from'); declare @tc int = @@trancount; insert t values (@tc); commit", 156);
        AreEqual(1, sim.ExecuteScalar("select a from t"));
    }

    [TestMethod]
    public void DoomedTransaction_RefusesToNest_ButTakesTableVariableWrites()
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError("set xact_abort on; begin tran; begin try select 1 / 0 end try begin catch begin tran end catch", 3930);
        AreEqual(0, sim.ExecuteScalar("select @@trancount"));
        var ex = sim.AssertSqlError("set xact_abort on; begin tran; begin try select 1 / 0 end try begin catch declare @t table (a int); insert @t values (1); select count(*) from @t end catch", 3998);
        AreEqual(1, ex.Errors.Count);
    }

    private static Simulation WithKeyedTable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (id int constraint pk_p primary key, n int, d int default 1); insert p values (1, 1, 1); create table c (pid int references p (id))");
        return sim;
    }

    /// <summary>
    /// A constraint refused from the table's definition ends the batch past
    /// the scope's own TRY, with Msg 1750 after it, and leaves the transaction
    /// (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table p add constraint q unique (nosuch)", 1911)]
    [DataRow("alter table p add constraint q default 1 for nosuch", 1752)]
    [DataRow("alter table p add constraint q default 1 for d", 1781)]
    [DataRow("alter table p add constraint q primary key (n)", 1779)]
    [DataRow("alter table p add constraint q foreign key (nosuch) references p (id)", 1769)]
    public void ConstraintRefusedFromTheDefinition_EndsTheBatchAlone(string statement, int number)
    {
        var sim = WithKeyedTable();
        using var connection = sim.CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand($"begin tran; begin try {statement} end try begin catch select 'caught' end catch; select 'after'").ExecuteScalar());
        AreEqual(number, ex.Errors[0].Number);
        AreEqual(1750, ex.Errors[1].Number);
        AreEqual(0, ex.Errors[1].State);
        AreEqual(1, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void ConstraintRefusedFromTheDefinition_InADynamicBatch_IsCaughtByTheCaller()
        => AreEqual("1750 1", WithKeyedTable().ExecuteScalar(
            "begin tran; begin try exec ('alter table p add constraint q unique (nosuch)') end try begin catch select concat(error_number(), ' ', xact_state()) end catch; rollback"));

    /// <summary>
    /// A bare <c>THROW</c> of a structural failure aborts as the failure would
    /// have, so nothing is left for Msg 3998 to roll back (probed 2026-12-30
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("truncate table p", 4712)]
    [DataRow("alter table p add x int not null", 4901)]
    public void StructuralFailure_ThrownAgain_RollsBackWithoutMsg3998(string statement, int number)
    {
        var sim = WithKeyedTable();
        using var connection = sim.CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand($"begin tran; begin try {statement} end try begin catch throw end catch").ExecuteNonQuery());
        AreEqual(1, ex.Errors.Count);
        AreEqual(number, ex.Number);
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void DropOfATemporalTable_Caught_LeavesTheTransactionCommittable()
        => AreEqual("13552 1", new Simulation().ExecuteScalar("""
            create table h (id int not null primary key, f datetime2 generated always as row start not null, t datetime2 generated always as row end not null, period for system_time (f, t)) with (system_versioning = on);
            begin tran; begin try drop table h end try begin catch select concat(error_number(), ' ', xact_state()) end catch; rollback
            """));
}
