using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Tests for <c>BEGIN TRY ... END TRY BEGIN CATCH ... END CATCH</c>,
/// the <c>ERROR_*()</c> functions, live <c>@@ERROR</c>, and <c>THROW</c>
/// (both forms). Semantics probed against SQL Server 2025 (2026-05-12).
/// </summary>
[TestClass]
public sealed class TryCatchTests
{
    // ---- basic TRY/CATCH ----

    /// <summary>
    /// A THROW ending the batch from a CATCH body is the one error: the parse
    /// stops there rather than reading on for END CATCH, and the reader hands
    /// out the caught SELECT's rows without raising its caught error (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin try select 10 / x from (values (1), (0)) v (x); end try begin catch throw; end catch;", 8134)]
    [DataRow("begin try select 10 / x from (values (1), (0)) v (x); end try begin catch throw 50001, 'm', 1; end catch", 50001)]
    public void ThrowInCatch_IsTheOneError(string sql, int number)
    {
        using var reader = new Simulation().ExecuteReader(sql);
        IsTrue(reader.Read());
        AreEqual(10, reader.GetInt32(0));
        IsFalse(reader.Read());
        var error = Throws<SimulatedSqlException>(() => reader.NextResult());
        AreEqual(number, error.Number);
        HasCount(1, error.Errors);
    }

    [TestMethod]
    public void Try_NoError_ReturnsTryBody()
        => AreEqual(1, new Simulation().ExecuteScalar(
            "begin try select 1 end try begin catch select 2 end catch"));

