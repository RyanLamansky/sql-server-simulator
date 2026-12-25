using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Column-level GRANT / DENY enforcement (Msg 230 / 229). A base-table read
/// requires SELECT on every column it touches; a write requires UPDATE on every
/// assigned column and SELECT on every column it reads; a column DENY overrides
/// a table GRANT; a wholly inaccessible object falls back to the object-level
/// Msg 229. INSERT stays object-grain. Probe-confirmed against SQL Server 2025
/// (dbo.col_t with id/a/b/c and the W1–W5 grants).
/// </summary>
[TestClass]
public sealed class ColumnLevelGrantTests
{
    // visuser holds: GRANT SELECT(id), GRANT SELECT(a), DENY SELECT(c),
    // GRANT UPDATE(b) — and no table-level grant.
    private static Simulation Seeded()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.col_t (id int not null, a int, b int, c int)",
            "insert dbo.col_t values (1, 10, 20, 30)",
            "create user u without login",
            "grant select (id) on dbo.col_t to u",
            "grant select (a) on dbo.col_t to u",
            "deny select (c) on dbo.col_t to u",
            "grant update (b) on dbo.col_t to u");
        return sim;
    }

    [TestMethod]
    public void Select_GrantedColumns_Succeed()
    {
        var sim = Seeded();
        AreEqual(1, sim.ExecuteScalar("execute as user = 'u'; select id from dbo.col_t"));
        AreEqual(10, sim.ExecuteScalar("execute as user = 'u'; select a from dbo.col_t"));
    }

    [TestMethod]
    public void Select_UngrantedColumn_Raises230()
    {
        var ex = Seeded().AssertSqlError("execute as user = 'u'; select b from dbo.col_t", 230);
        Contains("SELECT permission was denied on the column 'b'", ex.Message);
        Contains("of the object 'col_t'", ex.Message);
    }

    [TestMethod]
    public void Select_DeniedColumn_Raises230()
    {
        var ex = Seeded().AssertSqlError("execute as user = 'u'; select c from dbo.col_t", 230);
        Contains("column 'c'", ex.Message);
    }

    [TestMethod]
    public void ColumnDeny_BeatsTableGrant()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (a int, b int)",
            "insert dbo.t values (1, 2)",
            "create user u without login",
            "grant select on dbo.t to u",
            "deny select (b) on dbo.t to u");
        // Table grant covers a; the column DENY on b overrides the table grant.
        AreEqual(1, sim.ExecuteScalar("execute as user = 'u'; select a from dbo.t"));
        _ = sim.AssertSqlError("execute as user = 'u'; select b from dbo.t", 230);
    }

    [TestMethod]
    public void SelectStar_OverPartialGrant_Raises230OnFirstOffendingColumn()
    {
        // id (ok), a (ok), b (no SELECT) — b is the first inaccessible column by ordinal.
        var ex = Seeded().AssertSqlError("execute as user = 'u'; select * from dbo.col_t", 230);
        Contains("column 'b'", ex.Message);
    }

    [TestMethod]
    public void CountStar_ChecksEveryColumn_Raises230()
    {
        // COUNT(*) names no column, which real checks as requiring SELECT on all.
        var ex = Seeded().AssertSqlError("execute as user = 'u'; select count(*) from dbo.col_t", 230);
        Contains("column 'b'", ex.Message);
    }

    [TestMethod]
    public void Count_OverGrantedColumn_Succeeds()
    {
        var sim = Seeded();
        AreEqual(1, sim.ExecuteScalar("execute as user = 'u'; select count(id) from dbo.col_t"));
    }

    [TestMethod]
    public void Where_OverDeniedColumn_Raises230()
    {
        var ex = Seeded().AssertSqlError("execute as user = 'u'; select id from dbo.col_t where c = 1", 230);
        Contains("column 'c'", ex.Message);
    }

    [TestMethod]
    public void Where_OverGrantedColumn_Succeeds()
    {
        var sim = Seeded();
        // id and a both granted; a=10 matches the single row.
        AreEqual(1, sim.ExecuteScalar("execute as user = 'u'; select id from dbo.col_t where a = 10"));
    }

    [TestMethod]
    public void ZeroAccess_Raises229_NotColumnLevel()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int, a int)",
            "insert dbo.t values (1, 2)",
            "create user u without login");
        // No grant of any kind — the object-level check fails first (Msg 229),
        // even for an explicit column reference.
        var ex = sim.AssertSqlError("execute as user = 'u'; select id from dbo.t", 229);
        Contains("SELECT permission was denied on the object 't'", ex.Message);
    }

    [TestMethod]
    public void Update_AssignedColumn_Succeeds()
    {
        var sim = Seeded();
        // UPDATE(b) granted; WHERE reads id (granted).
        _ = sim.ExecuteNonQuery("execute as user = 'u'; update dbo.col_t set b = 99 where id = 1");
        AreEqual(99, sim.ExecuteScalar("select b from dbo.col_t where id = 1"));
    }

    [TestMethod]
    public void Update_UnassignedGrantColumn_Raises230()
    {
        // No UPDATE(a) grant — assigning a is denied at column grain.
        var ex = Seeded().AssertSqlError("execute as user = 'u'; update dbo.col_t set a = 99 where id = 1", 230);
        Contains("UPDATE permission was denied on the column 'a'", ex.Message);
    }

    [TestMethod]
    public void Update_SetReadingColumn_RequiresSelectOnIt()
    {
        // SET b = b + 1 reads b; UPDATE(b) is granted but SELECT(b) is not.
        var ex = Seeded().AssertSqlError("execute as user = 'u'; update dbo.col_t set b = b + 1 where id = 1", 230);
        Contains("SELECT permission was denied on the column 'b'", ex.Message);
    }

    [TestMethod]
    public void Update_ConstantSet_NeedsOnlyUpdateOnTarget()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int, b int)",
            "insert dbo.t values (1, 2)",
            "create user u without login",
            "grant update (b) on dbo.t to u");
        // Constant SET, no WHERE — reads nothing, needs only UPDATE(b).
        _ = sim.ExecuteNonQuery("execute as user = 'u'; update dbo.t set b = 5");
        AreEqual(5, sim.ExecuteScalar("select b from dbo.t"));
    }

    [TestMethod]
    public void Delete_WhereOverDeniedColumn_Raises230()
    {
        var ex = Seeded().AssertSqlError("execute as user = 'u'; delete dbo.col_t where c = 1", 230);
        Contains("SELECT permission was denied on the column 'c'", ex.Message);
    }

    [TestMethod]
    public void Insert_WithoutGrant_Raises229_ObjectGrain()
    {
        // INSERT is object-grain: no INSERT grant → Msg 229 on the object.
        var ex = Seeded().AssertSqlError("execute as user = 'u'; insert dbo.col_t (id) values (2)", 229);
        Contains("INSERT permission was denied on the object 'col_t'", ex.Message);
    }

    [TestMethod]
    public void DatabasePermissions_SurfaceMinorId_AndColName()
    {
        var sim = Seeded();
        using var reader = sim.ExecuteReader(
            "select p.minor_id, col_name(p.major_id, p.minor_id), p.state_desc " +
            "from sys.database_permissions p " +
            "where p.major_id = object_id('dbo.col_t') and p.permission_name = 'SELECT' " +
            "order by p.minor_id");
        // GRANT id (1), GRANT a (2), DENY c (4).
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        AreEqual("id", reader.GetString(1));
        AreEqual("GRANT", reader.GetString(2));
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
        AreEqual("a", reader.GetString(1));
        IsTrue(reader.Read());
        AreEqual(4, reader.GetInt32(0));
        AreEqual("c", reader.GetString(1));
        AreEqual("DENY", reader.GetString(2));
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void GrantColumnList_UnknownColumn_Raises4615()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (a int)",
            "create user u without login");
        var ex = sim.AssertSqlError("grant select (nope) on dbo.t to u", 4615);
        Contains("Invalid column name 'nope'", ex.Message);
    }

    [TestMethod]
    public void ColumnGrant_RevealsAllColumnMetadata()
    {
        // A column grant reveals the object object-grain, so
        // sys.columns shows every column (incl. the ungranted / denied ones).
        var sim = Seeded();
        AreEqual(4, sim.ExecuteScalar(
            "execute as user = 'u'; select count(*) from sys.columns where object_id = object_id('dbo.col_t')"));
    }

    // ---- Column list after the object name: GRANT SELECT ON t (cols) ----
    // The alternate placement real SQL Server also accepts; it applies the
    // columns to every permission in the statement.

    [TestMethod]
    public void ColumnListAfterObjectName_Enforces_LikePermissionPlacement()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int, secret int)",
            "insert dbo.t values (7, 8)",
            "create user u without login",
            "grant select on dbo.t (id) to u");
        AreEqual(7, sim.ExecuteScalar("execute as user = 'u'; select id from dbo.t"));
        var ex = sim.AssertSqlError("execute as user = 'u'; select secret from dbo.t", 230);
        Contains("column 'secret'", ex.Message);
    }

    [TestMethod]
    public void ColumnListAfterObjectName_StoredAsMinorIdRows()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int, secret int)",
            "create user u without login",
            "grant select on dbo.t (id) to u");
        AreEqual(1, sim.ExecuteScalar(
            "select count(*) from sys.database_permissions " +
            "where major_id = object_id('dbo.t') and minor_id = 1 and permission_name = 'SELECT'"));
    }

    [TestMethod]
    public void ColumnList_BothPlacements_Raises1019()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (a int, b int)",
            "create user u without login");
        var ex = sim.AssertSqlError("grant select (a) on dbo.t (b) to u", 1019);
        Contains("Invalid column list after object name", ex.Message);
    }

    [TestMethod]
    public void ColumnList_OnSchemaScope_Raises1020()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create user u without login");
        var ex = sim.AssertSqlError("grant select on schema::dbo (a) to u", 1020);
        Contains("Sub-entity lists", ex.Message);
    }

    // ---- Every refusal one statement earns (probed 2026-10-04 against SQL Server 2025) ----

    private static string Numbers(SimulatedSqlException ex) => string.Join(",", ex.Errors.Select(static e => $"{e.Number}"));

    private static Simulation FourColumns(string grants)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table dbo.t (id int, a int, b varchar(10), c int); insert dbo.t values (1, 10, 'x', 100)",
            "create user u without login",
            grants);
        return sim;
    }

    [TestMethod]
    public void SelectStar_ReportsEveryDeniedColumn()
    {
        var ex = FourColumns("grant select (a) on dbo.t to u").AssertSqlError("execute as user = 'u'; select * from dbo.t", 230);
        AreEqual("230,230,230", Numbers(ex));
        AreEqual("id,b,c", string.Join(",", ex.Errors.Select(static e => e.Message.Split('\'')[1])));
    }

    [TestMethod]
    public void UpdateWithWhere_ReportsTheReadThenTheWrite()
    {
        var sim = FourColumns("grant insert on dbo.t to u");
        AreEqual("229,229", Numbers(sim.AssertSqlError("execute as user = 'u'; update dbo.t set a = 1 where id = 1", 229)));
        AreEqual("229,229", Numbers(sim.AssertSqlError("execute as user = 'u'; delete dbo.t where id = 1", 229)));
        AreEqual("229,229", Numbers(FourColumns("grant update on dbo.t to u").AssertSqlError("execute as user = 'u'; merge dbo.t d using (select 9 id) s on d.id = s.id when not matched then insert (id) values (9);", 229)));
        var columns = FourColumns("grant update (a) on dbo.t to u; grant select (id) on dbo.t to u").AssertSqlError("execute as user = 'u'; update dbo.t set a = 1, b = 'w' where c = 100", 230);
        AreEqual("230,230", Numbers(columns));
        Contains("SELECT permission was denied on the column 'c'", columns.Errors[0].Message);
        Contains("UPDATE permission was denied on the column 'b'", columns.Errors[1].Message);
    }

    [TestMethod]
    public void ColumnGrant_BeatsTheSamePrincipalsTableDeny()
    {
        var sim = FourColumns("deny select on dbo.t to u; grant select (a) on dbo.t to u");
        AreEqual(10, sim.ExecuteScalar("execute as user = 'u'; select a from dbo.t"));
        _ = sim.AssertSqlError("execute as user = 'u'; select b from dbo.t", 230);
    }

    [TestMethod]
    public void ColumnGrant_UnderSchemaDeny_IsTheObjectLevel229()
    {
        var sim = FourColumns("deny select on schema::dbo to u; grant select (a) on dbo.t to u");
        _ = sim.AssertSqlError("execute as user = 'u'; select a from dbo.t", 229);
        var other = FourColumns("create role r; alter role r add member u; deny select on dbo.t to r; grant select (a) on dbo.t to u");
        _ = other.AssertSqlError("execute as user = 'u'; select a from dbo.t", 229);
    }

    [TestMethod]
    public void ColumnRevokeOfATableGrant_LeavesARevokeRow()
    {
        var sim = FourColumns("grant select on dbo.t to u; revoke select (b) on dbo.t from u");
        AreEqual("GRANT:0,REVOKE:3", sim.ExecuteScalar("select string_agg(concat(state_desc, ':', minor_id), ',') within group (order by minor_id) from sys.database_permissions where grantee_principal_id = user_id('u') and class = 1"));
        AreEqual(10, sim.ExecuteScalar("execute as user = 'u'; select a from dbo.t"));
        _ = sim.AssertSqlError("execute as user = 'u'; select b from dbo.t", 230);
        _ = sim.ExecuteNonQuery("grant select on schema::dbo to u");
        _ = sim.AssertSqlError("execute as user = 'u'; select b from dbo.t", 230);
        _ = sim.ExecuteNonQuery("revoke select on schema::dbo from u; revoke select on dbo.t from u");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.database_permissions where grantee_principal_id = user_id('u') and class = 1"));
    }

    [TestMethod]
    public void HasPermsByName_AnswersColumnsAndTheWholeObject()
    {
        var sim = FourColumns("grant select on dbo.t to u; deny select (b) on dbo.t to u; grant update (a) on dbo.t to u");
        AreEqual("1|0|1|0|0|NULL|1", sim.ExecuteScalar("""
            execute as user = 'u';
            select concat_ws('|',
                has_perms_by_name('dbo.t', 'OBJECT', 'SELECT', 'a', 'COLUMN'),
                has_perms_by_name('dbo.t', 'OBJECT', 'SELECT', 'b', 'COLUMN'),
                has_perms_by_name('dbo.t', 'OBJECT', 'UPDATE', 'a', 'COLUMN'),
                has_perms_by_name('dbo.t', 'OBJECT', 'SELECT'),
                has_perms_by_name('dbo.t', 'OBJECT', 'SELECT', 'nosuch', 'COLUMN'),
                isnull(cast(has_perms_by_name('dbo.t', 'OBJECT', 'NOSUCH') as varchar), 'NULL'),
                has_perms_by_name('dbo.t', 'OBJECT', 'ANY'))
            """));
        AreEqual(0, sim.ExecuteScalar("execute as user = 'u'; select has_perms_by_name('dbo.nosuch', 'OBJECT', 'SELECT')"));
    }

    [TestMethod]
    public void ForeignKey_NeedsReferencesOnTheReferencedColumns()
    {
        var sim = FourColumns("alter table dbo.t alter column id int not null");
        sim.ExecuteBatches("alter table dbo.t add constraint pk_t primary key (id)", "grant references (a) on dbo.t to u; grant create table to u; grant alter on schema::dbo to u");
        var ex = sim.AssertSqlError("execute as user = 'u'; create table dbo.child (x int references dbo.t (id))", 230);
        AreEqual("230,1088,1750", Numbers(ex));
        AreEqual((byte)20, ex.Errors[1].State);
        Contains("\"dbo.t\"", ex.Errors[1].Message);
    }

    /// <summary>
    /// A nested query's correlated reference reads the enclosing query's
    /// column, so it takes the grant a direct reference does — wherever the
    /// nested query sits, and in a write's SET list and WHERE too, where it
    /// would otherwise copy the column into one the principal can read.
    /// </summary>
    [TestMethod]
    [DataRow("select id, (select t.b) from t")]
    [DataRow("select id, (select (select t.b)) from t")]
    [DataRow("select id, (select top 1 x from o where o.x < t.b) from t")]
    [DataRow("select id, (select t.b for json path) from t")]
    [DataRow("select id from t where exists (select 1 where t.b = 42)")]
    [DataRow("select id from t where id in (select t.b)")]
    [DataRow("select id from t where 42 = any (select t.b union all select 1)")]
    [DataRow("select id from t order by (select t.b)")]
    [DataRow("select a.id from t a join t c on a.id = c.id and exists (select 1 where c.b = 42)")]
    [DataRow("select t.id from t cross apply (select 1 n where t.b = 42) d")]
    [DataRow("select t.id, d.v from t cross apply (values (t.b)) d(v)")]
    [DataRow("select t.id, s.value from t cross apply string_split(cast(t.b as varchar(9)), ',') s")]
    [DataRow("with c as (select id, (select t.b) z from t) select * from c")]
    [DataRow("select id, (select v.b) from v")]
    [DataRow("update t set id = (select t.b)")]
    [DataRow("update t set id = 5 where exists (select 1 where t.b = 42)")]
    [DataRow("delete t where exists (select 1 where t.b = 42)")]
    [DataRow("update v set id = (select v.b)")]
    [DataRow("delete v where exists (select 1 where v.b = 42)")]
    public void CorrelatedReference_ToUngrantedColumn_Raises230(string statement)
        => Contains("column 'b'", Correlated().AssertSqlError($"execute as user = 'u'; {statement}", 230).Message);

    [TestMethod]
    [DataRow("select top 1 (select t.id) from t order by id desc", 2)]
    [DataRow("select count(*) from t where exists (select 1 from o where o.x = t.id)", 1)]
    [DataRow("select top 1 id as b from t order by b desc", 2)]
    [DataRow("update t set id = (select t.id + 1) where exists (select 1 from o where o.x = t.id); select @@rowcount", 1)]
    [DataRow("delete t where exists (select 1 from o where o.x = t.id); select @@rowcount", 1)]
    public void CorrelatedReference_ToGrantedColumn_Reads(string statement, int expected)
        => AreEqual(expected, Correlated().ExecuteScalar($"execute as user = 'u'; {statement}"));

    /// <summary>
    /// So does a column named in an argument of a FROM source — a function's,
    /// a <c>.nodes()</c> receiver — and one an XML method reads through
    /// <c>sql:column</c>, where the value reaches the caller by another route.
    /// </summary>
    [TestMethod]
    [DataRow("select id, z.v from t cross apply f(t.b) z")]
    [DataRow("select id, z.v from t outer apply m(b + 1) z")]
    [DataRow("select id, z.v from t cross apply f(case when b = 42 then 1 end) z")]
    [DataRow("select id, (select v from f(t.b)) from t")]
    [DataRow("select id, (select v from m(t.b)) from t")]
    [DataRow("select id, z.v from t cross apply (select v from f(t.b)) z")]
    [DataRow("select id from t where exists (select 1 from f(t.b))")]
    [DataRow("select id from t where exists (select 1 from o cross apply f(t.b) z)")]
    [DataRow("select id from t order by (select v from f(b))")]
    [DataRow("with n as (select id, b from t) select id, z.v from n cross apply f(n.b) z")]
    [DataRow("select id, (select v from f(v.b)) from v")]
    [DataRow("insert o select v from t cross apply f(t.b) z")]
    [DataRow("insert o select (select v from f(t.b)) from t")]
    [DataRow("delete t where (select v from f(t.b)) = 42")]
    [DataRow("declare @i int; select @i = z.v from t cross apply f(b) z")]
    [DataRow("declare c cursor for select z.v from t cross apply f(b) z; open c; fetch c")]
    [DataRow("select id, x.value('sql:column(\"b\")', 'int') from t")]
    [DataRow("select id, x.value('sql:column(\"t.b\")', 'int') from t")]
    [DataRow("select id, x.query('<r>{sql:column(\"b\")}</r>') from t")]
    [DataRow("select id from t where x.exist('/a[sql:column(\"b\") = 42]') = 1")]
    [DataRow("select id, (select x.value('sql:column(\"b\")', 'int')) from t")]
    [DataRow("select id from t cross apply t.x.nodes('/a[sql:column(\"t.b\") = 42]') z(n)")]
    [DataRow("select id, (select count(*) from t.x.nodes('/a[sql:column(\"t.b\") = 42]') z(n)) from t")]
    [DataRow("update t set id = x.value('sql:column(\"b\")', 'int')")]
    public void ArgumentReadingUngrantedColumn_Raises230(string statement)
        => Contains("column 'b'", Correlated().AssertSqlError($"execute as user = 'u'; {statement}", 230).Message);

    /// <summary>A <c>.nodes()</c> source reads its column whatever is taken from its rows.</summary>
    [TestMethod]
    [DataRow("select id, n.value('.', 'int') from t cross apply t.y.nodes('/a') z(n)")]
    [DataRow("select id from t cross apply t.y.nodes('/a') z(n)")]
    [DataRow("select id, (select count(*) from t.y.nodes('/a') z(n)) from t")]
    public void NodesOverUngrantedColumn_Raises230(string statement)
        => Contains("column 'y'", Correlated().AssertSqlError($"execute as user = 'u'; {statement}", 230).Message);

    [TestMethod]
    [DataRow("select max(z.v) from t cross apply f(t.id) z", 2)]
    [DataRow("select max(v) from (select (select v from f(t.id)) v from t) d", 2)]
    [DataRow("select max(x.value('sql:column(\"id\")', 'int')) from t", 2)]
    [DataRow("select count(*) from t cross apply t.x.nodes('/a[sql:column(\"t.id\") = 1]') z(n)", 1)]
    [DataRow("select max(z.v) from o cross apply f(o.x) z", 1)]
    [DataRow("select top 1 id as b from t order by (b) desc", 2)]
    public void ArgumentReadingGrantedColumn_Reads(string statement, int expected)
        => AreEqual(expected, Correlated().ExecuteScalar($"execute as user = 'u'; {statement}"));

    // u may read id and x, not b or y, of t and id, not b, of the view over it, and write either.
    private static Simulation Correlated()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int, b int, x xml, y xml); insert t values (1, 42, '<a>5</a>', '<a>6</a>'), (2, 7, '<a>7</a>', '<a>8</a>'); create table o (x int); insert o values (1)",
            "create function f(@x int) returns table as return (select @x as v)",
            "create function m(@x int) returns @r table (v int) as begin insert @r values (@x) return end",
            "create view v as select id, b from t",
            "create user u without login; grant select (id), update (id) on t to u; grant delete on t to u",
            "grant select (id), update (id) on v to u; grant delete on v to u; grant select, insert, update on o to u",
            "grant select (x) on t to u; grant select on f to u; grant select on m to u");
        return sim;
    }

    /// <summary>
    /// A column row is an exception to the grantee's state on the object as a
    /// whole, kept per grantor: what the object row covers isn't stored, an
    /// object-wide statement replaces the column rows it reaches, and a
    /// GRANT or DENY replaces only its own grantor's rows (probed 2026-10-15
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("grant select (a) on p to u1; grant select on p to u1", "0|SL|G|dbo")]
    [DataRow("grant select on p to u1; grant select (a) on p to u1", "0|SL|G|dbo")]
    [DataRow("grant select on p to u1 with grant option; grant select (a) on p to u1", "0|SL|W|dbo")]
    [DataRow("grant select on p to u1; grant select (a) on p to u1 with grant option", "0|SL|G|dbo 1|SL|W|dbo")]
    [DataRow("grant select (a) on p to u1 with grant option; grant select on p to u1", "0|SL|G|dbo 1|SL|W|dbo")]
    [DataRow("grant select (a) on p to u1 with grant option; grant select on p to u1 with grant option", "0|SL|W|dbo")]
    [DataRow("deny select on p to u1; grant select (a) on p to u1", "0|SL|D|dbo 1|SL|G|dbo")]
    [DataRow("deny select on p to u1; deny select (a) on p to u1", "0|SL|D|dbo")]
    [DataRow("grant select (a) on p to u1; deny select on p to u1", "0|SL|D|dbo")]
    [DataRow("deny select (a) on p to u1; grant select on p to u1", "0|SL|G|dbo")]
    [DataRow("grant select on p to u1; revoke select (a) on p to u1; grant select (a) on p to u1", "0|SL|G|dbo")]
    [DataRow("grant select on p to u1; revoke select (a) on p to u1; deny select (a) on p to u1", "0|SL|G|dbo 1|SL|D|dbo")]
    [DataRow("grant select on p to u1 with grant option; execute as user = 'u1'; grant select on p to u2; revert; grant select on p to u2", "0|SL|G|dbo 0|SL|G|u1 0|SL|W|dbo")]
    [DataRow("grant select on p to u1 with grant option; execute as user = 'u1'; grant select on p to u2; revert; deny select on p to u2", "0|SL|D|dbo 0|SL|G|u1 0|SL|W|dbo")]
    [DataRow("grant select on p to u1 with grant option; execute as user = 'u1'; grant select (a) on p to u2; revert; grant select (a) on p to u2", "0|SL|W|dbo 1|SL|G|dbo 1|SL|G|u1")]
    public void PermissionRows_KeepOnlyExceptionsPerGrantor(string statements, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table p (a int, b int, c int);
            create user u1 without login;
            create user u2 without login;
            {statements};
            select string_agg(concat_ws('|', minor_id, rtrim(type), state, user_name(grantor_principal_id)), ' ')
                within group (order by minor_id, type, state, user_name(grantor_principal_id))
            from sys.database_permissions where major_id = object_id('p')
            """));

    [TestMethod]
    public void ObjectDeny_OverAColumnGrantOption_NeedsCascade()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (a int); create user u1 without login; grant select (a) on p to u1 with grant option");
        _ = sim.AssertSqlError("deny select on p to u1", 4611);
        _ = sim.ExecuteNonQuery("deny select on p to u1 cascade");
        AreEqual("0|D", sim.ExecuteScalar("select string_agg(concat_ws('|', minor_id, state), ' ') from sys.database_permissions where major_id = object_id('p')"));
    }
}
