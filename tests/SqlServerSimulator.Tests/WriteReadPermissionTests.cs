using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What an <c>UPDATE</c>, <c>DELETE</c>, <c>INSERT</c> or <c>MERGE</c> reads
/// takes its grant whatever it reads it through — another source, the view,
/// CTE or derived table it writes through — and one that reads nothing it may
/// not goes ahead. Each statement runs twice, the second time from its kept
/// plan.
/// </summary>
[TestClass]
public sealed class WriteReadPermissionTests
{
    [TestMethod]
    [DataRow("u", "update o set n = vt.s from vt where o.id=vt.id")]
    [DataRow("u", "update o set n = vt.s from o join vt on o.id=vt.id")]
    [DataRow("u", "update o set n = d.s from (select * from t) d where o.id=d.id")]
    [DataRow("u", "update o set n = d.s from (select id, s from vt) d where o.id=d.id")]
    [DataRow("u", "update o set n = d.s from (select id, s from (select * from t) e) d where o.id=d.id")]
    [DataRow("u", "with c as (select * from t) update o set n = c.s from c where o.id=c.id")]
    [DataRow("u", "with c as (select * from t), e as (select id, s from c) update o set n = e.s from e where o.id=e.id")]
    [DataRow("u", "update o set n = g.s from g() g where o.id=g.id")]
    [DataRow("u", "update o set n = m.s from m() m where o.id=m.id")]
    [DataRow("u", "update o set n = z.s from o cross apply (select s from t where t.id=o.id) z")]
    [DataRow("u", "update o set n = z.s from o cross apply (select g.s from g() g where g.id=o.id) z")]
    [DataRow("u", "delete o from vt where o.id=vt.id and vt.s=4242")]
    [DataRow("u", "delete o from (select * from t) d where o.id=d.id and d.s=4242")]
    [DataRow("u", "delete o from g() g where o.id=g.id and g.s=4242")]
    [DataRow("u", "with c as (select id from t where s=4242) delete o from c where o.id=c.id")]
    [DataRow("u", "update o set n = p.s from (values(1)) k(i) join vt p on p.id=k.i where o.id=k.i")]
    [DataRow("u", "update o set n = 5 where id in (select id from vt where s = 4242)")]
    [DataRow("u", "update o set n = (select s from vt)")]
    [DataRow("u", "update o set n = (select max(s) from g())")]
    [DataRow("u", "insert o(id,n) select id+5, s from vt")]
    [DataRow("u", "merge o using vt on vt.id=o.id when matched then update set n=vt.s;")]
    [DataRow("u", "merge o using (select * from t) d on d.id=o.id when matched then update set n=d.s;")]
    [DataRow("u", "update v set pub = (select r from f(v.hidden))")]
    [DataRow("u", "update v set pub = (select max(r) from f(hidden))")]
    [DataRow("u", "update v set pub = hidden")]
    [DataRow("u", "update v set pub = (select v.hidden)")]
    [DataRow("u", "update v set pub = (select max(value) from openjson('['+cast(hidden as varchar(9))+']'))")]
    [DataRow("u", "update v set pub = q.r from v cross apply f(v.hidden) q")]
    [DataRow("u", "update v set pub = 7 where hidden = 4242")]
    [DataRow("u", "update v set pub = 7 where exists (select 1 from f(hidden) where r = 4242)")]
    [DataRow("u", "update vj set n = hidden")]
    [DataRow("u", "update vj set n = (select r from f(hidden))")]
    [DataRow("u", "update vj set n = (select r from f(vj.hidden))")]
    [DataRow("u", "update vj set n = 3 where hidden = 4242")]
    [DataRow("u", "update vj set n = 3 where exists (select 1 from f(hidden) where r = 4242)")]
    [DataRow("u", "update vi set pub = hidden")]
    [DataRow("u", "update vi set pub = (select r from f(hidden))")]
    [DataRow("u", "update vi set pub = (select r from f(vi.hidden))")]
    [DataRow("u", "update vi set pub = 3 where exists (select 1 from f(hidden) where r = 4242)")]
    [DataRow("u", "update vu set pub = (select r from f(hidden))")]
    [DataRow("u", "update vu set pub = 3 where exists (select 1 from f(hidden) where r = 4242)")]
    [DataRow("u", "update t set pub = (select r from f(t.s))")]
    [DataRow("u", "update t set s = o.n from t join o on o.id = t.id")]
    [DataRow("u", "update o set n = 1 from o join v on v.hidden = o.id")]
    [DataRow("u", "update o set n = 1 output v.hidden from o join v on v.id = o.id")]
    [DataRow("u", "update o set n = 1 from o join v on v.id = o.id where exists (select 1 where v.hidden = 4242)")]
    [DataRow("u", "update o set n = (select r from f(v.hidden)) from o join v on v.id = o.id")]
    [DataRow("u", "update o set n = q.r from o join v on v.id = o.id cross apply f(v.hidden) q")]
    [DataRow("u", "update o set n = q.x from o join v on v.id = o.id cross apply (select v.hidden x) q")]
    [DataRow("u", "update o set n = q.r from o join f((select max(s) from t)) q on q.r > 0")]
    [DataRow("u", "delete o from o join v on v.id = o.id and v.hidden = 4242")]
    [DataRow("u", "update w set pub = w.s from t w")]
    [DataRow("u", "update w set pub = q.r from t w cross apply f(w.s) q")]
    [DataRow("u", "with c as (select id, s, pub from t) update c set pub = s")]
    [DataRow("u", "with c as (select id, s, pub from t) update c set pub = (select r from f(s))")]
    [DataRow("u", "with c as (select id, pub from t where s = 4242) update c set pub = 1")]
    [DataRow("u", "update d set pub = d.s from (select id, s, pub from t) d")]
    [DataRow("u", "update d set pub = 1 from (select id, pub from t where s = 4242) d")]
    [DataRow("u", "update d set pub = q.r from (select id, s, pub from t) d cross apply f(d.s) q")]
    [DataRow("w", "update v set pub = 7 from v join o on o.id=v.id where v.hidden=4242")]
    [DataRow("w", "update v set pub = 7 from v join o on o.id+4241=v.hidden")]
    [DataRow("w", "update v set pub = v.hidden from v join o on o.id=v.id")]
    [DataRow("w", "update v set pub = 7 from v where exists (select 1 where v.hidden=4242)")]
    [DataRow("w", "delete v from v join o on o.id=v.id where v.hidden=4242")]
    [DataRow("w", "delete v where hidden=4242")]
    [DataRow("w", "delete v where exists (select 1 from f(hidden) where r=4242)")]
    [DataRow("w", "with c as (select id, s, pub from t) update c set pub = s")]
    [DataRow("w", "with c as (select id, pub from t where s = 4242) update c set pub = 1")]
    [DataRow("w", "with c as (select id, pub from t where s = 4242) delete c")]
    [DataRow("w", "with c as (select * from v) update c set pub = hidden")]
    [DataRow("w", "with c as (select id, pub from v where hidden = 4242) delete c")]
    [DataRow("w", "update d set pub = d.s from (select id, s, pub from t) d")]
    [DataRow("w", "update d set pub = 1 from (select id, pub from t where s = 4242) d")]
    [DataRow("w", "delete d from (select id from t where s = 4242) d")]
    [DataRow("w", "update d set pub = q.r from (select id, s, pub from t) d cross apply f(d.s) q")]
    [DataRow("w", "delete d from (select id, hidden from v) d where d.hidden = 4242")]
    [DataRow("w", "update g() set s = 5")]
    [DataRow("w", "delete g() where s = 4242")]
    [DataRow("w", "with c as (select id, pub from t where s = 4242) merge c using (values(1)) k(i) on k.i = c.id when matched then update set pub = 1;")]
    [DataRow("w", "merge v using (values(1)) k(i) on k.i = v.id and v.hidden = 4242 when matched then update set pub = 1;")]
    [DataRow("w", "with c as (select id, s from t) insert o(id, n) select id + 5, s from c")]
    [DataRow("w", "update v set pub = (select v.hidden) from v join o on o.id = v.id")]
    [DataRow("w", "update v set pub = 1 from v join o on exists (select 1 where v.hidden = 4242)")]
    [DataRow("w", "update x set pub = (select x.hidden) from v x join o on o.id = x.id")]
    [DataRow("w", "update t set pub = 5 output deleted.s where id = 1")]
    [DataRow("w", "delete t output deleted.s")]
    [DataRow("u", "update t set pub = 5 output deleted.s from t where t.id = 1")]
    [DataRow("u", "update x set pub = 5 output inserted.s from t x join o on o.id = x.id")]
    [DataRow("u", "update t set pub = 5 output deleted.* from t join o on o.id = t.id")]
    [DataRow("w", "delete t output deleted.s from t where t.id = 1")]
    [DataRow("w", "delete t output deleted.s from t join o on o.id = t.id")]
    [DataRow("w", "declare @r table (s int); delete x output deleted.s into @r from t x where x.id = 1")]
    [DataRow("w", "delete v output deleted.hidden from v join o on o.id = v.id")]
    [DataRow("u", "declare @v int; update t set @v = 1")]
    [DataRow("u", "declare @v int; update t set @v = 1 from t join o on o.id = t.id")]
    public void ReadingAnUngrantedColumn_IsRefused(string user, string statement)
    {
        using var connection = Tables().CreateOpenConnection();
        for (var run = 0; run < 2; run++)
        {
            _ = connection.CreateCommand($"execute as user = '{user}'").ExecuteNonQuery();
            var refused = Throws<SimulatedSqlException>(() => connection.CreateCommand(statement).ExecuteNonQuery(), $"run {run}");
            Contains(refused.Number, (int[])[229, 230], refused.Message);
            _ = connection.CreateCommand("revert").ExecuteNonQuery();
        }
        AreEqual("0/1", connection.CreateCommand("select concat((select max(pub) from t), '/', (select max(n) from o))").ExecuteScalar());
    }

