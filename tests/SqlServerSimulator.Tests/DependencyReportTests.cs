using System.Data;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What the dependency surfaces report of a module's body:
/// <c>sys.sql_expression_dependencies</c>, <c>sys.dm_sql_referenced_entities</c>
/// and the legacy <c>sys.sql_dependencies</c>. Every row was generated from SQL
/// Server 2025's answers (2026-12-27).
/// </summary>
[TestClass]
public sealed class DependencyReportTests
{
    private static Simulation Fixture()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table dbo.Orders (Id int not null, Name nvarchar(50), Doc xml, Gone int); create table dbo.Items (Id int)",
            "create function dbo.F (@i int) returns int as begin return @i end",
            "create function dbo.Tvf (@i int) returns table as return select @i i",
            "create procedure dbo.Callee as select 1 x",
            "create view dbo.V as select Id, Name from dbo.Orders",
            "create type dbo.Type from int; create type dbo.TT as table (a int); create sequence dbo.Seq; create synonym dbo.Syn for dbo.Orders; create synonym dbo.Lost for dbo.NoSuch; create partition function PF (int) as range left for values (1)",
            "create xml schema collection dbo.X as '<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"a\" type=\"xs:string\"/></xs:schema>'");
        return simulation;
    }

    private const string Stored = """
        select isnull(string_agg(concat(nullif(referenced_class, 1), case when referenced_class = 1 then '' else ':' end, referenced_database_name + '.', referenced_schema_name + '.', referenced_entity_name,
            case when referenced_id is null then '?' else '' end, case is_caller_dependent when 1 then ' caller' else '' end, case is_ambiguous when 1 then ' ambiguous' else '' end), ', ')
            within group (order by referenced_class, referenced_entity_name, referenced_schema_name), '')
        from sys.sql_expression_dependencies where referencing_id = object_id('dbo.P')
        """;

    private const string Reported = """
        begin try
            select isnull(string_agg(concat(referenced_schema_name + '.', referenced_entity_name, '.' + referenced_minor_name, ':', case is_selected when 1 then 's' else '' end, case is_updated when 1 then 'u' else '' end,
                case is_select_all when 1 then 'a' else '' end, case is_insert_all when 1 then 'i' else '' end, case is_all_columns_found when 1 then 'f' else '' end, case is_ambiguous when 1 then '~' else '' end,
                case is_incomplete when 1 then '!' else '' end), ', ') within group (order by referenced_class, referenced_entity_name, referenced_schema_name, referenced_minor_name), '')
            from sys.dm_sql_referenced_entities('dbo.P', 'OBJECT')
        end try begin catch select error_message() end catch
        """;

    private const string Legacy = """
        select isnull(string_agg(concat(object_name(referenced_major_id), '.' + col_name(referenced_major_id, referenced_minor_id), ':', case is_selected when 1 then 's' else '' end, case is_updated when 1 then 'u' else '' end,
            case is_select_all when 1 then 'a' else '' end), ', ') within group (order by object_name(referenced_major_id), referenced_minor_id), '')
        from sys.sql_dependencies where object_id = object_id('dbo.P')
        """;

    /// <summary>
    /// A name with <c>?</c> has no id. The report's letters are the flags
    /// selected, updated, select-all, insert-all and all-columns-found, with
    /// <c>~</c> for an ambiguous row and <c>!</c> for an incomplete one.
    /// </summary>
    [TestMethod]
    [DataRow("select Id from dbo.NoSuch", "dbo.NoSuch?", "dbo.NoSuch:!", "")]
    [DataRow("select Id from nowhere.Orders", "nowhere.Orders?", "nowhere.Orders:!", "")]
    [DataRow("select Id from inserted", "inserted?", "inserted:!", "")]
    [DataRow("exec NoSuch", "NoSuch? caller", "NoSuch:", "")]
    [DataRow("exec master..NoSuch", "master..NoSuch? caller", ".NoSuch:", "")]
    [DataRow("exec sp_help; exec sys.sp_who; exec sp_NoSuch", "sp_NoSuch? caller", "sp_NoSuch:", "")]
    [DataRow("select dbo.NoSuch(1)", "dbo.NoSuch?", "dbo.NoSuch:!", "")]
    [DataRow("select dbo.NoSuch(Id) from dbo.Orders", "dbo.NoSuch? ambiguous, dbo.Orders", "dbo.NoSuch:~!, dbo.Orders:!", "")]
    [DataRow("select dbo.F(Id) from dbo.Items", "dbo.F ambiguous, dbo.Items", "dbo.F:, dbo.Items:sf, dbo.Items.Id:sf", "F:, Items.Id:s")]
    [DataRow("select dbo.F(1); select dbo.F(Id) from dbo.Items", "dbo.F, dbo.Items", "dbo.F:, dbo.Items:sf, dbo.Items.Id:sf", "F:, Items.Id:s")]
    [DataRow("select nowhere.F(1)", "nowhere.F?", "nowhere.F:!", "")]
    [DataRow("exec dbo.Lost; select Id from dbo.Syn", "dbo.Lost, dbo.Syn", "dbo.Lost:, dbo.Syn:sf", "Lost:, Syn:s")]
    [DataRow("select * from dbo.Lost", "dbo.Lost", "dbo.Lost:!", "")]
    [DataRow("select Id from dbo.Items; select Id from dbo.NoSuch", "dbo.Items, dbo.NoSuch?", "dbo.Items:sf!, dbo.Items.Id:sf!, dbo.NoSuch:!", "Items.Id:s")]
    [DataRow("select Id from dbo.Items; exec dbo.NoSuch", "dbo.Items, dbo.NoSuch?", "dbo.Items:sf, dbo.Items.Id:sf, dbo.NoSuch:", "Items.Id:s")]
    [DataRow("update o set Name = n.Name from dbo.Orders o join dbo.NoSuch n on n.Id = o.Id", "dbo.NoSuch?, o?, dbo.Orders", "dbo.NoSuch:!, o:!, dbo.Orders:!", "")]
    [DataRow("create table #t (Id int); insert #t select Id from dbo.Orders; update o set Name = '' from dbo.Orders o join #t t on t.Id = o.Id", "o?, dbo.Orders", "o:, dbo.Orders:", "")]
    [DataRow("select Id into #t from dbo.Orders; select Name from dbo.Orders o where Id in (select Id from #t)", "dbo.Orders", "dbo.Orders:s, dbo.Orders.Id:sf", "Orders.Id:s")]
    [DataRow("declare @t table (Id int); insert @t select Id from dbo.Orders; delete x from @t x", "dbo.Orders", "dbo.Orders:sf, dbo.Orders.Id:sf", "Orders.Id:s")]
    [DataRow("with c as (select Id, Name from dbo.Orders) update c set Name = N''", "dbo.Orders", "dbo.Orders:suf, dbo.Orders.Id:sf, dbo.Orders.Name:sf", "Orders:su, Orders.Id:s, Orders.Name:s")]
    [DataRow("with x as (select Id from dbo.Items), y as (select * from x) delete y where Id = 1", "dbo.Items", "dbo.Items:suf, dbo.Items.Id:sf", "Items:su, Items.Id:s")]
    [DataRow("with x as (select Id, Name from dbo.Orders) insert x (Id, Name) values (1, 'x')", "dbo.Orders", "dbo.Orders:suf, dbo.Orders.Id:suf, dbo.Orders.Name:suf", "Orders.Id:su, Orders.Name:su")]
    [DataRow("update y set Id = 1 from (select Id from dbo.Items) y", "dbo.Items", "dbo.Items:uf, dbo.Items.Id:sf", "Items:u, Items.Id:s")]
    [DataRow("update dbo.Orders set Name = o2.Name from dbo.Orders o2", "dbo.Orders", "dbo.Orders:uf, dbo.Orders.Name:suf", "Orders.Name:su")]
    [DataRow("delete Items output deleted.Id into dbo.Orders (Id)", "Items, dbo.Orders", "Items:uf, Items.Id:sf, dbo.Orders:uf, dbo.Orders.Id:uf", "Items:u, Items.Id:s, Orders.Id:u")]
    [DataRow("truncate table dbo.Items", "dbo.Items", "dbo.Items:", "")]
    [DataRow("truncate table dbo.NoSuch", "dbo.NoSuch?", "dbo.NoSuch:", "")]
    [DataRow("declare @a dbo.Type, @b TT, @c xml(dbo.X), @d sysname; select next value for dbo.Seq, $partition.PF(1)", "dbo.Seq, 6:TT, 6:dbo.Type, 10:dbo.X, 21:PF", "dbo.Seq:, TT:, dbo.Type:, dbo.X:, PF:", "Seq:")]
    [DataRow("declare @t table (a dbo.Type, x xml(dbo.X)); select a from @t", "6:dbo.Type, 10:dbo.X", "dbo.Type:, dbo.X:", "")]
    [DataRow("create table #q (a dbo.Type); select a from #q", "", "", "")]
    [DataRow("select t.c.value('@a', 'int') from dbo.Orders o cross apply o.Doc.nodes('/a') t(c) where o.Doc.exist('/a') = 1", "o.Doc.exist? ambiguous, dbo.Orders, t.c.value? ambiguous", "Doc.exist:~, dbo.Orders:sf, dbo.Orders.Doc:sf, c.value:~", "Orders.Doc:s")]
    [DataRow("declare @x xml; select @x.value('(/a)[1]', 'int'), t.c.query('.') from @x.nodes('/a') t(c)", "t.c.query? ambiguous", "c.query:~", "")]
    [DataRow("update dbo.Orders set Doc.modify('delete /a')", "dbo.Orders", "dbo.Orders:uf, dbo.Orders.Doc:suf", "Orders.Doc:su")]
    [DataRow("select o.Id, t.i from dbo.Orders o cross apply dbo.Tvf(o.Id) t", "dbo.Orders, dbo.Tvf", "dbo.Orders:sf, dbo.Orders.Id:sf, dbo.Tvf:sf, dbo.Tvf.i:sf", "Orders.Id:s, Tvf.i:s")]
    [DataRow("declare c cursor for select Id from dbo.Items; open c; fetch next from c; close c; deallocate c", "dbo.Items", "dbo.Items:sf, dbo.Items.Id:sf", "Items.Id:s")]
    [DataRow("alter table dbo.Items add z int; create index ix on dbo.Items (Id); update statistics dbo.Items; grant select on dbo.Items to public", "", "", "")]
    [DataRow("select name from sysobjects; select name from dbo.sysusers; select name from master..sysdatabases; select name from sys.objects", "", "", "")]
    [DataRow("select Id from dbo.Orders with (nolock) where Id = 1; select value from string_split('a', ',')", "dbo.Orders", "dbo.Orders:sf, dbo.Orders.Id:sf", "Orders.Id:s")]
    [DataRow("insert dbo.Items exec dbo.Callee", "dbo.Callee, dbo.Items", "dbo.Callee:, dbo.Items:uif", "Items:u")]
    [DataRow("exec dbo.Orders; exec dbo.V", "dbo.Orders, dbo.V", "dbo.Orders:, dbo.V:", "")]
    [DataRow("insert Items (Id) select o.Id from Orders o (nolock) join Items i (readpast) on i.Id = o.Id", "Items, Orders", "Items:suf, Items.Id:suf, Orders:sf, Orders.Id:sf", "Items.Id:su, Orders.Id:s")]
    [DataRow("insert into Items(Id) select t.i from Tvf(1) t", "Items, Tvf", "Items:uf, Items.Id:uf, Tvf:sf, Tvf.i:sf", "Items.Id:u, Tvf.i:s")]
    [DataRow("update Orders set Name = N'' where Id in (select Id from Orders)", "Orders", "Orders:suf, Orders.Id:sf, Orders.Name:uf", "Orders.Id:s, Orders.Name:u")]
    [DataRow("delete dbo.Orders where exists (select 1 from dbo.Orders o where o.Id = Orders.Gone)", "dbo.Orders", "dbo.Orders:suf, dbo.Orders.Gone:sf, dbo.Orders.Id:sf", "Orders:su, Orders.Id:s, Orders.Gone:s")]
    [DataRow("update Items set Id = Id where Id in (select Gone from Orders where Gone > 1)", "Items, Orders", "Items:uf, Items.Id:suf, Orders:sf, Orders.Gone:sf", "Items.Id:su, Orders.Gone:s")]
    [DataRow("with c as (select * from dbo.Items), d as (select * from c) select * from d", "dbo.Items", "dbo.Items:af, dbo.Items.Id:af", "Items.Id:a")]
    [DataRow("with c as (select * from dbo.Items) delete c", "dbo.Items", "dbo.Items:uaf, dbo.Items.Id:af", "Items:ua, Items.Id:a")]
    [DataRow("select q.* from (select x.*, i.Id n from dbo.V x join dbo.Items i on i.Id = x.Id) q", "dbo.Items, dbo.V", "dbo.Items:sf, dbo.Items.Id:sf, dbo.V:af, dbo.V.Id:af, dbo.V.Name:af", "Items.Id:s, V.Id:a, V.Name:a")]
    [DataRow("if exists (select * from dbo.Items) print 'x'; if exists (select o.*, 1 b from dbo.V o) print 'x'", "dbo.Items, dbo.V", "dbo.Items:sf, dbo.V:af, dbo.V.Id:af, dbo.V.Name:af", "Items:s, V.Id:a, V.Name:a")]
    [DataRow("select x.*, (select max(Id) from dbo.V) m from dbo.V x", "dbo.V", "dbo.V:saf, dbo.V.Id:saf, dbo.V.Name:af", "V.Id:sa, V.Name:a")]
    [DataRow("select top (5) * from dbo.Items; select top 5 o.* from dbo.V o", "dbo.Items, dbo.V", "dbo.Items:af, dbo.Items.Id:af, dbo.V:af, dbo.V.Id:af, dbo.V.Name:af", "Items.Id:a, V.Id:a, V.Name:a")]
    [DataRow("select dbo.F(Id) as Name, (select max(Name) from dbo.V) as Gone, 1 Id from dbo.Orders", "dbo.F ambiguous, dbo.Orders, dbo.V", "dbo.F:, dbo.Orders:sf, dbo.Orders.Id:sf, dbo.V:sf, dbo.V.Name:sf", "F:, Orders.Id:s, V.Name:s")]
    [DataRow("select q.Id from dbo.Orders o outer apply (select 1 Id where o.Gone = 1) q", "dbo.Orders", "dbo.Orders:sf, dbo.Orders.Gone:sf", "Orders.Gone:s")]
    [DataRow("select o.Name, i.Id from (dbo.Orders o join dbo.Items i on i.Id = o.Id)", "dbo.Items, dbo.Orders", "dbo.Items:sf, dbo.Items.Id:sf, dbo.Orders:sf, dbo.Orders.Id:sf, dbo.Orders.Name:sf", "Items.Id:s, Orders.Id:s, Orders.Name:s")]
    [DataRow("select Name from dbo.V where Id in (select Id from dbo.Items union select Gone from dbo.Orders)", "dbo.Items, dbo.Orders, dbo.V", "dbo.Items:sf, dbo.Items.Id:sf, dbo.Orders:sf, dbo.Orders.Gone:sf, dbo.V:sf, dbo.V.Id:sf, dbo.V.Name:sf", "Items.Id:s, Orders.Gone:s, V.Id:s, V.Name:s")]
    [DataRow("declare c cursor for select Name from dbo.Orders for update of Name; select Id from dbo.Items option (loop join, maxdop 1)", "dbo.Items, dbo.Orders", "dbo.Items:sf, dbo.Items.Id:sf, dbo.Orders:sf, dbo.Orders.Name:sf", "Items.Id:s, Orders.Name:s")]
    [DataRow("select Id from Items; delete Items", "Items", "Items:suf, Items.Id:sf", "Items:su, Items.Id:s")]
    [DataRow("select count(*) from Orders; update Orders set Name = N''", "Orders", "Orders:suf, Orders.Name:uf", "Orders:su, Orders.Name:u")]
    [DataRow("select * from Items; delete Items", "Items", "Items:uaf, Items.Id:af", "Items:ua, Items.Id:a")]
    [DataRow("select count(*) from Items; select * from Items", "Items", "Items:saf, Items.Id:af", "Items:sa, Items.Id:a")]
    [DataRow("insert Items values (1); select Id from Items", "Items", "Items:suif, Items.Id:sf", "Items:su, Items.Id:s")]
    [DataRow("delete Orders where Id = 1", "Orders", "Orders:uf, Orders.Id:sf", "Orders:u, Orders.Id:s")]
    [DataRow("delete o from Orders o join Orders p on p.Id = o.Id", "Orders", "Orders:suf, Orders.Id:sf", "Orders:su, Orders.Id:s")]
    [DataRow("delete Orders where Id in (select p.Gone from Orders p)", "Orders", "Orders:suf, Orders.Gone:sf, Orders.Id:sf", "Orders:su, Orders.Id:s, Orders.Gone:s")]
    [DataRow("delete Orders where exists (select 1 from Orders)", "Orders", "Orders:suf", "Orders:su")]
    [DataRow("with c as (select * from Orders) update c set Name = N'' where Id = 1", "Orders", "Orders:uaf, Orders.Doc:af, Orders.Gone:af, Orders.Id:af, Orders.Name:af", "Orders:ua, Orders.Id:a, Orders.Name:a, Orders.Doc:a, Orders.Gone:a")]
    [DataRow("with c as (select Id from Orders) delete c", "Orders", "Orders:suf, Orders.Id:sf", "Orders:su, Orders.Id:s")]
    [DataRow("select * from Items where exists (select * from Items)", "Items", "Items:saf, Items.Id:af", "Items:sa, Items.Id:a")]
    [DataRow("update Items set Id = 1 where exists (select 1 from Items)", "Items", "Items:suf, Items.Id:uf", "Items:su, Items.Id:u")]
    [DataRow("select Id from Orders; insert Orders values (1, N'', null, 2)", "Orders", "Orders:suif, Orders.Id:sf", "Orders:su, Orders.Id:s")]
    [DataRow("delete Items from Items i join Orders o on o.Id = i.Id", "Items, Orders", "Items:uf, Items.Id:sf, Orders:sf, Orders.Id:sf", "Items:u, Items.Id:s, Orders.Id:s")]
    [DataRow("select x.Id from ((select Name from Orders) o (n) join Orders x on x.Gone = 1)", "Orders", "Orders:sf, Orders.Gone:sf, Orders.Id:sf, Orders.Name:sf", "Orders.Id:s, Orders.Name:s, Orders.Gone:s")]
    [DataRow("select q.Id from ((select Id from Items) union select Id from V) q", "Items, V", "Items:sf, Items.Id:sf, V:sf, V.Id:sf", "Items.Id:s, V.Id:s")]
    [DataRow("update Orders set Name = N'' where Id in (select Id from Items) set nocount on", "Items, Orders", "Items:sf, Items.Id:sf, Orders:uf, Orders.Id:sf, Orders.Name:uf", "Items.Id:s, Orders.Id:s, Orders.Name:u")]
    public void AProceduresBody(string body, string stored, string reported, string legacy)
    {
        var simulation = Fixture();
        _ = simulation.ExecuteNonQuery($"create procedure dbo.P as {body}");
        AreEqual(stored, simulation.ExecuteScalar(Stored));
        AreEqual(reported, simulation.ExecuteScalar(Reported));
        AreEqual(legacy, simulation.ExecuteScalar(Legacy));
    }

    /// <summary>
    /// A column dropped since keeps the module from binding, so that no
    /// statement of it tells how it uses what it names, while real's stored
    /// rows stand.
    /// </summary>
    [TestMethod]
    [DataRow("select Id from dbo.Items; select Gone, Id from dbo.Orders", "dbo.Items, dbo.Orders", "dbo.Items:!, dbo.Orders:!")]
    [DataRow("if 1 = 0 begin select Gone from Orders end", "Orders", "Orders:!")]
    [DataRow("exec Callee; select Gone from dbo.Orders", "Callee? caller, dbo.Orders", "Callee:!, dbo.Orders:!")]
    [DataRow("update o set Gone = 1 from dbo.Orders o", "dbo.Orders", "o:!, dbo.Orders:!")]
    [DataRow("create table #t (a int); select o.Gone from dbo.Orders o join #t on a = Id", "dbo.Orders", "dbo.Orders:")]
    public void AProcedureOverADroppedColumn(string body, string stored, string reported)
    {
        var simulation = Fixture();
        simulation.ExecuteBatches($"create procedure dbo.P as {body}", "alter table dbo.Orders drop column Gone");
        AreEqual(stored, simulation.ExecuteScalar(Stored));
        AreEqual(reported, simulation.ExecuteScalar(Reported));
    }

    /// <summary>
    /// Outside a <c>TRY</c> the module's binder errors go out ahead of the rows
    /// and Msg 2020 behind them, none ending the statement or, under
    /// <c>XACT_ABORT</c>, its transaction; within one, only the rows do.
    /// </summary>
    [TestMethod]
    [DataRow("dbo.Column", "207,207,2020")]
    [DataRow("dbo.Missing", "2020")]
    public void TheErrorsOfAnIncompleteReport(string module, string errors)
    {
        var simulation = Fixture();
        simulation.ExecuteBatches(
            "create procedure dbo.[Column] as select Gone from dbo.Orders; select Id, Gone from dbo.Orders",
            "create procedure dbo.Missing as select Id from dbo.NoSuch",
            "alter table dbo.Orders drop column Gone; create table dbo.Log (error int, rows int)");
        var read = $"select referenced_entity_name from sys.dm_sql_referenced_entities('{module}', 'OBJECT')";
        using var connection = simulation.CreateOpenConnection();
        var raised = Throws<SimulatedSqlException>(() => connection.CreateCommand($"set xact_abort on; begin tran; {read}; insert dbo.Log values (@@error, @@rowcount); commit; set xact_abort off").ExecuteNonQuery());
        AreEqual(errors, string.Join(',', raised.Errors.Select(static error => error.Number)));
        AreEqual("2020 1", connection.CreateCommand("select concat(error, ' ', rows) from dbo.Log").ExecuteScalar());

        using (var reader = connection.CreateCommand($"begin try {read}; select @@error end try begin catch select -1 end catch").ExecuteReader())
        {
            IsTrue(reader.Read());
            IsFalse(reader.Read());
            IsTrue(reader.NextResult());
            IsTrue(reader.Read());
            AreEqual(0, reader.GetValue(0));
        }

        AreEqual("2020 1", connection.CreateCommand($"declare @t table (error int); begin try insert @t exec('declare @r table (n sysname); insert @r {read.Replace("'", "''", StringComparison.Ordinal)}; select @@error') end try begin catch insert @t values (-1) end catch; select concat(max(error), ' ', count(*)) from @t").ExecuteScalar());
    }

    /// <summary>Every kind of module is bound again as it was created.</summary>
    [TestMethod]
    [DataRow("create view dbo.M as select Id, Gone from dbo.Orders", "dbo.M", "OBJECT")]
    [DataRow("create function dbo.M () returns int as begin return (select max(Gone) from dbo.Orders) end", "dbo.M", "OBJECT")]
    [DataRow("create function dbo.M (@a int) returns table as return select Gone from dbo.Orders where Id = @a", "dbo.M", "OBJECT")]
    [DataRow("create function dbo.M () returns @t table (a int) as begin insert @t select Gone from dbo.Orders; return end", "dbo.M", "OBJECT")]
    [DataRow("create trigger dbo.M on dbo.Items after insert as select i.Id, o.Gone from inserted i join dbo.Orders o on o.Id = i.Id", "[dbo].[M]", "object")]
    [DataRow("create procedure dbo.M @a int, @t dbo.TT readonly with encryption as select Gone from dbo.Orders where Id = @a or Id in (select a from @t)", "dbo.M", "OBJECT")]
    [DataRow("create trigger M on database for create_table as select Gone from dbo.Orders", "[M]", "DATABASE_DDL_TRIGGER")]
    public void EveryModule_ReportsItsErrors(string create, string name, string entityClass)
    {
        var simulation = Fixture();
        _ = simulation.ExecuteNonQuery(create);
        var read = $"select referenced_entity_name from sys.dm_sql_referenced_entities('{name}', '{entityClass}')";
        _ = simulation.ExecuteNonQuery(read);
        _ = simulation.ExecuteNonQuery("alter table dbo.Orders drop column Gone");
        using var connection = simulation.CreateOpenConnection();
        var raised = Throws<SimulatedSqlException>(() => connection.CreateCommand(read).ExecuteNonQuery());
        AreEqual("207,2020", string.Join(',', raised.Errors.Select(static error => error.Number)));
        AreEqual("M 1", $"{raised.Errors[0].Procedure} {raised.Errors[0].LineNumber}");
    }

    /// <summary>A reader that stops before the report's end isn't told that it is incomplete.</summary>
    [TestMethod]
    public void AReportReadInPart_RaisesNothing()
    {
        var simulation = Fixture();
        _ = simulation.ExecuteNonQuery("create procedure dbo.P as select o.Id from dbo.Orders o join dbo.NoSuch n on n.Id = o.Id");
        IsNotNull(simulation.ExecuteScalar("select top 1 referenced_entity_name from sys.dm_sql_referenced_entities('dbo.P', 'OBJECT')"));
    }

    /// <summary>A trigger's <c>inserted</c> and <c>deleted</c> are listed, with its table's columns and, in the report alone, the table's id.</summary>
    [TestMethod]
    public void ATriggersPseudoTables()
    {
        var simulation = Fixture();
        _ = simulation.ExecuteNonQuery("create trigger dbo.P on dbo.Orders after update as select i.Name from inserted i join deleted d on d.Id = i.Id");
        AreEqual("deleted?, inserted?", simulation.ExecuteScalar(Stored));
        AreEqual("deleted:sf, deleted.Id:sf, inserted:sf, inserted.Id:sf, inserted.Name:sf", simulation.ExecuteScalar(Reported));
        AreEqual("Orders", simulation.ExecuteScalar("select distinct object_name(referenced_id) from sys.dm_sql_referenced_entities('dbo.P', 'OBJECT')"));
    }

    /// <summary>
    /// A pseudo-table's star is written out as its columns, an INSTEAD OF
    /// trigger's has none, and <c>UPDATE(column)</c> reads the column of an
    /// object the report doesn't name.
    /// </summary>
    [TestMethod]
    [DataRow("dbo.Items after insert as select * from inserted; if update(Id) print 'x'", "inserted:sf, inserted.Id:sf, Items.Id:sf")]
    [DataRow("dbo.V instead of insert as select Id from inserted; if update(Name) or update(Id) print 'x'", "inserted:sf, V.Id:sf, V.Name:sf")]
    public void ATriggersColumns(string trigger, string reported)
    {
        var simulation = Fixture();
        _ = simulation.ExecuteNonQuery($"create trigger dbo.P on {trigger}");
        AreEqual(reported, simulation.ExecuteScalar(Reported));
    }

    /// <summary>A module is bound again under the quoted identifier setting it was created with.</summary>
    [TestMethod]
    public void AModuleOfQuotedStrings()
        => AreEqual("dbo.Items:sf, dbo.Items.Id:sf", Fixture().ExecuteBatchesScalar(
            "set quoted_identifier off", "create procedure dbo.P as select Id from dbo.Items where 'x' = \"abc\"", "set quoted_identifier on; " + Reported));

    /// <summary>The types a module's parameters and returned value are declared with are references too.</summary>
    [TestMethod]
    [DataRow("create procedure dbo.P @a dbo.Type, @t dbo.TT readonly as select 1 a", "6:dbo.TT, 6:dbo.Type")]
    [DataRow("create function dbo.P (@a int) returns dbo.Type as begin return @a end", "6:dbo.Type")]
    [DataRow("create function dbo.P () returns @r table (b dbo.Type) as begin return end", "6:dbo.Type")]
    public void TheTypesOfADeclaration(string create, string stored)
    {
        var simulation = Fixture();
        _ = simulation.ExecuteNonQuery(create);
        AreEqual(stored, simulation.ExecuteScalar(Stored));
    }

    /// <summary>A name without a schema is looked for in the module's own before <c>dbo</c>.</summary>
    [TestMethod]
    public void AModulesOwnSchema()
        => AreEqual("Own:sf, Own.Id:sf", Fixture().ExecuteBatchesScalar(
            "create schema app", "create table app.Own (Id int)", "create procedure app.P as select Id from Own", Reported.Replace("dbo.P", "app.P", StringComparison.Ordinal)));
}
