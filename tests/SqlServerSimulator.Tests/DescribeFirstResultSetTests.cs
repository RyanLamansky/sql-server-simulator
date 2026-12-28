using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>sp_describe_first_result_set</c>, probed 2026-09-24 against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class DescribeFirstResultSetTests
{
    private const string Tables = """
        create table da (id int identity primary key, v varchar(10) not null, n numeric(5, 2), s nvarchar(max), c as id * 2);
        create table db (id int, w nvarchar(20));
        """;

    private static Simulation Seeded()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(Tables, "create view dv as select id, v from da");
        return sim;
    }

    // One line per column: name, nullable, type name, max_length, identity, updateable, computed, tds type, tds length.
    private static string Describe(Simulation sim, string tsql, string? parameters = null)
    {
        using var connection = sim.CreateOpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = parameters is null
            ? "exec sp_describe_first_result_set @tsql = @t"
            : "exec sp_describe_first_result_set @tsql = @t, @params = @p";
        var t = command.CreateParameter();
        t.ParameterName = "@t";
        t.Value = tsql;
        _ = command.Parameters.Add(t);
        if (parameters is not null)
        {
            var p = command.CreateParameter();
            p.ParameterName = "@p";
            p.Value = parameters;
            _ = command.Parameters.Add(p);
        }
        using var reader = command.ExecuteReader();
        var lines = new List<string>();
        while (reader.Read())
        {
            lines.Add(string.Join(" ",
                reader.IsDBNull(2) ? "-" : reader.GetString(2), reader.GetBoolean(3) ? "null" : "notnull", reader.GetString(5), reader.GetInt16(6).ToInvariantString(),
                reader.GetBoolean(27) ? "identity" : "-", reader.GetBoolean(29) ? "updateable" : "-", reader.GetBoolean(30) ? "computed" : "-",
                reader.GetInt32(35), reader.GetInt32(36)));
        }
        return string.Join(" | ", lines);
    }

    /// <summary>
    /// A legacy LOB describes as unbounded, its TDS length 2³¹ − 1 (an
    /// ntext's one byte short), and a FOR XML / FOR JSON stream's column
    /// leaves its identity, updatable and computed flags NULL (probed
    /// 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select nt, t, i from lob", "-1:0:1:0|-1:0:1:0|-1:0:1:0")]
    [DataRow("select 1 a for xml raw", "-1:-:-:-")]
    [DataRow("select 1 a for json path", "-1:-:-:-")]
    public void LegacyLobsAndStreams(string tsql, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table lob (nt ntext, t text, i image);
            select string_agg(concat_ws(':', max_length, isnull(str(is_identity_column, 1), '-'), isnull(str(is_updateable, 1), '-'), isnull(str(is_computed_column, 1), '-')), '|') within group (order by column_ordinal)
            from sys.dm_exec_describe_first_result_set(N'{tsql}', null, 0)
            """));

    [TestMethod]
    public void LegacyLobTdsLengths()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table lob (nt ntext, t text, i image)");
        AreEqual("nt null ntext -1 - updateable - 99 2147483646 | t null text -1 - updateable - 35 2147483647 | i null image -1 - updateable - 34 2147483647",
            Describe(sim, "select nt, t, i from lob"));
    }

    [TestMethod]
    public void BaseTableColumns()
        => AreEqual(
            "id notnull int 4 identity - - 56 4 | v notnull varchar(10) 10 - updateable - 167 10 | n null numeric(5,2) 5 - updateable - 108 17 | s null nvarchar(max) -1 - updateable - 231 65535 | c null int 4 - - computed 38 4",
            Describe(Seeded(), "select id, v, n, s, c from da"));

    [TestMethod]
    public void Expressions()
        => AreEqual(
            "a notnull int 4 - - computed 56 4 | b notnull varchar(1) 1 - - computed 167 1 | c null int 4 - - computed 38 4 | d notnull numeric(2,1) 5 - - computed 108 17 | - null bigint 8 - - computed 38 8",
            Describe(Seeded(), "select 1 as a, 'x' as b, null as c, 1.5 as d, cast(1 as bigint) + 1"));

    [TestMethod]
    public void AggregatesAndWindows_AreNotComputed()
        => AreEqual(
            "id notnull int 4 identity - - 56 4 | - null int 4 - - - 38 4",
            Describe(Seeded(), "select id, count(*) from da group by id"));

    [TestMethod]
    public void ViewColumns_TraceToTheirBaseColumns()
        => AreEqual(
            "id notnull int 4 identity - - 56 4 | v notnull varchar(10) 10 - updateable - 167 10",
            Describe(Seeded(), "select * from dv"));

    [TestMethod]
    public void Parameters_AreDeclared()
        => AreEqual("p null int 4 - - computed 38 4", Describe(Seeded(), "select @p as p", "@p int"));

    [TestMethod]
    public void FirstResultAfterOtherStatements_AndNothingRuns()
    {
        var sim = Seeded();
        AreEqual("w null nvarchar(20) 40 - updateable - 231 40", Describe(sim, "insert db values (1, N'a'); declare @x int = 1; select w from db"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from db"));
    }

    [TestMethod]
    public void NoResultSet_DescribesNothing()
        => AreEqual(string.Empty, Describe(Seeded(), "insert db values (1, N'a')"));

    [TestMethod]
    public void CompileError_IsFollowedByMsg11501()
    {
        var ex = Seeded().AssertSqlError("exec sp_describe_first_result_set N'select nosuch from da'", 207);
        AreEqual(11501, ex.Errors[1].Number);
    }

    [TestMethod]
    public void MissingObject_IsFollowedByMsg11529()
    {
        var ex = Seeded().AssertSqlError("exec sp_describe_first_result_set N'select * from nosuch'", 208);
        AreEqual(11529, ex.Errors[1].Number);
    }

    [TestMethod]
    [DataRow("select id, n from da union all select 1, 2", "notnull null")]
    [DataRow("select id, id from da union select n, 2 from da", "null notnull")]
    [DataRow("select id, n from da intersect select n, id from da", "notnull notnull")]
    [DataRow("select id, n from da except select n, id from da", "notnull null")]
    public void SetOperation_CombinesItsBranchesNullability(string tsql, string expected)
        => AreEqual(expected, string.Join(" ", Describe(Seeded(), tsql).Split(" | ").Select(column => column.Split(' ')[1])));

    [TestMethod]
    public void ConstantThatFailsToConvert_IsDescribedNotRun()
        => AreEqual("x null int 4 - - computed 38 4", Describe(Seeded(), "select cast('a' as int) as x"));

    [TestMethod]
    public void MalformedParameterList_IsFollowedByMsg11501()
    {
        var ex = Seeded().AssertSqlError("exec sp_describe_first_result_set N'select 1', N'@p'", 102);
        AreEqual(11501, ex.Errors[1].Number);
    }

    // ---- sys.dm_exec_describe_first_result_set ----

    [TestMethod]
    public void Dmv_DescribesAsTheProcedureDoes()
    {
        using var reader = Seeded().ExecuteReader(
            "select column_ordinal, name, is_nullable, system_type_name, max_length, is_identity_column, error_number from sys.dm_exec_describe_first_result_set(N'select id, v from da', null, 0)");
        AreEqual(7, reader.FieldCount);
        AreEqual(
            "1 id False int 4 True - | 2 v False varchar(10) 10 False -",
            string.Join(" | ", reader.EnumerateRecords().Select(r => $"{r.GetInt32(0)} {r.GetString(1)} {r.GetBoolean(2)} {r.GetString(3)} {r.GetInt16(4)} {r.GetBoolean(5)} {(r.IsDBNull(6) ? "-" : r.GetInt32(6))}")));
    }

    [TestMethod]
    [DataRow("select nosuch from da", "0 207 16 1 SYNTAX Invalid column name 'nosuch'. | 1 11501 16 1 SYNTAX The batch could not be analyzed because of compile errors.")]
    [DataRow("select * from nosuch", "0 208 16 1 SYNTAX Invalid object name 'nosuch'. | 1 11529 16 1 MISC The metadata could not be determined because every code path results in an error; see previous errors for some of these.")]
    [DataRow("select from", "0 156 15 1 SYNTAX Incorrect syntax near the keyword 'from'. | 1 11501 16 1 SYNTAX The batch could not be analyzed because of compile errors.")]
    public void Dmv_AnswersErrorsAsRows(string tsql, string expected)
    {
        using var connection = Seeded().CreateOpenConnection();
        using var command = connection.CreateCommand(
            "select column_ordinal, error_number, error_severity, error_state, error_type_desc, error_message, name from sys.dm_exec_describe_first_result_set(@t, null, 0)",
            ("@t", tsql));
        using var reader = command.ExecuteReader();
        AreEqual(expected, string.Join(" | ", reader.EnumerateRecords().Select(r =>
        {
            IsTrue(r.IsDBNull(6));
            return $"{r.GetInt32(0)} {r.GetInt32(1)} {r.GetInt32(2)} {r.GetInt32(3)} {r.GetString(4)} {r.GetString(5)}";
        })));
    }

    [TestMethod]
    public void Dmv_TakesParametersAndDescribesNothingForNullOrNoResult()
    {
        var sim = Seeded();
        AreEqual("int", sim.ExecuteScalar("select system_type_name from sys.dm_exec_describe_first_result_set(N'select @p + 1 as x', N'@p int', 0)"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.dm_exec_describe_first_result_set(null, null, 0)"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.dm_exec_describe_first_result_set(N'print 1', null, null)"));
    }

    [TestMethod]
    public void Dmv_RequiresExactlyThreeArguments()
    {
        var sim = Seeded();
        sim.AssertSqlError("select * from sys.dm_exec_describe_first_result_set(N'select 1', null)", 313,
            "An insufficient number of arguments were supplied for the procedure or function sys.dm_exec_describe_first_result_set.");
        sim.AssertSqlError("select * from sys.dm_exec_describe_first_result_set(N'select 1', null, 0, 1)", 8144,
            "Procedure or function sys.dm_exec_describe_first_result_set has too many arguments specified.");
    }

    /// <summary>
    /// A column's identity / updatable / computed flags trace through a view, a
    /// derived table, a CTE and an inline function to what it reads: a view's
    /// expression stays computed, a derived table's doesn't, an inline
    /// function's identity column reads as updatable, and its numeric literal
    /// reports numeric (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select * from dbo.v", "id:1:0:0|a:0:1:0|x:0:0:1")]
    [DataRow("select d.id, d.a, d.k from (select id, a, a + 1 k from dbo.t) d", "id:1:0:0|a:0:1:0|k:0:0:0")]
    [DataRow("with c as (select id, a * 2 k from dbo.t) select id, k from c", "id:1:0:0|k:0:0:0")]
    [DataRow("select * from dbo.itf()", "id:0:1:0|a:0:1:0|z:0:0:1|y:0:0:1")]
    public void TheFlags_TraceThroughTheSource(string query, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int identity primary key, a int)",
            "create view v as select id, a, a + 1 x from dbo.t",
            "create function itf() returns table as return select id, a, a * 2 z, 1.5 y from dbo.t");
        AreEqual(expected, sim.ExecuteScalar($"""
            select string_agg(concat(name, ':', 0 + is_identity_column, ':', 0 + is_updateable, ':', 0 + is_computed_column), '|') within group (order by column_ordinal)
            from sys.dm_exec_describe_first_result_set(N'{query}', null, 0)
            """));
        AreEqual("numeric", sim.ExecuteScalar("select type_name(system_type_id) from sys.columns where object_id = object_id('itf') and name = 'y'"));
    }

    /// <summary>
    /// Describing follows a column's COLMETADATA character: a grouping
    /// column is updatable, a view's aggregate updatable where a derived
    /// table's is neither, a constant and a no-op cast's column what they read,
    /// and a column set flagged (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select a, count(*) n from dbo.t group by a", "a:0:1:0:0|n:0:0:0:0")]
    [DataRow("select * from dbo.vg", "a:0:1:0:0|n:0:1:0:0")]
    [DataRow("select q.n from (select count(*) n from dbo.t) q", "n:0:0:0:0")]
    [DataRow("select 1 k, (a) p, cast(b as varchar(10)) cb from dbo.t", "k:0:0:1:0|p:0:1:0:0|cb:0:1:0:0")]
    [DataRow("select v from (values (1)) q(v)", "v:0:0:0:0")]
    [DataRow("select * from dbo.s", "k:0:1:0:0|cset:0:1:0:1")]
    public void TheFlags_FollowTheColumnsCharacter(string query, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int identity primary key, a int not null, b varchar(10) null); create table s (k int primary key, sp int sparse null, cset xml column_set for all_sparse_columns)",
            "create view vg as select a, count(*) n from dbo.t group by a");
        AreEqual(expected, sim.ExecuteScalar($"""
            select string_agg(concat(name, ':', 0 + is_identity_column, ':', 0 + is_updateable, ':', 0 + is_computed_column, ':', 0 + is_sparse_column_set), '|') within group (order by column_ordinal)
            from sys.dm_exec_describe_first_result_set(N'{query}', null, 0)
            """));
    }

    /// <summary>Real types order_by_is_descending bit (probed 2026-09-26 against SQL Server 2025).</summary>
    [TestMethod]
    public void OrderByIsDescending_IsBit()
    {
        using var reader = new Simulation().ExecuteReader("exec sp_describe_first_result_set N'select 1 a'");
        AreEqual("bit", reader.GetDataTypeName(reader.GetOrdinal("order_by_is_descending")));
    }

    /// <summary>
    /// JSON_VALUE is nvarchar(4000), JSON_QUERY nvarchar(4000) unless its
    /// document is a MAX string, and OPENJSON's key a NOT NULL nvarchar(4000)
    /// beside an nvarchar(max) value and a NOT NULL tinyint type, none of them
    /// updatable (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void JsonResults_DescribeTheirSizes()
    {
        var sim = Seeded();
        AreEqual(
            "a null nvarchar(4000) 8000 - - computed 231 8000 | b null nvarchar(4000) 8000 - - computed 231 8000 | c null nvarchar(max) -1 - - computed 231 65535 | d null nvarchar(4000) 8000 - - computed 231 8000",
            Describe(sim, "select json_value(v, '$.a') a, json_query(N'{\"a\":[1]}', '$.a') b, json_query(s, '$.a') c, json_query(v) d from da"));
        AreEqual(
            "key notnull nvarchar(4000) 8000 - - - 231 8000 | value null nvarchar(max) -1 - - - 231 65535 | type notnull tinyint 1 - - - 48 1",
            Describe(sim, "select * from openjson(N'{\"a\":1}')"));
    }

    [TestMethod]
    public void OpenJsonKey_ComparesBinary()
        => AreEqual("A|b", new Simulation().ExecuteScalar("""
            select string_agg([key], '|') within group (order by [key]) from openjson(N'{"b":1,"A":2,"a":3}') where [key] <> 'a'
            """));

    /// <summary>
    /// The follow-up error reports the line of the error it follows, and a
    /// missing object names the procedure on both (probed 2026-09-28).
    /// </summary>
    [TestMethod]
    public void CompileErrors_FollowUpTakesTheirLine()
    {
        var ex = new Simulation().AssertSqlError("select 1;\n\nexec sp_describe_first_result_set N'select 1\nselect from'", 156);
        AreEqual(2, ex.Errors[1].LineNumber);
        ex = new Simulation().AssertSqlError("select 1;\n\nexec sp_describe_first_result_set N'select * from nosuch'", 208);
        AreEqual("11529 1 sp_describe_first_result_set", $"{ex.Errors[1].Number} {ex.Errors[1].LineNumber} {ex.Errors[1].Procedure}");
    }

    /// <summary>
    /// rowversion describes as BIGBINARY (173) and sql_variant at 8009 (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void RowVersionAndVariant_TdsTypes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dr (id int, g rowversion)");
        AreEqual("g notnull timestamp 8 - - - 173 8", Describe(sim, "select g from dr"));
        Assert.EndsWith(" 98 8009", Describe(sim, "select cast(1 as sql_variant) v"));
    }

    /// <summary>
    /// The statement must be a Unicode string, and the browse mode 0 to 2, each
    /// refused at line 1 (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec sp_describe_first_result_set", 201, (byte)20)]
    [DataRow("exec sp_describe_first_result_set null", 214, (byte)21)]
    [DataRow("exec sp_describe_first_result_set 'select 1 a'", 214, (byte)21)]
    [DataRow("exec sp_describe_first_result_set N'select 1 a', null, 3", 11552, (byte)1)]
    [DataRow("exec sp_describe_undeclared_parameters 'select @p'", 214, (byte)21)]
    public void ArgumentRefusals(string sql, int number, byte state)
    {
        var error = new Simulation().AssertSqlError(sql, number);
        AreEqual((state, 1), (error.Errors[0].State, error.Errors[0].LineNumber));
    }

    // ---- Code paths, probed 2026-12-28 against SQL Server 2025 ----

    private static Simulation WithProcedures()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (i int, s varchar(5) not null)",
            "create procedure one as select 1 a",
            "create procedure two @i int, @s varchar(5) output as if @i = 1 select 1 a else select 2 a, 3 b",
            "create procedure temporary as create table #a (x int); insert #a values (1); select x from #a",
            "create procedure dynamic @s nvarchar(max) as exec (@s)",
            "create procedure returns @i int as if @i = 1 return 1; select i from t",
            "create procedure fails as throw 50001, 'x', 1",
            "create procedure recurses as if 1 = 0 exec recurses; select 1 a",
            "create procedure trick as if 1 = 0 set fmtonly off; select 1 a",
            "create procedure missing as select * from absent",
            "create function f() returns int as begin return 1 end",
            "create queue q");
        return sim;
    }

    // Each column's name, type and whether it takes NULL.
    private static string Shape(string tsql)
    {
        using var connection = WithProcedures().CreateOpenConnection();
        using var command = connection.CreateCommand($"exec sp_describe_first_result_set N'{tsql.Replace("'", "''")}'");
        using var reader = command.ExecuteReader();
        var columns = new List<string>();
        while (reader.Read())
            columns.Add($"{(reader.IsDBNull(2) ? "-" : reader.GetString(2))} {reader.GetString(5)}{(reader.GetBoolean(3) ? " null" : "")}");
        return string.Join(", ", columns);
    }

    [TestMethod]
    [DataRow("if 1 = 0 select 1 a else select 2 a", "a int")]
    [DataRow("if 1 = 0 select 1 a else select 2 b", "- int")]
    [DataRow("if 1 = 0 select 1 a else select 2 A", "- int")]
    [DataRow("if 1 = 0 select 1 a else select cast(null as int) a", "a int null")]
    [DataRow("if 1 = 0 select cast('x' as varchar(5)) a else select cast('x' as varchar(9)) a", "a varchar(9) null")]
    [DataRow("if 1 = 0 select cast('x' as nvarchar(max)) a else select cast('x' as nvarchar(9)) a", "a nvarchar(max) null")]
    [DataRow("if 1 = 0 return; select 1 a", "a int")]
    [DataRow("return; select 1 a", "")]
    [DataRow("begin return end; select 1 a", "")]
    [DataRow("goto l; select 'x' a; l: select 2 b", "b int")]
    [DataRow("while 1 = 1 begin if 1 = 0 break; select 1 a end", "a int")]
    [DataRow("begin try print 'x' end try begin catch select 2 b end catch", "b int")]
    [DataRow("if 1 = 0 throw 50001, 'x', 1 else select 1 a", "a int")]
    [DataRow("throw 50001, 'x', 1", "")]
    [DataRow("print 'x'; begin throw 50001, 'x', 1 end;", "")]
    [DataRow("set nocount on raiserror('x', 16, 1) with nowait", "")]
    [DataRow("if 1 = 0 select * from absent", "")]
    [DataRow("if @i > 0 exec absent", "")]
    [DataRow("raiserror('x', 10, 1); select 1 a", "a int")]
    [DataRow("select 1 a; select * from absent", "a int")]
    [DataRow("if 1 = 0 select * from absent else select 1 a", "a int")]
    [DataRow("begin try exec absent end try begin catch select 1 a end catch", "a int")]
    [DataRow("exec one; select 'x' b", "a int")]
    [DataRow("exec returns", "i int null")]
    [DataRow("exec fails; select 1 a", "a int")]
    [DataRow("exec recurses", "a int")]
    [DataRow("exec trick", "a int")]
    [DataRow("exec dynamic N'select 1 a' with result sets ((z bigint not null))", "z bigint")]
    [DataRow("exec one with result sets none", "")]
    [DataRow("exec sp_executesql N'select 1 a; select 2 b'", "a int")]
    [DataRow("create table made (i int); drop table t; select i from t", "i int null")]
    [DataRow("receive message_body, message_type_name from q", "message_body varbinary(max) null, message_type_name nvarchar(128) null")]
    [DataRow("delete t output deleted.i, deleted.s", "i int null, s varchar(5)")]
    public void EveryPath_LeadsToOneShape(string tsql, string expected) => AreEqual(expected, Shape(tsql));

    [TestMethod]
    [DataRow("if 1 = 0 select 1 a else select 'x' a", 11509, "the statement 'select 1 a' is not compatible with the statement 'select 'x' a'.")]
    [DataRow("if 1 = 0 select 1 a; select 1 a, 2 b", 11509, "the statement 'select 1 a' is not compatible with the statement 'select 1 a, 2 b'.")]
    [DataRow("if 1 = 0 select cast(1 as decimal(9, 2)) a else select cast(1 as decimal(9, 3)) a", 11509, "the statement 'select cast(1 as decimal(9, 2)) a' is not compatible with the statement 'select cast(1 as decimal(9, 3)) a'.")]
    [DataRow("if 1 = 0 select 'x' b else exec dbo.one", 11511, "the statement 'select 1 a' in procedure 'one' is not compatible with the statement 'select 'x' b' in the main batch.")]
    [DataRow("exec dbo.two", 11512, "the statement 'select 1 a' in procedure 'two' is not compatible with the statement 'select 2 a, 3 b' in procedure 'two'.")]
    [DataRow("declare @s nvarchar(9); exec (@s)", 11513, "statement 'exec (@s)' contains dynamic SQL.  Consider using the WITH RESULT SETS clause to explicitly describe the result set.")]
    [DataRow("exec dynamic N'select 1'", 11514, "statement 'exec (@s)' in procedure 'dynamic'  contains dynamic SQL.  Consider using the WITH RESULT SETS clause to explicitly describe the result set.")]
    [DataRow("exec master.dbo.xp_msver", 11519, "statement 'exec master.dbo.xp_msver' invokes an extended stored procedure.")]
    [DataRow("select i + @p a from t", 11521, "statement 'select i + @p a from t' uses an undeclared parameter in a context that affects its metadata.")]
    [DataRow("create table #a (i int); insert #a values (1); select 1 a", 11525, "statement 'insert #a values (1)' uses a temp table.  Metadata discovery only supports temp tables when analyzing a single-statement batch.")]
    [DataRow("exec temporary", 11526, "statement 'insert #a values (1)' in procedure 'temporary' uses a temp table.")]
    [DataRow("declare c cursor for select 1 a; open c; fetch next from c", 11527, "statement 'fetch next from c' does not support metadata discovery.")]
    [DataRow("throw 50001, 'x', 1; select 1 a", 11530, "there are no code paths that reach the end of the batch.")]
    [DataRow("if 1 = 0 throw 50001, 'x', 1 else throw 50002, 'x', 1", 11530, "there are no code paths that reach the end of the batch.")]
    [DataRow("begin try throw 50001, 'x', 1 end try begin catch throw end catch", 11530, "there are no code paths that reach the end of the batch.")]
    public void ABatchWithNoOneShape_IsRefused(string tsql, int number, string reason)
    {
        var refusal = Throws<SimulatedSqlException>(() => Shape(tsql));
        AreEqual(number, refusal.Number);
        AreEqual("The metadata could not be determined because " + reason, refusal.Message);
        AreEqual("sp_describe_first_result_set", refusal.Errors[0].Procedure);
    }

    /// <summary>A procedure is walked once however often its callers call it.</summary>
    [TestMethod]
    [Timeout(20_000, CooperativeCancellation = false)]
    public void NestedCalls_AreWalkedOnceEach()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(["create procedure n0 as select 1 a", .. Enumerable.Range(1, 30).Select(static n => $"create procedure n{n} as if 1 = 0 exec n{n - 1} else exec n{n - 1}")]);
        AreEqual("a", sim.ExecuteScalar("select name from sys.dm_exec_describe_first_result_set(N'exec n30', null, 0)"));
    }

    /// <summary>What a statement quotes is cut at a hundred characters.</summary>
    [TestMethod]
    public void ALongStatement_IsCutShort()
    {
        var columns = string.Join(", ", Enumerable.Range(0, 60).Select(static n => $"{n} c{n}"));
        var refusal = Throws<SimulatedSqlException>(() => Shape($"if 1 = 0 select {columns} else select 1 a"));
        AreEqual($"The metadata could not be determined because the statement '{("select " + columns)[..100]}' is not compatible with the statement 'select 1 a'.", refusal.Message);
    }

    /// <summary>A parameter nothing declares is described around, but for where it would give a column its value.</summary>
    [TestMethod]
    [DataRow("select i from t where i = @p", true)]
    [DataRow("select i from t where s like @p + '%' and s = @q", true)]
    [DataRow("select top (@n) i from t", true)]
    [DataRow("select i from t order by i offset @o rows fetch next @f rows only", true)]
    [DataRow("select cast(@p as int) a", true)]
    [DataRow("select case when i = @p then 1 else 0 end a from t", true)]
    [DataRow("select iif(@p = 1, 1, 0) a", true)]
    [DataRow("select (select max(i) from t where i = @p) a", true)]
    [DataRow("with c as (select i from t where i = @p) select * from c", true)]
    [DataRow("insert t output inserted.i values (@a, @b)", true)]
    [DataRow("exec sp_executesql N'select @q a', N'@q int', @p", true)]
    [DataRow("select @p", false)]
    [DataRow("select isnull(@p, 1) a", false)]
    [DataRow("select case when i = 1 then @p else 0 end a from t", false)]
    [DataRow("select iif(1 = 1, @p, 0) a", false)]
    [DataRow("select len(@p) a", false)]
    [DataRow("select i from t union all select @p", false)]
    public void AnUndeclaredParameter_MattersOnlyToTheColumns(string tsql, bool described)
    {
        if (described)
            AreNotEqual("", Shape(tsql));
        else
            AreEqual(11521, Throws<SimulatedSqlException>(() => Shape(tsql)).Number);
    }

    [TestMethod]
    [DataRow("one", "a int")]
    [DataRow("returns", "i int")]
    [DataRow("two", "11512 CONFLICTING_RESULTS")]
    [DataRow("temporary", "11526 TEMPORARY_TABLE")]
    [DataRow("dynamic", "11514 DYNAMIC_SQL")]
    [DataRow("missing", "208 SYNTAX, 11529 MISC")]
    [DataRow("fails", "")]
    [DataRow("t", "11531 OBJECT_TYPE_NOT_SUPPORTED")]
    [DataRow("f", "11531 OBJECT_TYPE_NOT_SUPPORTED")]
    [DataRow("absent", "11532 OBJECT_DOES_NOT_EXIST")]
    public void AnObject_IsDescribedByItsId(string name, string expected)
        => AreEqual(expected, WithProcedures().ExecuteScalar($"""
            select isnull(string_agg(isnull(name + ' ' + system_type_name, concat(error_number, ' ', error_type_desc)), ', ') within group (order by column_ordinal), '')
            from sys.dm_exec_describe_first_result_set_for_object(object_id('{name}'), 0)
            """));
}
