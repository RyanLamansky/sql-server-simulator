using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// The <c>$IDENTITY</c> and <c>$ROWGUID</c> pseudo-columns: a bare token, in
/// any case, reads the source's identity column or <c>ROWGUIDCOL</c> and
/// names the result after it — through a view or CTE that passes it straight
/// through, but never a derived table — while a delimited <c>[$identity]</c>
/// is an ordinary name (probed 2026-10-06 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class IdentityPseudoColumnTests
{
    private static Simulation WithTable()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table t (id int identity(5, 1), v int); insert t (v) values (1), (2)");
        return sim;
    }

    [TestMethod]
    public void Identity_ReadsTheIdentityColumn()
    {
        var sim = WithTable();
        using var reader = sim.ExecuteReader("select $identity, $IDENTITY + 1 as x from t order by $identity");
        AreEqual("id", reader.GetName(0));
        IsTrue(reader.Read());
        AreEqual(5, reader.GetInt32(0));
        AreEqual(6, reader.GetInt32(1));
        CollectionAssert.AreEqual(new[] { false, true }, sim.ColumnNullability("select $identity, $identity + 1 from t"));
    }

    [TestMethod]
    [DataRow("select t.$identity from t where $identity > 5", 6)]
    [DataRow("select x.$identity from t x where x.$identity = 6", 6)]
    [DataRow("with c as (select id as k from t) select max($identity) from c", 6)]
    [DataRow("declare @t table (id int identity(3, 1), v int); insert @t (v) values (4); select $identity from @t", 3)]
    [DataRow("select count(*) from t group by $identity having $identity = 5", 1)]
    public void Identity_ResolvesAcrossShapes(string sql, int expected)
        => AreEqual(expected, WithTable().ExecuteScalar(sql));

    [TestMethod]
    public void Identity_ThroughAView()
    {
        var sim = WithTable();
        sim.ExecuteBatches("create view v as select id, v from t");
        AreEqual(6, sim.ExecuteScalar("select max($identity) from v"));
    }

    [TestMethod]
    [DataRow("select $identity from (select id from t) d")]
    [DataRow("select d.$identity from (select * from t) d")]
    [DataRow("select [$identity] from t")]
    [DataRow("with c as (select id + 0 as id from t) select $identity from c")]
    public void Identity_Msg207WhereNothingCarriesIt(string sql)
        => WithTable().AssertSqlError(sql, 207, "Invalid column name '$identity'.");

    [TestMethod]
    public void Identity_TableWithoutOne_Msg207AsWritten()
        => AssertSqlError("create table u (v int); select $IDENTITY from u", 207, "Invalid column name '$IDENTITY'.");

    [TestMethod]
    public void Identity_TwoSourcesCarryingOne_Msg209()
    {
        var sim = WithTable();
        sim.ExecuteBatches("create table u (id2 bigint identity, w int); insert u (w) values (2)");
        _ = sim.AssertSqlError("select $identity from t cross join u", 209);
        AreEqual(5, sim.ExecuteScalar("select min($identity) from t cross join (select 1 z) x"));
    }

    [TestMethod]
    public void Identity_InWritesAndOutput()
    {
        var sim = WithTable();
        AreEqual(7, sim.ExecuteScalar("insert t (v) output inserted.$identity values (3)"));
        _ = sim.ExecuteNonQuery("update t set v = 9 where $identity = 5; delete t where $identity = 6");
        AreEqual("5:9,7:3", sim.ExecuteScalar("select string_agg(concat(id, ':', v), ',') within group (order by id) from t"));
    }

    [TestMethod]
    public void RowGuid_ReadsTheRowGuidColumn()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create table g (k uniqueidentifier rowguidcol default '00000000-0000-0000-0000-000000000001', v int); insert g (v) values (1)");
        using var reader = sim.ExecuteReader("select $rowguid, $ROWGUID from g");
        AreEqual("k", reader.GetName(0));
        IsTrue(reader.Read());
        AreEqual(new Guid("00000000-0000-0000-0000-000000000001"), reader.GetGuid(1));
        _ = sim.AssertSqlError("create table h (v int); select $rowguid from h", 207);
    }

    /// <summary><c>IDENTITYCOL</c> and <c>ROWGUIDCOL</c>, the older spellings, are keywords, so only a delimited name is a column called that (probed 2026-12-31 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select identitycol from t where IDENTITYCOL > 5", 6)]
    [DataRow("select x.identitycol + 1 from t x where x.identitycol = 6", 7)]
    [DataRow("select max(IdentityCol) from t", 6)]
    [DataRow("select v from t order by identitycol desc", 2)]
    [DataRow("update t set v = 9 where identitycol = 5; select v from t where id = 5", 9)]
    [DataRow("select count(rowguidcol) from g", 1)]
    [DataRow("select a.v from g a join g b on a.rowguidcol = b.rowguidcol", 3)]
    public void OlderSpellings_ReadTheSameColumns(string sql, int expected)
    {
        var simulation = WithTable();
        simulation.ExecuteBatches("create table g (k uniqueidentifier rowguidcol default newid(), v int); insert g (v) values (3)");
        AreEqual(expected, simulation.ExecuteScalar(sql));
    }

    [TestMethod]
    public void OlderSpellings_NameTheirColumn()
    {
        using var reader = WithTable().ExecuteReader("select identitycol from t");
        AreEqual("id", reader.GetName(0));
        WithTable().AssertSqlError("select [identitycol] from t", 207, "Invalid column name 'identitycol'.");
        WithTable().AssertSqlError("select identitycol from (select id from t) d", 207, "Invalid column name 'identitycol'.");
        WithTable().AssertSqlError("select rowguidcol from t", 207, "Invalid column name 'rowguidcol'.");
    }

    /// <summary>
    /// Either is read through whatever passes it straight through, in every
    /// clause of a write too, and two passing one are ambiguous (probed
    /// 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select count(rowguidcol) from v", 2)]
    [DataRow("select count($rowguid) from w", 2)]
    [DataRow("with c as (select * from v) select count(rowguidcol) from c", 2)]
    [DataRow("update v set n = 1 where identitycol = 1; select @@rowcount", 1)]
    [DataRow("delete v where rowguidcol is not null; select @@rowcount", 2)]
    [DataRow("with c as (select * from g) update c set n = 1 where $rowguid is not null; select @@rowcount", 2)]
    [DataRow("merge g using (select 1 x) s on identitycol = s.x when matched then update set n = 3; select @@rowcount", 1)]
    [DataRow("merge g t using v s on t.id = s.id and s.rowguidcol is not null when matched and t.identitycol = 2 then delete; select @@rowcount", 1)]
    [DataRow("declare @o table (o int); merge g t using (select 1 x) s on t.id = s.x when matched then delete output deleted.identitycol into @o; select o from @o", 1)]
    [DataRow("insert g ($rowguid, n) values (null, 3); select n from g where k is null", 3)]
    [DataRow("update g set $rowguid = null; select count(*) from g where k is null", 2)]
    [DataRow("update t set n = (select t.identitycol * 10) from g t; select max(n) from g", 20)]
    [DataRow("update g set n = (select count(*) from g x where x.rowguidcol = g.$rowguid); select max(n) from g", 1)]
    [DataRow("update r set m = (select r.identitycol + 5); select max(n) from g", 7)]
    [DataRow("declare @o table (o int); merge v using (select 2 x) s on v.id = s.x when matched then update set n = 1 output inserted.identitycol into @o; select o from @o", 2)]
    [DataRow("declare @o table (o int); merge r using (select 2 x) s on r.i = s.x when matched then delete output deleted.$identity into @o; select o from @o", 2)]
    [DataRow("declare @o table (o int); delete r output deleted.identitycol into @o where m = 6; select o from @o", 2)]
    [DataRow("declare @o table (o int); update r set m = 1 output inserted.$identity into @o where identitycol = 1; select o from @o", 1)]
    [DataRow("declare @o table (o int); insert r (m) output inserted.$identity into @o values (9); select o from @o", 3)]
    [DataRow("declare @o table (o int); with c as (select id as i, n from g) delete c output deleted.identitycol into @o where n = 5; select o from @o", 1)]
    public void KeyColumns_ReadThroughViewsAndInWrites(string sql, int expected) => AreEqual(expected, WithViews().ExecuteScalar(sql));

    [TestMethod]
    public void TwoPassingARowGuid_AreAmbiguous()
    {
        _ = WithViews().AssertSqlError("select rowguidcol from g a join v b on a.id = b.id", 209);
        _ = WithViews().AssertSqlError("select $rowguid from (select * from g) d", 207);
    }

    private static Simulation WithViews()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table g (id int identity primary key, k uniqueidentifier rowguidcol default newid(), n int); insert g (n) values (5), (6)",
            "create view v as select id, k, n from g",
            "create view w as select k as renamed from v",
            "create view r as select id as i, k as g, n as m from g");
        return simulation;
    }
}