    [TestMethod]
    [DataRow("u", "update o set n = 5 from o join (values(1)) k(i) on k.i=o.id")]
    [DataRow("u", "update o set n = q.r from o cross apply f(o.n) q")]
    [DataRow("u", "update v set pub = id")]
    [DataRow("u", "update v set pub = (select r from f(v.id))")]
    [DataRow("u", "update v set pub = (select max(r) from f(pub))")]
    [DataRow("u", "update vi set pub = (select r from f(id))")]
    [DataRow("u", "update vj set n = (select r from f(n))")]
    [DataRow("u", "with c as (select id, pub from t) update c set pub = 1")]
    [DataRow("u", "with c as (select id, n from o) update c set n = 2")]
    [DataRow("u", "update d set n = 1 from (select id, n from o) d")]
    [DataRow("u", "delete d from (select id, n from o) d")]
    [DataRow("u", "update o set n = d.id from (select id from t) d where d.id=o.id")]
    [DataRow("u", "with c as (select id, pub from t) update o set n = c.pub from c where c.id=o.id")]
    [DataRow("w", "with c as (select id, pub from t) update c set pub = 1")]
    [DataRow("w", "with c as (select id, pub from t) delete c where id = 1")]
    [DataRow("w", "with c as (select id, n from o) update c set n = 2")]
    [DataRow("w", "with c as (select id, n from o) delete c")]
    [DataRow("w", "with c as (select id, pub from v) update c set pub = 1")]
    [DataRow("w", "with c as (select id, pub from v), e as (select id, pub from c) update e set pub = 1")]
    [DataRow("w", "update d set pub = 1 from (select id, pub from t) d")]
    [DataRow("w", "delete d from (select id, pub from t) d")]
    [DataRow("w", "update v set pub = 1 from v join o on o.id = v.id")]
    [DataRow("w", "with c as (select id, n from o) insert c values (7, 7)")]
    [DataRow("w", "with c as (select id, n from o) merge c using (values(1)) k(i) on k.i = c.id when matched then update set n = 1;")]
    [DataRow("w", "update t set pub = pub + 1 where id = 1")]
    [DataRow("u", "update o set n = v.pub from o join v on v.id = o.id")]
    [DataRow("u", "update t set pub = o.n from t join o on o.id = t.id")]
    [DataRow("u", "update t set pub = 5 output deleted.pub, inserted.id from t join o on o.id = t.id")]
    [DataRow("w", "declare @v int; update o set @v = n from o join t on t.id = o.id")]
    [DataRow("u", "update o set n = t.pub from o join t on t.id = o.id where t.pub = 0")]
    [DataRow("u", "update o set n = t.pub output t.id from o join t on t.id = o.id")]
    [DataRow("u", "delete o from o join v on v.id = o.id where v.pub = 0")]
    [DataRow("u", "update o set n = q.r from o join f((select max(pub) from t)) q on q.r = 0")]
    [DataRow("w", "with c as (select id, n from o) insert c output inserted.id values (8, 8)")]
    [DataRow("w", "declare @r table (id int); with c as (select id, n from o) insert c output inserted.id into @r values (8, 8)")]
    public void ReadingWhatIsGranted_GoesAhead(string user, string statement)
    {
        using var connection = Tables().CreateOpenConnection();
        for (var run = 0; run < 2; run++)
        {
            _ = connection.CreateCommand($"execute as user = '{user}'; begin tran").ExecuteNonQuery();
            // An INSTEAD OF trigger counts its own row too.
            IsGreaterThanOrEqualTo(1, connection.CreateCommand(statement).ExecuteNonQuery(), $"run {run}");
            _ = connection.CreateCommand("rollback; revert").ExecuteNonQuery();
        }
    }

