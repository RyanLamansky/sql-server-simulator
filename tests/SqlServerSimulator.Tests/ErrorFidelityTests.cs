using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// Errors whose number, state or class real reports differently by the shape
/// that raised them — probed 2026-09-24 against SQL Server 2025, every case
/// asserting real's number, state and wording.
/// </summary>
[TestClass]
public sealed class ErrorFidelityTests
{
    // ---- precision and scale by where the type is written ----

    [TestMethod]
    [DataRow("declare @d decimal(39)", "Column or parameter #1: Specified column precision 39 is greater than the maximum precision of 38.")]
    [DataRow("declare @a int; declare @d decimal(39)", "Column or parameter #2: Specified column precision 39 is greater than the maximum precision of 38.")]
    [DataRow("declare @f float(100)", "Column or parameter #1: Specified column precision 100 is greater than the maximum precision of 53.")]
    [DataRow("create table t (a int, d decimal(39, 0))", "Column or parameter #2: Specified column precision 39 is greater than the maximum precision of 38.")]
    [DataRow("create table t (a int, b int, f float(60))", "Column or parameter #3: Specified column precision 60 is greater than the maximum precision of 53.")]
    [DataRow("create procedure p @a int, @d decimal(39) as select 1", "Column or parameter #2: Specified column precision 39 is greater than the maximum precision of 38.")]
    public void PrecisionPastTheMaximum_RaisesMsg2750(string sql, string message)
        => AssertSqlError(sql, 2750, 1, message);

    [TestMethod]
    [DataRow("select cast(1 as decimal(39, 0))", "The size (39) given to the type 'decimal' exceeds the maximum allowed (38).")]
    [DataRow("select cast(1 as numeric(39, 1))", "The size (39) given to the type 'numeric' exceeds the maximum allowed (38).")]
    [DataRow("declare @a int, @d decimal(39, 0)", "The size (39) given to the type 'decimal' exceeds the maximum allowed (38).")]
    [DataRow("create function f (@d decimal(40, 0)) returns int as begin return 1 end", "The size (40) given to the type 'decimal' exceeds the maximum allowed (38).")]
    public void PrecisionWithAScalePastTheMaximum_RaisesMsg2717(string sql, string message)
        => AssertSqlError(sql, 2717, 1, message);

    [TestMethod]
    public void CastPrecisionAlone_ClampsToTheMaximum()
        => AreEqual("numeric|38|0|float", new Simulation().ExecuteScalar("""
            select concat(cast(sql_variant_property(cast(1.5 as numeric(39)), 'BaseType') as varchar(20)), '|',
                          cast(sql_variant_property(cast(1.5 as numeric(39)), 'Precision') as varchar(20)), '|',
                          cast(sql_variant_property(cast(1.5 as numeric(39)), 'Scale') as varchar(20)), '|',
                          cast(sql_variant_property(cast(1 as float(54)), 'BaseType') as varchar(20)))
            """));