    [TestMethod]
    public void Try_BadConversion_Caught_ReturnsCatchBody()
        => AreEqual(2, new Simulation().ExecuteScalar(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select 2 end catch"));

    [TestMethod]
    public void Try_ConversionError_Caught()
        => AreEqual("caught", new Simulation().ExecuteScalar(
            "declare @x int; begin try set @x = 'abc' end try begin catch select 'caught' end catch"));

    [TestMethod]
    public void Try_ConstraintViolation_Caught()
        => AreEqual("caught", new Simulation().ExecuteScalar("""
            create table t (id int primary key);
            insert into t values (1);
            begin try insert into t values (1) end try begin catch select 'caught' end catch
            """));

    // ---- statement-level atomicity preserved ----

    [TestMethod]
    public void Try_MultiRowInsert_MidFailure_RollsBackPartial()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            create table #t (id int primary key);
            begin try insert into #t values (1), (1), (2) end try begin catch select count(*) from #t end catch
            """));

    // ---- ERROR_*() functions ----

    [TestMethod]
    public void ErrorNumber_BadConversion_Returns245()
        => AreEqual(245, new Simulation().ExecuteScalar(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select error_number() end catch"));

    [TestMethod]
    public void ErrorMessage_BadConversion_ReturnsMessage()
    {
        var msg = (string?)new Simulation().ExecuteScalar(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select error_message() end catch");
        Contains("Conversion failed", msg!, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void ErrorSeverity_Returns16()
        => AreEqual(16, new Simulation().ExecuteScalar(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select error_severity() end catch"));

    [TestMethod]
    public void ErrorState_BadConversion_Returns1()
        => AreEqual(1, new Simulation().ExecuteScalar(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select error_state() end catch"));

    [TestMethod]
    public void ErrorLine_SingleLineBatch_Returns1()
        => AreEqual(1, new Simulation().ExecuteScalar(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select error_line() end catch"));

    /// <summary>
    /// The failing SET is on batch line 3; ERROR_LINE() reports it, not the
    /// TRY / batch start.
    /// </summary>
    [TestMethod]
    public void ErrorLine_MultiLineBatch_ReportsFailingStatementLine()
        => AreEqual(3, new Simulation().ExecuteScalar(
            "declare @x int\nbegin try\nset @x = cast('abc' as int)\nend try begin catch select error_line() end catch"));

    [TestMethod]
    public void ErrorLine_MatchesExceptionLineNumber()
    {
        // ERROR_LINE() reports the same line the surfaced exception carries.
        var sim = new Simulation();
        var caught = sim.AssertSqlError("declare @x int\nset @x = cast('abc' as int)", 245);
        AreEqual(2, caught.LineNumber);
        AreEqual(2, sim.ExecuteScalar(
            "declare @x int\nbegin try set @x = cast('abc' as int) end try begin catch select error_line() end catch"));
    }

    /// <summary>
    /// Errors real places by a token rather than by their statement (probed
    /// 2027-01-01 against SQL Server 2025): a repeated variable on the token
    /// after its declaration, <c>FOR SYSTEM_TIME</c> on the table's name, a
    /// <c>MATCH</c>'s on the pattern's end.
    /// </summary>
    [TestMethod]
    [DataRow("declare @p int\ndeclare @p int\n\nselect 1", 134, 4)]
    [DataRow("declare @p int = 1\ndeclare @p int =\n2\n\nselect 1", 134, 5)]
    [DataRow("declare @p int, @p decimal(5,\n2)\n, @q int", 134, 3)]
    [DataRow("declare @p int\ndeclare @p int", 134, 2)]
    [DataRow("declare @p table (a int)\ndeclare @p table (a int)\n\nselect 1", 134, 2)]
    [DataRow("declare @p int\ndeclare @p cursor\n\nselect 1", 134, 4)]
    [DataRow("select a\nfrom t\nfor system_time all", 13544, 2)]
    [DataRow("select 1 from t t1, e, t t2\nwhere match(\nt1-(e)->\nt2)", 13901, 4)]
    public void ErrorLine_OfAToken(string sql, int number, int line)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int)", "create table e as edge");
        AreEqual(line, simulation.AssertSqlError(sql, number).LineNumber);
    }

    [TestMethod]
    public void ErrorProcedure_OutsideProc_ReturnsNull()
    {
        using var reader = new Simulation().ExecuteReader(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select error_procedure() end catch");
        IsTrue(reader.Read());
        IsTrue(reader.IsDBNull(0));
    }

    [TestMethod]
    public void Error_Functions_OutsideCatch_ReturnNull()
    {
        using var reader = new Simulation().ExecuteReader(
            "select error_number(), error_message(), error_severity(), error_state(), error_line(), error_procedure()");
        IsTrue(reader.Read());
        for (var i = 0; i < 6; i++)
            IsTrue(reader.IsDBNull(i), $"column {i} should be NULL outside CATCH");
    }

    // ---- @@ERROR live behavior ----

    [TestMethod]
    public void AtAtError_InsideCatch_ReturnsErrorNumber()
        => AreEqual(245, new Simulation().ExecuteScalar(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select @@error end catch"));

    [TestMethod]
    public void AtAtError_AfterCatch_Returns0()
    {
        // Inside CATCH: SELECT @@ERROR reads 245 (failing stmt's value).
        // That SELECT succeeds, so @@ERROR resets to 0 immediately after.
        // The follow-up SELECT @@ERROR reads 0.
        using var reader = new Simulation().ExecuteReader(
            "begin try declare @tv int = cast('abc' as int) end try begin catch select @@error as inside end catch; select @@error as after");
        IsTrue(reader.Read());
        AreEqual(245, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(0, reader.GetInt32(0));
    }

    [TestMethod]
    public void AtAtError_NoTryCatch_StaysZero()
        => AreEqual(0, new Simulation().ExecuteScalar(
            "select @@error"));

    // ---- nested TRY/CATCH ----

    [TestMethod]
    public void NestedTry_InnerCatchSwallows_OuterDoesntFire()
    {
        // The inner CATCH eats the bad-conversion, the outer TRY runs to
        // completion without an error, and its CATCH is skipped. Result:
        // nothing visible to the caller.
        using var reader = new Simulation().ExecuteReader(
            "begin try begin try declare @tv int = cast('abc' as int) end try begin catch end catch end try begin catch select 'outer' end catch");
        // No row set produced.
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void NestedTry_InnerRethrows_OuterCatches()
        => AreEqual(245, new Simulation().ExecuteScalar(
            "begin try begin try declare @tv int = cast('abc' as int) end try begin catch throw end catch end try begin catch select error_number() end catch"));

    [TestMethod]
    public void NestedTry_InnerCatchOwnError_OuterDoesntSee()
    {
        // Inner CATCH absorbs the bad conversion, then the outer CATCH
        // won't run since the outer TRY block completes normally.
        using var reader = new Simulation().ExecuteReader(
            "begin try begin try declare @tv int = cast('abc' as int) end try begin catch select 'inner-caught' end catch end try begin catch select 'outer' end catch");
        IsTrue(reader.Read());
        AreEqual("inner-caught", reader.GetString(0));
        IsFalse(reader.NextResult());
    }

    // ---- THROW ----

    [TestMethod]
    public void Throw_NoArgs_OutsideCatch_Msg10704()
        => new Simulation().AssertSqlError("throw", 10704);

    /// <summary>
    /// The Msg 10704 check is lexical — a bare THROW inside a CATCH whose
    /// TRY body succeeded (so the CATCH skip-parses) must not raise it.
    /// SSMS's Select-Top-1000 server-properties batch has this shape:
    /// the CATCH rethrows unless ERROR_NUMBER() is a tolerated permission
    /// error, and the TRY body normally succeeds.
    /// </summary>
    [TestMethod]
    public void Throw_NoArgs_InsideSkippedCatch_Parses()
        => AreEqual(7, new Simulation().ExecuteScalar("""
            declare @x int;
            begin try set @x = 1 end try
            begin catch
                if (error_number() not in (297, 300)) begin throw end
            end catch
            select 7
            """));

    [TestMethod]
    public void Throw_NoArgs_InsideCatch_Rethrows()
    {
        // Bare `throw` re-raises out of the batch (no outer TRY/CATCH).
        var ex = new Simulation().AssertSqlError(
            "begin try declare @tv int = cast('abc' as int) end try begin catch throw end catch", 245);
        Contains("Conversion failed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void Throw_Value_RaisesCustomError()
    {
        var ex = new Simulation().AssertSqlError(
            "throw 50001, 'custom message', 7", 50001);
        AreEqual("custom message", ex.Message);
        AreEqual(7, ex.State);
        AreEqual(16, ex.Class);
    }

    /// <summary>Only the state's low byte is kept, so 256 raises state 0.</summary>
    [TestMethod]
    [DataRow("0", 0)]
    [DataRow("255", 255)]
    [DataRow("256", 0)]
    [DataRow("300", 44)]
    [DataRow("2147483647", 255)]
    [DataRow("@s", 1)]
    public void Throw_Value_StateKeepsItsLowByte(string state, int expected)
        => AreEqual(expected, new Simulation().AssertSqlError($"declare @s int = 257; throw 50000, 'x', {state}", 50000).State);

    [TestMethod]
    [DataRow("throw 50000, 'x', -1", "Invalid value -1 for state. State value must not be less than 0.")]
    [DataRow("declare @s int = -3; throw 50000, 'x', @s", "Invalid value -3 for state. State value must not be less than 0.")]
    public void Throw_Value_NegativeState_RaisesMsg2756(string sql, string message)
        => new Simulation().AssertSqlError(sql, 2756, message);

    /// <summary>
    /// A number below 50000 is Msg 35100 — including the 0 a NULL variable
    /// reads as — and it is checked before the state.
    /// </summary>
    [TestMethod]
    [DataRow("throw 49999, 'x', 1", 49999)]
    [DataRow("throw -5, 'x', 1", -5)]
    [DataRow("throw 49999, 'x', -1", 49999)]
    [DataRow("declare @n int; throw @n, 'x', 1", 0)]
    public void Throw_Value_NumberBelow50000_RaisesMsg35100(string sql, int number)
    {
        var ex = new Simulation().AssertSqlError(sql, 35100);
        AreEqual(string.Create(CultureInfo.InvariantCulture, $"Error number {number} in the THROW statement is outside the valid range. Specify an error number in the valid range of 50000 to 2147483647."), ex.Message);
        AreEqual(10, ex.State);
    }

    /// <summary>
    /// A variable argument converts the way <c>CAST</c> would, and a NULL one
    /// reads as 0 or the empty message.
    /// </summary>
    [TestMethod]
    [DataRow("declare @n varchar(10) = '50002';", "@n, 'x', 1", 50002, "x", 1)]
    [DataRow("declare @n decimal(10, 2) = 50003.7;", "@n, 'x', 1", 50003, "x", 1)]
    [DataRow("declare @m int = 5;", "50000, @m, 1", 50000, "5", 1)]
    [DataRow("declare @m nvarchar(10);", "50000, @m, 1", 50000, "", 1)]
    [DataRow("declare @s int;", "50000, 'x', @s", 50000, "x", 0)]
    public void Throw_Value_VariableArgumentsConvert(string declare, string arguments, int number, string message, int state)
    {
        using var reader = new Simulation().ExecuteReader($"""
            {declare}
            begin try throw {arguments} end try
            begin catch select error_number(), error_message(), error_state() end catch
            """);
        IsTrue(reader.Read());
        AreEqual(number, reader.GetInt32(0));
        AreEqual(message, reader.GetString(1));
        AreEqual(state, reader.GetInt32(2));
    }

    [TestMethod]
    public void Throw_Value_NumberVariableOverflowingInt_RaisesMsg8115()
        => new Simulation().AssertSqlError("declare @n bigint = 3000000000; throw @n, 'x', 1", 8115);

    /// <summary>
    /// Each argument is a literal or a variable: an expression, parentheses or
    /// a unary <c>+</c> is a syntax error, and a number literal that isn't an
    /// <c>int</c> is Msg 1080. A leading <c>-</c> on a literal is accepted.
    /// </summary>
    [TestMethod]
    [DataRow("throw 50000, 'a' + 'b', 1", 102, "Incorrect syntax near '+'.")]
    [DataRow("throw +50000, 'x', 1", 102, "Incorrect syntax near '+'.")]
    [DataRow("throw 50000, 'x', (1)", 102, "Incorrect syntax near '('.")]
    [DataRow("throw 50000, 1, 1", 102, "Incorrect syntax near '1'.")]
    [DataRow("throw null, 'x', 1", 156, "Incorrect syntax near the keyword 'null'.")]
    [DataRow("throw 50000, 'x', null", 156, "Incorrect syntax near the keyword 'null'.")]
    [DataRow("throw 3000000000, 'x', 1", 1080, "The integer value 3000000000 is out of range.")]
    [DataRow("throw 50000.5, 'x', 1", 1080, "The integer value 50000.5 is out of range.")]
    [DataRow("throw - 50000, 'x', 1", 35100, "Error number -50000 in the THROW statement is outside the valid range. Specify an error number in the valid range of 50000 to 2147483647.")]
    public void Throw_Value_ArgumentGrammar(string sql, int number, string message)
        => new Simulation().AssertSqlError(sql, number, message);

    [TestMethod]
    public void Throw_Value_Caught_ErrorFunctionsReflectValues()
    {
        using var reader = new Simulation().ExecuteReader("""
            begin try throw 50042, 'custom', 9 end try
            begin catch select error_number() as n, error_message() as m, error_state() as st, error_severity() as sev end catch
            """);
        IsTrue(reader.Read());
        AreEqual(50042, reader.GetInt32(0));
        AreEqual("custom", reader.GetString(1));
        AreEqual(9, reader.GetInt32(2));
        AreEqual(16, reader.GetInt32(3));
    }

    [TestMethod]
    public void Throw_Value_WithVariableArgs()
    {
        using var reader = new Simulation().ExecuteReader("""
            declare @num int = 50100, @msg nvarchar(50) = 'param', @st tinyint = 3;
            begin try throw @num, @msg, @st end try
            begin catch select error_number() as n, error_message() as m, error_state() as st end catch
            """);
        IsTrue(reader.Read());
        AreEqual(50100, reader.GetInt32(0));
        AreEqual("param", reader.GetString(1));
        AreEqual(3, reader.GetInt32(2));
    }

    // ---- grammar edge cases ----

    [TestMethod]
    public void EmptyTryBody_Msg102()
        => new Simulation().AssertSqlError(
            "begin try end try begin catch select 1 end catch", 102);

    [TestMethod]
    public void EmptyCatchBody_Works()
        => AreEqual(1, new Simulation().ExecuteScalar(
            "begin try select 1 end try begin catch end catch"));

    [TestMethod]
    public void CaseInsensitiveTryAndCatch()
        => AreEqual(2, new Simulation().ExecuteScalar(
            "BEGIN TrY DECLARE @tv int = cast('abc' as int) END try BEGIN catch SELECT 2 END Catch"));

    [TestMethod]
    public void EmptyCatch_NoError_NoOutput()
    {
        using var reader = new Simulation().ExecuteReader(
            "begin try select 1 end try begin catch end catch");
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        IsFalse(reader.NextResult());
    }

    // ---- transactions inside CATCH ----

    [TestMethod]
    public void TranInsideCatch_RollbackUndoesPartial()
    {
        // Standard pattern: catch the error, roll back the transaction.
        // The simulator preserves the implicit transaction state — caught
        // errors don't auto-rollback (matches real SQL Server's XACT_ABORT
        // OFF default).
        using var conn = new Simulation().CreateDbConnection();
        conn.Open();
        using var setup = conn.CreateCommand();
        setup.CommandText = "create table t (id int primary key)";
        _ = setup.ExecuteNonQuery();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            begin try
                begin tran;
                insert into t values (1);
                insert into t values (1);
            end try
            begin catch
                if @@trancount > 0 rollback
            end catch;
            select count(*) from t
            """;
        AreEqual(0, cmd.ExecuteScalar());
    }

    // ---- skip-mode interaction ----

    [TestMethod]
    public void TryCatch_InUnTakenIfBranch_NeverRuns()
    {
        // IF cond is false → TRY body skip-dispatches. The bad conversion
        // doesn't execute (skip-mode gates the actual evaluation), so CATCH
        // never fires.
        using var reader = new Simulation().ExecuteReader(
            "if 1=0 begin try declare @tv int = cast('abc' as int) end try begin catch select 'caught' end catch select 'after'");
        IsTrue(reader.Read());
        AreEqual("after", reader.GetString(0));
    }

    [TestMethod]
    public void TryCatch_AfterErrorInTry_RestOfTryBodySkipped()
    {
        // After bad-conversion in TRY, the subsequent INSERT and SELECT
        // skip; CATCH then runs.
        using var reader = new Simulation().ExecuteReader("""
            create table #t (id int);
            begin try
                declare @tv int = cast('abc' as int)
                insert into #t values (999)
                select 'after-error-in-try'
            end try
            begin catch
                select count(*) from #t
            end catch
            """);
        IsTrue(reader.Read());
        AreEqual(0, reader.GetInt32(0));
    }

    // ---- a deferred statement's name-resolution error ----

    /// <summary>
    /// A missing object is met when real recompiles the statement it deferred,
    /// and no TRY in the same scope catches that — nested ones included — so
    /// the error ends the batch; raised inside a procedure or dynamic batch the
    /// TRY called, it is caught (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin try select * from nonexistent end try begin catch select 'caught' end catch; select 'after'", 208)]
    [DataRow("begin try begin try select * from nonexistent end try begin catch select 'inner' end catch end try begin catch select 'outer' end catch", 208)]
    [DataRow("create table t (a int); begin try select zz from t end try begin catch select 'caught' end catch", 207)]
    public void Try_DeferredNameResolutionError_IsNotCaught(string sql, int number)
        => new Simulation().AssertSqlError(sql, number);

    [TestMethod]
    public void Try_NameResolutionErrorOfACalledBatch_IsCaught()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create proc p as select * from nonexistent");
        AreEqual(208, simulation.ExecuteScalar("begin try exec p end try begin catch select error_number() end catch"));
        AreEqual(208, simulation.ExecuteScalar("begin try exec ('select * from nonexistent') end try begin catch select error_number() end catch"));
    }

