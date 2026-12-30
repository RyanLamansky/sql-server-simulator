using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

[TestClass]
public sealed class FmtOnlyTests
{
    /// <summary>
    /// <c>WAITFOR</c> doesn't wait under FMTONLY (probed 2026-10-17 against
    /// SQL Server 2025, a three-second delay returning at once), so a command
    /// timeout shorter than the delay never fires.
    /// </summary>
    [TestMethod]
    public void WaitFor_DoesNotWait()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("set fmtonly on; waitfor delay '00:01:00'; set fmtonly off; select 1");
        command.CommandTimeout = 1;
        AreEqual(1, command.ExecuteScalar());
    }

    [TestMethod]
    [DataRow("insert t values (2)")]
    [DataRow("update t set a = 3")]
    [DataRow("delete t")]
    [DataRow("merge t using (select 1 a) s on t.a = s.a when matched then update set a = 4;")]
    [DataRow("insert t select a from t")]
    [DataRow("select a into #y from t")]
    public void SuppressedWrite_ReportsZeroRowsAffected(string statement)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int); insert t values (1)");
        using var connection = sim.CreateOpenConnection();
        AreEqual(0, connection.CreateCommand($"set fmtonly on; {statement}").ExecuteNonQuery());
        _ = connection.CreateCommand("set fmtonly off").ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("select count(*) from t where a = 1").ExecuteScalar());
    }

    [TestMethod]
    [DataRow("set nocount on; set fmtonly on; insert t values (1); set fmtonly off", -1)]
    [DataRow("set fmtonly on; set nocount on; insert t values (1); set fmtonly off", 0)]
    public void SuppressedWrite_UnderNoCount(string sql, int expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        AreEqual(expected, sim.ExecuteNonQuery(sql));
    }

    [TestMethod]
    public void SuppressedWrite_OutputReturnsEmptyResultSet()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        using var reader = sim.ExecuteReader("set fmtonly on; insert t output inserted.a values (5); set fmtonly off");
        AreEqual(1, reader.FieldCount);
        AreEqual("a", reader.GetName(0));
        IsFalse(reader.Read());
    }

    /// <summary>
    /// Every statement is met once, in the text's order, whichever way the
    /// batch would have gone (this and what follows probed 2026-12-28 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("if 1 = 0 select 1 a", "a")]
    [DataRow("if 1 = 0 select 1 a else select 2 b", "a b")]
    [DataRow("while 1 = 0 begin select 1 a; break; select 2 b end", "a b")]
    [DataRow("declare @i int = 0; while @i < 3 begin select 1 a; set @i += 1 end", "a")]
    [DataRow("begin try select 1/0 a end try begin catch select 2 b end catch", "a b")]
    [DataRow("select 1 a; return; select 2 b", "a b")]
    [DataRow("goto l; select 1 a; l: select 2 b", "a b")]
    [DataRow("throw 50001, 'x', 1; select 1 a", "a")]
    [DataRow("exec p 1", "one two")]
    [DataRow("exec('if 1 = 0 select 1 a')", "a")]
    [DataRow("exec sp_executesql N'if @p = 1 select 1 a else select 2 b', N'@p int', 1", "a b")]
    [DataRow("(select 1 a)", "a")]
    [DataRow("delete t output deleted.i", "i")]
    [DataRow("update t set i = 1 output inserted.i x", "x")]
    [DataRow("merge t using (values (1)) v(i) on t.i = v.i when matched then delete output $action q;", "q")]
    [DataRow("delete t output deleted.i into t", "")]
    [DataRow("exec sp_who", "spid")]
    [DataRow("print 'x'; raiserror('x', 16, 1); rollback; commit; kill 9999; declare c cursor for select 1 a; open c; fetch next from c", "")]
    public void EveryStatement_IsDescribedOnce(string batch, string columns)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (i int); insert t values (1)", "create procedure p @i int as begin if @i = 1 select 1 one else select 2 two; return 7 end");
        using var connection = sim.CreateOpenConnection();
        using var reader = connection.CreateCommand($"set fmtonly on; {batch}; set fmtonly off").ExecuteReader();
        var named = new List<string>();
        do
        {
            if (reader.FieldCount != 0)
                named.Add(reader.GetName(0));
            IsFalse(reader.Read());
        } while (reader.NextResult());
        AreEqual(columns, string.Join(' ', named));
    }

    [TestMethod]
    [DataRow("create table made (i int)", "select object_id('made')", null)]
    [DataRow("exec('create table made (i int)')", "select object_id('made')", null)]
    [DataRow("exec sp_rename 't', 'made'", "select object_id('made')", null)]
    [DataRow("exec sp_addextendedproperty 'a', 1", "select count(*) from sys.extended_properties", 0)]
    [DataRow("drop table t", "select count(*) from t", 1)]
    [DataRow("truncate table t", "select count(*) from t", 1)]
    [DataRow("create user made without login", "select user_id('made')", null)]
    [DataRow("begin tran", "select @@trancount", 0)]
    [DataRow("execute as user = 'guest'", "select user_name()", "dbo")]
    [DataRow("use master", "select db_name()", "simulated")]
    [DataRow("set datefirst 3", "select convert(int, @@datefirst)", 7)]
    [DataRow("exec sp_set_session_context 'a', 1", "select session_context(N'a')", null)]
    public void NothingElse_HasAnEffect(string statement, string look, object? expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (i int); insert t values (1)");
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand($"set fmtonly on; {statement}; set fmtonly off").ExecuteNonQuery();
        AreEqual(expected ?? DBNull.Value, connection.CreateCommand(look).ExecuteScalar());
        // A data adapter asks the same way.
        using (var reader = connection.CreateCommand(statement).ExecuteReader(System.Data.CommandBehavior.SchemaOnly))
            IsFalse(reader.Read());
        AreEqual(expected ?? DBNull.Value, connection.CreateCommand(look).ExecuteScalar());
    }

    [TestMethod]
    [DataRow("declare @x int = 3; set @x = 5", "select @x", 5)]
    [DataRow("declare @x int = 1; select @x = 9", "select @x", 9)]
    [DataRow("declare @x int = 1; select @x = i + 8 from t", "select @x", 1)]
    [DataRow("declare @x int; if 1 = 0 set @x = 3", "select @x", 3)]
    [DataRow("declare @x int = 0; while @x < 5 set @x += 1", "select @x", 1)]
    [DataRow("declare @x int; exec sp_executesql N'set @p = 3', N'@p int output', @x output", "select @x", 3)]
    public void Variables_TakeTheirValues(string statements, string look, int expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (i int); insert t values (1)");
        AreEqual(expected, sim.ExecuteScalar($"set fmtonly on; {statements}; set fmtonly off; {look}"));
    }

    /// <summary>The idiom a procedure opens with to run in full when a client would only describe it.</summary>
    [TestMethod]
    public void ItsOwnSetFmtOnlyOff_RunsAProcedureUntilItReturns()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p as if 1 = 0 begin set fmtonly off end; create table #a (x int); insert #a values (4); select x from #a");
        using var connection = sim.CreateOpenConnection();
        using var reader = connection.CreateCommand("set fmtonly on; exec p; select 1 y").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(4, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsFalse(reader.Read());
    }

    /// <summary>A table the batch would create isn't there for what follows, and no CATCH sees the error.</summary>
    [TestMethod]
    [DataRow("create table #t (i int); select * from #t")]
    [DataRow("begin try exec('create table #t (i int); select * from #t') end try begin catch select 1 a end catch")]
    public void ATableTheBatchCreates_IsMissing(string batch)
        => _ = new Simulation().AssertSqlError($"set fmtonly on; {batch}", 208);

    /// <summary>sp_prepare runs nothing, and answers columns for a single query or write alone.</summary>
    [TestMethod]
    [DataRow("select 1 a", "a")]
    [DataRow("begin select 1 a end;", "a")]
    [DataRow("with c as (select 1 a) select a from c", "a")]
    [DataRow("insert t output inserted.i values (1)", "i")]
    [DataRow("insert t values (1)", "")]
    [DataRow("select 1 a; select 2 b", "")]
    [DataRow("if 1 = 0 select 1 a", "")]
    [DataRow("declare @i int = 3; select @i a", "")]
    [DataRow("exec sp_who", "")]
    [DataRow("begin try select 1 a end try begin catch end catch", "")]
    public void Prepare_DescribesOneQueryOrWrite(string statement, string column)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (i int)");
        using (var reader = sim.ExecuteReader($"declare @h int; exec sp_prepare @h output, null, N'{statement}'"))
            AreEqual(column, reader.FieldCount == 0 ? "" : reader.GetName(0));
        AreEqual(0, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public void Prepare_OfDdl_LeavesItToTheExecution()
        => AreEqual("0 1", new Simulation().ExecuteScalar("""
            declare @h int, @before int;
            exec sp_prepare @h output, null, N'create table made (i int)';
            set @before = iif(object_id('made') is null, 0, 1);
            exec sp_execute @h;
            select concat(@before, ' ', iif(object_id('made') is null, 0, 1))
            """));

    /// <summary>
    /// A batch ended by a missing name of its own leaves FMTONLY as it found
    /// it, where one ended otherwise, or by a batch it called, leaves what it
    /// set: SqlClient wraps a SchemaOnly command so, and the connection is of
    /// use after its error.
    /// </summary>
    [TestMethod]
    [DataRow("set fmtonly on; select * from absent", 1)]
    [DataRow("set fmtonly on; create table #t (i int); select * from #t", 1)]
    [DataRow("set fmtonly on; insert absent values (1)", 1)]
    [DataRow("set fmtonly on; exec('select * from absent')", 0)]
    [DataRow("set fmtonly on; exec absent", 0)]
    [DataRow("set fmtonly on; declare @x int = 1/0", 0)]
    public void AnErrorsEnd(string batch, int rowsAfter)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (i int); insert t values (1)");
        using var connection = sim.CreateOpenConnection();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand(batch).ExecuteNonQuery());
        using var reader = connection.CreateCommand("select i from t").ExecuteReader();
        AreEqual(rowsAfter == 1, reader.Read());
    }

    /// <summary>A batch so ended that began under FMTONLY goes back to it, having turned it off (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    public void AnErrorsEnd_GoesBackToFmtOnly()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (i int); insert t values (1)");
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand("set fmtonly on").ExecuteNonQuery();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand("set fmtonly off; select * from absent").ExecuteNonQuery());
        using var reader = connection.CreateCommand("select i from t").ExecuteReader();
        IsFalse(reader.Read());
    }

    [TestMethod]
    [DataRow("declare @x int = next value for s")]
    [DataRow("declare @x int; set @x = next value for s")]
    [DataRow("declare @x int; select @x = next value for s")]
    [DataRow("declare @x int = (select max(i) from t)")]
    public void AVariable_ReadsNeitherSequenceNorTable(string batch)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (i int); insert t values (1); create sequence s as int start with 1");
        AreEqual("<NULL> 1", sim.ExecuteScalar($"set fmtonly on; {batch}; set fmtonly off; select concat(isnull(convert(varchar(9), @x), '<NULL>'), ' ', next value for s)"));
    }
}