    /// <summary>A trigger is toggled with <c>ALTER</c> on its table, whose absence reads as there being none.</summary>
    [TestMethod]
    [DataRow("disable trigger tvi on vi")]
    [DataRow("disable trigger all on vi")]
    [DataRow("enable trigger tvi on vi")]
    [DataRow("disable trigger all on database")]
    [DataRow("disable trigger all on all server")]
    public void TogglingATrigger_TakesAlter(string statement)
    {
        var sim = Tables();
        _ = sim.AssertSqlError($"execute as user = 'u'; {statement}", 1088);
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.triggers where is_disabled = 1"));
        _ = sim.ExecuteNonQuery($"grant alter on vi to u; execute as user = 'u'; disable trigger tvi on vi");
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.triggers where is_disabled = 1"));
    }

    /// <summary>
    /// A write through a CTE, derived table or function call is judged on what
    /// lies beneath it as one through the object itself is: the grants on the
    /// object it names, and past it each object another owner holds.
    /// </summary>
    [TestMethod]
    [DataRow("delete s.w where id = 1")]
    [DataRow("with c as (select id, v from s.w) delete c where id = 1")]
    [DataRow("with c as (select id, v from s.w) update c set v = 9")]
    [DataRow("with c as (select id, v from s.w) insert c values (9, 9)")]
    [DataRow("with c as (select id, v from s.w) merge c using (values (1)) k(i) on k.i = c.id when matched then delete;")]
    [DataRow("with b as (select id, v from s.w), c as (select id, v from b) update c set v = 9")]
    [DataRow("update d set v = 9 from (select id, v from s.w) d")]
    [DataRow("delete d from (select id, v from s.w) d")]
    [DataRow("with c as (select id, v from dbo.over_w) delete c")]
    [DataRow("delete s.f() where id = 1")]
    [DataRow("update s.f() set v = 9")]
    [DataRow("insert s.f() values (9, 9)")]
    [DataRow("update d set v = 9 from s.f() d")]
    [DataRow("exec s.deletes")]
    [DataRow("exec s.updates")]
    [DataRow("exec s.merges")]
    [DataRow("exec s.inserts")]
    [DataRow("exec s.deletes_through")]
    [DataRow("exec s.deletes_joined")]
    [DataRow("insert s.own values (1)")]
    [DataRow("with c as (select id, v from vw) update c set v = 9")]
    [DataRow("update d set v = 9 from (select id, v from vw) d")]
    [DataRow("with c as (select id, v x from vw) update c set x = 9")]
    [DataRow("with shadow as (select id, v from other_t) update shadow set v = 9")]
    [DataRow("with shadow as (select id, v from other_t) delete shadow")]
    [DataRow("delete away")]
    [DataRow("update away set v = 9")]
    [DataRow("with c as (select id, v from away) update c set v = 9")]
    public void WriteUnderAnotherOwner_IsRefused(string statement)
    {
        using var connection = Chained().CreateOpenConnection();
        _ = connection.CreateCommand("execute as login = 'l'").ExecuteNonQuery();
        for (var run = 0; run < 2; run++)
        {
            var refused = Throws<SimulatedSqlException>(() => connection.CreateCommand(statement).ExecuteNonQuery(), $"run {run}");
            Contains(refused.Number, (int[])[229, 230], refused.Message);
        }
        _ = connection.CreateCommand("revert").ExecuteNonQuery();
        AreEqual("1:1 1:1 1:1", connection.CreateCommand("select concat((select string_agg(concat(id, ':', v), ',') from t), ' ', (select string_agg(concat(id, ':', v), ',') from other_t), ' ', (select string_agg(concat(id, ':', v), ',') from far.dbo.t))").ExecuteScalar());
    }

