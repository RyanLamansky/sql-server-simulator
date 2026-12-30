using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A write through a view, CTE or derived table that left-joins a body nothing
/// reads changes the table beside it, and a cursor over one holds and writes
/// both sides. Every expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class ViewWriteUnreadJoinTests
{
    private static string? Run(string statement, string table = "a")
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table a (id int primary key, k int); insert a values (1, 1), (2, 2), (3, 3);
            create table b (id int primary key, k int); insert b values (1, 9), (2, 5)
            """,
            "create view w as select a.id, a.k from a left join (select id from b) v on v.id = a.id",
            "create view w2 as select id, k from w",
            "create view wr as select a.id, a.k from (select id from b) v right join a on v.id = a.id",
            "create view wb as select id, k from b",
            "create view wv as select a.id, a.k from a left join wb on wb.id = a.id");
        return (string?)sim.ExecuteScalar($"declare @seen table (n int); {statement}; select string_agg(concat(id, ':', k), ' ') within group (order by id) from {table}");
    }

    [TestMethod]
    [DataRow("update w set k = 55 where id = 1")]
    [DataRow("update w2 set k = 55 where id = 1")]
    [DataRow("update wr set k = 55 where id = 1")]
    [DataRow("update wv set k = 55 where id = 1")]
    [DataRow("with q as (select a.id, a.k from a left join (select id from b) v on v.id = a.id) update q set k = 55 where id = 1")]
    [DataRow("update q set k = 55 from (select a.id, a.k from a left join (select id from b) v on v.id = a.id) q where q.id = 1")]
    [DataRow("merge w using (select 1 id) s on s.id = w.id when matched then update set k = 55")]
    [DataRow("update w set k = 55 output inserted.id into @seen where id = 1")]
    [DataRow("declare @i int, @k int; declare c cursor for select id, k from w for update; open c; fetch next from c into @i, @k; update w set k = 55 where current of c; close c; deallocate c")]
    public void AWriteThroughIt(string statement) => AreEqual("1:55 2:2 3:3", Run(statement));

    [TestMethod]
    public void ACursor_WritesTheSideNothingReads() => AreEqual("1:99 2:5", Run(
        "declare @i int, @k int; declare c cursor local for select a.id, a.k from a left join (select id, k from b) v on v.id = a.id order by a.id; open c; fetch next from c into @i, @k; update b set k = 99 where current of c; close c", "b"));

    [TestMethod]
    public void AKeyset_MissesARowWhoseOtherSideWent() => AreEqual("-2", new Simulation().ExecuteScalar("""
        create table a (id int primary key, k int); insert a values (1, 1), (2, 2);
        create table b (id int primary key, k int); insert b values (1, 9), (2, 5);
        declare c cursor local keyset for select a.id, a.k from a left join (select id, k from b) v on v.id = a.id order by a.id;
        declare @id int, @k int;
        open c; fetch next from c into @id, @k; delete from b where id = 2; fetch next from c into @id, @k;
        select cast(@@fetch_status as varchar(9))
        """));
}
