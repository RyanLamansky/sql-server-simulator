using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Statements real refuses however plausible they look. Every expectation was
/// read off SQL Server 2025 on 2027-01-01.
/// </summary>
[TestClass]
public sealed class StrictnessAgainstRealTests
{
    /// <summary>Only the server's own objects live in sys and INFORMATION_SCHEMA.</summary>
    [TestMethod]
    [DataRow("create table sys.q (a int)", 2760)]
    [DataRow("select 1 a into sys.q", 2760)]
    [DataRow("create sequence sys.q", 2760)]
    [DataRow("create synonym sys.q for t", 2760)]
    [DataRow("create type sys.q from int", 2760)]
    [DataRow("create type information_schema.q as table (a int)", 2760)]
    [DataRow("create queue sys.q", 2760)]
    [DataRow("create xml schema collection sys.q as '<xsd:schema xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"/>'", 15247)]
    public void TheSystemSchemasTakeNoObject(string statement, int number)
        => _ = new Simulation().AssertSqlError(statement, number);

    /// <summary>A module, a synonym and a sequence are made and dropped in the current database alone, its own name included.</summary>
    [TestMethod]
    [DataRow("drop view simulated.dbo.v", "DROP VIEW")]
    [DataRow("drop view if exists simulated..v", "DROP VIEW")]
    [DataRow("drop proc simulated.dbo.p", "DROP PROCEDURE")]
    [DataRow("if 1 = 0 drop function simulated.dbo.f", "DROP FUNCTION")]
    [DataRow("drop trigger simulated.dbo.tr", "DROP TRIGGER")]
    [DataRow("drop synonym simulated.dbo.s", "DROP SYNONYM")]
    [DataRow("drop sequence simulated.dbo.s", "DROP SEQUENCE")]
    [DataRow("create sequence simulated.dbo.s", "CREATE SEQUENCE")]
    [DataRow("alter sequence simulated.dbo.s restart", "CREATE SEQUENCE")]
    [DataRow("create synonym simulated.dbo.s for t", "CREATE SYNONYM")]
    [DataRow("create rule simulated.dbo.r as @a > 1", "CREATE RULE")]
    [DataRow("create default simulated.dbo.d as 1", "CREATE DEFAULT")]
    public void ADatabasePrefixIsRefused(string statement, string named)
        => new Simulation().AssertSqlError(statement, 166, $"'{named}' does not allow specifying the database name as a prefix to the object name.");

    [TestMethod]
    [DataRow("drop type simulated.dbo.ty", "The type name 'simulated.dbo.ty' contains more than the maximum number of prefixes. The maximum is 1.")]
    [DataRow("drop xml schema collection simulated.dbo.sc", "The xml schema collection name 'simulated.dbo.sc' contains more than the maximum number of prefixes. The maximum is 1.")]
    [DataRow("drop queue a.b.c.q", "The queue name 'a.b.c.q' contains more than the maximum number of prefixes. The maximum is 2.")]
    [DataRow("drop view a.b.c.v", "The object name 'a.b.c.v' contains more than the maximum number of prefixes. The maximum is 2.")]
    public void OnePrefixTooManyIsRefused(string statement, string message)
        => new Simulation().AssertSqlError(statement, 117, message);

    private const string Views = """
        create table t (a int primary key, b int, comp as a + 1); create table r (a int, rv rowversion, b int); create table i (id int identity, a int);
        exec ('create view v as select a, comp, b from t'); exec ('create view d as select a, b + 1 z from t'); exec ('create view vr as select a, rv, b from r'); exec ('create view vi as select id, a from i');
        exec ('create function f () returns table as return select a, comp, b from t')
        """;

    /// <summary>
    /// A view's computed column counts among those an INSERT without a column
    /// list fills, and then refuses it, where a table's and a CTE's doesn't.
    /// </summary>
    [TestMethod]
    [DataRow("insert v values (1, 2)", 213)]
    [DataRow("insert v values (1, default, 2)", 271)]
    [DataRow("insert v select 1, 2", 213)]
    [DataRow("insert v select 1, 2, 3", 271)]
    [DataRow("insert v exec ('select 1, 2')", 271)]
    [DataRow("insert f() values (1, 2)", 213)]
    [DataRow("insert vr values (1, 2)", 213)]
    [DataRow("merge v using (select 7 k) s on v.a = s.k when not matched then insert values (k, 1);", 213)]
    [DataRow("merge v using (select 7 k) s on v.a = s.k when not matched then insert values (k, 1, 1);", 271)]
    [DataRow("merge d using (select 7 k) s on d.a = s.k when not matched then insert values (k);", 213)]
    [DataRow("merge d using (select 7 k) s on d.a = s.k when not matched then insert values (k, 1);", 4406)]
    [DataRow("merge vi using (select 7 k) s on vi.a = s.k when not matched then insert values (1, k);", 8101)]
    [DataRow("merge vr using (select 7 k) s on vr.a = s.k when not matched then insert values (k, 1);", 213)]
    public void AViewsComputedColumnCountsInAnInsert(string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Views);
        _ = sim.AssertSqlError(statement, number);
    }

    [TestMethod]
    [DataRow("insert t values (1, 2)")]
    [DataRow("insert v (a, b) values (1, 2)")]
    [DataRow("insert vr values (1, default, 2)")]
    [DataRow("insert vi values (1)")]
    [DataRow("with c as (select a, comp, b from t) insert c values (1, 2)")]
    [DataRow("with c as (select * from v) insert c values (1, 2)")]
    [DataRow("merge vr using (select 7 k) s on vr.a = s.k when not matched then insert values (k, default, 1);")]
    [DataRow("with c as (select a, comp, b from t) merge c using (select 7 k) s on c.a = s.k when not matched then insert values (k, 1);")]
    public void AnInsertThatNamesOrLeavesItOutGoesThrough(string statement)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Views);
        AreEqual(1, sim.ExecuteNonQuery(statement));
    }

    /// <summary>A value its column doesn't take is refused through a view of a join as in the table, before any row is read.</summary>
    [TestMethod]
    [DataRow("update j set d = 2", 206)]
    [DataRow("update j set d = b where 1 = 0", 206)]
    [DataRow("update j set v = 'x'", 257)]
    [DataRow("update j set d = 2 from j join s z on z.a = j.a", 206)]
    [DataRow("with q as (select t.d from t join s on s.a = t.a) update q set d = 2", 206)]
    public void AssignmentThroughAJoinViewIsTyped(string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (a int primary key, b int, d date); create table s (a int, v varbinary(5)); insert t values (1, 1, null); insert s (a) values (1);
            exec ('create view j as select t.a, t.b, t.d, s.v from t join s on s.a = t.a')
            """);
        _ = sim.AssertSqlError(statement, number);
        AreEqual(1, sim.ExecuteNonQuery("update j set d = '2020-01-01'"));
    }

    private const string Collection = "create xml schema collection sc as '<xsd:schema xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><xsd:element name=\"r\" type=\"xsd:int\"/></xsd:schema>'";

    /// <summary>A schema collection stays while anything is typed by it.</summary>
    [TestMethod]
    [DataRow("create table u (x xml(sc))", "dbo.u")]
    [DataRow("create procedure u @x xml(sc) as select 1", "dbo.u")]
    [DataRow("create function u () returns xml(sc) as begin return null end", "dbo.u")]
    [DataRow("create function u () returns @t table (x xml(sc)) as begin return end", "dbo.u")]
    [DataRow("create function u () returns table as return select cast('<r>1</r>' as xml(sc)) x", "dbo.u")]
    [DataRow("create view u as select convert(xml(sc), '<r>1</r>') x", "dbo.u")]
    [DataRow("create procedure u as declare @x xml(sc)", null)]
    public void ASchemaCollectionInUseStays(string user, string? named)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Collection);
        _ = sim.ExecuteNonQuery(user);
        if (named is null)
            _ = sim.ExecuteNonQuery("drop xml schema collection sc");
        else
            sim.AssertSqlError("drop xml schema collection sc", 6328, $"Specified collection 'sc' cannot be dropped because it is used by object '{named}'.");
    }

    [TestMethod]
    public void AMissingSchemaCollectionIsReportedAsThat()
        => new Simulation().AssertSqlError("drop xml schema collection nope", 15151, "Cannot drop the xml schema collection 'nope', because it does not exist or you do not have permission.");

    /// <summary>CONVERT from xml takes styles 0 to 3, 1 and 3 leaving a text of whitespace as it is, and no style for NULL.</summary>
    [TestMethod]
    [DataRow("convert(varchar(50), x)", "<a>&#x20;<b/>&#x20;</a>")]
    [DataRow("convert(varchar(50), x, 0)", "<a>&#x20;<b/>&#x20;</a>")]
    [DataRow("convert(varchar(50), x, 1)", "<a> <b/> </a>")]
    [DataRow("convert(nvarchar(50), x, 2)", "<a>&#x20;<b/>&#x20;</a>")]
    [DataRow("convert(nvarchar(50), x, 3)", "<a> <b/> </a>")]
    [DataRow("convert(varchar(50), x, null)", "<a>&#x20;<b/>&#x20;</a>")]
    [DataRow("convert(varchar(50), convert(xml, x, 99))", "<a>&#x20;<b/>&#x20;</a>")]
    [DataRow("convert(varchar(99), convert(varbinary(50), convert(xml, '<a/>'), 1), 1)", "0xFFFE3C0061002F003E00")]
    [DataRow("isnull(try_convert(varchar(50), x, 4), 'null')", "null")]
    public void XmlIsWrittenAsItsStyleSays(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select {expression} from (select convert(xml, N'<a> <b/> </a>', 1) x) q"));

    [TestMethod]
    [DataRow("select convert(varchar(50), cast('<a/>' as xml), 4)")]
    [DataRow("select convert(varbinary(50), cast('<a/>' as xml), 99)")]
    [DataRow("declare @s int = -1; select convert(nvarchar(50), cast('<a/>' as xml), @s)")]
    public void AnotherStyleIsRefused(string query) => _ = new Simulation().AssertSqlError(query, 6358);

    /// <summary>A NULL style gives NULL, its value evaluated all the same.</summary>
    [TestMethod]
    public void AConvertOfANullStyleStillFails()
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError("declare @s int, @z int = 0; select convert(varchar(10), 1 / @z, @s)", 8134);
        AreEqual(DBNull.Value, sim.ExecuteScalar("declare @s int; select convert(varchar(10), 1, @s)"));
    }

    /// <summary>A spatial method's arguments are counted as the batch compiles, over a NULL instance too.</summary>
    [TestMethod]
    [DataRow("g.STArea(1)", "The STArea function requires 0 argument(s).")]
    [DataRow("g.STDistance()", "The STDistance function requires 1 argument(s).")]
    [DataRow("g.STRelate(g)", "The STRelate function requires 2 argument(s).")]
    [DataRow("g.BufferWithTolerance(1)", "The BufferWithTolerance function requires 3 argument(s).")]
    public void ASpatialMethodsArgumentsAreCounted(string call, string message)
        => new Simulation().AssertSqlError($"select {call} from (select cast(null as geometry) g) q", 174, message);

    /// <summary>A failed SET LANGUAGE ends nothing under XACT_ABORT, and passes unseen in a TRY around a dynamic batch.</summary>
    [TestMethod]
    public void AFailedSetLanguageEndsNothing()
    {
        var sim = new Simulation();
        using var connection = sim.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "set xact_abort on; begin tran; set language nosuch; create table kept (a int); commit";
        AreEqual(2740, ThrowsExactly<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.CommandText = "declare @seen int = 0; begin try exec ('set language nosuch') end try begin catch set @seen = 1 end catch; select concat(@seen, ' ', object_name(object_id('kept')))";
        AreEqual("0 kept", command.ExecuteScalar());
    }

    /// <summary>A variable FETCH names is declared before the batch runs.</summary>
    [TestMethod]
    [DataRow("fetch c into @zz")]
    [DataRow("declare @a int; fetch next from c into @a, @b")]
    [DataRow("if 1 = 0 fetch c into @zz")]
    [DataRow("exec ('create procedure p as fetch c into @zz')")]
    public void FetchesIntoADeclaredVariable(string statement)
        => _ = new Simulation().AssertSqlError(statement, 137);

    /// <summary>A cursor's query reports its errors where a SELECT would, and a name taken where the query begins.</summary>
    [TestMethod]
    [DataRow("declare c cursor for\nselect zz\nfrom t", 207, 2)]
    [DataRow("declare c cursor for\nselect a from t where\nzz = 1", 207, 3)]
    [DataRow("declare c cursor for\n  select a\nfrom nosuch", 208, 2)]
    [DataRow("declare c cursor for select a from t\ndeclare c\ncursor for\nselect a from t", 16915, 4)]
    public void ACursorsErrorsAreAtTheirLine(string statement, int number, int line)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        AreEqual(line, sim.AssertSqlError(statement, number).LineNumber);
    }

    /// <summary>An ALTER TABLE or CREATE INDEX refused for what it says of a column is a compile error: no TRY of its own scope catches it, and the caller goes on.</summary>
    [TestMethod]
    [DataRow("alter table t alter column b nosuch", 2715)]
    [DataRow("alter table v add z int", 4909)]
    [DataRow("alter table t add period for system_time (a, b)", 13501)]
    [DataRow("create index i on t (b) where b = 'x'", 10612)]
    public void AStructuresCompileErrorEndsItsBatchAlone(string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int, b int); exec ('create view v as select a from t')");
        _ = sim.AssertSqlError($"begin try {statement} end try begin catch end catch", number);
        AreEqual($"{number} 1", sim.ExecuteScalar($"begin tran; begin try exec ('{statement.Replace("'", "''", StringComparison.Ordinal)}') end try begin catch select concat(error_number(), ' ', xact_state()) end catch"));
        using var connection = sim.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"exec ('{statement.Replace("'", "''", StringComparison.Ordinal)}'); create table went_on (a int)";
        AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.tables where name = 'went_on'"));
    }

    /// <summary>A sequence's options are judged as the statement runs, where a TRY catches them.</summary>
    [TestMethod]
    [DataRow("create sequence s increment by 0", 11700)]
    [DataRow("create sequence s as varchar(5)", 11702)]
    [DataRow("create sequence s start with 1 minvalue 5", 11703)]
    [DataRow("create sequence s cache 0", 11706)]
    [DataRow("create sequence s as tinyint start with 300", 11708)]
    public void ASequencesOptionsAreCaught(string statement, int number)
    {
        var sim = new Simulation();
        AreEqual(number, sim.ExecuteScalar($"begin try {statement} end try begin catch select error_number() end catch"));
        AreEqual(1, sim.ExecuteScalar($"if 1 = 0 {statement}; select 1"));
        _ = sim.ExecuteNonQuery($"create procedure p as {statement}");
    }

    /// <summary>A module may be made over a table whose clustered index is disabled, and fails as it runs.</summary>
    [TestMethod]
    [DataRow("create procedure m as select * from t", "exec m")]
    [DataRow("create view m as select * from t", "select * from m")]
    [DataRow("create function m () returns table as return select * from t", "select * from m()")]
    [DataRow("create procedure m as insert t values (1)", "exec m")]
    public void AModuleOverADisabledIndexIsMade(string create, string use)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int not null constraint pk primary key); alter index pk on t disable");
        _ = sim.ExecuteNonQuery(create);
        _ = sim.AssertSqlError(use, 8655);
    }

    /// <summary>OPENJSON's base64 passes over what its alphabet lacks.</summary>
    [TestMethod]
    [DataRow("!!", "0x")]
    [DataRow("YWJj!!", "0x616263")]
    [DataRow("-_-_", "0x")]
    public void Base64PassesOverOtherCharacters(string text, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select convert(varchar(40), a, 1) from openjson('{{\"a\":\"{text}\"}}') with (a varbinary(10))"));

    /// <summary>A bounded column with room for no further group of digits refuses what the text trails (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("YWJj!", 4, 13612)]
    [DataRow("YWJjYWJj!", 8, 13612)]
    [DataRow("YWJjYWJj!!!!", 8, 13613)]
    public void Base64TrailingCharactersNeedRoom(string text, int length, int number)
        => _ = new Simulation().AssertSqlError($"select a from openjson('{{\"a\":\"{text}\"}}') with (a varbinary({length}))", number);

    /// <summary>
    /// A table named in a database that isn't there is refused as its batch
    /// compiles, and in a module as that is called, ending that batch alone
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table nodb.dbo.t add b int")]
    [DataRow("truncate table nodb..t")]
    [DataRow("create table nodb..t (a int)")]
    [DataRow("select 1 a into nodb.dbo.t")]
    [DataRow("if 1 = 0 truncate table nodb.dbo.t")]
    [DataRow("exec ('create procedure p as truncate table nodb.dbo.t'); exec p")]
    public void TableInAMissingDatabase(string statement)
        => new Simulation().AssertSqlError(statement, 2702, "Database 'nodb' does not exist.");

    [TestMethod]
    public void TableInAMissingDatabase_LeavesTheTransactionOpen()
        => AreEqual("2702 1 1", new Simulation().ExecuteScalar("create table n (x int); begin tran; insert n values (1); begin try exec ('truncate table nodb.dbo.t') end try begin catch select concat(error_number(), ' ', xact_state(), ' ', count(*)) from n end catch"));

    /// <summary>Recovery reads on past an undeclared variable FETCH names.</summary>
    [TestMethod]
    public void FetchIntoAnUndeclaredVariableInATry()
        => AreEqual(1, Assert.ThrowsExactly<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery("begin try fetch cu into @q end try begin catch select 1 end catch")).Errors.Count);
}