    // ---- ROWCOUNT interaction ----

    [TestMethod]
    public void Throw_OutsideTry_PropagatesErrorOutOfBatch()
        => new Simulation().AssertSqlError(
            "throw 50500, 'standalone', 1", 50500);

    // ---- THROW is a contextual keyword (not in the reserved list) ----

    [TestMethod]
    public void Throw_UsableAsColumnAlias()
    {
        // Real SQL Server (probe-confirmed 2026-05-12): `select 1 throw`
        // parses as `select 1 AS throw` — THROW is non-reserved so it can
        // be a column alias. Statement adjacency for THROW requires a `;`.
        using var reader = new Simulation().ExecuteReader("select 1 throw");
        IsTrue(reader.Read());
        AreEqual("throw", reader.GetName(0));
        AreEqual(1, reader.GetInt32(0));
    }

    [TestMethod]
    public void Throw_UsableAsVariableName()
        => AreEqual(5, new Simulation().ExecuteScalar("declare @throw int = 5; select @throw"));

    [TestMethod]
    public void SelectSemicolonThrow_Works()
    {
        // With `;` separator, the SELECT runs and THROW raises.
        using var conn = new Simulation().CreateDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "select 1; throw 50000, 'msg', 1";
        _ = Throws<SimulatedSqlException>(() =>
        {
            using var reader = cmd.ExecuteReader();
            while (reader.Read() || reader.NextResult()) { }
        });
    }

