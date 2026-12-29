using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>SET DATEFORMAT</c> and the numeric date strings it reorders — a sample
/// of a matrix of twenty-three strings under all six orders and five types,
/// probed 2026-09-24 against SQL Server 2025, where every cell matched. Each
/// expected value is real's <c>CONVERT(varchar(10), TRY_CAST(s AS type), 23)</c>,
/// and <c>#</c> is a string it refuses.
/// </summary>
[TestClass]
public sealed class SetDateFormatTests
{
    private static string Read(string order, string text, string type) =>
        (string)new Simulation().ExecuteScalar(
            $"set dateformat {order}; select isnull(convert(varchar(10), try_cast('{text}' as {type}), 23), '#')")!;

    [TestMethod]
    [DataRow("dmy", "12/11/2024", "date", "2024-11-12")]
    [DataRow("dmy", "12/31/2024", "date", "#")]
    [DataRow("dmy", "24-12-11", "date", "2011-12-24")]
    [DataRow("dmy", "1/2/3", "datetime2", "2003-02-01")]
    // A year-first date: year-month-day to the newer types whatever the order,
    // the order's month / day sequence to the legacy pair.
    [DataRow("dmy", "2024-12-11", "date", "2024-12-11")]
    [DataRow("dmy", "2024-12-11", "datetime", "2024-11-12")]
    [DataRow("dmy", "2024-11-12 10:00", "smalldatetime", "2024-12-11")]
    [DataRow("dmy", "2024-11-12T10:00:00", "datetime", "2024-11-12")]
    [DataRow("dmy", "2024-31-12", "datetime", "2024-12-31")]
    [DataRow("dmy", "2024-31-12", "date", "#")]
    // Month names and unseparated digits don't move.
    [DataRow("dmy", "Dec 11 2024", "date", "2024-12-11")]
    [DataRow("dmy", "20241211", "datetime", "2024-12-11")]
    [DataRow("ymd", "12/11/2024", "date", "2024-12-11")]
    [DataRow("ymd", "12.11.24", "date", "2012-11-24")]
    [DataRow("ymd", "1/2/3", "date", "2001-02-03")]
    // ydm refuses every form but a four-digit-year-first one to the newer types.
    [DataRow("ydm", "24-12-11", "datetime", "2024-11-12")]
    [DataRow("ydm", "24-12-11", "date", "#")]
    [DataRow("ydm", "12/11/2024", "date", "#")]
    [DataRow("ydm", "12/11/2024", "datetime", "2024-11-12")]
    // A year in the middle: the legacy pair always, the newer types under myd and dym.
    [DataRow("myd", "12-2024-11", "date", "2024-12-11")]
    [DataRow("dym", "12-2024-11", "datetime2", "2024-11-12")]
    [DataRow("mdy", "12-2024-11", "date", "#")]
    [DataRow("dmy", "12-2024-11", "datetime", "2024-11-12")]
    [DataRow("dym", "24-12-11", "date", "2012-11-24")]
    [DataRow("myd", "11-12-24", "date", "2012-11-24")]
    public void NumericDate_ReadsInTheSessionsOrder(string order, string text, string type, string expected)
        => AreEqual(expected, Read(order, text, type));

    [TestMethod]
    public void InvalidOrder_RaisesMsg2741()
        => new Simulation().AssertSqlError("set dateformat xyz", 2741, "SET DATEFORMAT date order 'xyz' is invalid.");

    [TestMethod]
    [DataRow("set dateformat DMY")]
    [DataRow("set dateformat 'dmy'")]
    [DataRow("declare @f varchar(3) = 'dmy'; set dateformat @f")]
    public void Order_TakesANameALiteralOrAVariable(string set)
        => AreEqual("dmy", new Simulation().ExecuteScalar($"{set}; select date_format from sys.dm_exec_sessions where session_id = @@spid"));