    /// <summary>What the caller holds beneath the CTE is enough, a join's other sources and temporary tables asking nothing.</summary>
    [TestMethod]
    [DataRow("with c as (select mine.id, mine.v from mine join t on t.id = mine.id) update c set v = 5")]
    [DataRow("update d set v = 5 from (select mine.id, mine.v from mine join t on t.id = mine.id) d")]
    [DataRow("update c set v = 5 from (select id, v from (select mine.id, mine.v from mine join t on t.id = mine.id) i) c")]
    [DataRow("with c as (select id, w from vw) update c set w = 5")]
    [DataRow("with c as (select id, v, row_number() over (order by id) n from mine) update c set v = n")]
    [DataRow("with c as (select top 1 * from mine order by id) delete c")]
    [DataRow("create table #t (id int, v int); insert #t values (1, 1); with c as (select id, v, row_number() over (order by id) n from #t) update c set v = n")]
    [DataRow("select 1 id, 2 v into #t; update d set v = 5 from (select * from #t) d")]
    [DataRow("declare @t table (id int); insert @t values (1); with c as (select * from @t) delete c")]
    [DataRow("exec own_deletes")]
    [DataRow("exec own_updates")]
    [DataRow("with c as (select id, v from parts) insert c values (2, 2), (12, 2)")]
    public void WriteTheCallerOrTheChainCovers_GoesAhead(string statement)
    {
        using var connection = Chained().CreateOpenConnection();
        _ = connection.CreateCommand($"execute as login = 'l'; {statement}").ExecuteNonQuery();
    }

