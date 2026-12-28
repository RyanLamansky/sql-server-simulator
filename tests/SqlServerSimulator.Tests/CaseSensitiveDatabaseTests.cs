using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Names in a database whose collation tells case apart: a column's compare
/// under its table's database's collation, an alias's under the current one's,
/// and a temporary table's, a table variable's and a system view's columns tell
/// no case apart (probed 2026-12-28 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class CaseSensitiveDatabaseTests
{
    /// <summary><c>cs</c>, whose <c>t</c> has two columns that differ in case alone, and the case-insensitive <c>ci</c>.</summary>
    private static Simulation Seeded(string use = "cs")
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create database cs collate Latin1_General_CS_AS; create database ci collate Latin1_General_CI_AS",
            "use ci; create table t (id int, a int); insert t values (1, 2)",
            "use ci; exec('create view v as select id, a from t')",
            "use cs; create table t (id int, a int, A int); insert t values (1, 3, 4); create table One (Id int, Nm varchar(9)); insert One values (1, 'n')",
            "use cs; exec('create view v as select id, a, A from t'); exec('create function f() returns table as return select id, A from t')",
            "use cs; exec('create function g() returns @r table (id int) as begin insert @r (ID) values (1) return end')",
            "use cs; exec('create procedure p @A int as select @A')",
            $"use {use}; create table #x (id int, b int); insert #x values (1, 2)");
        return simulation;
    }

    // Each row's columns, comma-separated, the rows semicolon-separated.
    private static string Run(string sql, string use = "cs")
    {
        using var reader = Seeded(use).ExecuteReader($"use {use}; create table #x (id int, b int); insert #x values (1, 2); {sql}");
        var rows = new List<string>();
        do
        {
            while (reader.Read())
                rows.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "null" : reader.GetValue(i).ToString())));
        }
        while (reader.NextResult());
        return string.Join(';', rows);
    }

    [TestMethod]
    [DataRow("select a, A from t", "3,4")]
    [DataRow("select * from t", "1,3,4")]
    [DataRow("select x.a, X.a from t x, t X", "3,3")]
    [DataRow("select a as q, A as Q from t order by Q, q", "3,4")]
    [DataRow("select * from (select a, A from t) d where A = 4", "3,4")]
    [DataRow("with c as (select a, A from t), C as (select A as a from t) select c.A, C.a from c, C", "4,4")]
    [DataRow("select v.x, v.X from (values (1, 2)) v(x, X)", "1,2")]
    [DataRow("select a, sum(A) as S from t group by a having sum(A) > 1 order by S", "3,4")]
    [DataRow("select a, max(A) over (partition by a) from t", "3,4")]
    [DataRow("select sum(id) over w, sum(id) over W from t window w as (order by a), W as (order by A)", "1,1")]
    [DataRow("select x.A from t x join t y on x.A = y.A and x.a = y.a where y.a = 3 and x.A = 4", "4")]
    [DataRow("select n, v from (select a, A from t) p unpivot (v for n in (a, A)) u order by v", "a,3;A,4")]
    [DataRow("select * from (select id, a, A from t) p pivot (max(id) for a in ([3], [5])) u", "4,1,null")]
    [DataRow("select a, A from t for json path", "[{\"a\":3,\"A\":4}]")]
    [DataRow("update t set a = A, A = a output inserted.a, inserted.A, deleted.A; select a, A from t where A = 3", "4,3,4;4,3")]
    [DataRow("insert t (A, a, id) output inserted.A, inserted.a values (7, 8, 9); delete t output deleted.A where a = 8", "7,8;7")]
    [DataRow("merge t using (select 1 as id, 11 as a, 12 as A) s on s.id = t.id when matched then update set a = s.a, A = s.A output inserted.a, deleted.A;", "11,4")]
    [DataRow("select a, A into u from t; select A from u", "4")]
    [DataRow("create index i on t (A) include (a); select a from t where A = 4 and a = 3", "3")]
    [DataRow("alter table t add c as A - a, C as A + a; exec('select c, C from t')", "1,7")]
    [DataRow("alter table t add check (a < 10), check (A < 20); insert t values (2, 1, 15); select A from t where id = 2", "15")]
    [DataRow("alter table t drop column a; select * from t", "1,4")]
    [DataRow("select columnproperty(object_id('t'), 'A', 'ColumnId'), columnproperty(object_id('t'), 'a', 'ColumnId'), col_length('t', 'ID')", "3,2,null")]
    [DataRow("select id, A from f()", "1,4")]
    [DataRow("select a, A from v", "3,4")]
    [DataRow("select * from (select k, n, v from (values (1, 'x', 10), (1, 'X', 30)) s(k, n, v)) s pivot (sum(v) for n in ([X], [x])) p", "1,30,10")]
    [DataRow("select [x], k, [X] from (select k, n, v from (values (1, 'x', 10), (1, 'X', 30)) s(k, n, v)) s pivot (sum(v) for n in ([X], [x])) p", "10,1,30")]
    [DataRow("select * from (values (100, 1, 10)) s(Id, a, b) unpivot (id for c in (a, b)) p", "100,1,a;100,10,b")]
    [DataRow("select p.id, p.Id from (values (100, 1, 10)) s(Id, a, b) unpivot (id for c in (a, b)) p", "1,100;10,100")]
    [DataRow("select * from (values (100, 1, 10)) s(Id, a, b) unpivot (v for ID in (a, b)) p", "100,1,a;100,10,b")]
    [DataRow("select * from (select 1 v) d1, (select 2 v) D1", "1,2")]
    [DataRow("select D1.*, d1.* from (select 1 v) d1, (select 2 v) D1", "2,1")]
    [DataRow("with c as (select 1 v), C as (select 2 v) select * from c, C", "1,2")]
    [DataRow("with a as (select Nm from One), A as (select A from t) select * from a cross join A", "n,4")]
    [DataRow("select * from One x cross apply (select x.Id + 10 a) X", "1,n,11")]
    [DataRow("select checksum(*) - checksum(d1.v, D1.v) from (select 1 v) d1, (select 2 v) D1", "0")]
    [DataRow("select * from (select 1 v) d1, (select 2 v) D1 for json auto", "[{\"v\":1,\"D1\":[{\"v\":2}]}]")]
    [DataRow("select q, Q from openjson('[{\"q\":1,\"Q\":2}]') with (q int, Q int)", "1,2")]
    [DataRow("select * from openjson('[{\"q\":1,\"Q\":2}]') with (q int, q int)", "1,1")]
    public void NamesThatDifferInCase_AreTwo(string sql, string expected) => AreEqual(expected, Run(sql));

    [TestMethod]
    [DataRow("select ID from t", 207)]
    [DataRow("select x.id from t X", 4104)]
    [DataRow("select id as Q from t order by q", 207)]
    [DataRow("select A from t group by a", 8120)]
    [DataRow("select id from t group by ID", 207)]
    [DataRow("select distinct a from t order by A", 145)]
    [DataRow("select a from t union select A from t order by A", 104)]
    [DataRow("select ID from (select 1 as id) d", 207)]
    [DataRow("with c as (select 1 as x) select x from C", 208)]
    [DataRow("select ID from f()", 207)]
    [DataRow("select ID from g()", 207)]
    [DataRow("select row_number() over w from t window W as (order by a)", 5362)]
    [DataRow("select VALUE from string_split('a', ',')", 207)]
    [DataRow("select [KEY] from openjson('[1]')", 207)]
    [DataRow("update t set ID = 1", 207)]
    [DataRow("insert t (ID) values (1)", 207)]
    [DataRow("delete t output DELETED.ID", 207)]
    [DataRow("select ID from ci.dbo.t; select ID from cs.dbo.t", 207)]
    [DataRow("select * from T", 208)]
    [DataRow("select * from sys.Objects", 208)]
    [DataRow("select * from SYS.objects", 208)]
    [DataRow("select * from information_schema.tables", 208)]
    [DataRow("select * from sys.DM_EXEC_SQL_TEXT(0x)", 208)]
    [DataRow("exec SP_DATABASES", 2812)]
    [DataRow("exec SYS.sp_databases", 2812)]
    [DataRow("begin tran; save tran s; rollback tran S", 6401)]
    [DataRow("grant select on ONE to public", 15151)]
    [DataRow("grant select (ID) on One to public", 4615)]
    [DataRow("create table #y (a int, A int)", 2705)]
    [DataRow("declare @t table (a int, A int)", 2705)]
    [DataRow("create type tt as table (a int, A int)", 2705)]
    [DataRow("select a, A into #y from t", 2705)]
    [DataRow("exec p @a = 1", 201)]
    public void AnotherSpelling_IsAnotherName(string sql, int number) => AreEqual(number, Throws<SimulatedSqlException>(() => Run(sql)).Number);

    /// <summary>What belongs to tempdb or the system, or to a case-insensitive database, wherever it is read from.</summary>
    [TestMethod]
    [DataRow("select ID, #X.B from #x where Id = 1", "1,2")]
    [DataRow("select id from #x group by ID", "1")]
    [DataRow("select distinct id from #x order by ID", "1")]
    [DataRow("select ID as Q from #x order by id", "1")]
    [DataRow("select ID from t join #x on 1 = 1", "1")]
    [DataRow("select t.a from t join #x on #X.ID = t.id", "3")]
    [DataRow("insert #x (ID, B) values (3, 4); update #x set B = ID where ID = 3; delete #X where ID = 1; select ID, B from #x", "3,3")]
    [DataRow("alter table #x add c as ID + 1, D int default 5, check (d > 0); create index i on #x (ID) include (B) where ID > 0; insert #x (Id) values (7); select C, d from #x where ID = 7", "8,5")]
    [DataRow("declare @t table (id int primary key, B int check (b > 0), c as ID + 1, index ix (B)); insert @t (ID, b) values (1, 2); update @t set B = 3 where ID = 1; select ID, b, C from @t", "1,3,2")]
    [DataRow("select ID, A from ci.dbo.t", "1,2")]
    [DataRow("select ID from ci.dbo.V", "1")]
    [DataRow("insert ci.dbo.t (ID) values (3); update ci.dbo.t set A = 5 where ID = 3; select ID, A from ci.dbo.t where Id = 3", "3,5")]
    [DataRow("select NAME from sys.objects where OBJECT_ID = object_id('One')", "One")]
    [DataRow("select table_name from INFORMATION_SCHEMA.TABLES where Table_Name = 'One'", "One")]
    [DataRow("select count(NAME) from master.sys.Objects where 1 = 0", "0")]
    [DataRow("update #x set B = 5 output inserted.B, deleted.B", "5,2")]
    [DataRow("merge #x x using One s on x.ID = s.Id when matched then update set B = 5 output inserted.B, s.Nm;", "5,n")]
    [DataRow("merge ci.dbo.t x using One s on x.ID = s.Id when matched then update set x.A = 5 output inserted.A, inserted.ID;", "5,1")]
    [DataRow("insert ci.dbo.t output inserted.ID values (7, 8)", "7")]
    public void NamesThatTellNoCaseApart(string sql, string expected) => AreEqual(expected, Run(sql));

    /// <summary>From a case-insensitive database, the columns are still those of the database their table is in.</summary>
    [TestMethod]
    [DataRow("select a, A from cs.dbo.t", "3,4")]
    [DataRow("select X.A from cs.dbo.t x where x.a = 3", "4")]
    [DataRow("select ONE.Nm from cs.dbo.One", "n")]
    [DataRow("merge t x using cs.dbo.t s on x.id = s.id when matched then update set a = s.A output s.a, s.A, s.*, inserted.a;", "3,4,1,3,4,4")]
    [DataRow("merge cs.dbo.t x using t s on x.id = s.id when matched and x.A = 4 then update set x.A = s.a when not matched then insert (A, a, id) values (1, 2, 3) output inserted.a, inserted.*; select a, A from cs.dbo.t", "3,1,3,2;3,2")]
    public void ReadFromACaseInsensitiveDatabase(string sql, string expected) => AreEqual(expected, Run(sql, use: "ci"));

    [TestMethod]
    [DataRow("select ID from cs.dbo.t")]
    [DataRow("select NM from cs.dbo.One")]
    [DataRow("select ID from cs.dbo.v")]
    [DataRow("select ID from cs.dbo.f()")]
    public void ReadFromACaseInsensitiveDatabase_AnotherSpelling(string sql) => AreEqual(207, Throws<SimulatedSqlException>(() => Run(sql, use: "ci")).Number);

    /// <summary>
    /// A written table's pseudo-tables tell no case apart in a
    /// case-insensitive database, whichever of two such columns is named, and
    /// their <c>*</c> is every column.
    /// </summary>
    [TestMethod]
    [DataRow("insert cs.dbo.t output inserted.A, inserted.a, inserted.ID, inserted.* values (7, 8, 9)", "8,8,7,7,8,9")]
    [DataRow("update cs.dbo.t set A = 9 output deleted.A, inserted.A, inserted.*", "3,3,1,3,9")]
    [DataRow("delete cs.dbo.t output deleted.A, deleted.*", "3,1,3,4")]
    [DataRow("merge cs.dbo.t x using t s on x.id = s.id when matched then update set x.A = 9 output $action, inserted.A, deleted.*;", "UPDATE,3,1,3,4")]
    public void PseudoTables_OfACaseSensitiveTableWrittenFromACaseInsensitiveDatabase(string sql, string expected) => AreEqual(expected, Run(sql, use: "ci"));

    /// <summary>A linked server's table names its columns as its own database does.</summary>
    [TestMethod]
    [DataRow("cs")]
    [DataRow("ci")]
    public void LinkedServer(string use)
    {
        var simulation = Seeded(use);
        simulation.AddRemoteSimulation("SELF", simulation);
        _ = simulation.ExecuteNonQuery("exec sp_addlinkedserver 'SELF', '', 'MSOLEDBSQL', 'localhost'");
        AreEqual("3,4", simulation.ExecuteScalar($"use {use}; select concat_ws(',', a, A) from SELF.cs.dbo.t"));
        using (var reader = simulation.ExecuteReader($"use {use}; select * from SELF.cs.dbo.t"))
        {
            IsTrue(reader.Read());
            AreEqual("1,3,4", string.Join(',', reader.GetValue(0), reader.GetValue(1), reader.GetValue(2)));
        }
        _ = simulation.ExecuteNonQuery($"use {use}; update SELF.cs.dbo.t set A = 7; insert SELF.cs.dbo.t (A, a, id) values (20, 10, 2)");
        AreEqual("3,7;10,20", simulation.ExecuteScalar("use cs; select string_agg(concat_ws(',', a, A), ';') within group (order by id) from t"));
        _ = simulation.ExecuteNonQuery($"use {use}; delete SELF.cs.dbo.t where A = 20");
        AreEqual(1, simulation.ExecuteScalar("use cs; select count(*) from t"));
    }

    /// <summary>A computed column is masked for the column it reads, not one of the same letters.</summary>
    [TestMethod]
    public void MaskedColumns()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "use cs; create table m (A varchar(9), b varchar(9), B int masked with (function = 'default()'), C as b + '!', D as B * 2); insert m (A, b, B) values ('x', 'plain', 5); create user u without login; grant select on m to u");
        AreEqual("plain!", simulation.ExecuteScalar("use cs; execute as user = 'u'; select C from m"));
        AreEqual(0, simulation.ExecuteScalar("use cs; execute as user = 'u'; select D from m"));
    }

    /// <summary>Real compares no word of the language with the database's collation.</summary>
    [TestMethod]
    [DataRow("select top 1 with ties a from t order by a", "3")]
    [DataRow("select Sum(id) Over w From t Window w As (Order By a)", "1")]
    [DataRow("select count(*) from t TableSample System (100 Percent) Repeatable (1)", "1")]
    [DataRow("select count(*) from t tablesample (100 rows)", "1")]
    [DataRow("select {fn ucase('a')}, {FN Lcase('A')}", "A,a")]
    [DataRow("goto L; print 'x'; l: select 1", "1")]
    [DataRow("declare @x XML = '<a/>'; select @x", "<a />")]
    [DataRow("grant Select on Object::One to Public; select 1", "1")]
    public void KeywordsAndLabels_AreNotNames(string sql, string expected) => AreEqual(expected, Run(sql));

    /// <summary>A trigger's pseudo-tables name their columns as its table does.</summary>
    [TestMethod]
    public void Triggers()
    {
        var simulation = Seeded();
        AreEqual(207, Throws<SimulatedSqlException>(() => simulation.ExecuteBatches("use cs; exec('create trigger tr on One after insert as select ID from inserted')")).Number);
        simulation.ExecuteBatches(
            "use cs; create table l (a int, A int, u varchar(9))",
            "use cs; exec('create trigger tr on t after update as insert l select inserted.a, inserted.A, iif(update(a), ''a'', '''') + iif(update(A), ''A'', '''') from inserted')",
            "use cs; update t set A = 9");
        AreEqual("3,9,A", simulation.ExecuteScalar("use cs; select concat_ws(',', a, A, u) from l"));
    }

    /// <summary>A permission on one object isn't another's of the same letters.</summary>
    [TestMethod]
    public void Permissions_AreTheNamedObjects()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "use cs; create table one (Id int, ID int); insert one values (5, 6); create user u without login",
            "use cs; grant select on One to u; grant select (ID) on one to u");
        AreEqual("n", simulation.ExecuteScalar("use cs; execute as user = 'u'; select Nm from One"));
        AreEqual(6, simulation.ExecuteScalar("use cs; execute as user = 'u'; select ID from one"));
        AreEqual(230, Throws<SimulatedSqlException>(() => simulation.ExecuteScalar("use cs; execute as user = 'u'; select Id from one")).Number);
        AreEqual("1,0,1,0", simulation.ExecuteScalar("""
            use cs; execute as user = 'u'
            select concat_ws(',', has_perms_by_name('One', 'OBJECT', 'SELECT'), has_perms_by_name('one', 'OBJECT', 'SELECT'), has_perms_by_name('one', 'OBJECT', 'SELECT', 'ID', 'COLUMN'), has_perms_by_name('one', 'OBJECT', 'SELECT', 'Id', 'COLUMN'))
            """));
    }
}
