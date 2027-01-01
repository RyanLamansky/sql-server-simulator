using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Database snapshots: making one, reading it beside its changed source, what
/// it and its source refuse, and going back to it. All but the way back was
/// probed against SQL Server 2025 on 2027-01-01.
/// </summary>
[TestClass]
public sealed class DatabaseSnapshotTests
{
    private const string Files = "on (name = app, filename = '/var/opt/mssql/data/app.ss')";

    private static Simulation WithSnapshot()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create database app",
            "use app; create table t (id int identity primary key, v varchar(20)); insert t (v) values ('a'), ('b'); exec ('create view w as select * from t')",
            $"create database app_s {Files} as snapshot of app");
        return simulation;
    }

    private static string Rows(Simulation simulation, string database) =>
        (string)simulation.ExecuteScalar($"select isnull(string_agg(concat(id, v), ' ') within group (order by id), '') from {database}.dbo.t")!;

    [TestMethod]
    public void Snapshot_KeepsWhatItsSourceWas()
    {
        var simulation = WithSnapshot();
        _ = simulation.ExecuteNonQuery("use app; insert t (v) values ('c'); update t set v = 'x' where id = 1; drop view w; create table late (a int)");
        AreEqual("1x 2b 3c", Rows(simulation, "app"));
        AreEqual("1a 2b", Rows(simulation, "app_s"));
        AreEqual(2, simulation.ExecuteScalar("select count(*) from app_s.dbo.w"));
        _ = simulation.AssertSqlError("select * from app_s.dbo.late", 208);
        AreEqual("1 1 1 1", simulation.ExecuteScalar("""
            select concat_ws(' ', cast(is_read_only as int), snapshot_isolation_state, case when source_database_id = db_id('app') then 1 end, (select count(*) from sys.master_files where database_id = db_id('app_s') and is_sparse = 1))
            from sys.databases where name = 'app_s'
            """));
    }

    [TestMethod]
    [DataRow("insert app_s.dbo.t (v) values ('x')", 3906)]
    [DataRow("use app_s; create table z (a int)", 3906)]
    [DataRow("use app_s; drop table t", 3906)]
    [DataRow("drop database app", 3709)]
    [DataRow("exec sp_detach_db 'app'", 3709)]
    [DataRow("exec sp_detach_db 'app_s'", 3706)]
    [DataRow("alter database app_s set read_write", 5093)]
    [DataRow("alter database app_s set offline", 5093)]
    [DataRow("alter database app_s modify name = other", 902)]
    [DataRow("backup database app_s to disk = 'x'", 3002)]
    [DataRow("backup database app to disk = 'x'; restore database app from disk = 'x' with replace", 3709)]
    [DataRow("create database z as snapshot of app", 5127)]
    [DataRow("create database z on (name = app) as snapshot of app", 1036)]
    [DataRow("create database z on (name = app, filename = '/z.ss', size = 10) as snapshot of app", 1815)]
    [DataRow("create database z on (name = app, filename = '/z.ss') log on (name = app_log, filename = '/y.ss') as snapshot of app", 1815)]
    [DataRow("create database z on (name = app, filename = '/z.ss'), (name = app_log, filename = '/y.ss') as snapshot of app", 5114)]
    [DataRow("create database z on (name = app, filename = '/z.ss'), (name = app, filename = '/y.ss') as snapshot of app", 5104)]
    [DataRow("create database z on (name = app, filename = '/z.ss') collate Latin1_General_BIN2 as snapshot of app", 1825)]
    [DataRow("create database z on (name = app, filename = 'z.ss') as snapshot of app", 5105)]
    [DataRow("create database z on (name = app, filename = '/var/opt/mssql/data/app.ss') as snapshot of app", 1823)]
    [DataRow("create database z on (name = app, filename = '/z.ss') as snapshot of app_s", 1821)]
    [DataRow("create database z on (name = master, filename = '/z.ss') as snapshot of master", 1816)]
    [DataRow("create database z on (name = app, filename = '/z.ss') as snapshot of nosuch", 911)]
    [DataRow("create database app_s on (name = app, filename = '/z.ss') as snapshot of app", 1801)]
    [DataRow("begin tran; create database z on (name = app, filename = '/z.ss') as snapshot of app", 226)]
    public void Refused(string statement, int number)
        => AreEqual(number, WithSnapshot().AssertSqlError(statement, number).Errors[0].Number);

    [TestMethod]
    public void OfflineSource_TakesItsSnapshotAlong()
    {
        var simulation = WithSnapshot();
        _ = simulation.ExecuteNonQuery("use master; alter database app set offline");
        Contains("'app'", simulation.AssertSqlError("use master; select * from app_s.dbo.t", 942).Message);
        _ = simulation.ExecuteNonQuery("use master; alter database app set online");
        AreEqual("1a 2b", Rows(simulation, "app_s"));
    }

    [TestMethod]
    [DataRow("insert app.dbo.t (v) values ('c'); delete app.dbo.t where id = 1")]
    [DataRow("use app; drop view w; alter table t add z int; create table late (a int); insert t (v) values ('c')")]
    public void GoingBack_RestoresRowsAndDefinitions(string changes)
    {
        var simulation = WithSnapshot();
        foreach (var name in (string[])["app_s", "'app_s'"])
        {
            _ = simulation.ExecuteNonQuery(changes);
            _ = simulation.ExecuteNonQuery($"use master; restore database app from database_snapshot = {name}");
            AreEqual("1a 2b", Rows(simulation, "app"));
            AreEqual("1a 2b", Rows(simulation, "app_s"));
            AreEqual(2, simulation.ExecuteScalar("select count(*) from app.dbo.w"));
            AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('app.dbo.late')"));
            _ = simulation.AssertSqlError("drop database app", 3709);
        }
        _ = simulation.ExecuteNonQuery("insert app.dbo.t (v) values ('d')");
        AreEqual("1a 2b 3d", Rows(simulation, "app"));
        AreEqual("R", simulation.ExecuteScalar("select top 1 restore_type from msdb.dbo.restorehistory"));
    }

    [TestMethod]
    [DataRow("restore database app from database_snapshot = nosuch", 3137)]
    [DataRow("restore database nosuch from database_snapshot = app_s", 3137)]
    [DataRow("create database z on (name = app, filename = '/z.ss') as snapshot of app; restore database app from database_snapshot = app_s", 3137)]
    [DataRow("restore database app from database_snapshot = app_s with recovery", 4355)]
    [DataRow("use app; restore database app from database_snapshot = app_s", 3102)]
    [DataRow("begin tran; restore database app from database_snapshot = app_s", 3021)]
    public void GoingBack_Refused(string statement, int number)
        => _ = WithSnapshot().AssertSqlError(statement, number);

    [TestMethod]
    public void DropDatabase_GoesOnPastOneItCannotDrop()
    {
        var simulation = WithSnapshot();
        _ = simulation.ExecuteNonQuery("create database other");
        AreEqual("3709 3701", string.Join(' ', TestHelpers.Numbers(simulation.AssertSqlError("drop database app, nosuch, other", 3709))));
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select db_id('other')"));
        _ = simulation.ExecuteNonQuery("use master; drop database app_s, app");
    }
}
