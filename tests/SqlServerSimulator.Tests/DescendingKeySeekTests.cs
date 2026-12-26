namespace SqlServerSimulator;

/// <summary>
/// A seek of a key that runs down reads it down, and so which rows a TOP
/// without an ORDER BY takes (each probed 2026-12-26 against SQL Server 2025).
/// </summary>
[TestClass]
public class DescendingKeySeekTests
{
    private const string Setup = """
        create table c (id int not null, v int not null, w int not null default 0); create clustered index cx on c (id desc); create index iv on c (v desc);
        insert c (id, v) select value, value from generate_series(1, 3000) order by newid();
        create table u (a int not null, b int not null, primary key clustered (a, b desc)); insert u select value % 3, value from generate_series(1, 3000) order by newid()
        """;

    /// <summary>Of two indexes over the same columns that run opposite ways, a hint says which is read.</summary>
    [TestMethod]
    [DataRow("up", "100,101,102")]
    [DataRow("down", "140,139,138")]
    public void AHintedTwin_ReadsItsOwnWay(string index, string expected)
    {
        foreach (var declared in new[] { "index down (v desc), index up (v)", "index up (v), index down (v desc)" })
        {
            var simulation = new Simulation();
            _ = simulation.ExecuteNonQuery($"create table t (id int not null primary key, v int not null, w int not null default 0, {declared}); insert t (id, v) select value, value from generate_series(1, 300)");
            Assert.AreEqual(expected, simulation.ExecuteScalar($"select string_agg(v, ',') from (select top (3) v from t with (index({index})) where v between 100 and 140) x"), declared);
        }
    }

    /// <summary>Rows sharing a descending key stay in the order they came to it, one whose key was assigned since last (probed 2026-12-26 against SQL Server 2025).</summary>
    [TestMethod]
    public void RowsSharingAKey_KeepTheirOrder()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table s (k int not null, n int not null); create clustered index cs on s (k desc); insert s values (1, 1); insert s values (2, 2); insert s values (1, 3); insert s values (2, 4); insert s values (3, 5); insert s values (2, 6); insert s values (1, 7)");
        const string Read = "select string_agg(n, ',') from (select top (100) n from s where k between {0}) x";
        Assert.AreEqual("5,2,4,6,1,3,7", simulation.ExecuteScalar(string.Format(System.Globalization.CultureInfo.InvariantCulture, Read, "1 and 3")));
        Assert.AreEqual("2,4,6,1,3,7", simulation.ExecuteScalar(string.Format(System.Globalization.CultureInfo.InvariantCulture, Read, "0 and 2")));
        _ = simulation.ExecuteNonQuery("update s set k = 2 where n = 2");
        Assert.AreEqual("5,4,6,2,1,3,7", simulation.ExecuteScalar(string.Format(System.Globalization.CultureInfo.InvariantCulture, Read, "1 and 3")));
    }

    [TestMethod]
    [DataRow("select top (3) id from c where id < 1269", "1268,1267,1266")]
    [DataRow("select top (3) id from c where id between 100 and 110", "110,109,108")]
    [DataRow("select id from c where id between 100 and 104", "104,103,102,101,100")]
    [DataRow("select v from c where v between 100 and 104", "104,103,102,101,100")]
    [DataRow("select id from c where id in (5, 9, 7)", "9,7,5")]
    [DataRow("delete top (3) c output deleted.id where id < 1269", "1268,1267,1266")]
    [DataRow("delete top (3) c output deleted.id where id between 100 and 110", "110,109,108")]
    [DataRow("delete top (2) c output deleted.id where id in (5, 9, 7)", "9,7")]
    [DataRow("update top (3) c set w = 1 output inserted.id where id < 900", "899,898,897")]
    [DataRow("set rowcount 3; delete c output deleted.id where id < 800", "799,798,797")]
    [DataRow("select top (3) b from u where a = 1 and b < 500", "499,496,493")]
    [DataRow("select top (3) b from u where a = 1", "2998,2995,2992")]
    [DataRow("delete top (3) u output deleted.b where a = 1 and b < 500", "499,496,493")]
    [DataRow("delete top (3) u output deleted.b where a = 1", "2998,2995,2992")]
    [DataRow("select top (3) b from u where a > 0", "2998,2995,2992")]
    public void ReadsItDown(string statement, string expected)
    {
        // Whether another session has a write open decides only how the rows are read.
        foreach (var writes in new[] { false, true })
        {
            var simulation = new Simulation();
            _ = simulation.ExecuteNonQuery(Setup);
            using var writer = simulation.CreateOpenConnection();
            if (writes)
                _ = writer.CreateCommand("begin tran; insert c (id, v) values (9000, 9000); insert u values (0, 9000)").ExecuteNonQuery();
            using var connection = simulation.CreateOpenConnection();
            using var command = connection.CreateCommand(statement);
            using var reader = command.ExecuteReader();
            var read = new List<int>();
            while (reader.Read())
                read.Add(reader.GetInt32(0));
            Assert.AreEqual(expected, string.Join(',', read), $"writes {writes}");
        }
    }
}