    // u may write s.w and s.f, another owner's over dbo's t, and run that
    // owner's procedures, but not write t; vw but for its column v; and away,
    // over another database's table.
    private static Simulation Chained()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create login l with password = 'P4ssword!'; create login m with password = 'P4ssword!'",
            "create database far",
            "use far; create user u for login l; create table t (id int primary key, v int); insert t values (1, 1); grant select on t to u",
            "use simulated; create user u for login l; create user o without login",
            "create table t (id int primary key, v int, w int); insert t values (1, 1, 1); create table other_t (id int primary key, v int); insert other_t values (1, 1); create table mine (id int primary key, v int); insert mine values (1, 1)",
            "create schema s authorization o",
            "create view s.w as select id, v from dbo.t",
            "create view over_w as select id, v from s.w",
            "create view vw as select id, v, w from t",
            "create view away as select id, v from far.dbo.t",
            "create function s.f() returns table as return (select id, v from dbo.t)",
            "create procedure s.deletes as delete dbo.t",
            "create procedure s.updates as update dbo.t set v = 9 where id = 1",
            "create procedure s.merges as merge dbo.t using (values (1)) k(i) on k.i = t.id when matched then delete;",
            "create procedure s.inserts as insert dbo.t values (9, 9, 9)",
            "create procedure s.deletes_through as with c as (select id from dbo.t) delete c",
            "create procedure s.deletes_joined as delete d from (select id from dbo.t) d",
            "create table s.own (id int)",
            "create trigger s.takes on s.own after insert as delete dbo.t",
            "create procedure own_deletes as delete other_t where id = 1",
            "create procedure own_updates as with c as (select id, v from other_t) update c set v = 3",
            "create synonym shadow for mine",
            "create table low (id int primary key check (id < 10), v int); create table high (id int primary key check (id >= 10), v int)",
            "create view parts as select id, v from low union all select id, v from high",
            "grant select, insert on parts to u",
            "grant select, insert, update, delete on s.w to u; grant select, insert, update, delete on s.f to u; grant select, insert, update, delete on over_w to u; grant select, update on vw to u; deny update on vw(v) to u; grant select, insert, update, delete on away to u",
            "grant select on t to u; grant execute on schema::s to u; grant insert on s.own to u; grant execute on own_deletes to u; grant execute on own_updates to u; grant select, insert, update, delete on mine to u; grant select, insert, update, delete on shadow to u");
        return sim;
    }

    // s of t, hidden of the views over it, is what neither user may read: u
    // holds column grants alone, w the writes at the table's grain.
    private static Simulation Tables()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t(id int primary key, s int, pub int, x xml); insert t values(1,4242,0,'<a/>')",
            "create table o(id int primary key, n int, x xml); insert o values(1,1,'<a/>')",
            "create view v as select id, s as hidden, pub from t",
            "create view vt as select id, s from t",
            "create view vj as select t.id, t.s hidden, o.n from t join o on o.id=t.id",
            "create view vi as select id, s hidden, pub from t",
            "create trigger tvi on vi instead of update as begin update t set pub = i.pub from t join inserted i on i.id = t.id end",
            "create view vu as select id, s hidden, pub from t union all select id+100, s, pub from t",
            "create trigger tvu on vu instead of update as begin update t set pub = i.pub from t join inserted i on i.id = t.id end",
            "create function g() returns table as return select id, s from t",
            "create function m() returns @r table(id int, s int) as begin insert @r select id, s from t return end",
            "create function f(@x int) returns table as return select @x r",
            "create synonym syv for vt",
            "create user u without login",
            "grant select, update, delete, insert on o to u",
            "grant select on f to u",
            "grant select on v(id,pub) to u; grant update on v(pub) to u",
            "grant select on vj(id,n) to u; grant update on vj(n) to u",
            "grant select on vi(id,pub) to u; grant update on vi(pub) to u",
            "grant select on vu(id,pub) to u; grant update on vu(pub) to u",
            "grant update on t(pub) to u; grant select on t(id,pub) to u",
            "create user w without login; grant update, delete, insert on t to w; grant select on t(id,pub) to w; grant select on f to w; grant update, delete, insert on v to w; grant select on v(id,pub) to w; grant select, update, delete, insert on o to w; grant update, delete on g to w");
        return sim;
    }
}
