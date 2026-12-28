using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary><c>ADD</c> / <c>DROP SENSITIVITY CLASSIFICATION</c> and <c>sys.sensitivity_classifications</c>, probed 2026-12-28 against SQL Server 2025.</summary>
[TestClass]
public sealed class SensitivityClassificationTests
{
    private static Simulation Seeded()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int, a varchar(10), b int, c as a + 'x', [d e] int); create table t2 (a int)",
            "create view v as select a from t");
        return simulation;
    }

    private static object? Rows(Simulation simulation) => simulation.ExecuteScalar("""
        select string_agg(concat_ws('|', object_name(major_id), col_name(major_id, minor_id), isnull(label, '-'), isnull(label_id, '-'), isnull(information_type, '-'), isnull(information_type_id, '-'), isnull(rank, -1), isnull(rank_desc, '-')), ',')
            within group (order by major_id, minor_id)
        from sys.sensitivity_classifications where class = 1 and class_desc = 'OBJECT_OR_COLUMN'
        """);

    [TestMethod]
    public void AColumnHasTheLastOneGiven()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "add sensitivity classification to dbo.t.a with (label = 'Confidential', information_type = 'Financial')",
            "add sensitivity classification to t.b, dbo.t2.a with (label = 'L', label_id = '1', information_type = N'T', information_type_id = '2', rank = high)",
            "add sensitivity classification to dbo.t.[d e] with (rank = none)");
        AreEqual("t|a|Confidential|-|Financial|-|-1|-,t|b|L|1|T|2|30|HIGH,t|d e|-|-|-|-|0|NONE,t2|a|L|1|T|2|30|HIGH", Rows(simulation));
        _ = simulation.ExecuteNonQuery("add sensitivity classification to t.b with (rank = low)");
        _ = simulation.ExecuteNonQuery("drop sensitivity classification from t.a, t.id, dbo.t2.a");
        AreEqual("t|b|-|-|-|-|10|LOW,t|d e|-|-|-|-|0|NONE", Rows(simulation));
    }

    [TestMethod]
    [DataRow("t.c with (label = 'x')", 16111, "Sensitivity classification operations cannot be used on computed column 'c'.")]
    [DataRow("dbo.t.nosuch with (label = 'x')", 16109, "Column 'nosuch' was not found in table 't' or you do not have permission to access it.")]
    [DataRow("dbo.nosuch.a with (label = 'x')", 16108, "Table 'nosuch' was not found or you do not have permission to access it.")]
    [DataRow("nosuch.t.a with (label = 'x')", 16107, "Schema 'nosuch' was not found or you do not have permission to access it.")]
    [DataRow("dbo.v.a with (label = 'x')", 16116, "Object 'v' is not a table.")]
    [DataRow("#t.a with (label = 'x')", 16108, "Table '#t' was not found or you do not have permission to access it.")]
    [DataRow("t with (label = 'x')", 16103, "Sensitivity classification is not supported for the specified object.")]
    [DataRow("simulated.dbo.t.a with (label = 'x')", 16110, "Specification of database part of object name is not supported.")]
    [DataRow("t.a with (label = 'x', label = 'y')", 16104, "Sensitivity classification option 'LABEL' was repeated.")]
    [DataRow("t.a with (rank = nosuch)", 16114, "Sensitivity rank must be one of the following: NONE, LOW, MEDIUM, HIGH, CRITICAL.")]
    [DataRow("t.a with (rank = 'high')", 16113, "Sensitivity rank must not be provided as string.")]
    [DataRow("t.a with (label = '')", 16106, "Option 'LABEL' is empty.")]
    [DataRow("t.a with (nosuch = 'x')", 16101, "Option 'nosuch' is not supported for sensitivity classification.")]
    [DataRow("t.a with (label = null)", 156, "Incorrect syntax near the keyword 'null'.")]
    [DataRow("t.a with ()", 102, "Incorrect syntax near ')'.")]
    [DataRow("t.a", 102, "Incorrect syntax near 'a'.")]
    public void Refused(string rest, int number, string message)
        => Seeded().AssertSqlError($"add sensitivity classification to {rest}", number, message);

    [TestMethod]
    public void OneColumnMissing_LeavesTheOthersAsTheyWere()
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery("add sensitivity classification to t.a with (label = 'x')");
        _ = simulation.AssertSqlError("add sensitivity classification to t.a, t.nosuch with (label = 'y')", 16109);
        _ = simulation.AssertSqlError("drop sensitivity classification from t.a, t.nosuch", 16109);
        AreEqual("t|a|x|-|-|-|-1|-", Rows(simulation));
    }

    /// <summary>It stays with its column through a change of type and a rename, and goes with it, and a rollback puts back what was.</summary>
    [TestMethod]
    public void ItIsTheColumns()
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "add sensitivity classification to t.a, t.b with (label = 'x')",
            "alter table t drop column c, b; alter table t alter column a varchar(20)",
            "exec sp_rename 'dbo.t.a', 'aa', 'column'",
            "begin tran; add sensitivity classification to t.aa, t.id with (label = 'y'); rollback",
            "begin tran; drop sensitivity classification from t.aa; rollback");
        AreEqual("t|aa|x|-|-|-|-1|-", Rows(simulation));
    }

    [TestMethod]
    public void ARestoredDatabase_HasThem()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create database d",
            "use d; create table t (a int, [b]]c] int); add sensitivity classification to t.a, t.[b]]c] with (label = 'it''s', information_type_id = 'i', rank = critical)",
            "use master; backup database d to disk = 'd.bak'; drop database d; restore database d from disk = 'd.bak'");
        AreEqual("1 it's i 40|2 it's i 40", simulation.ExecuteScalar("select string_agg(concat_ws(' ', minor_id, label, information_type_id, rank), '|') within group (order by minor_id) from d.sys.sensitivity_classifications"));
    }

    /// <summary>Real takes a DDL trigger for the statements' events and fires none.</summary>
    [TestMethod]
    [DataRow("add_sensitivity_classification, drop_sensitivity_classification, alter_table")]
    [DataRow("ddl_database_level_events")]
    public void NoDdlTriggerFires(string events)
    {
        var simulation = Seeded();
        simulation.ExecuteBatches(
            "create table l (e varchar(60))",
            $"create trigger tr on database for {events} as insert l values (eventdata().value('(/EVENT_INSTANCE/EventType)[1]', 'varchar(60)'))",
            "add sensitivity classification to t.a with (label = 'x'); drop sensitivity classification from t.a; alter table t2 add b int");
        AreEqual("ALTER_TABLE", simulation.ExecuteScalar("select string_agg(e, ',') from l"));
    }

    /// <summary>Neither needs a semicolon ahead of it.</summary>
    [TestMethod]
    [DataRow("add sensitivity classification to t.a with (label = 'x') add sensitivity classification to t.b with (label = 'y')")]
    [DataRow("select 1 as x add sensitivity classification to t.a with (label = 'x') drop sensitivity classification from t.id add sensitivity classification to t.b with (label = 'y')")]
    [DataRow("declare @i int = 0 add sensitivity classification to t.a with (label = 'x') begin tran add\n sensitivity classification to t.b with (label = 'y') commit")]
    [DataRow("exec('create procedure p as add sensitivity classification to t.a with (label = ''x'') add sensitivity classification to t.b with (label = ''y'')') exec p")]
    public void FollowsAStatementWithNoSemicolon(string sql)
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery(sql);
        AreEqual("t|a|x|-|-|-|-1|-,t|b|y|-|-|-|-1|-", Rows(simulation));
    }

    /// <summary>A label keeps characters its literal's code page has none of.</summary>
    [TestMethod]
    public void ALabelIsUnicode()
    {
        var simulation = Seeded();
        _ = simulation.ExecuteNonQuery("add sensitivity classification to t.a with (label = 'Ω''☃', information_type = N'é')");
        AreEqual("t|a|Ω'☃|-|é|-|-1|-", Rows(simulation));
    }

    /// <summary>A classification masks nothing, and takes nothing from the mask of a column beside it or of its own.</summary>
    [TestMethod]
    [DataRow("a", "one")]
    [DataRow("a + 'x'", "onex")]
    [DataRow("m", "xxxx")]
    [DataRow("mc", "tXXX@XXXX.com")]
    [DataRow("nullif(a, m)", "xxxx")]
    [DataRow("nullif(m, a)", "xxxx")]
    [DataRow("case when id = 1 then mc else a end", "tXXX@XXXX.com")]
    [DataRow("case when id = 2 then a else m end", "xxxx")]
    [DataRow("concat(a, m)", "xxxx")]
    [DataRow("(select a from t)", "one")]
    [DataRow("max(a) over ()", "one")]
    [DataRow("(select top 1 v from (select a, m from t) p unpivot (v for n in (a, m)) u)", "xxxx")]
    [DataRow("(select top 1 v from (select a, a as aa from t) p unpivot (v for n in (a, aa)) u)", "one")]
    public void BesideAMask(string expression, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int, a varchar(20), m varchar(20) masked with (function = 'default()'), mc varchar(20) masked with (function = 'email()'))",
            "insert t values (1, 'one', 'two', 'three@four.com')",
            "add sensitivity classification to t.a, t.mc with (label = 'L')",
            "create user u without login; grant select on t to u");
        AreEqual(expected, simulation.ExecuteScalar($"execute as user = 'u'; select {expression} from t"));
    }

    /// <summary>The recursive member that brings a classified column masks no column of the CTE beside a masked one.</summary>
    [TestMethod]
    [DataRow("x", "oneone")]
    [DataRow("y", "xxxx")]
    public void InARecursiveCte_BesideAMask(string column, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a varchar(20), m varchar(20) masked with (function = 'default()'))",
            "insert t values ('one', 'two')",
            "add sensitivity classification to t.a with (label = 'L')",
            "create user u without login; grant select on t to u");
        AreEqual(expected, simulation.ExecuteScalar($"""
            execute as user = 'u';
            with r as (select a as x, m as y, 0 as l from t union all select cast(r.x + t.a as varchar(20)), r.y, l + 1 from r cross join t where l < 1)
            select {column} from r where l = 1
            """));
    }
}
