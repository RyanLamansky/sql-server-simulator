using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A DYNAMIC cursor follows its live rows in its order across the writes made
/// while it is open — a key moved later, a row deleted ahead, rows inserted, a
/// value changing what its WHERE passes — and a fetch or positioned update
/// loop over it runs in linear time (probed 2026-10-25 against SQL Server
/// 2025).
/// </summary>
[TestClass]
public sealed class CursorDynamicOrderTests
{
    [TestMethod]
    [DataRow("id int primary key", "select id from k", "update k set id = 10 where id = 2", "1,3,4,5,10")]
    [DataRow("id int primary key", "select id from k", "delete k where id = 3; insert k values (6, 6), (0, 0)", "1,2,4,5,6")]
    [DataRow("id int primary key", "select id from k where v > 0", "update k set v = 0 where id = 4; update k set v = 9 where id = 2", "1,2,3,5")]
    [DataRow("id int", "select id from k", "update k set id = id * 10 where id >= 3; delete k where id = 2", "1,30,40,50")]
    public void WritesWhileOpen_AreFollowed(string key, string query, string writes, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table k ({key}, v int); insert k values (1, 1), (2, 2), (3, 3), (4, 4), (5, 5);
            declare @x int, @seq varchar(100);
            declare c cursor local dynamic for {query};
            open c; fetch c into @x; set @seq = cast(@x as varchar(10));
            {writes};
            while 1 = 1 begin fetch c into @x; if @@fetch_status <> 0 break; set @seq += ',' + cast(@x as varchar(10)); end;
            close c; deallocate c;
            select @seq
            """));

    /// <summary>
    /// An ORDER BY an index delivers orders the rows the same way, and an
    /// update of its column moves its row in the order.
    /// </summary>
    [TestMethod]
    [DataRow("select id, name, x from t order by name", "update t set name = 'a' where id = 4; update t set name = 'z' where id = 1; update t set x = 99 where id = 5; delete t where id = 6; insert t values (7, 'g', 70)", "1b10 2d20 3f30 7g70 5j99 1z10")]
    [DataRow("select id, name, x from t order by id desc", "update t set x = x + 1 where id = 3; update t set id = 0 where id = 2; update t set id = 9 where id = 1; insert t values (-1, 'q', 1); delete t where id = 4", "6l60 5j50 3f31 0d20 -1q1")]
    [DataRow("select id, name, x from t where x > 15 order by name desc", "update t set name = 'c' where id = 5; update t set x = 5 where id = 3; update t set x = 25 where id = 1", "6l60 5j50 4h40 2d20 5c50 1b25")]
    public void OrderedWritesWhileOpen_AreFollowed(string query, string writes, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table t (id int primary key, name varchar(10), x int); create index ix_name on t (name);
            insert t values (1, 'b', 10), (2, 'd', 20), (3, 'f', 30), (4, 'h', 40), (5, 'j', 50), (6, 'l', 60);
            declare @a int, @n varchar(10), @x int, @seq varchar(200);
            declare c cursor local for {query};
            open c;
            fetch c into @a, @n, @x; set @seq = concat(@a, @n, @x);
            fetch c into @a, @n, @x; set @seq += concat(' ', @a, @n, @x);
            {writes};
            while 1 = 1 begin fetch c into @a, @n, @x; if @@fetch_status <> 0 break; set @seq += concat(' ', @a, @n, @x); end;
            close c; deallocate c;
            select @seq
            """));

    /// <summary>
    /// Nor does it miss a row that comes to the keys its WHERE seeks, or meet
    /// one that leaves them (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("s = 1", "update t set s = 1 where id = 4; update t set s = 2 where id = 5; update t set s = 2 where id = 1", "1 3 4 7 9")]
    [DataRow("s = 1", "insert t values (6, 1, 0), (8, 2, 0), (0, 1, 0); delete t where id = 3", "1 5 6 7 9")]
    [DataRow("s = 1", "begin tran; update t set s = 1 where id = 4; delete t where id = 5; rollback; update t set x = 7 where s = 1", "1 3 5 7 9")]
    [DataRow("s = 1", "update t set s = null where id = 3; update t set s = 1 where id = 10; update t set id = 20 where id = 5", "1 7 9 10 20")]
    [DataRow("s in (1, 3) and x = 0", "update t set s = 3 where id = 4; update t set x = 1 where id = 7", "1 3 4 5 9")]
    [DataRow("id between 1 and 5", "insert t values (2, 9, 9); update t set id = 0 where id = 4; delete t where id = 3", "1 2 5")]
    [DataRow("id between 1 and 3 + 2 * @@trancount", "begin tran", "1 3 4 5")]
    public void SoughtRows_ComeAndGo(string where, string writes, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table t (id int primary key, s int, x int); create index ix on t (s);
            insert t values (1, 1, 0), (3, 1, 0), (4, 2, 0), (5, 1, 0), (7, 1, 0), (9, 1, 0), (10, null, 0);
            declare @a int, @seq varchar(200);
            declare c cursor local for select id from t where {where};
            open c; fetch c into @a; set @seq = @a;
            {writes};
            while 1 = 1 begin fetch c into @a; if @@fetch_status <> 0 break; set @seq += concat(' ', @a); end;
            close c; deallocate c;
            select @seq
            """));

    /// <summary>
    /// A cursor over a join follows its joined rows the same way: a row
    /// joining another once its join column changes, an outer join's row
    /// losing its match, a derived table's WHERE passing a row it didn't.
    /// </summary>
    [TestMethod]
    [DataRow("select p.id, o.id, o.amt from p join o on o.p_id = p.id", "delete o where id = 3; update o set p_id = 5 where id = 4; insert o values (7, 6, 70); update o set amt = 99 where id = 5", "1/1/10 2/2/20 5/4/40 5/5/99 6/6/60 6/7/70")]
    [DataRow("select p.id, o.id, o.amt from p left join o on o.p_id = p.id", "delete o where id = 4; update o set amt = amt + 1 where id = 5; delete p where id = 3", "1/1/10 2/2/20 4/-/- 5/5/51 6/6/60")]
    [DataRow("select q.id, q.oid, q.amt from (select p.id, o.id as oid, o.amt from p join o on o.p_id = p.id where o.amt > 15) q", "update o set amt = 5 where id = 4; update o set amt = 77 where id = 5", "2/2/20 3/3/30 5/5/77 6/6/60")]
    [DataRow("select p.id, o.id, o.amt from p join o on o.p_id = p.id order by p.id desc", "update o set p_id = 2 where id = 5; update o set amt = 1 where id = 3; delete o where id = 4; insert o values (7, 3, 70)", "6/6/60 3/3/1 3/7/70 2/2/20 2/5/50 1/1/10")]
    public void JoinWritesWhileOpen_AreFollowed(string query, string writes, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table p (id int primary key, name varchar(10)); insert p select value, concat('p', value) from generate_series(1, 6);
            create table o (id int primary key, p_id int, amt int); insert o select value, value, value * 10 from generate_series(1, 6);
            declare @a int, @b int, @m int, @seq varchar(200);
            declare c cursor local for {query};
            open c; fetch c into @a, @b, @m;
            set @seq = concat(@a, '/', isnull(cast(@b as varchar(10)), '-'), '/', isnull(cast(@m as varchar(10)), '-'));
            {writes};
            while 1 = 1
            begin
                fetch c into @a, @b, @m;
                if @@fetch_status <> 0 break;
                set @seq += concat(' ', @a, '/', isnull(cast(@b as varchar(10)), '-'), '/', isnull(cast(@m as varchar(10)), '-'));
            end;
            close c; deallocate c;
            select @seq
            """));

    /// <summary>
    /// A fetch over a join reads its row at its addresses from the joined
    /// rows' order, where each joined every pair of rows to find one.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void JoinFetchLoop_RunsInLinearTime() =>
        AreEqual(767862, new Simulation().ExecuteScalar("""
            create table p (id int primary key, name varchar(20)); insert p select value, concat('p', value) from generate_series(1, 16000);
            create table o (id int primary key, p_id int, amt int); insert o select value, value, value % 97 from generate_series(1, 16000);
            declare @n varchar(20), @a int, @s int = 0;
            declare c cursor local for select p.name, o.amt from p join o on o.p_id = p.id;
            open c; fetch c into @n, @a;
            while @@fetch_status = 0 begin set @s += @a; fetch c into @n, @a; end;
            close c; deallocate c;
            select @s
            """));

    /// <summary>
    /// An update leaving a join's columns alone keeps the joined rows' order,
    /// so a positioned update loop over a join reads it once.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void JoinPositionedUpdateLoop_RunsInLinearTime() =>
        AreEqual(783862, new Simulation().ExecuteScalar("""
            create table p (id int primary key, name varchar(20)); insert p select value, concat('p', value) from generate_series(1, 16000);
            create table o (id int primary key, p_id int, amt int); insert o select value, value, value % 97 from generate_series(1, 16000);
            declare @n varchar(20), @a int;
            declare c cursor local for select p.name, o.amt from p join o on o.p_id = p.id;
            open c; fetch c into @n, @a;
            while @@fetch_status = 0 begin update o set amt = amt + 1 where current of c; fetch c into @n, @a; end;
            close c; deallocate c;
            select sum(amt) from o
            """));

    /// <summary>
    /// Each positioned update reads its cursor's row where it stands, and the
    /// fetch after it keeps the order the update left in place, where each
    /// walked every row.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    [DataRow("id int primary key", "")]
    [DataRow("id int", "")]
    [DataRow("id int primary key", "order by id desc")]
    public void PositionedUpdateLoop_RunsInLinearTime(string key, string orderBy) =>
        AreEqual(783862, new Simulation().ExecuteScalar($"""
            create table t ({key}, x int); insert t select value, value % 97 from generate_series(1, 16000);
            declare @x int;
            declare c cursor local for select x from t {orderBy};
            open c; fetch c into @x;
            while @@fetch_status = 0 begin update t set x = x + 1 where current of c; fetch c into @x; end;
            close c; deallocate c;
            select sum(x) from t
            """));
}