    // A syntax error in a TRY body is a compile error of the whole batch, not
    // an error the CATCH handles; and a CATCH block opening where a statement
    // belongs is Msg 102 naming its BEGIN (probed 2026-09-25 against SQL
    // Server 2025).
    [TestMethod]
    [DataRow("select 0; begin try select from end try begin catch select 1 end catch", 156, "Incorrect syntax near the keyword 'from'.")]
    [DataRow("select 0; begin try selec 1 end try begin catch select 1 end catch", 102, "Incorrect syntax near 'selec'.")]
    [DataRow("begin catch", 102, "Incorrect syntax near 'begin'.")]
    [DataRow("begin try begin catch", 102, "Incorrect syntax near 'begin'.")]
    [DataRow("begin try select 1 begin catch end catch", 102, "Incorrect syntax near 'begin'.")]
    public void SyntaxErrorInATryBody_RefusesTheBatch(string sql, int number, string message)
        => new Simulation().AssertSqlError(sql, number, message);

    [TestMethod]
    public void SyntaxErrorInDynamicSql_IsCaughtByTheCallersTry()
        => AreEqual(156, new Simulation().ExecuteScalar("begin try exec('selec from t') end try begin catch select error_number() end catch"));
    // ---- probed 2026-10-02 against SQL Server 2025 ----

