using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The one-way implicit-conversion rule a value meets on its way into a typed
/// target, probed 2026-09-24 against SQL Server 2025 over every ordered pair of
/// thirty-one types (a variable of each initialized from one of every other),
/// plus binary comparison and a new database's rowversion counter.
/// </summary>
[TestClass]
public sealed class AssignmentConversionTests
{
    [TestMethod]
    [DataRow("datetime", "decimal(10, 2)", 257, "Implicit conversion from data type datetime to decimal is not allowed. Use the CONVERT function to run this query.")]
    [DataRow("int", "xml", 206, "Operand type clash: int is incompatible with xml")]
    [DataRow("date", "int", 206, "Operand type clash: date is incompatible with int")]
    [DataRow("varchar(10)", "varbinary(10)", 257, "Implicit conversion from data type varchar to varbinary is not allowed. Use the CONVERT function to run this query.")]
    [DataRow("sql_variant", "int", 257, "Implicit conversion from data type sql_variant to int is not allowed. Use the CONVERT function to run this query.")]
    [DataRow("varchar(max)", "sql_variant", 206, "Operand type clash: varchar(max) is incompatible with sql_variant")]
    [DataRow("uniqueidentifier", "int", 206, "Operand type clash: uniqueidentifier is incompatible with int")]
    [DataRow("varbinary(10)", "float", 206, "Operand type clash: varbinary is incompatible with float")]
    public void Variable_RefusesAnImplicitConversionRealWont(string source, string target, int number, string message)
        => new Simulation().AssertSqlError($"declare @s {source}; declare @t {target} = @s", number, message);

    [TestMethod]
    [DataRow("int", "varchar(10)")]
    [DataRow("varchar(10)", "date")]
    [DataRow("date", "datetime")]
    [DataRow("datetime", "time")]
    [DataRow("bit", "sql_variant")]
    [DataRow("varchar(10)", "xml")]
    [DataRow("nvarchar(10)", "hierarchyid")]
    [DataRow("varbinary(10)", "int")]
    [DataRow("timestamp", "varbinary(10)")]
    public void Variable_AcceptsAnImplicitConversion(string source, string target)
        => IsNull(new Simulation().ExecuteScalar($"declare @s {(source == "timestamp" ? "rowversion" : source)}; declare @t {target} = @s; select 1 where 1 = 0"));

    [TestMethod]
    public void BareNull_IsAssignableToAnything()
        => AreEqual(1, new Simulation().ExecuteScalar("declare @x xml = null; declare @u uniqueidentifier; set @u = null; select 1"));

    [TestMethod]
    [DataRow("create table t (a uniqueidentifier default(null), b xml default (null), c datetimeoffset default ((null)), d geography default(null), e hierarchyid default(null), f int); insert t (f) values (1); select count(*) from t where a is null and b is null and c is null and d is null and e is null")]
    [DataRow("create table t (a uniqueidentifier, f int); alter table t add constraint df default ((null)) for a; insert t (f) values (1); select count(*) from t where a is null")]
    [DataRow("declare @u uniqueidentifier = (null); set @u = ((null)); select count(*) where @u is null")]
    [DataRow("create table t (g uniqueidentifier, x xml); insert t values ((null), (null)); update t set g = (null); select count(*) from t")]
    public void ParenthesizedNull_IsAssignableToAnything(string sql)
        => AreEqual(1, new Simulation().ExecuteScalar(sql));

    [TestMethod]
    [DataRow("declare @d decimal(10, 2); set @d = getdate()")]
    [DataRow("declare @d decimal(10, 2); select @d = getdate()")]
    [DataRow("create table t (d decimal(10, 2)); insert t values (getdate())")]
    [DataRow("create table t (d decimal(10, 2)); update t set d = getdate()")]
    [DataRow("create table t (d decimal(10, 2) default getdate())")]
    [DataRow("select isnull(cast(1 as decimal(10, 2)), getdate())")]
    public void EveryAssignmentSite_RaisesMsg257(string sql)
        => new Simulation().AssertSqlError(sql, 257);

