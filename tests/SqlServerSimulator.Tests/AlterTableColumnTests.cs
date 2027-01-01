using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for <c>ALTER TABLE ADD [COLUMN] col TYPE [...]</c> +
/// <c>ALTER TABLE DROP COLUMN [IF EXISTS] col [, col...]</c>. Probed wording
/// sourced from SQL Server 2025 on 2026-05-14.
/// </summary>
[TestClass]
public sealed class AlterTableColumnTests
{
    // --- ADD COLUMN — basic shapes ---

    [TestMethod]
    public void AddNullableColumn_BackfillsAsNull()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key, name nvarchar(50));
            insert t values (1, 'a'), (2, 'b');
            alter table t add note nvarchar(100);
            select count(*) from t where note is null
            """));

    [TestMethod]
    public void AddNullableColumn_WithDefault_DoesNotBackfill()
    {
        var sim = new Simulation();
        // SQL Server quirk: DEFAULT on a nullable ADD only applies to
        // future inserts; existing rows stay NULL even though the column
        // has a DEFAULT definition.
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key);
            insert t values (1), (2);
            alter table t add tag int default 99
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from t where tag is null"));
        _ = sim.ExecuteNonQuery("insert t (id) values (3)");
        AreEqual(99, sim.ExecuteScalar("select tag from t where id = 3"));
    }

    [TestMethod]
    public void AddNotNullColumn_WithDefault_BackfillsExistingRows()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key);
            insert t values (1), (2);
            alter table t add qty int not null default 0;
            select count(*) from t where qty = 0
            """));

    [TestMethod]
    public void AddNotNullColumn_DefaultGetUtcDate_ProducesConstantSnapshot()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key);
            insert t values (1), (2), (3);
            alter table t add created datetime not null default getutcdate();
            select count(distinct created) from t
            """));

    [TestMethod]
    public void AddNotNullColumn_WithoutDefault_OnNonEmptyTable_RaisesMsg4901()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int not null primary key);
            insert t values (1);
            alter table t add x int not null
            """, 4901);

    [TestMethod]
    public void AddNotNullColumn_WithoutDefault_OnEmptyTable_Succeeds()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key);
            alter table t add x int not null;
            select count(*) from t
            """));

    [TestMethod]
    public void AddIdentityColumn_BackfillsSequential()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key);
            insert t values (10), (20), (30);
            alter table t add iden int identity(100, 1)
            """);
        AreEqual(3, sim.ExecuteScalar("select count(*) from t"));
        AreEqual(3, sim.ExecuteScalar("select count(distinct iden) from t"));
        AreEqual(100, sim.ExecuteScalar("select min(iden) from t"));
        AreEqual(102, sim.ExecuteScalar("select max(iden) from t"));
    }

    [TestMethod]
    public void AddSecondIdentityColumn_RaisesMsg2744()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int not null primary key identity);
            alter table t add iden2 int identity(1, 1)
            """, 2744);

    [TestMethod]
    public void AddColumn_ColumnKeyword_RejectedMsg156()
    {
        // `ALTER TABLE … ADD` takes no COLUMN keyword (unlike DROP COLUMN /
        // ALTER COLUMN) — real SQL Server 2025 rejects it with Msg 156 near
        // COLUMN.
        var ex = new Simulation().AssertSqlError("""
            create table t (id int not null primary key);
            alter table t add column note nvarchar(50)
            """, 156);
        Assert.Contains("column", ex.Message);
    }

    [TestMethod]
    public void AddMultipleColumns_CommaList_AllAdded()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key);
            insert t values (1);
            alter table t add a int, b int default 99
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where a is null"));
        // Nullable with DEFAULT: existing row stays NULL.
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where b is null"));
    }

    [TestMethod]
    public void AddColumn_DuplicateName_RaisesMsg2705()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int not null primary key, name nvarchar(50));
            alter table t add name nvarchar(100)
            """, 2705);

    [TestMethod]
    public void AddColumn_InlineCheck_AppliedToFutureInserts()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key);
            alter table t add qty int constraint ck_qty check (qty is null or qty > 0)
            """);
        _ = sim.ExecuteNonQuery("insert t values (1, 5)");
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("insert t values (2, -5)"));
        AreEqual(547, ex.Number);
    }

    [TestMethod]
    public void AddColumn_InlineForeignKey_Enforced()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (pid int not null primary key);
            create table c (id int not null primary key);
            insert p values (1);
            alter table c add p_ref int constraint fk_pref references p(pid);
            insert c values (10, 1)
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("insert c values (20, 999)"));
        AreEqual(547, ex.Number);
    }

    [TestMethod]
    public void AddColumn_ComputedColumn_VisibleFromSelect()
        => AreEqual(20, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key);
            insert t values (10);
            alter table t add doubled as (id * 2);
            select doubled from t
            """));

    [TestMethod]
    public void AddColumn_VisibleInSysColumns()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key);
            alter table t add a int, b nvarchar(50)
            """);
        AreEqual(3, sim.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
    }

    // --- DROP COLUMN — basic shapes ---

    [TestMethod]
    public void DropColumn_RemovesFromTable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, a int, b int);
            insert t values (1, 10, 100);
            alter table t drop column b
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
        AreEqual(10, sim.ExecuteScalar("select a from t"));
    }

    [TestMethod]
    public void DropColumn_PreservesExistingRows()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key, name nvarchar(50));
            insert t values (1, 'a'), (2, 'b');
            alter table t drop column name;
            select count(*) from t
            """));

    [TestMethod]
    public void DropColumn_DoesNotExist_RaisesMsg4924()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int not null primary key);
            alter table t drop column missing
            """, 4924);

    [TestMethod]
    public void DropColumn_IfExists_Missing_Silent()
        => _ = new Simulation().ExecuteNonQuery("""
            create table t (id int not null primary key);
            alter table t drop column if exists missing
            """);

    [TestMethod]
    public void DropColumn_WithDefaultConstraint_RaisesMsg5074()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t (id int not null primary key, tag int default 99);
            alter table t drop column tag
            """, 5074);
        Contains("dependent on column 'tag'", ex.Message);
    }

    [TestMethod]
    public void DropColumn_WithCheckConstraint_RaisesMsg5074()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t (id int not null primary key, qty int, constraint ck_q check (qty > 0));
            alter table t drop column qty
            """, 5074);
        Contains("'ck_q'", ex.Message);
    }

    [TestMethod]
    public void DropColumn_PartOfPrimaryKey_RaisesMsg5074()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int not null primary key, val int);
            alter table t drop column id
            """, 5074);

    [TestMethod]
    public void DropColumn_ReferencedByOutgoingFk_RaisesMsg5074()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (pid int not null primary key);
            create table c (id int not null primary key, p_ref int constraint fk_p references p(pid));
            alter table c drop column p_ref
            """, 5074);
        Contains("'fk_p'", ex.Message);
    }

    [TestMethod]
    public void DropColumn_ReferencedByIncomingFk_RaisesMsg5074()
        => _ = new Simulation().AssertSqlError("""
            create table p (pid int not null primary key);
            create table c (id int not null primary key, p_ref int references p(pid));
            alter table p drop column pid
            """, 5074);

    [TestMethod]
    public void DropColumn_WithIndexKey_RaisesMsg5074()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t (id int not null primary key, a int);
            create index ix_a on t(a);
            alter table t drop column a
            """, 5074);
        Contains("The index 'ix_a'", ex.Message);
    }

    [TestMethod]
    public void DropColumn_WithIndexInclude_RaisesMsg5074()
    {
        var ex = new Simulation().AssertSqlError("""
            create table t (id int not null primary key, a int, b int);
            create index ix_inc on t(a) include (b);
            alter table t drop column b
            """, 5074);
        Contains("The index 'ix_inc'", ex.Message);
    }

    [TestMethod]
    public void DropColumn_MultiColumn_Atomic()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, a int, b int default 99);
            insert t values (1, 10, 100)
            """);
        // One blocker (b has DEFAULT) → both columns stay.
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t drop column a, b"));
        AreEqual(5074, ex.Number);
        AreEqual(3, sim.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
    }

    [TestMethod]
    public void DropColumn_MultiColumn_AllSucceed()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, a int, b int, c int);
            insert t values (1, 10, 100, 1000);
            alter table t drop column a, c
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
        AreEqual(100, sim.ExecuteScalar("select b from t"));
    }

    [TestMethod]
    public void DropColumn_IdentityColumn_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, iden int identity(1,1));
            insert t (id) values (10), (20);
            alter table t drop column iden
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
    }

    [TestMethod]
    public void AddThenDropColumn_RoundTripCleanlyAndPreservesRows()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key);
            insert t values (1), (2);
            alter table t add note nvarchar(100);
            alter table t drop column note;
            select count(*) from t
            """));

    // --- Storage ordinal remapping ---

    [TestMethod]
    public void DropMiddleColumn_RemainingColumnsReadable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, a int, b int, c int);
            insert t values (1, 10, 100, 1000);
            alter table t drop column b
            """);
        AreEqual(10, sim.ExecuteScalar("select a from t"));
        AreEqual(1000, sim.ExecuteScalar("select c from t"));
    }

    [TestMethod]
    public void DropMiddleColumn_PrimaryKeyStillEnforced()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, a int, b int);
            insert t values (1, 10, 100);
            alter table t drop column a
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("insert t values (1, 200)"));
        AreEqual(2627, ex.Number);
    }

    [TestMethod]
    public void DropMiddleColumn_IndexStillFunctions()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, mid int, b int);
            create unique index ix_b on t(b);
            insert t values (1, 10, 100);
            alter table t drop column mid
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("insert t values (2, 100)"));
        AreEqual(2601, ex.Number);
    }

    // --- ALTER COLUMN — type changes ---

    [TestMethod]
    public void AlterColumn_WidenVarchar_PreservesData()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int primary key, v varchar(10));
            insert t values (1, 'hello');
            alter table t alter column v varchar(50)
            """);
        AreEqual("hello", sim.ExecuteScalar("select v from t"));
    }

    [TestMethod]
    public void AlterColumn_WidenInt_PreservesData()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 42);
            alter table t alter column v bigint
            """);
        AreEqual(42L, sim.ExecuteScalar("select v from t"));
    }

    [TestMethod]
    public void AlterColumn_VarcharToNvarchar_PreservesText()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v varchar(20));
            insert t values (1, 'hello');
            alter table t alter column v nvarchar(20)
            """);
        AreEqual("hello", sim.ExecuteScalar("select v from t"));
    }

    [TestMethod]
    public void AlterColumn_NarrowVarcharFitting_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v varchar(50));
            insert t values (1, 'hi');
            alter table t alter column v varchar(10)
            """);
        AreEqual("hi", sim.ExecuteScalar("select v from t"));
    }

    [TestMethod]
    public void AlterColumn_NarrowVarcharOverflow_Raises2628()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v varchar(50));
            insert t values (1, 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaa')
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v varchar(10)"));
        AreEqual(2628, ex.Number);
        // Real names the table in full and reports no truncated value for
        // ALTER COLUMN (probed 2026-09-23).
        AreEqual("String or binary data would be truncated in table 'simulated.dbo.t', column 'v'. Truncated value: ''.", ex.Errors[0].Message);
    }

    [TestMethod]
    public void AlterColumn_IntToTinyint_FittingValues_Succeeds()
        => AreEqual((byte)5, new Simulation().ExecuteScalar("""
            create table t (v int);
            insert t values (5);
            alter table t alter column v tinyint;
            select v from t
            """));

    [TestMethod]
    public void AlterColumn_IntToTinyint_Overflow_Raises220()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v int);
            insert t values (5), (500)
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v tinyint"));
        AreEqual(220, ex.Number);
        Assert.Contains("tinyint", ex.Message);
        Assert.Contains("500", ex.Message);
    }

    [TestMethod]
    // Same source-type-keyed family as CAST and column assignment
    // (probe-confirmed 2026-07-31): a bigint source keeps the generic
    // Msg 8115, a float source reports the value-bearing Msg 232.
    public void AlterColumn_BigintToInt_Overflow_Raises8115()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v bigint);
            insert t values (3000000000)
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v int"));
        AreEqual(8115, ex.Number);
        Assert.Contains("data type int", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_FloatToTinyint_Overflow_Raises232WithValue()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v float);
            insert t values (300)
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v tinyint"));
        AreEqual(232, ex.Number);
        Assert.Contains("value = 300.000000", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_VarcharToInt_BadData_Raises245()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v varchar(20));
            insert t values ('hello'), ('123')
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v int"));
        AreEqual(245, ex.Number);
        // Real follows it with Msg 3621, as it doesn't the same error from an
        // INSERT or UPDATE (probed 2026-09-26), and under XACT_ABORT ON doesn't
        // (probed 2026-12-31).
        AreEqual(3621, ex.Errors[^1].Number);
        ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("set xact_abort on; alter table t alter column v int"));
        CollectionAssert.AreEqual(new[] { 245 }, TestHelpers.Numbers(ex));
    }

    [TestMethod]
    public void AlterColumn_VarcharToInt_GoodData_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v varchar(20));
            insert t values ('123'), ('456');
            alter table t alter column v int
            """);
        AreEqual(579, sim.ExecuteScalar("select sum(v) from t"));
    }

    [TestMethod]
    public void AlterColumn_VarcharToDate_BadData_Raises241()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v varchar(20));
            insert t values ('not-a-date')
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v date"));
        AreEqual(241, ex.Number);
    }

    [TestMethod]
    public void AlterColumn_DecimalPrecisionNarrow_Fitting_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v decimal(10,2));
            insert t values (99.99);
            alter table t alter column v decimal(5,2)
            """);
        AreEqual(99.99m, sim.ExecuteScalar("select v from t"));
    }

    [TestMethod]
    public void AlterColumn_DecimalPrecisionNarrow_Overflow_Raises8115()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v decimal(10,2));
            insert t values (999.99)
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v decimal(4,2)"));
        AreEqual(8115, ex.Number);
    }

    // --- ALTER COLUMN — nullability ---

    [TestMethod]
    public void AlterColumn_NullToNotNull_WithNullData_Raises515()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v varchar(10) null);
            insert t values (1, null), (2, 'x')
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v varchar(10) not null"));
        AreEqual(515, ex.Number);
        Assert.Contains("v", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_NullToNotNull_NoNullData_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v varchar(10) null);
            insert t values (1, 'a'), (2, 'b');
            alter table t alter column v varchar(10) not null
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from t where v is not null"));
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("insert t (id) values (3)"));
        AreEqual(515, ex.Number);
    }

    [TestMethod]
    public void AlterColumn_NotNullToNull_AlwaysSucceeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v varchar(10) not null);
            insert t values (1, 'a');
            alter table t alter column v varchar(10) null;
            insert t (id) values (2)
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where v is null"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("set ansi_null_dflt_on off;")]
    [DataRow("set ansi_null_dflt_off on;")]
    public void AlterColumn_NoNullabilityKeyword_MakesTheColumnNullable(string session)
    {
        // Omitting NULL / NOT NULL leaves the column nullable whatever it was,
        // whatever the session's nullability default (probed 2026-10-01 and
        // 2026-10-21 against SQL Server 2025).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"""
            {session}
            create table t (v int not null);
            alter table t alter column v bigint;
            insert t values (1), (null)
            """);
        AreEqual(2, sim.ExecuteScalar<int>("select count(*) from t"));
    }

    // --- ALTER COLUMN — blockers (Msg 5074) ---

    [TestMethod]
    public void AlterColumn_UnderPrimaryKey_Raises5074()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int not null primary key)");
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column id bigint not null"));
        AreEqual(5074, ex.Number);
        Assert.Contains("object", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_UnderOutgoingForeignKey_Raises5074()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (cid int primary key, pid int, constraint fk_c foreign key (pid) references p(id))
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table c alter column pid bigint"));
        AreEqual(5074, ex.Number);
        Assert.Contains("fk_c", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_UnderIncomingForeignKey_Raises5074()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key, v varchar(10));
            create table c (cid int primary key, pid int, foreign key (pid) references p(id))
            """);
        // p.v isn't referenced; alter should succeed.
        _ = sim.ExecuteNonQuery("alter table p alter column v varchar(50)");
        // p.id IS referenced — PK blocks first; both PK and incoming FK
        // dependencies surface in the multi-blocker enumeration.
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table p alter column id bigint not null"));
        AreEqual(5074, ex.Number);
    }

    [TestMethod]
    public void AlterColumn_UnderNonUniqueIndex_TypeChange_Raises5074()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int primary key, v varchar(50));
            create index ix_v on t(v)
            """);
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v nvarchar(50)"));
        AreEqual(5074, ex.Number);
        Assert.Contains("ix_v", ex.Message);
        Assert.Contains("index", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_UnderIndex_LengthWidening_Succeeds()
    {
        // Probe-confirmed: length widening within same SqlType family
        // (varchar(50) → varchar(100)) is allowed under an index.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int primary key, v varchar(50));
            create index ix_v on t(v);
            alter table t alter column v varchar(100)
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.indexes where name = 'ix_v'"));
    }

    [TestMethod]
    public void AlterColumn_UnderComputedDependency_Raises5074()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int, b as a * 2)");
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column a bigint"));
        AreEqual(5074, ex.Number);
        Assert.Contains("column 'b'", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_ComputedColumnItself_Raises4928()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int, b as a * 2)");
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column b bigint"));
        AreEqual(4928, ex.Number);
        Assert.Contains("COMPUTED", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_RowVersion_Raises4928()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int, v rowversion)");
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column v bigint"));
        AreEqual(4928, ex.Number);
        Assert.Contains("timestamp", ex.Message);
    }

    // --- ALTER COLUMN — grammar / preservation ---

    [TestMethod]
    public void AlterColumn_MissingColumn_Raises4924()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t alter column missing bigint"));
        AreEqual(4924, ex.Number);
        Assert.Contains("missing", ex.Message);
    }

    [TestMethod]
    public void AlterColumn_UnderCheck_AllowsTypeChange()
    {
        // Probe-confirmed: CHECK constraints don't block ALTER COLUMN.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v varchar(10), check (len(v) > 0));
            insert t values (1, 'x');
            alter table t alter column v varchar(20)
            """);
        AreEqual("x", sim.ExecuteScalar("select v from t"));
        // CHECK constraint still enforced after the type change.
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("insert t values (2, '')"));
        AreEqual(547, ex.Number);
    }

    [TestMethod]
    public void AlterColumn_PreservesDefault()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v varchar(10));
            alter table t add constraint df_v default ('d') for v;
            alter table t alter column v varchar(50);
            insert t (id) values (1)
            """);
        AreEqual("d", sim.ExecuteScalar("select v from t"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.default_constraints where name = 'df_v'"));
    }

    [TestMethod]
    public void AlterColumn_PreservesIdentity_WidensIntToBigInt()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int identity not null, v varchar(20));
            insert t (v) values ('a'), ('b');
            alter table t alter column id bigint not null
            """);
        // Identity advances post-alter (high-water mark survived the column
        // instance swap).
        _ = sim.ExecuteNonQuery("insert t (v) values ('c')");
        AreEqual(3L, sim.ExecuteScalar("select id from t where v = 'c'"));
    }

    [TestMethod]
    public void AlterColumn_IdentityToVarchar_RaisesMsg2749()
        => new Simulation().AssertSqlError(
            "create table t (id int identity, v varchar(20)); alter table t alter column id varchar(20)",
            2749,
            "Identity column 'id' must be of data type int, bigint, smallint, tinyint, or decimal or numeric with a scale of 0, unencrypted, and constrained to be nonnullable.");

    [TestMethod]
    public void AlterColumn_CollateClause_ParseAccepted()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v varchar(20));
            insert t values ('hello');
            alter table t alter column v varchar(50) collate Latin1_General_BIN
            """);
        AreEqual("hello", sim.ExecuteScalar("select v from t"));
    }

    [TestMethod]
    public void AlterColumn_NoOp_Succeeds()
    {
        // Same type, same nullability — should be a no-op pass-through.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v int not null);
            insert t values (42);
            alter table t alter column v int not null
            """);
        AreEqual(42, sim.ExecuteScalar("select v from t"));
    }

    [TestMethod]
    public void AlterColumn_EmptyTable_TypeChangeSucceeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v varchar(10));
            alter table t alter column v int;
            insert t values (42)
            """);
        AreEqual(42, sim.ExecuteScalar("select v from t"));
    }

    // === Stable column ids (sys.columns.column_id / sys.tables.max_column_id_used) ===

    private static string ColumnIds(Simulation sim) =>
        (string)sim.ExecuteScalar("""
            select string_agg(cast(name as varchar(20)) + '=' + cast(column_id as varchar), ',')
            from sys.columns where object_id = object_id('w_t')
            """)!;

    /// <summary>
    /// Dropping a column leaves a permanent hole: the survivors keep their
    /// ids and the watermark doesn't shrink (probe-confirmed).
    /// </summary>
    [TestMethod]
    public void DropColumn_LeavesAHoleInColumnIds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table w_t (c1 int, c2 int, c3 int); alter table w_t drop column c2");
        AreEqual("c1=1,c3=3", ColumnIds(sim));
        AreEqual(3, sim.ExecuteScalar("select max_column_id_used from sys.tables where object_id = object_id('w_t')"));
    }

    /// <summary>An added column takes watermark + 1 rather than filling a hole.</summary>
    [TestMethod]
    public void AddColumn_TakesTheNextIdPastTheWatermark()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table w_t (c1 int, c2 int, c3 int);
            alter table w_t drop column c2;
            alter table w_t add c4 int null
            """);
        AreEqual("c1=1,c3=3,c4=4", ColumnIds(sim));
        AreEqual(4, sim.ExecuteScalar("select max_column_id_used from sys.tables where object_id = object_id('w_t')"));
    }

    /// <summary>
    /// The watermark never resets, so ids keep climbing past every dropped
    /// column even when the live column count falls.
    /// </summary>
    [TestMethod]
    public void Watermark_NeverResets_AcrossRepeatedDropAndAdd()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table w_t (c1 int, c2 int, c3 int);
            alter table w_t drop column c2;
            alter table w_t add c4 int null;
            alter table w_t drop column c3, c4;
            alter table w_t add c9 int null
            """);
        AreEqual("c1=1,c9=5", ColumnIds(sim));
        AreEqual(5, sim.ExecuteScalar("select max_column_id_used from sys.tables where object_id = object_id('w_t')"));
    }

    /// <summary>A type change replaces the column but not its catalog identity.</summary>
    [TestMethod]
    public void AlterColumn_PreservesColumnId()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table w_t (c1 int, c2 int, c3 int);
            alter table w_t drop column c2;
            alter table w_t alter column c1 bigint
            """);
        AreEqual("c1=1,c3=3", ColumnIds(sim));
    }

    [TestMethod]
    public void RenameColumn_PreservesColumnId()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table w_t (c1 int, c2 int, c3 int); alter table w_t drop column c2");
        _ = sim.ExecuteNonQuery("exec sp_rename 'w_t.c3', 'renamed', 'column'");
        AreEqual("c1=1,renamed=3", ColumnIds(sim));
    }

    /// <summary>A fresh table's watermark is simply its column count.</summary>
    [TestMethod]
    public void FreshTable_WatermarkIsTheColumnCount()
        => AreEqual(3, new Simulation().ExecuteScalar("""
            create table w_t (c1 int, c2 int, c3 int);
            select max_column_id_used from sys.tables where object_id = object_id('w_t')
            """));

    // === PRIMARY KEY / UNIQUE column direction (sys.index_columns.is_descending_key) ===

    /// <summary>
    /// Direction has no runtime effect — rows are stored unordered either way
    /// — so the assertion is the catalog flag a schema-diff tool reads.
    /// </summary>
    private static string KeyDirections(Simulation sim, string table) =>
        (string)sim.ExecuteScalar($"""
            select string_agg(cast(c.name as varchar(20)) + '=' + cast(ic.is_descending_key as varchar), ',')
            from sys.index_columns ic
            join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id
            where ic.object_id = object_id('{table}')
            """)!;

    [TestMethod]
    public void TableLevelPrimaryKey_RecordsColumnDirection()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int not null, b int not null, constraint pk_t primary key (a desc, b asc))");
        AreEqual("a=1,b=0", KeyDirections(sim, "t"));
    }

    [TestMethod]
    public void TableLevelUnique_RecordsColumnDirection()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int not null, b int not null, constraint uq_t unique (a desc, b))");
        AreEqual("a=1,b=0", KeyDirections(sim, "t"));
    }

    [TestMethod]
    public void AlterTableAddConstraint_RecordsColumnDirection()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (a int not null, b int not null);
            alter table t add constraint pk_t primary key (b desc, a desc)
            """);
        AreEqual("b=1,a=1", KeyDirections(sim, "t"));
    }

    [TestMethod]
    public void KeyWithoutDirection_ReportsAscending()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int not null, b int not null, constraint pk_t primary key (a, b))");
        AreEqual("a=0,b=0", KeyDirections(sim, "t"));
    }

    /// <summary>
    /// The inline column-level form takes no direction at all — real rejects
    /// it where the table-level list accepts it.
    /// </summary>
    [TestMethod]
    public void InlinePrimaryKey_RejectsDirection()
        => new Simulation().AssertSqlError(
            "create table t (a int not null primary key desc, b int)",
            156,
            "Incorrect syntax near the keyword 'desc'.");

    /// <summary>
    /// An inline key clause on an added column may be the batch's last token —
    /// CREATE TABLE always has a closing paren after it, <c>ALTER TABLE … ADD</c>
    /// doesn't. Django's schema editor emits exactly this for a
    /// <c>unique=True</c> field added by a migration.
    /// </summary>
    [TestMethod]
    [DataRow("alter table t add c int null unique", "UQ")]
    [DataRow("alter table t add c int null unique nonclustered", "UQ")]
    [DataRow("alter table t add c int not null primary key", "PK")]
    public void AlterTableAddColumn_InlineKeyAtEndOfBatch_Creates(string alter, string type)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        _ = sim.ExecuteNonQuery(alter);
        AreEqual(1, sim.ExecuteScalar(
            $"select count(*) from sys.key_constraints where parent_object_id = object_id('t') and type = '{type}'"));
    }

    // ---- DEFAULT … WITH VALUES (probed 2026-09-24 against SQL Server 2025) ----

    [TestMethod]
    public void AddColumn_DefaultWithValues_FillsExistingRows()
        => AreEqual("8|9|7|-|5|4|-|0", new Simulation().ExecuteScalar("""
            create table a (id int);
            insert a values (1), (2);
            alter table a add d int default 8 with values;
            alter table a add e int null default 9 with values;
            alter table a add f int not null default 7 with values;
            alter table a add g int default 6;
            alter table a add h int constraint df_h default 5 with values;
            alter table a add j int default 4 with values, k int default 3;
            alter table a add n int default 0 with values not null;
            select top 1 concat(d, '|', e, '|', f, '|', isnull(cast(g as varchar), '-'), '|', h, '|', j, '|', isnull(cast(k as varchar), '-'), '|', n) from a
            """));

    [TestMethod]
    [DataRow("create table a (id int); alter table a add i int with values")]
    [DataRow("create table w (id int, x int default 1 with values)")]
    [DataRow("declare @t table (id int default 1 with values)")]
    public void WithValues_OutsideAnAddedDefault_RaisesMsg156(string sql)
        => new Simulation().AssertSqlError(sql, 156, "Incorrect syntax near the keyword 'values'.");

    /// <summary>
    /// A CHECK or DEFAULT keeps a column's type — family, collation, MAX-ness —
    /// but not its length or nullability; an index keeps its nullability too.
    /// Each blocker is its own Msg 5074, then Msg 4922 (probed 2026-09-25
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("v int check (v > 0)", "v bigint", "The object 'ck' is dependent on column 'v'.")]
    [DataRow("v varchar(10) check (v <> '')", "v nvarchar(10)", "The object 'ck' is dependent on column 'v'.")]
    [DataRow("v varchar(10) check (v <> '')", "v varchar(max)", "The object 'ck' is dependent on column 'v'.")]
    [DataRow("v varchar(10) check (v <> '')", "v varchar(10) collate Latin1_General_BIN2", "The object 'ck' is dependent on column 'v'.")]
    [DataRow("v int default 0", "v bigint", "The object 'df' is dependent on column 'v'.")]
    public void AlterColumn_TypeChangeUnderCheckOrDefault_IsBlocked(string column, string alter, string blocker)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (id int, {column.Replace(" check", " constraint ck check").Replace(" default", " constraint df default")})");
        var error = sim.AssertSqlError($"alter table t alter column {alter}", 5074);
        CollectionAssert.AreEqual(
            new[] { $"5074: {blocker}", "4922: ALTER TABLE ALTER COLUMN v failed because one or more objects access this column." },
            error.Errors.Cast<SimulatedError>().Select(e => $"{e.Number}: {e.Message}").ToArray());
    }

    [TestMethod]
    [DataRow("v varchar(10) check (v <> '')", "v varchar(5)")]
    [DataRow("v decimal(5,2) check (v > 0)", "v decimal(10,3)")]
    [DataRow("v int check (v > 0)", "v int not null")]
    public void AlterColumn_LengthOrNullabilityUnderCheck_Passes(string column, string alter)
        => AreEqual(0, new Simulation().ExecuteScalar($"create table t (id int, {column}); alter table t alter column {alter}; select count(*) from t"));

    [TestMethod]
    public void AlterColumn_NullabilityUnderAnIndex_IsBlocked()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int, v int); create index ix on t (v)");
        AreEqual("The index 'ix' is dependent on column 'v'.", sim.AssertSqlError("alter table t alter column v int not null", 5074).Errors[0].Message);
    }

    [TestMethod]
    public void DropColumn_Blockers_ComeInRealsKindOrder()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table p (v int primary key)",
            "create table t (id int, v int, constraint uq unique (v), constraint fk foreign key (v) references p(v))",
            "create index ix on t (v)",
            "alter table t add constraint ck check (v > 0)",
            "alter table t add constraint df default 0 for v",
            "alter table t add c as v + 1");
        var error = sim.AssertSqlError("alter table t drop column v", 5074);
        CollectionAssert.AreEqual(
            new[] { "df", "c", "ck", "uq", "ix", "fk" },
            error.Errors.Cast<SimulatedError>().Where(e => e.Number == 5074).Select(e => e.Message.Split('\'')[1]).ToArray());
    }

    // Narrowing a decimal below a stored value is Msg 8115 state 8, with the
    // statement's Msg 3621 after it (probed 2026-09-25 against SQL Server 2025).
    [TestMethod]
    public void AlterColumn_DecimalNarrowedBelowAStoredValue_IsMsg8115State8()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table cn (d decimal(10,2)); insert cn values (12345678.12)");
        var ex = simulation.AssertSqlError("alter table cn alter column d decimal(5,2)", 8115);
        AreEqual((byte)8, ex.State);
    }

    /// <summary>
    /// A drop that would leave no data column — a computed one doesn't count —
    /// is Msg 4923 naming the column that would, and each later name may repeat
    /// the COLUMN keyword (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table t (a int)", "alter table t drop column a", "a")]
    [DataRow("create table t (a int, b int)", "alter table t drop column b, a", "a")]
    [DataRow("create table t (a int, b int)", "alter table t drop column a, column b", "b")]
    [DataRow("create table t (a int, b as 1)", "alter table t drop column a", "a")]
    public void DroppingTheLastDataColumn_IsMsg4923(string create, string alter, string column)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(create);
        sim.AssertSqlError(alter, 4923, $"ALTER TABLE DROP COLUMN failed because '{column}' is the only data column in table 't'. A table must have at least one data column.");
    }

    [TestMethod]
    public void RepeatedColumnKeyword_DropsEach()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            create table t (a int, b int, c int);
            alter table t drop column a, column b;
            select count(*) from sys.columns where object_id = object_id('t')
            """));

    /// <summary>
    /// A multi-word type synonym names its type in ALTER COLUMN as in CREATE
    /// TABLE — Django's <c>FloatField</c> emits <c>double precision</c>
    /// (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("double precision", "float 8")]
    [DataRow("national character varying(10)", "nvarchar 20")]
    public void AlterColumn_MultiWordSynonym(string type, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table t (a int not null);
            alter table t alter column a {type} not null;
            select concat(type_name(system_type_id), ' ', max_length) from sys.columns where object_id = object_id('t')
            """));

    /// <summary>
    /// What a key, index, statistic or foreign key lets ALTER COLUMN change —
    /// the statement Django's schema editor re-issues for a column it only
    /// re-comments or re-nulls (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table x (k int not null primary key)", "k int not null")]
    [DataRow("create table x (k varchar(10) not null primary key)", "k varchar(20) not null")]
    [DataRow("create table x (k int not null unique)", "k int null")]
    [DataRow("create table x (k varchar(10) null unique)", "k varchar(20) null")]
    [DataRow("create table x (k nvarchar(10) null); create index i on x (k)", "k nvarchar(20) null")]
    [DataRow("create table x (k varbinary(10) not null); create index i on x (k)", "k varbinary(20) null")]
    [DataRow("create table x (k varchar(10) null); create statistics s on x (k)", "k varchar(20) null")]
    [DataRow("create table p (id int primary key); create table x (k int not null references p (id))", "k int null")]
    [DataRow("create table p (id int primary key); create table x (k int null references p (id))", "k int not null")]
    [DataRow("create table x (k int not null primary key); create table c (r int references x (k))", "k int not null")]
    public void AlterColumn_KeyOrForeignKeyColumn_Passes(string setup, string alter)
        => AreEqual(0, new Simulation().ExecuteScalar($"{setup}; alter table x alter column {alter}; select 0"));

    [TestMethod]
    [DataRow("create table x (k int not null primary key)", "k int null")]
    [DataRow("create table x (k varchar(10) not null primary key)", "k varchar(20) null")]
    [DataRow("create table x (k decimal(10, 2) not null primary key)", "k decimal(12, 2) not null")]
    [DataRow("create table x (k int null unique)", "k int not null")]
    [DataRow("create table x (k char(10) null); create index i on x (k)", "k char(20) null")]
    [DataRow("create table x (k datetime2(3) null); create index i on x (k)", "k datetime2(7) null")]
    [DataRow("create table x (k varchar(10) null); create index i on x (k)", "k varchar(5) null")]
    [DataRow("create table x (k varchar(10) null); create statistics s on x (k)", "k varchar(10) not null")]
    [DataRow("create table p (id varchar(10) primary key); create table x (k varchar(10) not null references p (id))", "k varchar(20) not null")]
    [DataRow("create table x (k varchar(10) not null primary key); create table c (r varchar(10) references x (k))", "k varchar(20) not null")]
    public void AlterColumn_KeyOrForeignKeyColumn_Msg5074(string setup, string alter)
        => _ = new Simulation().AssertSqlError($"{setup}; alter table x alter column {alter}", 5074);

    [TestMethod]
    public void AlterColumn_WidenedPrimaryKey_StillSeeksAndEnforces()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (k varchar(10) not null primary key);
            create table q (k int not null primary key);
            create table c (id int primary key, qk int not null references q (k));
            insert p values ('a'); insert q values (1); insert c values (1, 1);
            alter table p alter column k varchar(20) not null;
            alter table c alter column qk int null;
            insert p values ('abcdefghijklmnop'); insert c values (2, null)
            """);
        AreEqual("abcdefghijklmnop", sim.ExecuteScalar("select k from p where k = 'abcdefghijklmnop'"));
        _ = sim.AssertSqlError("insert p values ('a')", 2627);
        _ = sim.AssertSqlError("insert c values (3, 9)", 547);
    }

    /// <summary>
    /// ALTER COLUMN converts each value as a write would: a number too wide
    /// for a varchar is '*', a string cut short is Msg 2628 then 3621, and
    /// under ANSI_WARNINGS OFF a truncation cuts and an overflow stores NULL
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table t (a int); insert t values (12345); alter table t alter column a varchar(2); select a from t", "*")]
    [DataRow("set ansi_warnings off; create table t (a varchar(10)); insert t values ('abcdef'); alter table t alter column a varchar(3); select a from t", "abc")]
    [DataRow("set ansi_warnings off; create table t (a varbinary(10)); insert t values (0x0102030405); alter table t alter column a varbinary(2); select convert(varchar(10), a, 1) from t", "0x0102")]
    [DataRow("set ansi_warnings off; create table t (a int); insert t values (300); alter table t alter column a tinyint; select isnull(cast(a as varchar(5)), 'null') from t", "null")]
    public void AlterColumn_ConvertsAsAWrite(string sql, string expected)
        => AreEqual(expected, (string?)new Simulation().ExecuteScalar(sql));

    [TestMethod]
    [DataRow("create table t (a varchar(10)); insert t values ('abcdef'); alter table t alter column a varchar(3)", 2628)]
    [DataRow("create table t (a varbinary(10)); insert t values (0x0102030405); alter table t alter column a varbinary(2)", 2628)]
    [DataRow("create table t (a int); insert t values (null); alter table t alter column a int not null", 515)]
    public void AlterColumn_RefusedValue_EndsTheStatement(string sql, int number)
    {
        var ex = new Simulation().AssertSqlError(sql, number);
        AreEqual(3621, ex.Errors[1].Number);
    }

    [TestMethod]
    public void AlterColumn_NullIntoNotNull_NamesTheTableThreePart()
        => new Simulation().AssertSqlError("create table t (a int); insert t values (null); alter table t alter column a int not null", 515,
            "Cannot insert the value NULL into column 'a', table 'simulated.dbo.t'; column does not allow nulls. UPDATE fails.");

    [TestMethod]
    [DataRow("date", "int")]
    [DataRow("int", "date")]
    [DataRow("int", "uniqueidentifier")]
    public void AlterColumn_ConversionNoCastMakes_RaisesMsg206(string from, string to)
        => new Simulation().AssertSqlError($"create table t (a {from}); alter table t alter column a {to}", 206, $"Operand type clash: {from} is incompatible with {to}");

    [TestMethod]
    public void AlterColumn_ToRowversion_RaisesMsg4927()
        => new Simulation().AssertSqlError("create table t (a int, b binary(8)); alter table t alter column b rowversion", 4927, "Cannot alter column 'b' to be data type timestamp.");

    [TestMethod]
    public void AlterColumn_ToIdentity_IsASyntaxError()
        => _ = new Simulation().AssertSqlError("create table t (a int); alter table t alter column a int identity", 156);

    [TestMethod]
    public void AddColumn_PastTheMinimumRowSize_RaisesMsg1701()
        => _ = new Simulation().AssertSqlError("create table t (a char(8000)); alter table t add b char(100)", 1701);

    [TestMethod]
    [Description("A change only an explicit conversion makes is Msg 257, rows or not, save an xml column becoming a string or a binary (probed 2026-10-07 against SQL Server 2025).")]
    [DataRow("datetime", "int")]
    [DataRow("smalldatetime", "decimal(10,2)")]
    [DataRow("datetime", "bit")]
    [DataRow("date", "varbinary(50)")]
    [DataRow("sql_variant", "nvarchar(50)")]
    [DataRow("varchar(50)", "varbinary(50)")]
    [DataRow("varbinary(50)", "datetime2")]
    [DataRow("hierarchyid", "varchar(50)")]
    public void ExplicitOnlyChange_Raises257(string from, string to)
    {
        var ex = new Simulation().AssertSqlError($"create table t (c {from}); alter table t alter column c {to}", 257);
        StartsWith("Implicit conversion from data type ", ex.Errors[0].Message);
        AreEqual((byte)3, ex.State);
    }

    [TestMethod]
    [DataRow("nvarchar(max)")]
    [DataRow("varchar(50)")]
    [DataRow("varbinary(50)")]
    public void XmlColumn_BecomesAStringOrBinary(string to)
        => AreEqual(1, new Simulation().ExecuteScalar($"create table t (c xml); alter table t alter column c {to}; select count(*) from sys.columns where object_id = object_id('t') and type_name(system_type_id) <> 'xml'"));

    // Keys, an index with an included column and a foreign key, each past the column z that goes.
    private const string PastADroppedColumn = """
        create table t (z int null, id int not null primary key, a int not null, d as (a * 2) unique, s varchar(9) not null);
        create index ix on t (a) include (s);
        create table child (id int not null primary key, t_id int not null references t (id));
        insert t (z, id, a, s) values (0, 1, 3, 'c'), (0, 2, 2, 'b'), (0, 3, 1, 'a');
        insert child values (1, 3)
        """;

    [TestMethod]
    [DataRow("alter table t drop column z")]
    [DataRow("begin tran; alter table t drop column z; rollback")]
    [DataRow("begin tran; alter table t drop column z; rollback; alter table t drop column z")]
    [DataRow("alter table t drop column z; alter table t alter column d add persisted")]
    [DataRow("begin tran; alter table t drop column z; alter table t alter column d add persisted; rollback")]
    public void DropColumn_KeysAndIndexesFollowTheirColumns(string change)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(PastADroppedColumn, "set transaction isolation level serializable; begin tran; select a from t where a = 2; commit", change);

        AreEqual("The duplicate key value is (3).", simulation.AssertSqlError("insert t (id, a, s) values (3, 9, 'x')", 2627).Errors[0].Message.Split(". ")[^1]);
        AreEqual("The duplicate key value is (4).", simulation.AssertSqlError("insert t (id, a, s) values (9, 2, 'x')", 2627).Errors[0].Message.Split(". ")[^1]);
        _ = simulation.AssertSqlError("insert child values (2, 0)", 547);
        _ = simulation.AssertSqlError("delete t where id = 3", 547);
        AreEqual(2, simulation.ExecuteNonQuery("insert t (id, a, s) values (4, 4, 'd'); insert child values (2, 4)"));
        AreEqual("b", simulation.ExecuteScalar("select s from t where a = 2"));
        AreEqual("a:id,ix:a,ix:s", simulation.ExecuteScalar("""
            select string_agg(n, ',') within group (order by n) from (
                select concat(case when i.is_primary_key = 1 then 'a' else i.name end, ':', col_name(c.object_id, c.column_id)) n
                from sys.indexes i join sys.index_columns c on c.object_id = i.object_id and c.index_id = i.index_id
                where i.object_id = object_id('t') and (i.is_primary_key = 1 or i.name = 'ix')) x
            """));

        // A SERIALIZABLE reader of a range of ix holds off the row that would come into it.
        using var reader = simulation.CreateOpenConnection();
        _ = reader.CreateCommand("set transaction isolation level serializable; begin tran; select a from t where a between 2 and 9 order by a").ExecuteScalar();
        _ = simulation.AssertSqlError("set lock_timeout 0; update t set a = 7 where id = 3", 1222);
    }

    [TestMethod]
    public void DropColumn_BackupKeepsTheKeysColumns()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create database d", $"use d; {PastADroppedColumn}", "use d; alter table t drop column z", "backup database d to disk = 'd.bak'; restore database e from disk = 'd.bak' with move 'd' to 'e.mdf', move 'd_log' to 'e.ldf'");
        AreEqual("The duplicate key value is (3).", simulation.AssertSqlError("insert e.dbo.t (id, a, s) values (3, 9, 'x')", 2627).Errors[0].Message.Split(". ")[^1]);
    }

    // The other table may change, and commit, while one waits to roll back; the key between them follows both.
    [TestMethod]
    [DataRow("alter table c add q int", "alter table p drop column z")]
    [DataRow("alter table p add q int", "alter table c drop column z")]
    [DataRow("alter table c drop constraint fk", "alter table p drop column z")]
    [DataRow("alter table c drop column z", "alter table p drop column z")]
    public void DropColumn_BesideARollbackOfTheOtherTable_KeepsTheForeignKeysColumns(string rolledBack, string committed)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("""
            create table p (z int null, id int not null primary key, v int null);
            create table c (z int null, pid int not null constraint fk references p (id), w int null);
            insert p (id, v) values (1, 100), (2, 200); insert c (pid, w) values (1, 200)
            """);
        using var first = simulation.CreateOpenConnection();
        _ = first.CreateCommand($"begin tran; {rolledBack}").ExecuteNonQuery();
        simulation.ExecuteBatches(committed);
        _ = first.CreateCommand("rollback").ExecuteNonQuery();

        _ = simulation.AssertSqlError("insert c (pid, w) values (200, 1)", 547);
        _ = simulation.AssertSqlError("delete p where id = 1", 547);
        AreEqual(2, simulation.ExecuteNonQuery("insert c (pid, w) values (2, 7); delete c where pid = 2"));
        AreEqual("pid:id", simulation.ExecuteScalar("select concat(col_name(parent_object_id, parent_column_id), ':', col_name(referenced_object_id, referenced_column_id)) from sys.foreign_key_columns"));
    }

    // A permission on a column, and a mask lifted from one, are the column's and not its place's.
    [TestMethod]
    [DataRow("alter table t drop column z", "grant select on t (pub) to u; grant unmask on t (pub) to u")]
    [DataRow("select 1", "alter table t drop column z; grant select on t (pub) to u; grant unmask on t (pub) to u")]
    public void DropColumn_PermissionsStayWithTheirColumns(string afterGrant, string grant)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (z int, pub int masked with (function = 'default()'), secret int masked with (function = 'default()')); insert t values (0, 7, 42); create user u without login",
            grant, afterGrant);
        AreEqual(7, simulation.ExecuteScalar("execute as user = 'u'; select pub from t"));
        _ = simulation.AssertSqlError("execute as user = 'u'; select secret from t", 230);
        AreEqual("10", simulation.ExecuteScalar("execute as user = 'u'; select concat(has_perms_by_name('t', 'object', 'select', 'pub', 'column'), has_perms_by_name('t', 'object', 'select', 'secret', 'column'))"));
        AreEqual("pub", simulation.ExecuteScalar("select max(col_name(major_id, minor_id)) from sys.database_permissions where minor_id <> 0"));
    }

    [TestMethod]
    [DataRow("alter table t drop column z")]
    [DataRow("begin tran; alter table t drop column z; rollback")]
    public void DropColumn_OtherIndexesAndViewsFollowTheirColumns(string change)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (z int, id int not null constraint pk primary key, x xml, v nvarchar(50), y xml, b int, w nvarchar(50))",
            "create primary xml index xi on t (x); create fulltext catalog f as default; create fulltext index on t (v) key index pk",
            "create table s (z int, a int, b int, index cs clustered columnstore order (b))",
            "create view vw as select id, b, w from t",
            "insert t (id, x, v, y, b, w) values (1, '<a/>', 'apple', '<b/>', 5, 'pear')",
            change, change.Replace("table t", "table s", StringComparison.Ordinal));

        AreEqual("x", simulation.ExecuteScalar("select col_name(c.object_id, c.column_id) from sys.indexes i join sys.index_columns c on c.object_id = i.object_id and c.index_id = i.index_id where i.name = 'xi'"));
        AreEqual("b", simulation.ExecuteScalar("select col_name(c.object_id, c.column_id) from sys.index_columns c where c.object_id = object_id('s') and c.column_store_order_ordinal = 1"));
        AreEqual(1, simulation.ExecuteScalar("select count(*) from t where contains(v, 'apple')"));
        AreEqual("v", simulation.ExecuteScalar("select col_name(object_id, column_id) from sys.fulltext_index_columns"));
        AreEqual(1, simulation.ExecuteNonQuery("update vw set b = 6, w = 'plum'"));
        AreEqual("6 plum", simulation.ExecuteScalar("select concat(b, ' ', w) from t"));
        _ = simulation.AssertSqlError("alter table t drop column x", 5074);
        _ = simulation.AssertSqlError("alter table t drop column v", 7614);
        simulation.ExecuteBatches("alter table t drop column y");
        AreEqual(1, simulation.ExecuteScalar("select count(*) from t where contains(v, 'apple')"));
    }

    /// <summary>A column's <c>REFERENCES</c> may end the batch, its column list the last thing in it.</summary>
    [TestMethod]
    [DataRow("alter table child add parent int references parents (id)")]
    [DataRow("alter table child add parent int not null constraint fk references parents (id)")]
    [DataRow("alter table child add parent int null foreign key references parents (id)")]
    [DataRow("alter table child add parent int references parents")]
    public void AddColumn_ReferencesEndingTheBatch(string add)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table parents (id int primary key); create table child (id int)", add);
        AreEqual("parents", simulation.ExecuteScalar("select object_name(referenced_object_id) from sys.foreign_keys"));
        _ = simulation.AssertSqlError("insert child values (1, 2)", 547);
    }

    /// <summary>
    /// A second identity column is refused as the statement runs, not as a
    /// batch holding it compiles, which is what lets an install script add one
    /// behind a check of its version; its type and nullability are refused
    /// first, and two in one list always (probed 2026-12-27 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    public void AddColumn_ASecondIdentity()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int identity)");
        AreEqual(1, simulation.ExecuteScalar("if 1 = 0 begin alter table t add id2 bigint identity end; select count(*) from sys.columns where object_id = object_id('t')"));
        _ = simulation.ExecuteNonQuery("create procedure p as if 1 = 0 alter table t add id2 bigint identity");
        _ = simulation.AssertSqlError("alter table t add id2 bigint identity", 2744);
        _ = simulation.ExecuteNonQuery("create table u (a int)");
        _ = simulation.AssertSqlError("if 1 = 0 alter table u add x int identity, y int identity", 2744);
        _ = simulation.AssertSqlError("alter table t add id2 varchar(10) identity", 2749);
        _ = simulation.AssertSqlError("alter table t add id2 int null identity", 8147);
    }
}