    [TestMethod]
    public void AddedColumnPrecision_IsNumberedWithinTheTable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        sim.AssertSqlError("alter table t add e decimal(39, 0)", 2750, "Column or parameter #2: Specified column precision 39 is greater than the maximum precision of 38.");
    }

    [TestMethod]
    public void AliasTypePrecision_IsNumberedZero_AndFollowedByMsg225()
    {
        var ex = new Simulation().AssertSqlError("create type ty from decimal(39)", 2750);
        AreEqual("Column or parameter #0: Specified column precision 39 is greater than the maximum precision of 38.", ex.Errors[0].Message);
        AreEqual("The parameters supplied for the UDT \"ty\" are not valid.", ex.Errors[1].Message);
    }

    [TestMethod]
    [DataRow("select cast(1 as decimal(2, 3))")]
    [DataRow("declare @d decimal(38, 39)")]
    [DataRow("create procedure p @d decimal(2, 3) as select 1")]
    public void ScalePastPrecision_OutsideAColumn_RaisesMsg192(string sql)
        => AssertSqlError(sql, 192, 1, "The scale must be less than or equal to the precision.");

    [TestMethod]
    [DataRow("create table t (a int, d decimal(2, 3))", "The scale (3) for column 'd' must be within the range 0 to 2.")]
    [DataRow("declare @t table (a int, d decimal(2, 3))", "The scale (3) for column 'd' must be within the range 0 to 2.")]
    public void ScalePastPrecision_InAColumn_RaisesMsg183(string sql, string message)
        => AssertSqlError(sql, 183, 1, message);

    [TestMethod]
    public void RefusedDeclare_StillDeclaresTheVariable()
        => new Simulation().AssertSqlError("declare @f float(54) = 1; select @f", 2750);

    // ---- TOP / OFFSET / FETCH counts ----

    [TestMethod]
    [DataRow("declare @n int = null; select top (@n) 1", 1014)]
    [DataRow("declare @n int = null; select 1 order by 1 offset 0 rows fetch next @n rows only", 1014)]
    [DataRow("create table t (a int); declare @n int = null; delete top (@n) from t", 1014)]
    [DataRow("declare @n decimal(5, 0) = null; select top (@n) 1", 1060)]
    [DataRow("select top (cast(null as int)) 1", 1060)]
    [DataRow("select top ('1') 1", 1060)]
    [DataRow("select top '1' 1", 102)]
    [DataRow("select top (-1) 1", 127)]
    [DataRow("declare @n int = -1; select top (@n) 1", 127)]
    [DataRow("declare @n int = -1; select 1 order by 1 offset 0 rows fetch next @n rows only", 127)]
    [DataRow("select 1 order by 1 offset 0 rows fetch next -1 rows only", 10744)]
    [DataRow("select 1 order by 1 offset 1.5 rows", 10743)]
    [DataRow("declare @n int = null; select 1 order by 1 offset @n rows", 10743)]
    [DataRow("select 1 order by 1 offset '1' rows", 10743)]
    public void RowCount_RaisesRealsError(string sql, int number)
        => new Simulation().AssertSqlError(sql, number);

    [TestMethod]
    public void FetchOfAZeroVariable_FetchesNothing()
        => IsNull(new Simulation().ExecuteScalar("declare @n int = 0; select 1 order by 1 offset 0 rows fetch next @n rows only"));

    [TestMethod]
    public void NegativeDmlTop_IsFollowedByMsg3621()
    {
        var ex = new Simulation().AssertSqlError("create table t (a int); declare @n int = -1; update top (@n) t set a = 1", 127);
        AreEqual(3621, ex.Errors[^1].Number);
    }

    [TestMethod]
    [DataRow("insert t2 values (1, 2)", 213)]
    [DataRow("select a, count(*) from t2", 8120)]
    [DataRow("select * from (select a + 1 from t2) d", 8155)]
    [DataRow("select a from t2 with (nosuchhint)", 321)]
    [DataRow("select a from t2 where a = cast(0x01 as xml)", 206)]
    [DataRow("select a from t2 where dt = d", 402)]
    [DataRow("select x1.a from t2 x1 join t2 x2 on x1.dt = x2.d", 402)]
    [DataRow("update x1 set a = 1 from t2 x1 join t2 x2 on x1.dt = x2.d", 402)]
    [DataRow("insert t2 (dn) select getdate()", 257)]
    [DataRow("select a from t2 where ci = cs", 468)]
    [DataRow("select len(x) from t2", 8116)]
    [DataRow("select a from t2 order by x", 305)]
    [DataRow("select distinct x from t2", 421)]
    [DataRow("select a from t2 where a in (select a, d from t2)", 116)]
    [DataRow("select * from (select a, a from t2) x", 8156)]
    [DataRow("select row_number() over (order by 'x') from t2", 5309)]
    [DataRow("select row_number() over (order by 1) from t2", 5308)]
    [DataRow("select first_value(a) over (order by a rows between 1 following and 1 preceding) from t2", 4193)]
    [DataRow("select sum(a) over (order by a range between 1 preceding and current row) from t2", 4194)]
    [DataRow("select ntile(a) over (order by a) from t2", 4195)]
    [DataRow("select string_agg(ci, ci) from t2", 8733)]
    [DataRow("create table t3 (id int identity, a int); insert t3 values (1, 1)", 8101)]
    [DataRow("merge t2 t using (select 1 a) s on t.a = s.a when not matched then delete;", 10710)]
    [DataRow("merge t2 t using (select 1 a) s on t.a = s.a when not matched by source then insert (a) values (1);", 10711)]
    [DataRow("merge t2 t using (select 1 a) s on t.a = s.a when matched then delete when matched and s.a = 2 then delete;", 10714)]
    public void DeferredCompileError_EndsTheBatchPastItsOwnTry(string statement, int number)
    {
        var simulation = new Simulation();
        var ex = simulation.AssertSqlError($"""
            create table t2 (a int, d time, dt datetime, dn decimal(10, 2), x xml, ci varchar(10) collate Latin1_General_CI_AS, cs varchar(10) collate Latin1_General_CS_AS);
            begin try {statement} end try begin catch print 'caught' end catch; create table u (a int)
            """, number);
        AreEqual(1, ex.Errors.Count);
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('u')"));
    }

    [TestMethod]
    public void RunTimeSeverity15_EndsTheBatch_ButATryCatchesIt()
    {
        var simulation = new Simulation();
        _ = simulation.AssertSqlError("declare @n int = -1; select top (@n) 1; create table u (a int)", 127);
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('u')"));
        // The failing SELECT's columns are sent before its count is read.
        using var reader = simulation.ExecuteReader("declare @n int = -1; begin try select top (@n) 1 end try begin catch select 'caught' end catch");
        IsFalse(reader.Read());
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual("caught", reader.GetString(0));
    }

    // ---- window functions ----

    [TestMethod]
    [DataRow("row_number() over ()", "row_number")]
    [DataRow("ntile(2) over ()", "ntile")]
    [DataRow("cume_dist() over ()", "cume_dist")]
    [DataRow("lead(a) over (partition by a)", "lead")]
    [DataRow("first_value(a) over ()", "first_value")]
    [DataRow("last_value(a) over (partition by a rows unbounded preceding)", "last_value")]
    public void OverWithoutOrderBy_RaisesMsg4112(string window, string function)
        => AssertSqlError($"select {window} from (values (1)) t(a)", 4112, 1, $"The function '{function}' must have an OVER clause with ORDER BY.");

    [TestMethod]
    [DataRow("rank() over (partition by a rows unbounded preceding)", "rank", (byte)3)]
    [DataRow("cume_dist() over (order by a rows unbounded preceding)", "cume_dist", (byte)3)]
    [DataRow("lag(a) over (order by a rows unbounded preceding)", "lag", (byte)1)]
    [DataRow("lag(a) over (partition by a rows unbounded preceding)", "lag", (byte)1)]
    public void FrameOnAFrameRefusingFunction_RaisesMsg10752(string window, string function, byte state)
        => AssertSqlError($"select {window} from (values (1)) t(a)", 10752, state, $"The function '{function}' may not have a window frame.");

    [TestMethod]
    public void FrameAsTheOnlyElement_IsASyntaxError()
        => AssertSqlError("select lag(a) over (rows unbounded preceding) from (values (1)) t(a)", 102, 1, "Incorrect syntax near 'rows'.");

    // ---- variables ----

    [TestMethod]
    [DataRow("declare @t table (a int); select @t")]
    [DataRow("declare @t table (a int); set @t = 1")]
    [DataRow("declare @t table (a int); select @t.a from @t")]
    public void TableVariableAsAScalar_RaisesMsg137AtClass16(string sql)
    {
        var error = new Simulation().AssertSqlError(sql, 137).Errors[0];
        AreEqual((byte)16, error.Class);
        AreEqual((byte)1, error.State);
    }

    [TestMethod]
    [DataRow("declare @i int; select @i.a", "int")]
    [DataRow("declare @s varchar(9); select @s.foo()", "varchar")]
    public void MemberOfAScalarVariable_RaisesMsg258(string sql, string type)
        => AssertSqlError(sql, 258, 1, $"Cannot call methods on {type}.");

    // ---- keyword naming ----

    [TestMethod]
    [DataRow("values (1)", "Incorrect syntax near the keyword 'values'.")]
    [DataRow("create table t (a int); delete t order by a", "Incorrect syntax near the keyword 'order'.")]
    [DataRow("create table t (a int); select a from t where a is not not null", "Incorrect syntax near the keyword 'not'.")]
    public void ReservedKeywordAtTheCursor_RaisesMsg156(string sql, string message)
        => AssertSqlError(sql, 156, 1, message);

    [TestMethod]
    [DataRow("begin end", "Incorrect syntax near 'end'.")]
    [DataRow("select 1 end", "Incorrect syntax near 'end'.")]
    [DataRow("begin try end try begin catch select 1 end catch", "Incorrect syntax near 'try'.")]
    [DataRow("begin try", "Incorrect syntax near 'begin'.")]
    [DataRow("begin try select 1 end try begin catch", "Incorrect syntax near 'begin'.")]
    [DataRow("select", "Incorrect syntax near 'select'.")]
    public void StatementPositionEndAndEndOfInput_KeepMsg102(string sql, string message)
        => AssertSqlError(sql, 102, 1, message);

    /// <summary>
    /// An empty BEGIN … END is refused at the token after its END — a keyword
    /// there as Msg 156 — and at the END itself only where the batch ends
    /// (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("if 1 = 1 begin end;", 102, "Incorrect syntax near ';'.")]
    [DataRow("begin ; end;", 102, "Incorrect syntax near ';'.")]
    [DataRow("begin end select 1", 156, "Incorrect syntax near the keyword 'select'.")]
    [DataRow("if 1 = 1 begin end else begin end", 156, "Incorrect syntax near the keyword 'else'.")]
    public void EmptyBlock_IsRefusedAtTheTokenAfterItsEnd(string sql, int number, string message)
        => AssertSqlError(sql, number, 1, message);

    [TestMethod]
    public void CaseEnd_IsNamedAsAKeyword()
        => AssertSqlError("select case end", 156, 1, "Incorrect syntax near the keyword 'end'.");

    [TestMethod]
    [DataRow("select count(*) from t a zzz", "zzz")]
    [DataRow("select count(*) from t a hash join t b on b.a = a.a", "hash")]
    [DataRow("select a from t where 1 = 1 zzz", "zzz")]
    [DataRow("select a from t order by a zzz", "zzz")]
    public void StrayWordAfterASelect_RaisesMsg102(string select, string word)
        => AssertSqlError($"create table t (a int); {select}", 102, 1, $"Incorrect syntax near '{word}'.");

    // ---- DROP INDEX ----

    [TestMethod]
    [DataRow("drop index ixx")]
    [DataRow("drop index if exists ixx")]
    [DataRow("drop index ixx, iyy")]
    public void OnePartDropIndex_RaisesMsg159(string sql)
        => AssertSqlError(sql, 159, 1, "Must specify the table name and index name for the DROP INDEX statement.");

    [TestMethod]
    [DataRow("drop index ixz on dx", "dx.ixz", (byte)7)]
    [DataRow("drop index dbo.dx.ixz", "dbo.dx.ixz", (byte)7)]
    [DataRow("drop index nope.ixz", "nope.ixz", (byte)6)]
    public void MissingIndex_NamesTheTableAsWritten(string sql, string name, byte state)
        => AssertSqlError($"create table dx (id int); {sql}", 3701, state, $"Cannot drop the index '{name}', because it does not exist or you do not have permission.");

    // ---- date functions ----

    [TestMethod]
    [DataRow("dateadd(hour, 1, cast('2020-01-01' as date))", "hour", "dateadd", "date", (byte)1)]
    [DataRow("dateadd(tzoffset, 1, cast('2020-01-01' as datetime))", "tzoffset", "dateadd", "datetime", (byte)0)]
    [DataRow("datepart(hour, cast('2020-01-01' as date))", "hour", "datepart", "date", (byte)2)]
    [DataRow("datepart(year, cast('10:00' as time))", "year", "datepart", "time", (byte)3)]
    [DataRow("datepart(tzoffset, cast('2020-01-01' as datetime))", "tzoffset", "datepart", "datetime", (byte)6)]
    [DataRow("datename(hour, cast('2020-01-01' as date))", "hour", "datename", "date", (byte)4)]
    [DataRow("datename(year, cast('10:00' as time))", "year", "datename", "time", (byte)5)]
    [DataRow("datename(tzoffset, cast('2020-01-01' as datetime))", "tzoffset", "datename", "datetime", (byte)7)]
    [DataRow("datetrunc(hour, cast('2020-01-01' as date))", "hour", "datetrunc", "date", (byte)10)]
    [DataRow("datetrunc(year, cast('10:00' as time))", "year", "datetrunc", "time", (byte)10)]
    [DataRow("date_bucket(hour, 1, cast('2020-01-01' as date))", "hour", "Date_Bucket", "date", (byte)1)]
    public void DatepartForAnotherType_RaisesMsg9810(string call, string datepart, string function, string type, byte state)
        => AssertSqlError($"select {call}", 9810, state, $"The datepart {datepart} is not supported by date function {function} for data type {type}.");

    [TestMethod]
    public void DateTrunc_TruncatesATime()
        => AreEqual(new TimeSpan(10, 0, 0), new Simulation().ExecuteScalar("select datetrunc(hour, cast('10:42:17' as time))"));

    [TestMethod]
    [DataRow("switchoffset(sysdatetimeoffset(), 'x')", "switchoffset", (byte)0)]
    [DataRow("switchoffset(sysdatetimeoffset(), '+05')", "switchoffset", (byte)0)]
    [DataRow("switchoffset(sysdatetimeoffset(), '+5:00')", "switchoffset", (byte)0)]
    [DataRow("switchoffset(sysdatetimeoffset(), ' +05:00 ')", "switchoffset", (byte)0)]
    [DataRow("switchoffset(sysdatetimeoffset(), '+05:60')", "switchoffset", (byte)0)]
    [DataRow("switchoffset(sysdatetimeoffset(), '+14:01')", "switchoffset", (byte)0)]
    [DataRow("switchoffset(sysdatetimeoffset(), 900)", "switchoffset", (byte)1)]
    [DataRow("todatetimeoffset(sysdatetime(), 'x')", "todatetimeoffset", (byte)2)]
    [DataRow("todatetimeoffset(sysdatetime(), 900)", "todatetimeoffset", (byte)3)]
    public void InvalidOffset_RaisesMsg9812(string call, string function, byte state)
        => AssertSqlError($"select {call}", 9812, state, $"The timezone provided to builtin function {function} is invalid.");

    [TestMethod]
    public void OffsetString_TakesTheFullRange()
        => AreEqual("+14:00|-14:00", new Simulation().ExecuteScalar("""
            select concat(datename(tzoffset, switchoffset(sysdatetimeoffset(), '+14:00')), '|',
                          datename(tzoffset, switchoffset(sysdatetimeoffset(), '-14:00')))
            """));

    // ---- states ----

    [TestMethod]
    [DataRow("select 1 where 'a' like 'a' escape 'ab'", "ab")]
    [DataRow("declare @e varchar(5) = ''; select 1 where 'a' like 'a' escape @e", "")]
    public void InvalidLikeEscape_IsState1(string sql, string escape)
        => AssertSqlError(sql, 506, 1, $"The invalid escape character \"{escape}\" was specified in a LIKE predicate.");

    [TestMethod]
    [DataRow("default 1 default 2", "DEFAULT")]
    [DataRow("check (a > 0) check (a > 1)", "CHECK")]
    [DataRow("unique unique", "UNIQUE")]
    [DataRow("identity identity (1, 1)", "IDENTITY")]
    public void DoubledColumnConstraint_IsState0(string constraints, string kind)
        => AssertSqlError($"create table t (a int {constraints})", 8148, 0, $"More than one column {kind} constraint specified for column 'a', table 't'.");

    [TestMethod]
    public void DoubledColumnPrimaryKey_IsFollowedByMsg8110()
    {
        var ex = new Simulation().AssertSqlError("create table t (a int primary key primary key)", 8148);
        AreEqual(8110, ex.Errors[1].Number);
    }

    [TestMethod]
    [DataRow("select translate('abc', 'ab', 'x')", 1)]
    [DataRow("select translate(N'abc', N'ab', N'x')", 3)]
    [DataRow("select translate('abc' collate Latin1_General_100_CI_AS_SC_UTF8, 'ab', 'x')", 1)]
    [DataRow("select translate(N'abc' collate Latin1_General_100_CI_AS_SC, N'ab', N'x')", 3)]
    public void TranslateLengthMismatch_RaisesMsg9828_StateByStringFamily(string sql, int state)
        => AreEqual(state, new Simulation().AssertSqlError(sql, 9828).State);

    // A failed statement leaves @@ROWCOUNT at 0 whatever ran before it
    // (probed 2026-09-27 against SQL Server 2025).
    [TestMethod]
    [DataRow("insert t values (1)")]
    [DataRow("insert t values (-1)")]
    [DataRow("raiserror('x', 16, 1)")]
    [DataRow("execute as user = 'c'; delete t")]
    public void FailedStatement_ResetsRowCount(string failing)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user c without login; create table t (a int primary key check (a > 0)); insert t values (1)");
        AreEqual(0, sim.ExecuteScalar($"""
            declare @x int;
            begin try
                select @x = a from (values (1), (2)) v (a);
                {failing}
            end try
            begin catch
                select @@rowcount
            end catch
            """));
    }
}
