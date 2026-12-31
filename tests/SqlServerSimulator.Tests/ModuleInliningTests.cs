using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Tests for <c>sys.sql_modules.inline_type</c> / <c>is_inlineable</c> — the
/// scalar-UDF-inlining pair. A plain scalar function and an inline TVF both
/// report 1 / 1; a procedure, view, trigger and multi-statement TVF report
/// 0 / 0; and the probed disqualifier set drops a scalar function to 0 / 0.
/// Neither column is compatibility-level gated (probe-confirmed: a function
/// created at level 140 still reports 1 / 1). Probed against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class ModuleInliningTests
{
    /// <summary>
    /// The <c>inline_type</c> / <c>is_inlineable</c> pair rendered as
    /// <c>"1|1"</c>, which only <c>WITH INLINE = OFF</c> parts.
    /// </summary>
    private static string InlineFlags(Simulation simulation, string objectName)
        => (string)simulation.ExecuteScalar($"""
            select cast(cast(inline_type as int) as varchar(1)) + '|' + cast(cast(is_inlineable as int) as varchar(1))
            from sys.sql_modules where object_id = object_id('{objectName}')
            """)!;

    private static Simulation WithFunction(string body)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table dbo.t (id int, v int)", body);
        return simulation;
    }

    // ----- The module kinds -----

    [TestMethod]
    public void PlainScalarFunction_IsInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin return 1 end"), "dbo.f"));

    [TestMethod]
    public void InlineTableValuedFunction_IsInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f() returns table as return select 1 as a"), "dbo.f"));

    [TestMethod]
    public void MultiStatementTableValuedFunction_IsNot()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f() returns @r table (a int) as begin insert @r values (1); return end"), "dbo.f"));

    [TestMethod]
    public void Procedure_IsNot()
        => AreEqual("0|0", InlineFlags(WithFunction("create procedure dbo.p as select 1"), "dbo.p"));

    [TestMethod]
    public void View_IsNot()
        => AreEqual("0|0", InlineFlags(WithFunction("create view dbo.v as select 1 as a"), "dbo.v"));

    [TestMethod]
    public void Trigger_IsNot()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create trigger dbo.tr on dbo.t after insert as select 1"), "dbo.tr"));

    // ----- Probed inlineable despite looking otherwise -----

    [TestMethod]
    public void SchemaBound_StaysInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f() returns int with schemabinding as begin return 1 end"), "dbo.f"));

    [TestMethod]
    public void ReadingATable_StaysInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin return (select count(*) from dbo.t) end"), "dbo.f"));

    [TestMethod]
    public void IfElseWithOneReturn_StaysInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f(@x int) returns int as begin declare @r int; if @x > 0 set @r = 1 else set @r = 0; return @r end"),
            "dbo.f"));

    [TestMethod]
    public void PlainSelectAssignmentWithFrom_StaysInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin declare @s int; select @s = id from dbo.t; return @s end"),
            "dbo.f"));

    [TestMethod]
    public void SelfReferenceWithoutFrom_StaysInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin declare @s int = 0; select @s = @s + 1; return @s end"),
            "dbo.f"));

    [TestMethod]
    public void SessionAndMetadataScalars_StayInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin return @@spid + user_id() end"), "dbo.f"));

    [TestMethod]
    public void ExecuteAsCaller_StaysInlineable()
        => AreEqual("1|1", InlineFlags(
            WithFunction("create function dbo.f() returns int with execute as caller as begin return 1 end"), "dbo.f"));

    // ----- The probed disqualifiers -----

    [TestMethod]
    public void TimeDependentIntrinsic_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f() returns datetime as begin return getdate() end"), "dbo.f"));

    [TestMethod]
    public void CurrentTimestamp_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f() returns datetime as begin return current_timestamp end"), "dbo.f"));

    [TestMethod]
    public void RowCount_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin return @@rowcount end"), "dbo.f"));

    [TestMethod]
    public void TwoReturnStatements_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f(@x int) returns int as begin if @x > 0 return 1 return 0 end"), "dbo.f"));

    [TestMethod]
    public void WhileLoop_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin declare @i int = 0; while @i < 3 set @i = @i + 1; return @i end"),
            "dbo.f"));

    [TestMethod]
    public void TableVariable_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin declare @tv table (a int); insert @tv values (1); return (select count(*) from @tv) end"),
            "dbo.f"));

    [TestMethod]
    public void ExecuteAsOwner_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f() returns int with execute as owner as begin return 1 end"), "dbo.f"));

    [TestMethod]
    public void XmlDataTypeMethod_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f(@d xml) returns int as begin return @d.value('(/a)[1]', 'int') end"), "dbo.f"));

    [TestMethod]
    public void VariableAccumulationOverATable_IsNotInlineable()
        => AreEqual("0|0", InlineFlags(
            WithFunction("create function dbo.f() returns int as begin declare @s int = 0; select @s = @s + id from dbo.t; return @s end"),
            "dbo.f"));

    // ----- Statement forms, each probed 2026-12-31 against SQL Server 2025 -----

    [TestMethod]
    [DataRow("return case when @x <= 0 then 0 else dbo.f(@x - 1) end")]
    [DataRow("declare @r int = 1; if @x > 1 set @r = @x * dbo.f(@x - 1); return @r")]
    [DataRow("select top 1 @a = id from t order by id return @a")]
    [DataRow("select top (1) @a = id from t order by id return @a")]
    [DataRow("select top 1 with ties @a = id from t order by id return @a")]
    [DataRow("select @a = id from t order by id offset 3 rows fetch next 1 rows only return @a")]
    [DataRow("select @a = row_number() over (order by id) from t return @a")]
    [DataRow("set @a = (select top 5 max(id) from t order by 1) return @a")]
    [DataRow("return (select max(id) from (select top 5 id from t order by id) x)")]
    [DataRow("set @a += 2 return @a")]
    [DataRow("select @a = 1, @a = @a + 1 return @a")]
    [DataRow("select @a = sum(id) from t where id <> @a return @a")]
    [DataRow("select @x = @a + id from t return @x")]
    [DataRow("set @a = (select max(id) from t) + 1 set @a = @a + 1 return @a")]
    [DataRow("if @a = (select max(id) from t) set @a = @a + 1 return @a")]
    [DataRow("select @a = count(*) from t group by id with rollup return @a")]
    [DataRow("select @a = max(id) from t with (nolock) option (maxdop 1) return @a")]
    [DataRow("declare @c cursor return 1")]
    [DataRow("declare @p int, @q phone return 1")]
    [DataRow("declare @q as dbo.phone return 1")]
    [DataRow("return (select count(*) from simulated.dbo.vplain)")]
    [DataRow("return @@identity + @@trancount + error_number() + ident_current('t')")]
    [DataRow("return (select count(*) from sys.columns)")]
    [DataRow("return (select count(*) from sys.dm_exec_sessions)")]
    [DataRow("return (select count(*) from vplain)")]
    [DataRow("return (select count(*) from vcte)")]
    [DataRow("return (select max(vclock) from (select id vclock from t) x)")]
    [DataRow("return (select count(*) from t vclock)")]
    [DataRow("return (select count(*) from dbo.mclock())")]
    [DataRow("return datepart(year, dbo.sclock())")]
    [DataRow("return (select datepart(year, y) from vscalar)")]
    public void Inlines(string body) => AreEqual("1|1", InlineFlags(WithSources(body), "dbo.f"));

    [TestMethod]
    [DataRow("goto done done: return 1")]
    [DataRow("exec @a = dbo.f 1 return @a")]
    [DataRow("declare c cursor for select 1 open c fetch c into @a close c deallocate c return @a")]
    [DataRow("with c as (select 1 x) select @a = x from c return @a")]
    [DataRow("with c (x) as (select 1) select @a = x from c return @a")]
    [DataRow("select @a = id from t order by id return @a")]
    [DataRow("select top 2 @a = id from t order by id return @a")]
    [DataRow("select top (@x) @a = id from t order by id return @a")]
    [DataRow("select top 1 percent @a = id from t order by id return @a")]
    [DataRow("select @a = id from t order by id offset 1 rows return @a")]
    [DataRow("select @a = id from t order by id offset 0 rows fetch next 2 rows only return @a")]
    [DataRow("select @a += id from t return @a")]
    [DataRow("select @a = @a + 1 from (select 1 x) y return @a")]
    [DataRow("select @a = @a + 1 where 1 = 1 return @a")]
    [DataRow("select @a = @a + 1, @x = (select max(id) from t) return @a")]
    [DataRow("set @a = @a + (select 1) return @a")]
    [DataRow("set @a = (select max(id) from t where id > @a) return @a")]
    [DataRow("set @a += (select max(id) from t) return @a")]
    [DataRow("return @@error")]
    [DataRow("return @@nestlevel")]
    [DataRow("return rowcount_big()")]
    [DataRow("return scope_identity()")]
    [DataRow("return len(string_agg('a', ','))")]
    [DataRow("return datepart(year, current_date)")]
    [DataRow("declare @p int, @q phone = '1' return 1")]
    [DataRow("declare @q dbo.phone return len(@q)")]
    [DataRow("declare @q dbo.phone set @q = '1' return 1")]
    [DataRow("return (select count(*) from simulated.dbo.vclock)")]
    [DataRow("return (select count(*) from simulated..vclock)")]
    [DataRow("return (select count(*) from sys.tables)")]
    [DataRow("return (select count(*) from information_schema.columns)")]
    [DataRow("return (select count(*) from vclock)")]
    [DataRow("return (select count(*) from t, dbo.vclock)")]
    [DataRow("return (select count(*) from t where exists (select 1 from vrandom))")]
    [DataRow("return (select count(*) from vnested)")]
    [DataRow("return (select count(*) from dbo.iclock())")]
    [DataRow("return (select count(*) from t cross apply dbo.iclock() c)")]
    [DataRow("return (select count(*) from dbo.synclock)")]
    [DataRow("return (select count(*) from vcatalog)")]
    public void DoesNotInline(string body) => AreEqual("0|0", InlineFlags(WithSources(body), "dbo.f"));

    private static Simulation WithSources(string body)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int)",
            "create type phone from varchar(20)",
            "create view vplain as select top 5 id, @@spid s from t order by id",
            "create view vcte as with c as (select id from t) select id from c",
            "create view vclock as select getdate() y",
            "create view vrandom as select id, newid() n from t",
            "create view vnested as select 1 x from vclock",
            "create view vcatalog as select name from sys.objects",
            "create function iclock () returns table as return select y from vclock",
            "create function mclock () returns @r table (y datetime) as begin insert @r values (getdate()) return end",
            "create function sclock () returns datetime as begin return getdate() end",
            "create view vscalar as select dbo.sclock() y",
            "create synonym synclock for vclock",
            $"create function f (@x int) returns int as begin {(body.Contains("@a", StringComparison.Ordinal) ? "declare @a int; " : "")}{body} end");
        return simulation;
    }

    /// <summary>The answer is settled as the function is created, whatever becomes of what it reads.</summary>
    [TestMethod]
    public void AViewAlteredAfterwardsLeavesTheAnswer()
    {
        var simulation = WithSources("return (select count(*) from vplain)");
        _ = simulation.ExecuteNonQuery("alter view vplain as select getdate() y");
        AreEqual("1|1", InlineFlags(simulation, "dbo.f"));
        _ = simulation.ExecuteNonQuery("alter function f (@x int) returns int as begin return (select count(*) from vplain) end");
        AreEqual("0|0", InlineFlags(simulation, "dbo.f"));
    }

    [TestMethod]
    [DataRow("@p phone")]
    [DataRow("@p int, @q dbo.phone = '1'")]
    public void AnAliasTypedParameter_IsNotInlineable(string parameters) => AreEqual("0|0", InlineFlags(
        WithFunction($"create type phone from varchar(20); exec('create function dbo.f ({parameters.Replace("'", "''", StringComparison.Ordinal)}) returns int as begin return 1 end')"), "dbo.f"));

    // ----- Not compatibility-level gated -----

    [TestMethod]
    public void LoweringCompatibilityLevel_DoesNotChangeTheAnswer()
    {
        var simulation = WithFunction("create function dbo.f() returns int as begin return 1 end");
        _ = simulation.ExecuteNonQuery("alter database simulated set compatibility_level = 140");
        AreEqual("1|1", InlineFlags(simulation, "dbo.f"));
    }

    /// <summary>
    /// Inlineability isn't transitive: calling a function that can't be
    /// inlined leaves the caller inlineable (probe-confirmed).
    /// </summary>
    [TestMethod]
    public void CallingANonInlineableFunction_StaysInlineable()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create function dbo.inner_fn() returns datetime as begin return getdate() end",
            "create function dbo.outer_fn() returns int as begin return datepart(year, dbo.inner_fn()) end");
        AreEqual("0|0", InlineFlags(simulation, "dbo.inner_fn"));
        AreEqual("1|1", InlineFlags(simulation, "dbo.outer_fn"));
    }
}
