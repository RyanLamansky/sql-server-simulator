using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Composable DML: an <c>INSERT … SELECT</c> reading the rows a nested
/// <c>INSERT</c>, <c>UPDATE</c>, <c>DELETE</c> or <c>MERGE</c> sends through
/// its <c>OUTPUT</c>. Every expectation probed 2026-10-26 against SQL Server
/// 2025.
/// </summary>
[TestClass]
public sealed class ComposableDmlTests
{
    private const string Tables = """
        create table t (a int primary key, b int);
        create table h (a int, act nvarchar(10));
        insert t values (1, 10), (2, 20), (3, 30), (5, 50);
        """;

    [TestMethod]
    public void Merge_SendsItsActions_AndRowCountIsTheOuterInserts()
        => AreEqual("2|1UPDATE,4INSERT", new Simulation().ExecuteScalar(Tables + """
            insert h (a, act) select x.a, x.act from (merge t using (values (4, 40), (1, 11)) s (a, b) on t.a = s.a
                when matched then update set b = s.b when not matched then insert values (s.a, s.b) output inserted.a, $action) x (a, act);
            select concat(@@rowcount, '|', (select string_agg(concat(a, act), ',') within group (order by a) from h))
            """));

    [TestMethod]
    public void Merge_OverTablesItsBatchCreates()
        => AreEqual(2, new Simulation().ExecuteScalar(Tables + """
            create table m (a int primary key);
            insert h (a, act) select x.a, x.act from (merge m using (values (1), (2)) s (a) on m.a = s.a when not matched then insert values (s.a) output inserted.a, $action) x (a, act);
            select count(*) from h where act = 'INSERT'
            """));

    [TestMethod]
    public void Delete_WritesEveryRow_WhileTheOuterWhereFiltersWhatItInserts()
        => AreEqual("1|0|5", new Simulation().ExecuteScalar(Tables + """
            insert h select d.a, 'del' from (delete t output deleted.a where a >= 3) d where d.a > 3;
            select concat(@@rowcount, '|', (select count(*) from t where a >= 3), '|', (select a from h))
            """));

    [TestMethod]
    public void Update_FeedsExpressionsAndAColumnAliasList()
        => AreEqual("100upd|11", new Simulation().ExecuteScalar(Tables + """
            insert h (a, act) select u.a * 100, u.note from (update t set b = b + 1 output inserted.a, 'upd' as note where a = 1) u;
            select concat((select concat(a, act) from h), '|', (select b from t where a = 1))
            """));

