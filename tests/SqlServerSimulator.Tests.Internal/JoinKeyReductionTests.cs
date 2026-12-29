using SqlServerSimulator.Parser;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A joined source its own filter leaves many rows of — a table, or the
/// filtered derived table EF Core writes for an <c>Include</c> under a query
/// filter — is sought by the join keys of a partner with few, over the opt-in
/// <see cref="JoinDiagnostics"/> and <see cref="IndexSeekDiagnostics"/> traces.
/// </summary>
[TestClass]
public sealed class JoinKeyReductionTests
{
    private const string Setup = """
        create table o (id int not null primary key, tenant int not null, x int null);
        create table l (id int not null primary key, orderid int null, tenant int not null, deleted bit not null, note varchar(10) null, index i_t (tenant, deleted), index i_o (orderid));
        insert o select value, value % 2, value from generate_series(1, 400);
        insert l select value, value / 5, value % 2, 0, concat('n', value % 3) from generate_series(1, 2000);
        """;

    private static (List<string> Trace, string Rows) Run(string query, string more = "")
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        foreach (var statement in new[] { Setup, more })
        {
            command.CommandText = statement;
            if (statement.Length != 0)
                _ = command.ExecuteNonQuery();
        }

        (JoinDiagnostics.Sink, IndexSeekDiagnostics.Sink) = ([], []);
        try
        {
            command.CommandText = query;
            using var reader = command.ExecuteReader();
            var rows = new List<string>();
            while (reader.Read())
                rows.Add(string.Join('/', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "-" : reader.GetValue(i))));
            return ([.. JoinDiagnostics.Sink, .. IndexSeekDiagnostics.Sink], string.Join(' ', rows));
        }
        finally
        {
            (JoinDiagnostics.Sink, IndexSeekDiagnostics.Sink) = (null, null);
        }
    }

    [TestMethod]
    [DataRow("select o.id, l.id from o join l on l.orderid = o.id where o.id = 9 and l.tenant = 1 and l.deleted = 0", "9/45 9/47 9/49")]
    [DataRow("select o.id, l.id from l join o on l.orderid = o.id where o.id = 9 and l.tenant = 1 and l.deleted = 0", "9/45 9/47 9/49")]
    [DataRow("select o.id, l.id from o join l on l.tenant = o.tenant and l.orderid = o.id where o.id = 9 and l.tenant = 1 and l.deleted = 0", "9/45 9/47 9/49")]
    [DataRow("select o.id, l.id from o left join (select * from l where tenant = 1 and deleted = 0) l on l.orderid = o.id where o.id = 9", "9/45 9/47 9/49")]
    [DataRow("select o.id, l.id from o left join (select * from l where tenant = 1 and deleted = 0) l on l.orderid = o.id where o.id = 9 and l.note = 'n2'", "9/47")]
    [DataRow("select o.id, l.id from o join (select id, orderid from l where tenant = 1) l on l.orderid = o.id where o.id in (9, 10)", "9/45 9/47 9/49 10/51 10/53")]
    [DataRow("select o.id, l.id from o join live l on l.orderid = o.id where o.id = 9", "9/45 9/47 9/49")]
    [DataRow("with c as (select * from l where tenant = 1) select o.id, l.id from o left join c l on l.orderid = o.id where o.id = 9", "9/45 9/47 9/49")]
    [DataRow("select o.id, l.id, l.x from o left join (select l.id, l.orderid, p.x from l left join (select * from o where tenant = 1) p on p.id = l.orderid where l.tenant = 1) l on l.orderid = o.id where o.id = 9", "9/45/9 9/47/9 9/49/9")]
    public void AWideSourceBesideASmallOne_IsSoughtByTheJoinsKeys(string query, string rows)
    {
        var (trace, read) = Run(query, "create view live as select * from l where tenant = 1 and deleted = 0");
        AreEqual(rows, read);
        IsTrue(trace.Exists(static step => step.StartsWith("KeyReduction(l,keys=", StringComparison.Ordinal)), string.Join(' ', trace));
        Contains("SeekWidth(l,1)", trace);
    }

    /// <summary>A write through a view, CTE or derived table named in its FROM clause seeks the rows its WHERE and its join name.</summary>
    [TestMethod]
    [DataRow("update v set note = 'z' output inserted.id from live v where v.id = 45", "45")]
    [DataRow("update v set note = 'z' output inserted.id from live v where v.orderid = 9 and v.id > 45", "47 49")]
    [DataRow("delete v output deleted.id from live v join o on o.id = v.orderid where o.id = 9", "45 47 49")]
    [DataRow("update v set note = 'z' output inserted.id from live v join (values (9), (10)) k (k) on k.k = v.orderid", "45 47 49 51 53")]
    [DataRow("update v set note = 'z' output inserted.id from (values (9), (10)) k (k) join live v on k.k = v.orderid", "45 47 49 51 53")]
    [DataRow("with c as (select * from l where tenant = 1) update c set note = 'z' output inserted.id from c join (select max(id) id from o where x < 10) m on m.id = c.orderid", "45 47 49")]
    [DataRow("update d set note = 'z' output inserted.id from (select id, orderid, note from l where tenant = 1) d where d.orderid + 0 = 9 and d.id in (45, 47)", "45 47")]
    [DataRow("update j set note = 'z' output inserted.id from pairs j where j.id = 45", "45")]
    [DataRow("update j set note = 'z' output inserted.id from pairs j join (values (9)) k (k) on k.k = j.orderid", "45 47 49")]
    public void AWriteThroughAView_SeeksItsRows(string write, string rows)
    {
        var (trace, read) = Run(write, write.Contains("pairs", StringComparison.Ordinal)
            ? "create view pairs as select l.id, l.orderid, l.note, o.x from l join o on o.id = l.orderid where l.tenant = 1"
            : "create view live as select * from l where tenant = 1 and deleted = 0");
        AreEqual(rows, string.Join(' ', read.Split(' ').OrderBy(int.Parse)));
        IsTrue(trace.Exists(static step => step.StartsWith("Seek(l)", StringComparison.Ordinal) || step.StartsWith("SeekWidth(l", StringComparison.Ordinal)), string.Join(' ', trace));
        DoesNotContain("Scan(l)", trace, string.Join(' ', trace));
    }

    /// <summary>One through a body that numbers its rows reads no further than the last number asked for, and one partition where that is asked for.</summary>
    [TestMethod]
    [DataRow("with q as (select *, row_number() over (order by id) n from l) update q set note = 'z' output inserted.id where n <= 3", "OrderedScan(l)", "1 2 3")]
    [DataRow("with q as (select *, row_number() over (order by id) n from l) delete q output deleted.id where n between 2 and 3 and note <> 'n0'", "OrderedScan(l)", "2")]
    [DataRow("with q as (select *, row_number() over (order by id) n from l) update q set note = 'z' output inserted.id from q join o on o.id = q.n where q.n < 3", "OrderedScan(l)", "1 2")]
    [DataRow("with q as (select *, row_number() over (partition by orderid order by id desc) n from l) delete q output deleted.id where n > 3 and orderid = 9", "Seek(l)", "45 46")]
    [DataRow("with q as (select *, row_number() over (partition by orderid order by id) n from l) delete q output deleted.id where n > 1 and id < 9", null, "2 3 4 6 7 8")]
    public void AWriteThroughNumberedRows_StopsAtTheLastAsked(string write, string? step, string rows)
    {
        var (trace, read) = Run(write);
        AreEqual(rows, string.Join(' ', read.Split(' ').OrderBy(int.Parse)));
        IsTrue(step is null || trace.Contains(step), string.Join(' ', trace));
    }

    /// <summary>A preserved side keeps its rows, a small body is read whole, and a large partner reduces nothing.</summary>
    [TestMethod]
    [DataRow("select o.id, l.id from (select * from l where tenant = 1 and id < 4) l left join o on l.orderid = o.id and o.id = 9 order by l.id", "-/1 -/3")]
    [DataRow("select count(*) from (select * from l where tenant = 1) l full join o on l.orderid = o.id where o.id = 9 or o.id is null", "5")]
    [DataRow("select count(*) from o join (select * from l where tenant = 1) l on l.orderid = o.id", "998")]
    [DataRow("select o.id, s.k from o join (select * from small where k > 0) s on s.k = o.id where o.id = 9", "9/9")]
    public void WhatTheKeysCantReduce_IsReadWhole(string query, string rows)
    {
        var (trace, read) = Run(query, "create table small (k int); insert small select value from generate_series(1, 200)");
        AreEqual(rows, read);
        IsFalse(trace.Exists(static step => step.StartsWith("KeyReduction(", StringComparison.Ordinal)), string.Join(' ', trace));
    }

    /// <summary>The keys and the join take one reading of the partner: its rows are locked, waited for and counted once.</summary>
    [TestMethod]
    public void ThePartner_IsReadOnce()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = Setup;
        _ = command.ExecuteNonQuery();
        command.CommandText = """
            select o.x, l.id from o left join (select * from l where tenant = 1 and deleted = 0) l on l.orderid = o.id where o.id = 9;
            select range_scan_count + singleton_lookup_count from sys.dm_db_index_operational_stats(db_id(), object_id('o'), 1, null)
            """;
        using var reader = command.ExecuteReader();
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual(1L, reader.GetInt64(0));
    }
}