    [TestMethod]
    public void ErrorFunctions_ReadTheCallersCatch_FromACalledModule()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create procedure pe as select concat('p:', error_number(), ':', error_message())",
            "create function fe() returns int as begin return error_number() end",
            "create table t (a int)",
            "create trigger tr on t after insert as select concat('t:', error_number())");
        using var reader = sim.ExecuteReader("""
            begin try select 1 / 0 end try
            begin catch
              exec pe;
              exec ('select concat(''d:'', error_number(), '':'', error_line())');
              exec sp_executesql N'select concat(''s:'', error_number())';
              select concat('f:', dbo.fe());
              insert t values (1);
            end catch
            select concat('after:', error_number())
            """);
        var seen = new List<string>();
        do
        {
            while (reader.Read())
                seen.Add(reader.GetString(0));
        } while (reader.NextResult());
        AreEqual("p:8134:Divide by zero error encountered.|d:8134:1|s:8134|f:8134|t:8134|after:", string.Join("|", seen));
    }

    [TestMethod]
    public void ReturnInsideTryOrCatch_EndsTheBatch()
    {
        AreEqual("a", new Simulation().ExecuteScalar("begin try select 'a'; return; select 'b'; end try begin catch select 'c'; end catch select 'd';"));
        using var reader = new Simulation().ExecuteReader("begin try declare @x int = 1 / 0; end try begin catch select 'c'; return; end catch select 'd';");
        IsTrue(reader.Read());
        AreEqual("c", reader.GetString(0));
        IsFalse(reader.NextResult());
    }

    [TestMethod]
    public void ReturnInsideTry_InAProcedure_ReturnsItsStatus()
        => AreEqual(7, new Simulation().ExecuteBatchesScalar(
            "create procedure p as begin try return 7; end try begin catch end catch",
            "declare @rc int; exec @rc = p; select @rc"));

    [TestMethod]
    public void GotoOutOfCatch_Jumps()
        => AreEqual("l", new Simulation().ExecuteBatchesScalar(
            "create table t (a int)",
            "begin try insert t values (1 / 0) end try begin catch goto l; end catch select 'skipped'; l: select 'l'"));

    [TestMethod]
    public void RethrowKeepsTheOriginalSeverity()
    {
        var ex = new Simulation().AssertSqlError("begin try raiserror('r', 14, 5) end try begin catch throw; end catch", 50000);
        AreEqual((byte)14, ex.Errors[0].Class);
        AreEqual((byte)5, ex.Errors[0].State);
    }

    /// <summary>
    /// The end of a TRY…CATCH construct leaves <c>@@ROWCOUNT</c> at 0, whether
    /// or not its CATCH ran, where a statement inside either block reads its
    /// predecessor's count (probed 2026-10-08 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin try select 1 union all select 2 end try begin catch end catch select @@rowcount", 0)]
    [DataRow("begin try select 1 / 0 end try begin catch select 1 union all select 2 end catch select @@rowcount", 0)]
    [DataRow("begin try select 1 union all select 2; select @@rowcount end try begin catch end catch", 2)]
    [DataRow("begin try select 1 / 0 end try begin catch select 1 union all select 2; select @@rowcount end catch", 2)]
    public void EndCatch_ResetsRowCount(string batch, int expected)
    {
        using var reader = new Simulation().ExecuteReader(batch);
        object? last = null;
        do
        {
            while (reader.Read())
                last = reader.GetValue(0);
        }
        while (reader.NextResult());
        AreEqual(expected, last);
    }

    [TestMethod]
    public void ErrorProcedure_IsNvarchar128()
        => AreEqual(256, new Simulation().ExecuteBatchesScalar(
            "create procedure px as declare @x int = 1 / 0",
            "begin try exec px end try begin catch select sql_variant_property(error_procedure(), 'MaxLength') end catch"));

    /// <summary>
    /// Nothing below a failed statement of a TRY block runs, a construct of
    /// its own among it: control goes to the block's CATCH (compared
    /// 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin try; throw 60000, 'x', 1; begin try; insert t values (1); end try begin catch; insert t values (2); end catch; insert t values (4); end try begin catch; insert t values (3); end catch", "3")]
    [DataRow("begin try; insert t values (7); insert t values (7); if 1 = 1 begin begin try; insert t values (1); end try begin catch; insert t values (2); end catch end end try begin catch; insert t values (3); end catch", "3,7")]
    [DataRow("begin try; raiserror('a', 16, 1); while 1 = 1 begin begin try; insert t values (1); end try begin catch; insert t values (2); end catch end end try begin catch; insert t values (3); end catch", "3")]
    [DataRow("begin try; begin try; throw 60000, 'x', 1; end try begin catch; throw; begin try; insert t values (1); end try begin catch; insert t values (2); end catch end catch end try begin catch; insert t values (3); end catch", "3")]
    [DataRow("begin try; throw 60000, 'x', 1; begin try; begin try; insert t values (1); end try begin catch; insert t values (2); end catch end try begin catch; begin try; insert t values (5); end try begin catch; insert t values (6); end catch end catch end try begin catch; insert t values (3); end catch; insert t values (8)", "3,8")]
    [DataRow("begin try; begin try; throw 60000, 'x', 1; end try begin catch; insert t values (2); end catch; begin try; insert t values (1); end try begin catch; insert t values (5); end catch end try begin catch; insert t values (3); end catch", "1,2")]
    [DataRow("begin try; exec ('throw 60000, ''x'', 1'); begin try; insert t values (1); end try begin catch; insert t values (2); end catch end try begin catch; insert t values (3); end catch", "3")]
    public void ErrorInATry_PassesOverTheConstructsBelowIt(string script, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int primary key)");
        _ = simulation.ExecuteNonQuery(script);
        AreEqual(expected, simulation.ExecuteScalar("select string_agg(id, ',') within group (order by id) from t"));
        simulation.ExecuteBatches("truncate table t", "create procedure p as begin " + script + " end", "exec p");
        AreEqual(expected, simulation.ExecuteScalar("select string_agg(id, ',') within group (order by id) from t"));
    }

    /// <summary>The COMMIT a failed TRY block would have come to doesn't run (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    public void ErrorInATry_LeavesTheTransactionToItsCatch()
        => AreEqual("1 0 60000", new Simulation().ExecuteScalar("""
            create table t (id int primary key);
            declare @seen varchar(20);
            begin try
                begin tran; insert t values (1); throw 60000, 'x', 1;
                begin try commit end try begin catch rollback end catch
            end try
            begin catch
                set @seen = concat(@@trancount, ' '); rollback;
                set @seen = concat(@seen, (select count(*) from t), ' ', error_number());
            end catch
            select @seen
            """));

    /// <summary>
    /// @@ERROR past an IF or a WHILE is what the statement it ran left, which
    /// the next line's IF @@ERROR asks (compared 2026-12-29 with SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("if 1 = 1 insert t values (1)", 2627)]
    [DataRow("if 1 = 0 select 1 else insert t values (1)", 2627)]
    [DataRow("if 1 = 1 if 2 = 2 insert t values (1)", 2627)]
    [DataRow("if 1 = 1 begin insert t values (1) end", 2627)]
    [DataRow("if 1 = 1 commit", 3902)]
    [DataRow("if 1 / 0 = 1 select 1", 8134)]
    [DataRow("insert t values (1); if 1 = 1 update t set id = 5", 0)]
    [DataRow("insert t values (1); if 1 = 0 select 1", 0)]
    [DataRow("declare @i int = 0; while @i < 1 begin set @i += 1; if @i = 1 insert t values (1) end", 0)]
    public void ErrorNumber_PastAnIf_IsItsStatements(string script, int expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int primary key); insert t values (1); create table seen (e int)");
        try
        {
            _ = simulation.ExecuteNonQuery(script + "; insert seen select @@error");
        }
        catch (SimulatedSqlException)
        {
        }
        AreEqual(expected, simulation.ExecuteScalar("select e from seen"));
    }

    /// <summary>
    /// A bare THROW of an error that rolls its transaction back rolls back the
    /// one there is, though begun in the CATCH, and any other leaves it; none
    /// is left for the batch's end to complain of (compared 2026-12-29 with
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin try select convert(int, 'x') end try begin catch begin tran; throw; end catch", 245, 0)]
    [DataRow("begin tran; begin try select convert(int, 'x') end try begin catch ;throw; end catch", 245, 0)]
    [DataRow("begin try save tran sv end try begin catch begin tran; throw; end catch", 628, 0)]
    [DataRow("begin try select 1 / 0 end try begin catch begin tran; throw; end catch", 8134, 1)]
    [DataRow("begin tran; begin try select 1 / 0 end try begin catch ;throw; end catch", 8134, 1)]
    public void Rethrow_EndsTheTransactionAsTheErrorWould(string script, int number, int open)
    {
        using var connection = new Simulation().CreateOpenConnection();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand(script).ExecuteNonQuery());
        AreEqual(number, error.Number);
        HasCount(1, error.Errors);
        AreEqual(open, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }

    /// <summary>XACT_ABORT leaves RAISERROR's own refusals alone as it does what it raises (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("raiserror(50001, 16, 1)", 18054)]
    [DataRow("raiserror('%d', 16, 1, 'a')", 2786)]
    [DataRow("raiserror('%z', 16, 1)", 2787)]
    public void RaiserrorThatFails_UnderXactAbort_GoesOn(string statement, int number)
    {
        using var connection = new Simulation().CreateOpenConnection();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand($"create table went (x int); set xact_abort on; begin tran; {statement}; insert went values (1); commit").ExecuteNonQuery());
        AreEqual(number, error.Number);
        AreEqual(1, connection.CreateCommand("select count(*) from went").ExecuteScalar());
    }

    /// <summary>BEGIN TRY leaves @@ROWCOUNT at 0 (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    public void BeginTry_ResetsRowCount()
        => AreEqual(0, new Simulation().ExecuteScalar("declare @t table (x int); declare @seen int; insert @t values (1), (2); begin try set @seen = @@rowcount end try begin catch end catch; select @seen"));

    /// <summary>
    /// A bare THROW of a missing name's error, which a TRY round the statement
    /// itself wouldn't catch, reaches the enclosing CATCH as any does (compared
    /// 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec ('select * from nosuch')", 208)]
    [DataRow("exec ('select nocol from sys.objects')", 207)]
    public void RethrownMissingName_IsCaught(string statement, int number)
        => AreEqual(number, new Simulation().ExecuteScalar($"begin try begin try {statement} end try begin catch ;throw; end catch end try begin catch select error_number() end catch"));

    /// <summary>
    /// XACT_ABORT leaves an uncaught Msg 266 alone and rolls back at a bare
    /// THROW of any error, a missing object's DROP included (compared
    /// 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("set xact_abort on; exec ('begin tran'); insert went values (1); commit", 266, 0, 1)]
    [DataRow("set xact_abort on; begin tran; begin try drop table nosuch end try begin catch ;throw; end catch; insert went values (1)", 3701, 0, 0)]
    [DataRow("begin tran; begin try drop table nosuch end try begin catch set xact_abort on; throw; end catch; insert went values (1)", 3701, 0, 0)]
    [DataRow("begin try exec ('begin tran') end try begin catch ;throw; end catch; insert went values (1)", 266, 0, 0)]
    [DataRow("set xact_abort on; begin tran; drop table nosuch; insert went values (1); commit", 3701, 0, 1)]
    public void XactAbort_TellsWhatWasThrown(string script, int number, int open, int went)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table went (x int)").ExecuteNonQuery();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand(script).ExecuteNonQuery());
        AreEqual(number, error.Number);
        HasCount(1, error.Errors);
        AreEqual(open, connection.CreateCommand("select @@trancount").ExecuteScalar());
        AreEqual(went, connection.CreateCommand("select count(*) from went").ExecuteScalar());
    }

    /// <summary>A TRY … CATCH begins and ends with @@ERROR at 0 (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("raiserror('low', 5, 1) with seterror; begin try set @seen = @@error end try begin catch end catch")]
    [DataRow("begin try raiserror('low', 5, 1) with seterror end try begin catch end catch; set @seen = @@error")]
    [DataRow("begin try exec ('raiserror(''low'', 5, 1) with seterror') end try begin catch end catch; set @seen = @@error")]
    public void TryCatch_BeginsAndEndsWithoutAnError(string script)
        => AreEqual(0, new Simulation().ExecuteScalar($"declare @seen int = -1; {script}; select @seen"));

    /// <summary>A count of values that doesn't fit its table ends the report of what a batch can't bind (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select nocol from t; insert t values (1, 2); select nocol2 from t", "207,213")]
    [DataRow("insert t values (1, 2); insert t values (1, 2, 3)", "213")]
    [DataRow("insert t values (1, 2); select 1 +", "102")]
    public void ColumnCountMismatch_EndsTheReport(string script, string numbers)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (k int)");
        var error = ThrowsExactly<SimulatedSqlException>(() => simulation.ExecuteNonQuery(script));
        AreEqual(numbers, string.Join(',', error.Errors.Select(static entry => entry.Number)));
    }

    /// <summary>
    /// Refused in a doomed transaction, a DROP ends the batch and the
    /// transaction; other DDL leaves the batch to go on, a module's text gone
    /// with it (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("truncate table t", true)]
    [DataRow("alter table t add x int", true)]
    [DataRow("create index ix on t (id)", true)]
    [DataRow("create table made (a int)", true)]
    [DataRow("exec ('create view made as select 1 a')", true)]
    [DataRow("drop table t", false)]
    [DataRow("drop view nosuch", false)]
    [DataRow("drop table if exists nosuch", false)]
    public void DdlInADoomedTransaction_RaisesMsg3930(string statement, bool goesOn)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t (id int primary key)").ExecuteNonQuery();
        using var reader = connection.CreateCommand($"begin tran; begin try select convert(int, 'x') end try begin catch end catch; select 1; {statement}; select 2").ExecuteReader();
        var seen = new List<object>();
        var errors = new List<int>();
        for (var more = true; more;)
        {
            try
            {
                while (reader.Read())
                    seen.Add(reader.GetValue(0));
                more = reader.NextResult();
            }
            catch (SimulatedSqlException error)
            {
                errors.Add(error.Number);
            }
        }
        AreEqual(goesOn ? "1,2" : "1", string.Join(',', seen));
        AreEqual(goesOn ? "3930,3998" : "3930", string.Join(',', errors));
    }

    /// <summary>
    /// Once a batch has compiled, a branch it doesn't take raises nothing,
    /// though DDL ahead of it leaves its statement no longer fitting its table
    /// (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table t add e int null; if 1 = 0 insert t values (1); insert seen values (1)")]
    [DataRow("alter table t add e int null; while 1 = 0 insert t select 1; insert seen values (1)")]
    [DataRow("alter table t add e int null; begin try insert seen values (1) end try begin catch insert t values (1) end catch")]
    [DataRow("alter table t add e int null; insert seen values (1); return; insert t values (1)")]
    public void UntakenBranch_AfterDdl_RaisesNothing(string script)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (k int); create table seen (x int)");
        _ = simulation.ExecuteNonQuery(script);
        AreEqual(1, simulation.ExecuteScalar("select count(*) from seen"));
    }

    /// <summary>With ANSI_WARNINGS and ARITHABORT off a value that overflows the variable it is given is NULL (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("declare @x tinyint = 1; set @x = 1000; select @x")]
    [DataRow("declare @x tinyint = 1; select @x = 300; select @x")]
    [DataRow("declare @x decimal(5, 2) = 1000; select @x")]
    public void VariableOverflow_WithWarningsOff_IsNull(string script)
        => AreEqual(DBNull.Value, new Simulation().ExecuteScalar("set ansi_warnings off; set arithabort off; " + script));

    /// <summary>An INSERT's wrong number of values is reported at its own line, whatever they are (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("insert t values (@i, 2)", 213)]
    [DataRow("insert t (k) values (@i, 2)", 110)]
    [DataRow("insert t (k) select @i, 2", 121)]
    [DataRow("insert t select @i, 2", 213)]
    [DataRow("insert t values (1, 2)", 213)]
    public void ColumnCountMismatch_IsAtItsStatementsLine(string insert, int number)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (k int)");
        var error = ThrowsExactly<SimulatedSqlException>(() => simulation.ExecuteNonQuery($"declare @i int = 1\n{insert}\nselect 1"));
        AreEqual(number, error.Number);
        AreEqual(2, error.LineNumber);
    }

    /// <summary>
    /// A bare THROW in a TRY the CATCH opens raises the CATCH's error, and
    /// leaves <c>@@ERROR</c> at 0 (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin try set @z = 1/0 end try begin catch begin try ;throw end try begin catch select concat(@@error, '|', error_number()) end catch end catch", "0|8134")]
    [DataRow("begin try set @z = 1/0 end try begin catch begin try declare @x int; throw end try begin catch begin try ;throw end try begin catch select concat(@@error, '|', error_number()) end catch end catch end catch", "0|8134")]
    [DataRow("begin try set @z = 1/0 end try begin catch begin try set @z = 1/0 end try begin catch declare @y int end catch; begin try ;throw end try begin catch select concat(@@error, '|', error_number(), '|', error_line()) end catch end catch", "0|8134|1")]
    [DataRow("begin try begin try set @z = 1/0 end try begin catch ;throw end catch end try begin catch select concat(@@error, '|', error_number()) end catch", "0|8134")]
    [DataRow("begin try begin try set @z = 1/0 end try begin catch ;throw 50001, 'x', 1 end catch end try begin catch select concat(@@error, '|', error_number()) end catch", "50001|50001")]
    [DataRow("begin try raiserror('bad %d', 16, 1, 'x') end try begin catch select concat(@@error, '|', error_number()) end catch", "50000|2786")]
    [DataRow("begin try raiserror('bad %z', 16, 1) end try begin catch select concat(@@error, '|', error_number()) end catch", "50000|2787")]
    [DataRow("begin try raiserror('bad %d', 5, 1, 'x'); select concat(@@error, '|on') end try begin catch select 'caught' end catch", "0|on")]
    [DataRow("begin try raiserror('bad %d', 5, 1, 'x') with seterror; select concat(@@error, '|on') end try begin catch select 'caught' end catch", "0|on")]
    [DataRow("begin try raiserror(60001, 10, 1); select concat(@@error, '|on') end try begin catch select 'caught' end catch", "0|on")]
    [DataRow("begin try exec sp_executesql N'raiserror(''bad %d'', 5, 1, ''x''); select concat(@@error, ''|on'')' end try begin catch select 'caught' end catch", "2786|on")]
    public void RaisedAgain_AndItsAtAtError(string sql, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar("declare @z int; " + sql));

    /// <summary>
    /// An error raised under XACT_ABORT rolls back when it is thrown again,
    /// the option since turned off or not, with no Msg 3998 after it (compared
    /// 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("set xact_abort on; begin tran; begin try select 1/0 end try begin catch set xact_abort off; throw end catch", 8134)]
    [DataRow("set xact_abort on; begin tran; begin try raiserror('r', 16, 1) end try begin catch set xact_abort off; throw end catch", 50000)]
    [DataRow("set xact_abort on; begin tran; begin try exec ('select (') end try begin catch ;throw end catch", 102)]
    [DataRow("set xact_abort on; begin try select 1/0 end try begin catch set xact_abort off; begin tran; throw end catch", 8134)]
    [DataRow("begin tran; begin try insert tg values (1) end try begin catch ;throw end catch", 8134)]
    [DataRow("set arithabort on; set ansi_warnings off; begin tran; begin try select 1/0 end try begin catch set ansi_warnings on; throw end catch", 8134)]
    public void RaisedUnderXactAbort_ThrownAgain_RollsBack(string sql, int number)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table tg (id int)").ExecuteNonQuery();
        _ = connection.CreateCommand("create trigger trg on tg after insert as select 1/0").ExecuteNonQuery();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand(sql).ExecuteNonQuery());
        AreEqual(number, error.Number);
        AreEqual(1, error.Errors.Count);
        AreEqual("0|0", connection.CreateCommand("select concat(@@trancount, '|', @@error)").ExecuteScalar());
    }

    /// <summary>
    /// No TRY of a module's own takes the Msg 208 of a table it finds missing,
    /// whatever stands between the two; its caller's does (compared 2026-12-29
    /// with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("begin try select * from missing end try begin catch insert note values ('own') end catch")]
    [DataRow("begin try if 1 = 1 select * from missing end try begin catch insert note values ('own') end catch")]
    [DataRow("begin try begin select * from missing end end try begin catch insert note values ('own') end catch")]
    [DataRow("begin try while 1 = 1 begin select * from missing end end try begin catch insert note values ('own') end catch")]
    [DataRow("begin try if 1 = 1 begin select * from missing end else print 'x' end try begin catch insert note values ('own') end catch")]
    [DataRow("begin try if 1 = 1 begin try select * from missing end try begin catch insert note values ('inner') end catch end try begin catch insert note values ('own') end catch")]
    public void MissingTableInAModule_IsCaughtByTheCallersTryAlone(string body)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table note (n varchar(20))",
            "create proc p as " + body + "; insert note values ('on')",
            "begin try exec p end try begin catch insert note values (concat('caller ', error_number())) end catch");
        AreEqual("caller 208", simulation.ExecuteScalar("select string_agg(n, ',') from note"));
        AreEqual(208, simulation.AssertSqlError("exec p", 208).Number);
        AreEqual(1, simulation.ExecuteScalar("select count(*) from note"));
    }

    /// <summary>
    /// In a doomed transaction an INSERT … EXEC runs what it executes and is
    /// refused its write after; one the batch skips is refused nothing
    /// (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert t exec ('print ''in''; select 1'); print 'on'", "3930,3998|in,on")]
    [DataRow("insert t exec ('print ''in''; select 1 where 1 = 0'); print 'on'", "3930,3998|in,on")]
    [DataRow("insert into t (a) exec p; print 'on'", "3930,3930,3998|in,on")]
    [DataRow("insert t exec missing; print 'on'", "2812,3998|on")]
    [DataRow("insert t exec ('select 1; throw 50009, ''ie'', 1'); print 'on'", "50009,3998|")]
    [DataRow("if 1 = 0 insert t exec ('select 1'); print 'on'", "3998|on")]
    [DataRow("begin try declare @a int = convert(int, 'x'); begin try print 'n' end try begin catch insert t exec ('select 1') end catch end try begin catch print error_number() end catch", "3998|245")]
    [DataRow("insert t (a) values (1); print 'on'", "3930,3998|on")]
    public void InsertExec_InADoomedTransaction(string script, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (a int)", "create proc p as print 'in'; insert t values (2); select 1");
        using var connection = simulation.CreateOpenConnection();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand("declare @x int; begin tran; begin try set @x = convert(int, 'x') end try begin catch set @x = 1 end catch; " + script).ExecuteNonQuery());
        AreEqual(
            expected,
            string.Join(',', error.Errors.Where(static entry => entry.Class > 0).Select(static entry => entry.Number)) + "|" + string.Join(',', error.Errors.Where(static entry => entry.Class == 0).Select(static entry => entry.Message)));
        AreEqual(0, connection.CreateCommand("select count(*) from t").ExecuteScalar());
    }

    /// <summary>
    /// A RAISERROR a TRY loses fails the module it's in for its status alone,
    /// the caller's <c>@@ERROR</c> reading 0 (compared 2026-12-29 with SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("raiserror(50005, 10, 1)", "-6|0")]
    [DataRow("raiserror('bad %d', 0, 1, 'x')", "-6|0")]
    [DataRow("raiserror(50005, 10, 1); print 'x'", "-6|0")]
    [DataRow("raiserror(50005, 10, 1); return 3", "3|0")]
    public void RaiserrorLostInAModule_ShowsInItsStatus(string body, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create proc p as " + body);
        AreEqual(expected, simulation.ExecuteScalar("declare @r int, @e int; begin try exec @r = p; set @e = @@error; select concat(@r, '|', @e) end try begin catch select 'caught' end catch"));
    }

    /// <summary>An arithmetic error that aborts as its module's options say does so thrown again past them (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    public void ArithmeticAbortOfAModule_ThrownAgain_RollsBack()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create proc p as begin set ansi_warnings off; set arithabort on; select 1 / 0 end");
        using var connection = simulation.CreateOpenConnection();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand("begin tran; begin try exec p end try begin catch ;throw end catch").ExecuteNonQuery());
        AreEqual("8134", string.Join(',', error.Errors.Select(static entry => entry.Number)));
        AreEqual("0|0", connection.CreateCommand("select concat(@@error, '|', @@trancount)").ExecuteScalar());
    }

    /// <summary>Rows of several widths are refused at the line of what follows the list, or its last row's (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("insert t values\n(1),\n(1, 2)\nselect 1", 4)]
    [DataRow("insert t values\n(1),\n(1, 2)", 3)]
    [DataRow("declare @v int\ninsert t values\n(@v),\n(1, 2)\n\nselect 1", 6)]
    [DataRow("declare @v int\ninsert t values\n(@v),\n(1, 2);\nselect 1", 4)]
    [DataRow("select * from (values\n(1),\n(1, 2)) x (a)\nselect 1", 3)]
    public void RaggedValues_AreRefusedWhereTheListEnds(string sql, int line)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (k int)");
        AreEqual(line, simulation.AssertSqlError(sql, 10709).LineNumber);
    }

    /// <summary>A TRY takes the wrong number of arguments of a call it makes, a function's called as one a procedure is too, and not of one an expression makes (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("exec p 1, 2", "caught 8144")]
    [DataRow("exec p", "caught 201")]
    [DataRow("declare @i int; exec @i = f 1, 2", "caught 8144")]
    [DataRow("exec sp_executesql N'select 1', N'@a int', 1, 2", "caught 8144")]
    [DataRow("exec sp_helptext 'p', null, 3", "caught 8144")]
    [DataRow("select dbo.f(1, 2)", "8144")]
    [DataRow("select dbo.f()", "313")]
    public void WrongArgumentCount_InATry(string call, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create proc p @a int as print 'p'", "create function f (@a int) returns int as begin return @a end");
        using var connection = simulation.CreateOpenConnection();
        object? seen;
        try
        {
            seen = connection.CreateCommand($"begin try {call} end try begin catch select concat('caught ', error_number()) end catch").ExecuteScalar();
        }
        catch (SimulatedSqlException error)
        {
            seen = Convert.ToString(error.Number, System.Globalization.CultureInfo.InvariantCulture);
        }
        AreEqual(expected, seen);
    }

    /// <summary>
    /// A statement a doomed transaction refuses is passed over whole, the words
    /// of its own that open another statement elsewhere among it (compared
    /// 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table t drop column n")]
    [DataRow("alter table t drop column if exists n")]
    [DataRow("alter table t drop constraint if exists ck")]
    [DataRow("alter table t alter column n bigint")]
    [DataRow("alter table t add x int default 5 with values")]
    [DataRow("alter table t add constraint fk foreign key (n) references t (id) on delete no action on update no action")]
    [DataRow("alter table t with check add constraint c2 check (n > 0)")]
    [DataRow("alter table t set (lock_escalation = table)")]
    [DataRow("alter index ix on t set (allow_page_locks = off)")]
    [DataRow("alter index ix on t rebuild with (fillfactor = 50)")]
    [DataRow("create index i2 on t (n) with (fillfactor = 50)")]
    [DataRow("create table z (i int) with (data_compression = page)")]
    [DataRow("create statistics st on t (n) with fullscan")]
    [DataRow("create sequence s2 start with 5 increment by 2")]
    [DataRow("alter sequence s restart with 5")]
    [DataRow("update statistics t with fullscan")]
    [DataRow("dbcc checkident ('t', reseed, 5) with no_infomsgs")]
    [DataRow("dbcc checkident ('t', noreseed)")]
    [DataRow("disable trigger tr on t")]
    [DataRow("enable trigger tr on t")]
    [DataRow("exec sp_recompile 't'")]
    [DataRow("exec sp_settriggerorder 'tr', 'first', 'insert'")]
    [DataRow("update t with (rowlock) set n = 1")]
    [DataRow("insert t with (tablock) (n) values (1)")]
    public void RefusedInADoomedTransaction_GoesOnAfterIt(string statement)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int identity primary key, n int, constraint ck check (n < 50)); create index ix on t (n); create sequence s as int",
            "create trigger tr on t after insert as print 'x'");
        foreach (var separator in new[] { "; ", "\n" })
        {
            using var connection = simulation.CreateOpenConnection();
            var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand($"declare @x int; begin tran; begin try set @x = convert(int, 'x') end try begin catch set @x = 1 end catch; {statement}{separator}print 'on'").ExecuteNonQuery());
            AreEqual("3930,3998,0", string.Join(',', error.Errors.Select(static entry => entry.Number)));
            AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
        }
    }

    /// <summary>A statement that fails still says its overflow was NULL, between its error and Msg 3621 (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("update t set b = 1000", "515,3606,3621")]
    [DataRow("insert t (b) values (1000)", "515,3606,3621")]
    [DataRow("update t set a = 1000, c = convert(int, 'x')", "245,3606")]
    public void OverflowOfAFailedStatement_IsStillTold(string statement, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a tinyint null, b tinyint not null default 1, c int); insert t values (1, 1, 0)");
        using var connection = simulation.CreateOpenConnection();
        _ = connection.CreateCommand("set ansi_warnings off").ExecuteNonQuery();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand(statement).ExecuteNonQuery());
        AreEqual(expected, string.Join(',', error.Errors.Select(static entry => entry.Number)));
    }

    /// <summary>What follows a statement that failed is run, a SET after an ALTER or an UPDATE STATISTICS too (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("begin tran; alter database current collate Latin1_General_CI_AS\nset @v = 5; rollback", 226)]
    [DataRow("update statistics t (nosuch)\nset @v = 5", 2727)]
    [DataRow("update statistics t (nosuch); set @v = 5", 2727)]
    public void StatementAfterAFailedOne_IsRun(string script, int number)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int); create index ix on t (a); create table log (v int)");
        _ = simulation.AssertSqlError($"declare @v int = 0; {script}; insert log values (@v)", number);
        AreEqual(5, simulation.ExecuteScalar("select v from log"));
    }

    /// <summary>A SELECT … INTO is refused in a doomed transaction whatever follows it (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    public void SelectIntoBeforeATableVariablesWrite_InADoomedTransaction()
    {
        var simulation = new Simulation();
        _ = simulation.AssertSqlError("declare @tv table (a int); set xact_abort on; begin tran; begin try declare @x int = 1 / 0 end try begin catch select 1 a into z; delete @tv end catch", 3930);
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('z')"));
    }

    /// <summary>ALTER SEQUENCE of a missing one ends the batch and rolls back (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    public void AlterOfAMissingSequence_EndsTheBatch()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table log (v int)");
        _ = simulation.AssertSqlError("begin tran; insert log values (1); alter sequence nosuch restart; insert log values (2); commit", 15151);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from log"));
    }
}
