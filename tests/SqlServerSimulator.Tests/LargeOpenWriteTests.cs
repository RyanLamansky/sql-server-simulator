using System.Data.Common;

namespace SqlServerSimulator;

/// <summary>
/// Statements beside a transaction holding a great many rows it has deleted or
/// changed: each waits on the keys of its own that the transaction took away,
/// and on no other.
/// </summary>
[TestClass]
public class LargeOpenWriteTests
{
    private const string Table = """
        create table t (id int not null primary key, v int null, s nvarchar(20) not null, d as id * 2, index iv (v), index iu unique (s));
        alter table t set (lock_escalation = disable);
        insert t select value, value, concat('Name', value) from generate_series(1, 3000)
        """;

    // Twice over, since a key is looked for among so many in an index only once that has paid for itself.
    [TestMethod]
    [DataRow("insert t (id, v, s) values (500, 1, 'x')", true)]
    [DataRow("insert t (id, v, s) values (5000, 1, 'NAME500')", true)]
    [DataRow("insert t (id, v, s) values (5000, 1, 'x'); delete t where id = 5000", false)]
    [DataRow("select v from t where id = 500", true)]
    [DataRow("select v from t where id = 2500", false)]
    [DataRow("select v from t where id = cast(500 as bigint)", true)]
    [DataRow("select v from t where id in (2500, 2600, 500)", true)]
    [DataRow("select v from t where id in (2500, 2600, 2700)", false)]
    [DataRow("select v from t where id between 2100 and 2200", false)]
    [DataRow("select v from t where id between 1999 and 2100", true)]
    [DataRow("select v from t with (forceseek) where v = 500", true)]
    [DataRow("select v from t with (forceseek) where v = 2500", false)]
    [DataRow("select v from t with (forceseek) where s = N'name500'", true)]
    [DataRow("select v from t with (forceseek) where s like N'name199%'", true)]
    [DataRow("select v from t with (forceseek) where s like N'name2999%'", false)]
    [DataRow("select v from t with (serializable) where id between 2100 and 2200", false)]
    [DataRow("select v from t with (serializable) where id between 1900 and 2200", true)]
    [DataRow("select top (5) id from t where id > 2000 order by id", false)]
    [DataRow("select top (5) id from t where id > 1000 order by id", true)]
    [DataRow("select sum(v) from t where id between 2001 and 9000", false)]
    [DataRow("select count(*) from t where v between 2001 and 9000", false)]
    [DataRow("select sum(v) from t with (repeatableread) where id between 2001 and 9000", false)]
    [DataRow("select sum(t.v) from t join (values (1)) x (n) on x.n = 1 where t.id between 2001 and 9000", false)]
    [DataRow("select sum(id * len(s)) from t with (index(iv)) where v between 2001 and 9000", false)]
    [DataRow("update t set v = v where id between 2001 and 9000", false)]
    [DataRow("select sum(v) from t where id between 1999 and 9000", true)]
    [DataRow("select sum(v) from t with (forcescan) where id between 2001 and 9000", true)]
    [DataRow("select sum(v) from t with (index(0)) where id between 2001 and 2010", true)]
    [DataRow("select sum(v) from t where id between 2001 and 9000 option (table hint(t, forcescan))", true)]
    [DataRow("select sum(v) from t where id between 2001 and 2010 option (table hint(t, index(0)))", true)]
    [DataRow("select sum(v) from t with (index(1)) where id between 2001 and 9000", false)]
    [DataRow("select sum(v) from t with (forcescan, nolock) where id between 2001 and 9000", false)]
    [DataRow("update t set v = v where id = 500", true)]
    [DataRow("update t set v = v where id = 2500", false)]
    [DataRow("update t set id = 500 where id = 2500", true)]
    [DataRow("delete t where id = 500", true)]
    [DataRow("delete t where id = 2500; insert t (id, v, s) values (2500, 2500, 'Name2500')", false)]
    public void AKeyTakenAway_IsWaitedForAlone(string statement, bool waits)
    {
        foreach (var write in new[] { "delete t where id <= 2000", "update t set id = id + 10000, v = v + 10000, s = concat('moved', id) where id <= 2000" })
        {
            var simulation = new Simulation();
            _ = simulation.ExecuteNonQuery(Table);
            using var writer = simulation.CreateOpenConnection();
            _ = writer.CreateCommand($"begin tran; {write}").ExecuteNonQuery();
            using var other = simulation.CreateOpenConnection();
            _ = other.CreateCommand("set lock_timeout 0").ExecuteNonQuery();
            for (var time = 0; time < 4; time++)
            {
                if (waits)
                    Assert.AreEqual(1222, Assert.Throws<SimulatedSqlException>(() => Drain(other, statement)).Number, write);
                else
                    Drain(other, statement);
            }
            _ = writer.CreateCommand("rollback").ExecuteNonQuery();
            Assert.AreEqual(3000, simulation.ExecuteScalar("select count(*) from t"));
        }
    }

    /// <summary>A transaction that deletes its rows and inserts them again reads them all once, not once for each.</summary>
    [TestMethod]
    [Timeout(20000)]
    public void ReloadInOneTransaction_RunsInLinearTime() =>
        Assert.AreEqual(40000, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key, v int not null); alter table t set (lock_escalation = disable);
            insert t select value, 0 from generate_series(1, 40000);
            begin tran; delete t; insert t select value + 20000, 1 from generate_series(1, 40000); commit;
            select count(*) from t where v = 1
            """));

    private static void Drain(DbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        do
        {
            while (reader.Read())
            {
            }
        }
        while (reader.NextResult());
    }
}
