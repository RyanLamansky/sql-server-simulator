using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A WHERE's predicates that read no row are tested once, as real's startup
/// filter: where one isn't true, no table is read, whatever the rest would cost,
/// raise or wait for (probed 2026-12-29 against SQL Server 2025). Beside another
/// session's write, <c>tools/concurrency</c>'s <c>startup-filters</c> has more.
/// </summary>
[TestClass]
public sealed class StartupFilterTests
{
    private static Simulation Seeded()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int not null primary key, v int not null, s varchar(9) not null); insert t select value, 0, 'x' from generate_series(1, 200); create table u (id int not null primary key); insert u values (1), (2), (3)",
            "create function dbo.f (@i int) returns int as begin return @i end",
            "create view w as select id, v from t where id > 0");
        return simulation;
    }

    /// <summary>Neither the rows it would wait for nor those whose value can't be converted are met.</summary>
    [TestMethod]
    [DataRow("select count(*) from t where @no = 1 and cast(s as int) = 1", 0)]
    [DataRow("select count(*) from t where cast(s as int) = 1 and @no = 1", 0)]
    [DataRow("select count(*) from t where dbo.f(1) = 0", 0)]
    [DataRow("select count(*) from t where getdate() < '20000101'", 0)]
    [DataRow("select count(*) from t where @null = 1", 0)]
    [DataRow("select count(*) from t where exists (select 1 from u where id = 99)", 0)]
    [DataRow("select count(*) from t where 1 = (select count(*) from u where id = 99)", 0)]
    [DataRow("select count(*) from t where 5 in (select id from u)", 0)]
    [DataRow("select count(*) from u left join t on t.id = u.id where @no = 1", 0)]
    [DataRow("select count(*) from w where @no = 1", 0)]
    [DataRow("select count(*) from (select id from t where @no = 1 union all select id from u where @yes = 1) x", 3)]
    [DataRow("select count(*) from u where exists (select 1 from t where u.id = 77 and t.v = 0)", 0)]
    [DataRow("select count(n) from (select row_number() over (order by v) n from t where @no = 1) x where n < 5", 0)]
    [DataRow("update t set v = 1 where @no = 1; select @@rowcount", 0)]
    [DataRow("update t set v = 1 where v = 0 and @no = 1; select @@rowcount", 0)]
    [DataRow("delete t where @no = 1; select @@rowcount", 0)]
    [DataRow("update t set v = 1 from t join u on u.id = t.id where @no = 1; select @@rowcount", 0)]
    public void NoRowIsRead(string statement, int expected)
    {
        var simulation = Seeded();
        using var writer = simulation.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set v = v where id = 100").ExecuteNonQuery();
        using var connection = simulation.CreateOpenConnection();
        AreEqual(expected, connection.CreateCommand($"set nocount on; set lock_timeout 0; declare @no int = 0, @yes int = 1, @null int; {statement}").ExecuteScalar());
    }

    /// <summary>One that holds leaves the rest of the WHERE to the rows, asked anew by each execution.</summary>
    [TestMethod]
    public void OnesThatHold_LeaveTheRowsToTheRest()
    {
        using var connection = Seeded().CreateOpenConnection();
        AreEqual("0 5 0 5", connection.CreateCommand("""
            declare @on int = 0, @found varchar(20) = '';
            while @on < 4
            begin
                select @found += concat(count(*), ' ') from t where @on % 2 = 1 and id <= 5 and exists (select 1 from u where id = @on % 2);
                set @on += 1
            end;
            select rtrim(@found)
            """).ExecuteScalar());
    }

    /// <summary>What variables and calls answer is asked once, whatever a row then makes of them, and the function called once.</summary>
    [TestMethod]
    [DataRow("declare @m int = 0; select @m = @m + 1 from t where @m < 5; select @m", 200)]
    [DataRow("declare @m int = 0; select @m += 1 from t where id <= 50 and @m < 5 and dbo.f(@m) = 0; select @m", 50)]
    public void WhatHolds_IsAskedOnce(string statement, int expected) => AreEqual(expected, Seeded().ExecuteScalar(statement));

    /// <summary>A subquery that reads the row after all is asked of each, and an OR with a column is no filter of its own.</summary>
    [TestMethod]
    [DataRow("select count(*) from t where exists (select 1 from u where u.id < t.id and u.id > 2)", 197)]
    [DataRow("select count(*) from t where (select max(u.id) from u where u.id <= t.id) = 2", 1)]
    [DataRow("declare @no int = 0; select count(*) from t where @no = 1 or id = 3", 1)]
    [DataRow("select count(*) from t where rand() < 2 and newid() is not null", 200)]
    public void PredicatesThatReadTheRow_AreAskedOfIt(string statement, int expected) =>
        AreEqual(expected, Seeded().ExecuteScalar(statement));

    /// <summary>One that raises is left to the rows, of which there may be none.</summary>
    [TestMethod]
    public void OneThatRaises_RaisesForARow()
    {
        using var connection = Seeded().CreateOpenConnection();
        AreEqual(8134, Throws<SimulatedSqlException>(() => connection.CreateCommand("declare @z int = 0; select count(*) from t where 1 / @z = 1").ExecuteScalar()).Number);
        AreEqual(0, connection.CreateCommand("declare @z int = 0; select count(*) from t where @z = 1 and 1 / @z = 1").ExecuteScalar());
    }
}