    [TestMethod]
    public void Order_RevertsWhenAProcedureOrDynamicSqlReturns()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p as set dateformat dmy");
        AreEqual("mdy", sim.ExecuteScalar("exec p; exec ('set dateformat ymd'); select date_format from sys.dm_exec_sessions where session_id = @@spid"));
    }

    [TestMethod]
    public void Language_SetsTheOrder_UnlessThisBatchSetItFirst()
    {
        using var connection = new Simulation().CreateOpenConnection();
        AreEqual("dmy", connection.CreateCommand("set language british; select date_format from sys.dm_exec_sessions where session_id = @@spid").ExecuteScalar());
        AreEqual("ymd", connection.CreateCommand("set dateformat ymd; set language british; select date_format from sys.dm_exec_sessions where session_id = @@spid").ExecuteScalar());
        AreEqual("mdy", connection.CreateCommand("set language us_english; select date_format from sys.dm_exec_sessions where session_id = @@spid").ExecuteScalar());
    }

    [TestMethod]
    public void SameText_UnderTwoOrders_ReadsEachWay()
    {
        // A cached plan belongs to the order it was parsed under.
        using var connection = new Simulation().CreateOpenConnection();
        const string Query = "select convert(varchar(10), cast('01/02/2024' as datetime), 23)";
        AreEqual("2024-01-02", connection.CreateCommand(Query).ExecuteScalar());
        AreEqual("2024-01-02", connection.CreateCommand(Query).ExecuteScalar());
        _ = connection.CreateCommand("set dateformat dmy").ExecuteNonQuery();
        AreEqual("2024-02-01", connection.CreateCommand(Query).ExecuteScalar());
    }

    [TestMethod]
    public void StoredConversions_ReadInTheSessionsOrder()
        => AreEqual("2024-02-01", new Simulation().ExecuteScalar("""
            create table t (d date);
            set dateformat dmy;
            insert t values ('01/02/2024');
            select convert(varchar(10), d, 23) from t
            """));

    /// <summary>
    /// One text run again and again by sessions of two orders in turn, a plan
    /// kept for it, reads its dates by the order of whoever runs it.
    /// </summary>
    [TestMethod]
    [DataRow("select min(id) from t where d = '03/04/2024'")]
    [DataRow("select min(id) from t where d between '03/04/2024' and '03/04/2024'")]
    [DataRow("select min(id) from t where cast(d as date) = '03/04/2024'")]
    [DataRow("select min(id) from t where d >= '03/04/2024' and d < dateadd(day, 1, '03/04/2024')")]
    [DataRow("select min(id) from t where n = '03/04/2024'")]
    [DataRow("select datediff(day, '20240101', '03/04/2024')")]
    [DataRow("select id from w")]
    [DataRow("select id from f()")]
    [DataRow("select dbo.g()")]
    [DataRow("exec p")]
    public void SameText_ReadsByTheOrderOfTheSessionRunningIt(string text)
    {
        var simulation = new Simulation();
        foreach (var statement in (string[])
        [
            "create table t (id int primary key, d datetime not null, n datetime not null, index ix (d))",
            "insert t select value, dateadd(day, value, '20240101'), dateadd(day, value, '20240101') from generate_series(0, 400)",
            "create view w as select id from t where d = '03/04/2024'",
            "create function f() returns table as return select id from t where d = '03/04/2024'",
            "create function g() returns int as begin return (select id from t where d = '03/04/2024') end",
            "create procedure p as select id from t where d = '03/04/2024'",
        ])
        {
            _ = simulation.ExecuteNonQuery(statement);
        }
        using var monthFirst = simulation.CreateOpenConnection();
        using var dayFirst = simulation.CreateOpenConnection();
        _ = dayFirst.CreateCommand("set dateformat dmy").ExecuteNonQuery();
        for (var i = 0; i < 4; i++)
        {
            AreEqual(63, monthFirst.CreateCommand(text).ExecuteScalar());
            AreEqual(93, dayFirst.CreateCommand(text).ExecuteScalar());
        }
        for (var i = 0; i < 2; i++)
        {
            _ = monthFirst.CreateCommand("set dateformat dmy").ExecuteNonQuery();
            AreEqual(93, monthFirst.CreateCommand(text).ExecuteScalar());
            _ = monthFirst.CreateCommand("set dateformat mdy").ExecuteNonQuery();
            AreEqual(63, monthFirst.CreateCommand(text).ExecuteScalar());
        }
    }

    /// <summary>A constraint's date, one text for every session that writes the table, reads by the writer's order too (probed 2026-12-29 against SQL Server 2025).</summary>
    [TestMethod]
    public void CheckConstraint_ReadsByTheWritersOrder()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table u (id int identity primary key, s varchar(10), check (cast(s as date) < '05/01/2024'))").ExecuteNonQuery();
        for (var i = 0; i < 3; i++)
        {
            _ = connection.CreateCommand("set dateformat mdy").ExecuteNonQuery();
            AreEqual(1, connection.CreateCommand("insert u values ('04/03/2024')").ExecuteNonQuery());
            _ = connection.CreateCommand("set dateformat dmy").ExecuteNonQuery();
            AreEqual(547, Throws<SimulatedSqlException>(() => connection.CreateCommand("insert u values ('04/03/2024')").ExecuteNonQuery()).Number);
        }
    }

    /// <summary>Rows read while another session runs statements between them read by their own session's order.</summary>
    [TestMethod]
    public void RowsReadBesideAnotherSession_KeepTheirOrder()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int primary key, s varchar(10) not null, pad char(300) not null); insert t select value, '03/04/2024', 'x' from generate_series(1, 2000)");
        using var monthFirst = simulation.CreateOpenConnection();
        using var dayFirst = simulation.CreateOpenConnection();
        _ = dayFirst.CreateCommand("set dateformat dmy").ExecuteNonQuery();
        for (var run = 0; run < 3; run++)
        {
            using var reader = monthFirst.CreateCommand("select cast(s as datetime), pad from t").ExecuteReader();
            for (var row = 0; reader.Read(); row++)
            {
                AreEqual(new DateTime(2024, 3, 4), reader.GetDateTime(0));
                if (row % 100 == 0)
                    AreEqual(1, dayFirst.CreateCommand("select 1 where '20250101' > cast('13/04/2024' as datetime)").ExecuteScalar());
            }
        }
    }

    /// <summary>Two languages of one date order read month names each in its own.</summary>
    [TestMethod]
    public void SameText_ReadsMonthsInTheSessionsLanguage()
    {
        using var connection = new Simulation().CreateOpenConnection();
        for (var i = 0; i < 3; i++)
        {
            _ = connection.CreateCommand("set language french").ExecuteNonQuery();
            AreEqual(63, connection.CreateCommand("select datediff(day, '20240101', '4 mars 2024')").ExecuteScalar());
            _ = connection.CreateCommand("set language german").ExecuteNonQuery();
            AreEqual(241, Throws<SimulatedSqlException>(() => connection.CreateCommand("select datediff(day, '20240101', '4 mars 2024')").ExecuteScalar()).Number);
        }
    }

    /// <summary>A statement that asks a linked server, whose sessions have an order of their own, goes on reading its dates by its own.</summary>
    [TestMethod]
    [DataRow("select max(month(cast(t.s as date))) from t join zz.simulated.dbo.r r on r.id = t.id")]
    [DataRow("select max(month(cast(t.s as date))) from t where exists (select 1 from zz.simulated.dbo.r r where r.id = t.id)")]
    [DataRow("select max(month(cast(t.s as date))) from t cross join openquery(zz, 'select id from simulated.dbo.r') r")]
    [DataRow("insert got select t.s from t join zz.simulated.dbo.r r on r.id = t.id; select max(month(d)) from got")]
    [DataRow("exec ('select 1') at zz; select month(cast('01/02/2020' as date))")]
    public void StatementReadingALinkedServer_KeepsItsOrder(string statement)
    {
        var remote = new Simulation();
        _ = remote.ExecuteNonQuery("create table r (id int primary key); insert r values (1), (2), (3)");
        var simulation = new Simulation();
        simulation.AddRemoteSimulation("zz", remote);
        using var connection = simulation.CreateOpenConnection();
        _ = connection.CreateCommand("exec sp_addlinkedserver 'zz', 'SQL Server'; exec sp_serveroption 'zz', 'rpc out', 'true'").ExecuteNonQuery();
        _ = connection.CreateCommand("create table t (id int primary key, s varchar(10)); insert t values (1, '01/02/2020'), (2, '01/02/2020'), (3, '01/02/2020'); create table got (d date); set dateformat dmy").ExecuteNonQuery();
        using var reader = connection.CreateCommand(statement).ExecuteReader();
        var last = 0;
        do
        {
            while (reader.Read())
                last = reader.GetInt32(0);
        }
        while (reader.NextResult());
        AreEqual(2, last);
    }
}