    [TestMethod]
    [DataRow("insert t (d) select getdate()", 257)]
    [DataRow("insert t (d) select getdate() where 1 = 0", 257)]
    [DataRow("insert t (d) select getdate() union all select 1", 257)]
    [DataRow("insert t (x) select 1", 206)]
    [DataRow("insert t (i) select cast(null as date)", 206)]
    [DataRow("merge t using (select getdate() dt) s on 1 = 0 when not matched then insert (d) values (s.dt);", 257)]
    [DataRow("merge t using (select getdate() dt) s on 1 = 1 when matched then update set d = s.dt;", 257)]
    public void QuerySourcedAssignment_RaisesWhileCompiling(string statement, int number)
        => new Simulation().AssertSqlError($"create table t (d decimal(10, 2), x xml, i int); {statement}", number);

    [TestMethod]
    public void QuerySourcedBareNull_IsAssignable()
        => AreEqual(1, new Simulation().ExecuteScalar("create table t (x xml); insert t (x) select null; select count(*) from t"));

    [TestMethod]
    [DataRow("declare @i int; exec p @i", 206)]
    [DataRow("exec p 1", 206)]
    [DataRow("declare @dt datetime = getdate(); exec p null, @dt", 257)]
    [DataRow("declare @dt datetime = getdate(); exec p @d = @dt, @x = null", 257)]
    public void ProcedureArgument_RaisesWhenTheCallRuns(string call, int number)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p @x xml, @d decimal(10, 2) = 1 as select 1");
        _ = sim.AssertSqlError(call, number);
    }

    /// <summary>
    /// A refused argument is the <c>EXEC</c>'s own run-time error, though Msg
    /// 206 and 257 are otherwise numbers real raises only compiling: a
    /// <c>TRY</c> around the call catches it, and uncaught the batch goes on
    /// (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec p 1", 206)]
    [DataRow("declare @dt datetime = getdate(); exec p null, @dt", 257)]
    public void ProcedureArgument_IsTheCallsOwnError(string call, int number)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p @x xml, @d decimal(10, 2) = 1 as select 1");
        AreEqual(number, sim.ExecuteScalar($"begin try {call} end try begin catch select error_number() end catch"));
        _ = sim.AssertSqlError($"{call}; create table u (a int)", number);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.tables where name = 'u'"));
    }

    [TestMethod]
    public void ProcedureArgument_NullKeyword_IsAssignable()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p @x xml as select 1");
        AreEqual(1, sim.ExecuteScalar("exec p null"));
    }

    [TestMethod]
    public void SpExecuteSqlArgument_RaisesWhenTheCallRuns()
        => new Simulation().AssertSqlError("declare @dt datetime = getdate(); exec sp_executesql N'select @d', N'@d decimal(10, 2)', @dt", 257);

    [TestMethod]
    public void SpExecuteSqlArgument_NullKeyword_IsAssignable()
        => AreEqual(DBNull.Value, new Simulation().ExecuteScalar("exec sp_executesql N'select @x', N'@x xml', null"));

    [TestMethod]
    public void EmptyUpdate_StillRaises()
        => new Simulation().AssertSqlError("create table t (x xml); update t set x = 1 where 1 = 0", 206);

    [TestMethod]
    public void FunctionReturn_RaisesAtCreate()
        => new Simulation().AssertSqlError("create function f() returns decimal(10, 2) as begin return getdate() end", 257);

    [TestMethod]
    public void FunctionArgument_RaisesAtTheCall()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function f(@d decimal(10, 2)) returns int as begin return 1 end");
        _ = sim.AssertSqlError("declare @t datetime = getdate(); select dbo.f(@t)", 257);
    }

    [TestMethod]
    public void SideEffectInTheReturn_ReportsAlone()
        => new Simulation().AssertSqlError("create function f() returns int as begin return newid() end", 443);

    [TestMethod]
    public void Coalesce_StillUnifies()
        => IsNotNull(new Simulation().ExecuteScalar("select coalesce(cast(1 as decimal(10, 2)), getdate())"));

    // ---- binary comparison zero-pads the shorter side ----

    [TestMethod]
    [DataRow("0x0102 = 0x010200", 1)]
    [DataRow("0x0102 = 0x01020000", 1)]
    [DataRow("0x = 0x00", 1)]
    [DataRow("0x0102 < 0x010200", 0)]
    [DataRow("0x0100 > 0x01", 0)]
    [DataRow("cast(0x0102 as varbinary(5)) = cast(0x010200 as binary(3))", 1)]
    public void BinaryComparison_IgnoresTrailingZeros(string condition, int expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select case when {condition} then 1 else 0 end"));

    [TestMethod]
    public void BinaryDistinct_CollapsesTrailingZeros()
        => AreEqual("1|2", new Simulation().ExecuteScalar("""
            create table b (v varbinary(5));
            insert b values (0x0102), (0x010200);
            select concat((select count(distinct v) from b), '|', (select count(*) from b where v = 0x0102))
            """));

    // ---- rowversion ----

    [TestMethod]
    public void NewDatabase_CountsRowVersionsFrom2000()
        => AreEqual("0x00000000000007D0|0x00000000000007D1|0x00000000000007D0|2001", new Simulation().ExecuteScalar("""
            create table r (a int, v rowversion);
            declare @before varchar(20) = convert(varchar(20), @@dbts, 1);
            declare @min varchar(20) = convert(varchar(20), min_active_rowversion(), 1);
            declare @still varchar(20) = convert(varchar(20), @@dbts, 1);
            insert r (a) values (1);
            select concat(@before, '|', @min, '|', @still, '|', (select cast(v as bigint) from r))
            """));

    /// <summary>Every pair with <c>text</c>, <c>ntext</c> or <c>image</c> on either side, probed 2026-12-28 against SQL Server 2025 as an INSERT and as an UPDATE.</summary>
    [TestMethod]
    [DataRow("text", "char(5) varchar(50) varchar(max) nchar(5) nvarchar(50) nvarchar(max) sysname text ntext xml")]
    [DataRow("ntext", "char(5) varchar(50) varchar(max) nchar(5) nvarchar(50) nvarchar(max) sysname text ntext xml")]
    [DataRow("image", "image binary(5) varbinary(50) varbinary(max)")]
    [DataRow("char(5)", "text ntext image")]
    [DataRow("varchar(max)", "text ntext image")]
    [DataRow("nvarchar(50)", "text ntext")]
    [DataRow("varbinary(max)", "image")]
    [DataRow("rowversion", "image")]
    [DataRow("int", "")]
    [DataRow("date", "")]
    [DataRow("uniqueidentifier", "")]
    [DataRow("xml", "")]
    [DataRow("sql_variant", "")]
    [DataRow("json", "")]
    public void LegacyLob_IsAssignedAsRealDoes(string source, string takers)
    {
        string[] legacy = ["text", "ntext", "image"];
        var targets = legacy.Contains(source)
            ? [.. legacy, "bit", "int", "decimal(5,2)", "money", "float", "date", "time", "datetime", "datetime2", "datetimeoffset", "char(5)", "varchar(50)", "varchar(max)", "nchar(5)", "nvarchar(50)", "nvarchar(max)", "sysname", "binary(5)", "varbinary(50)", "varbinary(max)", "uniqueidentifier", "xml", "sql_variant", "hierarchyid", "geography", "json"]
            : legacy;
        var simulation = new Simulation();
        foreach (var target in targets)
        {
            foreach (var write in (string[])["insert @t (c) select v from @s", "update t set c = s.v from @t t join @s s on s.a = t.a"])
            {
                var sql = $"declare @s table (a int, v {source}); declare @t table (a int, c {target}); {write}";
                if (takers.Split(' ').Contains(target))
                    _ = simulation.ExecuteNonQuery(sql);
                else
                    _ = simulation.AssertSqlError(sql, 206);
            }
        }
    }
}
