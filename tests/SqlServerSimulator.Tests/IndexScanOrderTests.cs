using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The order of a query without one over a table with nonclustered indexes: real
/// scans an index that holds every column the query reads rather than the table
/// (probed 2026-12-26 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class IndexScanOrderTests
{
    // Each column has an order of its own, so the ids tell which index was read.
    private static string Ids(string columns, string indexes, string query, string more = "")
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            $"create table t ({columns}, a int not null, b int null, c char(200) not null{indexes}); insert t (id, a, b, c) select value, (value * 7) % 11, nullif((value * 5) % 11, 5), right(concat('0', (value * 3) % 11), 2) from generate_series(1, 10)",
            more.Length == 0 ? "select 1" : more);
        using var reader = simulation.ExecuteReader(query);
        var ids = new List<string>();
        while (reader.Read())
            ids.Add($"{reader["id"]}");
        return string.Join(',', ids);
    }

    private const string Key = "id int not null primary key", ByA = "8,5,2,10,7,4,1,9,6,3", ByB = "1,9,7,5,3,10,8,6,4,2", ById = "1,2,3,4,5,6,7,8,9,10";

    [TestMethod]
    [DataRow(", index ia (a)", "select id from t", ByA)]
    [DataRow(", index ia (a)", "select id, a from t", ByA)]
    [DataRow(", index ia (a)", "select id, b from t", ById)]
    [DataRow(", index ia (a)", "select * from t", ById)]
    [DataRow(", index ia (a) include (b, c)", "select * from t", ByA)]
    [DataRow(", index ia (a) where a > 0", "select id from t", ById)]
    [DataRow(", index ib (b)", "select id from t", ByB)]
    [DataRow(", index ia (a)", "select top 3 id from t", "8,5,2")]
    [DataRow(", index ia (a)", "select id from t where a <> 4 and a + 1 > 0", "8,5,2,7,4,1,9,6,3")]
    [DataRow(", index ia (a)", "select id from t where id > 3", "4,5,6,7,8,9,10")]
    [DataRow(", index ia (a)", "select id from (select id, a from t) d", ByA)]
    [DataRow(", index ia (a)", "select id, id % 2 as odd from t order by odd", "8,2,10,4,6,3,1,9,7,5")]
    [DataRow(", index ia (a desc)", "select id from t", "3,6,9,1,4,7,10,2,5,8")]
    public void IndexThatCoversTheQuery_IsScanned(string indexes, string query, string ids) => AreEqual(ids, Ids(Key, indexes, query));

    // Among several, the one of fewest pages; of those the one of the highest index id, inline indexes taking theirs from the last.
    [TestMethod]
    [DataRow(", index ia (a), index ib (b)", "", ByA)]
    [DataRow(", index ib (b), index ia (a)", "", ByB)]
    [DataRow("", "create index ia on t (a); create index ib on t (b)", ByB)]
    [DataRow("", "create index ib on t (b); create index ia on t (a)", ByA)]
    public void NarrowestAndLastIndex_IsScanned(string indexes, string more, string ids) => AreEqual(ids, Ids(Key, indexes, "select id from t", more));

    [TestMethod]
    public void HeapsIndex_LocatesByAddress()
    {
        AreEqual(ById, Ids("id int not null", ", index ia (a)", "select id from t"));
        AreEqual(ByA, Ids("id int not null", ", index ia (a) include (id)", "select id from t"));
    }

    private const string Shuffled =
        "insert t (id, a, b, x) select v, v % 3, (v * 5) % 7, nullif(v % 4, 0) from (select (value * 7) % 17 v, value from generate_series(1, 16)) d order by value";

    private static Simulation WithRowsOutOfOrder(string indexes)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches($"create table t (id int not null, a int not null, b int not null, x int null, c as cast(b as varchar(10)), {indexes}); {Shuffled}");
        return simulation;
    }

    private static string Rows(System.Data.Common.DbDataReader reader)
    {
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(':', Enumerable.Range(0, reader.FieldCount).Select(i => $"{reader[i]}")));
        return string.Join(' ', rows);
    }

    // Rows written out of key order come by the whole of the index: its columns up or down as each is, NULLs first, and then the clustered key.
    [TestMethod]
    [DataRow("index ia (a), primary key (id)", "select id from t", "3 6 9 12 15 1 4 7 10 13 16 2 5 8 11 14")]
    [DataRow("index ia (a), primary key (id)", "select top 4 id from t", "3 6 9 12")]
    [DataRow("index ia (a), primary key (id)", "select id from t with (index(1))", "1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16")]
    [DataRow("index ia (a), primary key (id)", "select id, b from t with (index(ia))", "3:1 6:2 9:3 12:4 15:5 1:5 4:6 7:0 10:1 13:2 16:3 2:3 5:4 8:5 11:6 14:0")]
    [DataRow("index ia (a), primary key (id)", "select id from t with (forcescan)", "3 6 9 12 15 1 4 7 10 13 16 2 5 8 11 14")]
    [DataRow("index ia (a), primary key (id)", "select id, a from t order by a desc", "14:2 11:2 8:2 5:2 2:2 16:1 13:1 10:1 7:1 4:1 1:1 15:0 12:0 9:0 6:0 3:0")]
    [DataRow("index ia (a), primary key (id)", "select string_agg(cast(id as varchar(9)), ',') from t", "3,6,9,12,15,1,4,7,10,13,16,2,5,8,11,14")]
    [DataRow("index ia (a), primary key (id)", "select a, string_agg(cast(id as varchar(9)), ',') from t group by a", "0:3,6,9,12,15 1:1,4,7,10,13,16 2:2,5,8,11,14")]
    [DataRow("index ia (a), primary key (id desc)", "select id from t", "15 12 9 6 3 16 13 10 7 4 1 14 11 8 5 2")]
    [DataRow("index ia (a desc), primary key (id)", "select id from t", "2 5 8 11 14 1 4 7 10 13 16 3 6 9 12 15")]
    [DataRow("index ia (a desc), primary key (id)", "select a, count(*) from t group by a", "0:5 1:6 2:5")]
    [DataRow("index ia (a desc), primary key (id)", "select distinct a from t", "0 1 2")]
    [DataRow("index ia (a desc), primary key (id)", "select a, string_agg(cast(id as varchar(9)), ',') from t group by a", "0:15,12,9,6,3 1:16,13,10,7,4,1 2:14,11,8,5,2")]
    [DataRow("index ia (a desc), primary key (id)", "select top 5 id from t order by a desc", "2 5 8 11 14")]
    [DataRow("index ia (a, b desc), primary key (id)", "select id from t", "15 12 9 6 3 4 1 16 13 10 7 11 8 5 2 14")]
    [DataRow("index ia (a, b desc), primary key (id)", "select id from t order by a", "15 12 9 6 3 4 1 16 13 10 7 11 8 5 2 14")]
    [DataRow("index ia (a, b desc), primary key (id)", "select id from t order by a desc", "14 2 5 8 11 7 10 13 16 1 4 3 6 9 12 15")]
    [DataRow("index ia (a, b desc), primary key (id)", "select id from t order by a, b desc", "15 12 9 6 3 4 1 16 13 10 7 11 8 5 2 14")]
    [DataRow("index ia (a, b desc), primary key (id)", "select id, row_number() over (order by a) from t", "15:1 12:2 9:3 6:4 3:5 4:6 1:7 16:8 13:9 10:10 7:11 11:12 8:13 5:14 2:15 14:16")]
    [DataRow("index ia (a, b desc), primary key (id)", "select a, b from t where a < 2 group by a, b", "0:1 0:2 0:3 0:4 0:5 1:0 1:1 1:2 1:3 1:5 1:6")]
    [DataRow("index ix (x), primary key (id)", "select id from t", "4 8 12 16 1 5 9 13 2 6 10 14 3 7 11 15")]
    [DataRow("index ix (x), primary key (id)", "select id from t order by x", "4 8 12 16 1 5 9 13 2 6 10 14 3 7 11 15")]
    [DataRow("index ix (x), primary key (id)", "select id from t order by x desc", "15 11 7 3 14 10 6 2 13 9 5 1 16 12 8 4")]
    [DataRow("index ix (x), primary key (id)", "select top 3 id from t order by x", "4 8 12")]
    [DataRow("index ia (a) include (c), index ib (b) include (c), primary key (id)", "select id from t", "3 6 9 12 15 1 4 7 10 13 16 2 5 8 11 14")]
    [DataRow("index ia (a) include (c), index ib (b) include (c), primary key (id)", "select id, c from t", "3:1 6:2 9:3 12:4 15:5 1:5 4:6 7:0 10:1 13:2 16:3 2:3 5:4 8:5 11:6 14:0")]
    [DataRow("index ia (a) include (id)", "select id from t", "15 12 9 6 3 7 4 1 16 13 10 14 11 8 5 2")]
    [DataRow("index ia (a) include (id)", "select id from t with (index(0))", "7 14 4 11 1 8 15 5 12 2 9 16 6 13 3 10")]
    public void RowsWrittenOutOfOrder_FollowTheIndexAndItsLocator(string indexes, string query, string rows)
    {
        using var reader = WithRowsOutOfOrder(indexes).ExecuteReader(query);
        AreEqual(rows, Rows(reader));
    }

    [TestMethod]
    [DataRow("index ia (a), primary key (id)", "3 6 9 12 15 17 1 4 7 10 13 16 2 5 8 11", "3 6 9 12 15 1 4 7 10 13 16 2 5 8 11 14")]
    [DataRow("index ix (x desc), primary key (id)", "3 7 11 15 17 2 6 10 1 5 9 13 4 8 12 16", "3 7 11 15 2 6 10 14 1 5 9 13 4 8 12 16")]
    public void WritesAndTheirRollback_AreFollowed(string indexes, string written, string rolledBack)
    {
        using var connection = WithRowsOutOfOrder(indexes).CreateOpenConnection();
        using (var before = connection.CreateCommand("select id from t").ExecuteReader())
            AreEqual(rolledBack, Rows(before));
        using (var during = connection.CreateCommand("begin tran; delete t where id = 14; insert t values (17, 0, 1, 3); select id from t").ExecuteReader())
            AreEqual(written, Rows(during));
        using var after = connection.CreateCommand("rollback; select id from t").ExecuteReader();
        AreEqual(rolledBack, Rows(after));
    }

    // The scan reads as it goes: it waits on a row another session holds as it comes to it, and not before.
    [TestMethod]
    [DataRow("select top 1 id from t", 4)]
    [DataRow("select top 1 id from t order by x", 4)]
    [DataRow("select case when exists (select id from t) then 1 end", 1)]
    [DataRow("select top 1 id from t with (nolock)", 4)]
    [DataRow("select top 1 id from t with (updlock, readpast)", 4)]
    public void RowHeldFurtherOn_IsNotWaitedOn(string query, int first)
    {
        var simulation = WithRowsOutOfOrder("index ix (x), primary key (id)");
        using var writer = simulation.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set b = 0 where id = 15").ExecuteNonQuery();
        AreEqual(first, simulation.ExecuteScalar($"set lock_timeout 0; {query}"));
        var error = simulation.AssertSqlError("set lock_timeout 0; select id from t", 1222);
        IsNotNull(error);
    }

    [TestMethod]
    public void RowMovedAlongTheIndex_IsReadWhereItStands()
    {
        var simulation = WithRowsOutOfOrder("index ix (x) include (a), primary key (id)");
        using var writer = simulation.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set x = null where id = 15; update t set x = 9 where id = 4").ExecuteNonQuery();
        AreEqual("8 12 15 16 1 5 9 13 2 6 10 14 3 7 11 4", Rows(simulation.ExecuteReader("select id from t with (nolock)")));
    }

    // A body that is a select list alone is one query with its reader; one that groups is not.
    [TestMethod]
    [DataRow("select top 3 id, a from (select id, a from t) d order by a", "3:0 6:0 9:0")]
    [DataRow("select top 3 id, a from (select id, a from t) d order by a desc", "14:2 11:2 8:2")]
    [DataRow("with d as (select id as i, a as k from t) select top 2 i, k from d order by k", "3:0 6:0")]
    public void SortOverAPlainBody_FollowsTheIndexBeneath(string query, string rows)
    {
        using var reader = WithRowsOutOfOrder("index ia (a), primary key (id)").ExecuteReader(query);
        AreEqual(rows, Rows(reader));
    }

    [TestMethod]
    public void ScannedIndex_IsTheOneTheUsageCountersCharge()
    {
        var simulation = WithRowsOutOfOrder("index ia (a) include (b), primary key (id)");
        simulation.ExecuteBatches("select id, b from t", "select id, a from t order by a", "select id, x from t");
        AreEqual("1:1 2:2", simulation.ExecuteScalar("select string_agg(concat(index_id, ':', user_scans), ' ') within group (order by index_id) from sys.dm_db_index_usage_stats where object_id = object_id('t')"));
    }
}