    [TestMethod]
    public void IdentityFunctions_WhereBothDraw_ReportTheOuterInsert()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int primary key); create table n (id int identity(7, 1), a int); create table audit (id int identity(100, 1), a int)");
        AreEqual("|1", sim.ExecuteScalar("insert audit (a) select i.a from (insert t output inserted.a values (1)) i; select concat(scope_identity(), '|', @@rowcount)"));
        AreEqual("101|101", sim.ExecuteScalar("insert audit (a) select i.id from (insert n (a) output inserted.id values (2)) i; select concat(scope_identity(), '|', @@identity)"));
    }

    [TestMethod]
    public void TheOuterInsertsFailure_RollsTheNestedWriteBack()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Tables + "create table pk (a int primary key); insert pk values (1)");
        _ = sim.AssertSqlError("insert pk select u.a from (update t set b = 999 output inserted.a where a = 1) u", 2627);
        AreEqual(10, sim.ExecuteScalar("select b from t where a = 1"));
    }

    [TestMethod]
    public void EachExecution_RunsTheNestedWriteAgain()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Tables);
        using var connection = sim.CreateOpenConnection();
        for (var i = 0; i < 3; i++)
            _ = connection.CreateCommand("insert h (a) select d.a from (delete top (1) t output deleted.a) d").ExecuteNonQuery();
        AreEqual("3|1", sim.ExecuteScalar("select concat((select count(*) from h), '|', (select count(*) from t))"));
    }

    [TestMethod]
    public void Variables_AWithPrefix_AndATableVariableTarget()
        => AreEqual("1|2", new Simulation().ExecuteScalar(Tables + """
            declare @v int = 1;
            declare @t table (a int);
            with c as (select 1 x) insert h (a, act) select d.a, 'var' from (delete t output deleted.a where a = @v) d where d.a = @v;
            insert @t select d.a from (update t set b = b output deleted.a where a in (2, 3)) d;
            select concat((select count(*) from h where act = 'var'), '|', (select count(*) from @t))
            """));

    [TestMethod]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a) d join t on 1 = 1", 10727)]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a) d cross apply (select 1 y) z", 10727)]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a) d, t", 10727)]
    [DataRow("insert h select distinct d.a, 'x' from (delete t output deleted.a) d", 10722)]
    [DataRow("insert h select top 1 d.a, 'x' from (delete t output deleted.a) d", 10717)]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a) d order by d.a", 10717)]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a) d group by d.a", 10717)]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a) d where d.a > 0 having 1 = 1", 10717)]
    [DataRow("insert h select max(d.a), 'x' from (delete t output deleted.a) d", 5322)]
    [DataRow("insert h select row_number() over (order by d.a), 'x' from (delete t output deleted.a) d", 5329)]
    [DataRow("insert h select d.a, (select 'x') from (delete t output deleted.a) d", 5323)]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a) d where d.a in (select a from t)", 5323)]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a) d union all select 1, 'z'", 10732)]
    [DataRow("insert h select d.a, 'x' from (delete t where a = 2) d", 10716)]
    [DataRow("insert h select d.a, 'x' from (delete t output deleted.a into h (a) where a = 2) d", 10716)]
    [DataRow("insert h select x.a, 'x' from (insert t (a, b) output inserted.a select y.a + 10, 0 from (delete t output deleted.a) y) x", 10731)]
    [DataRow("select * from (delete t output deleted.a) d", 10729)]
    public void TheOuterQuery_IsRefusedWhatRealRefuses(string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Tables);
        _ = sim.AssertSqlError(statement, number);
        AreEqual(4, sim.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    [DataRow("insert t (a, b) output inserted.a select 50, 0 union all select 60, 0", "50,60")]
    [DataRow("insert t (a, b) output inserted.a select 50, 0 except select 60, 0", "50")]
    [DataRow("insert t (a, b) output inserted.a select 50, 0", "50")]
    public void AnInsertsSource_EndsWithTheParenthesis(string nested, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar(Tables + $"create table g (a int); insert g select d.a from ({nested}) d; select string_agg(a, ',') within group (order by a) from g"));

    [TestMethod]
    [DataRow("delete t output deleted.a option (recompile)")]
    [DataRow("insert t (a, b) output inserted.a select 5, 0 option (maxdop 1)")]
    [DataRow("merge t using (select 9 a) s on t.a = s.a when matched then delete output deleted.a option (recompile)")]
    public void AnOptionClause_IsRefused(string nested)
        => _ = new Simulation().AssertSqlError(Tables + $"create table g (a int); insert g select d.a from ({nested}) d (a)", 10718);

    [TestMethod]
    [DataRow("create table g (a int); exec('create trigger tr on g after insert as begin declare @x int = 1 end')", "insert g select d.a from (delete t output deleted.a) d", 355)]
    [DataRow("create table p (a int primary key); create table g (a int references p(a))", "insert g select d.a from (delete t output deleted.a) d", 356)]
    [DataRow("create table g (a int primary key); create table c (a int references g(a))", "insert g select d.a from (delete t output deleted.a) d", 356)]
    public void ATargetWithATriggerOrAForeignKey_IsRefused(string setup, string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Tables + setup);
        _ = sim.AssertSqlError(statement, number);
        AreEqual(4, sim.ExecuteScalar("select count(*) from t"));
    }

    /// <summary>
    /// The nested statement's table may have triggers, which fire once the
    /// outer <c>INSERT</c> has written, over the rows the nested statement
    /// wrote and with the outer one's row count (probed 2026-12-27 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("after", "delete t output deleted.a where a < 3", "g 2, deleted 2, rows 2, t 2")]
    [DataRow("after", "delete t output deleted.a where a = 99", "g 0, deleted 0, rows 0, t 4")]
    [DataRow("instead of", "delete t output deleted.a where a < 3", "g 2, deleted 2, rows 2, t 4")]
    public void TheNestedTablesTriggers_FireAfterTheInsert(string timing, string nested, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            Tables + "create table g (a int); create table l (m varchar(99))",
            $"create trigger tr on t {timing} delete as insert l values (concat('g ', (select count(*) from g), ', deleted ', (select count(*) from deleted), ', rows ', @@rowcount, ', t ', (select count(*) from t)))");
        _ = sim.ExecuteNonQuery($"insert g select d.a from ({nested}) d");
        AreEqual(expected, sim.ExecuteScalar("select string_agg(m, '; ') from l"));
    }

    [TestMethod]
    public void TheNestedTablesTrigger_FailingUndoesBoth()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(Tables + "create table g (a int)", "create trigger tr on t after delete as throw 50001, 'no', 1");
        _ = sim.AssertSqlError("insert g select d.a from (delete t output deleted.a) d", 50001);
        AreEqual("4 0", sim.ExecuteScalar("select concat((select count(*) from t), ' ', (select count(*) from g))"));
    }

    /// <summary>
    /// What the identity functions read after the statement: the nested one's
    /// values, but the <c>INSERT</c>'s where both draw one (probed 2026-12-27
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("n", "delete m output deleted.a", "300")]
    [DataRow("i", "delete m output deleted.a", "300")]
    [DataRow("n", "insert m output inserted.a values (7)", "")]
    [DataRow("i", "insert m output inserted.a values (7)", "")]
    [DataRow("n", "insert j (a) output inserted.a values (7)", "200")]
    [DataRow("i", "insert j (a) output inserted.a values (7)", "100")]
    [DataRow("i", "insert j (a) output inserted.a select 1 where 1 = 0", "300")]
    [DataRow("n", "insert j (a) output inserted.a values (7)", "300", " where d.a = 99")]
    [DataRow("n", "insert j (a) output inserted.a values (7)", "300", " where 1 = 0")]
    public void Identity_AfterTheStatement(string target, string nested, string expected, string where = "")
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table n (a int); create table m (a int); insert m values (1);
            create table i (id int identity(100, 1), a int); create table j (id int identity(200, 1), a int); create table k (id int identity(300, 1), a int);
            insert k values (0); insert {target} (a) select d.a from ({nested}) d{where}; select concat(scope_identity(), '')
            """));

    /// <summary>An <c>INSERT</c> that fails, but in the nested table's trigger, leaves them as they were before it (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select d.a", "7", 547)]
    [DataRow("select 1 / (d.a - 5)", "5", 8134)]
    [DataRow("select d.a", "9", 50001, 100)]
    public void Identity_AfterTheStatementFails(string select, string value, int error, int identity = 300)
        => AreEqual($"{error} {identity}", new Simulation().ExecuteBatchesScalar(
            "create table i (id int identity(100, 1), a int check (a <> 7)); create table j (id int identity(200, 1), a int); create table k (id int identity(300, 1), a int)",
            "create trigger tj on j after insert as if exists (select * from inserted where a = 9) throw 50001, 'no', 1",
            $"""
            insert k values (0); declare @error int; begin try insert i (a) {select} from (insert j (a) output inserted.a values ({value})) d end try begin catch set @error = error_number() end catch;
            select concat(@error, ' ', scope_identity())
            """));

    /// <summary>The nested statement runs though the query around it reads none of its rows (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("where 1 = 0")]
    [DataRow("where null = 1")]
    [DataRow("where @none = 1")]
    [DataRow("where d.a = 99")]
    public void AFilterThatIsNeverTrue_LeavesTheNestedWrite(string where)
        => AreEqual("0 0 0", new Simulation().ExecuteScalar(Tables + $"create table g (a int); declare @none int = 0; insert g select d.a from (delete t output deleted.a) d {where}; select concat(@@rowcount, ' ', (select count(*) from g), ' ', (select count(*) from t))"));

    [TestMethod]
    [DataRow("0")]
    [DataRow("1")]
    public void ATopOfTheInserts_IsRefused(string top)
        => _ = new Simulation().AssertSqlError(Tables + $"create table g (a int); insert top ({top}) g select d.a from (delete t output deleted.a) d", 10717);
}
