using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Which CHECK constraints an UPDATE is judged by, seen through rows a
/// constraint added WITH NOCHECK let stand: only those reading a column it
/// sets. Every expectation probed 2026-12-30 against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class UntrustedConstraintUpdateTests
{
    private static Simulation WithLegacyRow()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int primary key);
            insert p values (1), (2);
            create table t (id int primary key, a int, b int, c as a * 3 persisted, r rowversion, pid int references p (id) on update cascade);
            insert t (id, a, b, pid) values (1, -1, 1, 1);
            alter table t with nocheck add constraint ca check (a > 0), constraint cc check (c > 0)
            """);
        return sim;
    }

    [TestMethod]
    [DataRow("update t set b = 2")]
    [DataRow("update t set id = 5")]
    [DataRow("update top (1) t set b = 2 from t join p on p.id = t.pid")]
    [DataRow("merge t using (select 1 k) s on t.id = s.k when matched then update set b = 2;")]
    [DataRow("with q as (select b from t) update q set b = 2")]
    [DataRow("declare c cursor for select b from t for update; open c; fetch c; update t set b = 2 where current of c; close c; deallocate c")]
    [DataRow("update p set id = 7 where id = 1")]
    public void SettingAnotherColumn_LeavesAnOldViolationAlone(string update)
        => _ = WithLegacyRow().ExecuteNonQuery(update);

    [TestMethod]
    [DataRow("update t set a = -2")]
    [DataRow("update t set a = a")]
    [DataRow("update t set b = 2, a = a")]
    [DataRow("merge t using (select 1 k) s on t.id = s.k when matched then update set a = -5;")]
    [DataRow("insert t (id, a) values (2, -1)")]
    public void SettingTheColumn_JudgesIt(string write)
        => _ = WithLegacyRow().AssertSqlError(write, 547);

    [TestMethod]
    [DataRow("check (1 = 0)", "b = 2", true)]
    [DataRow("check (dbo.f(a) > 0)", "b = 2", false)]
    [DataRow("check (dbo.f(a) > 0)", "a = -3", true)]
    [DataRow("check (r = 0x01)", "b = 2", true)]
    [DataRow("check (a > 0 or b > 100)", "b = 2", true)]
    [DataRow("check (a > 0 or b > 100)", "b = 200", false)]
    public void AConstraint_IsJudgedByWhatItReads(string constraint, string set, bool refused)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create function dbo.f(@x int) returns int as begin return @x end");
        _ = sim.ExecuteNonQuery($"create table t (a int, b int, r rowversion); insert t (a, b) values (-1, 1); alter table t with nocheck add {constraint}");
        if (refused)
            _ = sim.AssertSqlError($"update t set {set}", 547);
        else
            _ = sim.ExecuteNonQuery($"update t set {set}");
    }

    /// <summary>A nonclustered IGNORE_DUP_KEY key drops a duplicate before anything else of the row is judged, a clustered one after its NULLs.</summary>
    [TestMethod]
    [DataRow("unique", "insert t (k) values (1)", 0)]
    [DataRow("unique", "insert t (k, v) values (1, null), (2, 5)", 1)]
    [DataRow("unique", "insert t (k, v) select 1, null", 0)]
    [DataRow("unique", "insert t (k, v) values (3, null)", 515)]
    [DataRow("primary key", "insert t (k) values (1)", 515)]
    [DataRow("primary key", "insert t (k, v) values (1, null), (2, 5)", 515)]
    public void IgnoreDupKey_AndANull(string key, string insert, int expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (k int not null {key} with (ignore_dup_key = on), v int not null); insert t values (1, 1)");
        if (expected == 515)
            _ = sim.AssertSqlError(insert, 515);
        else
            AreEqual(expected, sim.ExecuteNonQuery(insert));
    }
}
