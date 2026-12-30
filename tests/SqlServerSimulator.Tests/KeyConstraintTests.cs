using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for PRIMARY KEY and UNIQUE constraints in CREATE TABLE:
/// inline + table-level grammar, named + auto-named constraints, NULL
/// semantics (PK rejects nullable; UNIQUE treats NULLs as equal — SQL Server's
/// signature divergence from ANSI), and Msg 2627 wording.
/// </summary>
[TestClass]
public sealed class KeyConstraintTests
{
    private static int RowCount(Simulation simulation, string projectionColumn, string tableName)
    {
        using var reader = simulation.ExecuteReader($"select {projectionColumn} from {tableName}");
        var count = 0;
        while (reader.Read())
            count++;
        return count;
    }

    [TestMethod]
    public void PrimaryKey_Inline_AcceptsInsert()
    {
        Assert.AreEqual(20, new Simulation().ExecuteScalar("""
            create table t (id int primary key, x int);
            insert t values (1, 10), (2, 20);
            select x from t where id = 2
            """));
    }

    [TestMethod]
    public void PrimaryKey_Inline_DefaultNullability_FlipsToNotNull()
    {
        // Declaring `int primary key` without explicit NULL/NOT NULL silently flips to NOT NULL.
        _ = new Simulation().AssertSqlError("""
            create table t (id int primary key);
            insert t values (null)
            """, 515);
    }

    [TestMethod]
    public void PrimaryKey_Inline_ExplicitNull_RaisesMsg8111()
        => new Simulation().AssertSqlError("create table t (id int null primary key)", 8111,
            "Cannot define PRIMARY KEY constraint on nullable column in table 't'.");

    [TestMethod]
    public void PrimaryKey_Inline_ExplicitNotNull_Works()
    {
        Assert.AreEqual(1, new Simulation().ExecuteScalar("""
            create table t (id int not null primary key);
            insert t values (1);
            select id from t
            """));
    }

    [TestMethod]
    public void PrimaryKey_Identity_Works()
    {
        Assert.AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (id int identity(1, 1) not null primary key, x int);
            insert t (x) values (10), (20);
            select id from t where x = 20
            """));
    }

    [TestMethod]
    public void PrimaryKey_DuplicateInsert_RaisesMsg2627()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int constraint pk_t primary key);
            insert t values (1)
            """);
        simulation.AssertSqlError("insert t values (1)", 2627,
            "Violation of PRIMARY KEY constraint 'pk_t'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (1).");
    }

    [TestMethod]
    public void PrimaryKey_DuplicateInsert_StringValue_RendersWithoutQuotes()
    {
        // SQL Server prints the duplicate string value bare (no surrounding quotes), unlike SqlValue.ToString.
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id nvarchar(50) not null constraint pk_t primary key);
            insert t values ('alpha')
            """);
        simulation.AssertSqlError("insert t values ('alpha')", 2627,
            "Violation of PRIMARY KEY constraint 'pk_t'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (alpha).");
    }

    [TestMethod]
    public void PrimaryKey_TableLevel_Composite_Works()
    {
        Assert.AreEqual(200, new Simulation().ExecuteScalar("""
            create table t (a int not null, b int not null, c int, constraint pk_t primary key (a, b));
            insert t values (1, 2, 100), (1, 3, 200), (2, 2, 300);
            select c from t where a = 1 and b = 3
            """));
    }

    [TestMethod]
    public void PrimaryKey_TableLevel_Composite_DuplicatePartialKeyOk()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int not null, b int not null, constraint pk_t primary key (a, b));
            insert t values (1, 2), (1, 3)
            """);
        Assert.AreEqual(2, RowCount(simulation, "a", "t"));
    }

    [TestMethod]
    public void PrimaryKey_TableLevel_Composite_DuplicateRaises()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int not null, b int not null, c int, constraint pk_t primary key (a, b));
            insert t values (1, 2, 100)
            """);
        simulation.AssertSqlError("insert t values (1, 2, 999)", 2627,
            "Violation of PRIMARY KEY constraint 'pk_t'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (1, 2).");
    }

    [TestMethod]
    public void PrimaryKey_TableLevel_OnExplicitNullColumn_RaisesMsg8111()
        => new Simulation().AssertSqlError("create table t (a int null, b int, constraint pk_t primary key (a, b))", 8111,
            "Cannot define PRIMARY KEY constraint on nullable column in table 't'.");

    [TestMethod]
    public void PrimaryKey_TableLevel_BareColumns_PromoteToNotNull()
    {
        // Probe-confirmed against SQL Server 2025: table-level PK promotes
        // bare-int columns (no explicit NULL/NOT NULL) to NOT NULL —
        // inserting NULL surfaces Msg 515 rather than ignoring the PK.
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int, b int, constraint pk_t primary key (a, b))");
        _ = simulation.AssertSqlError("insert t values (null, 2)", 515);
    }

    [TestMethod]
    public void PrimaryKey_Multiple_RaisesMsg8110()
        => new Simulation().AssertSqlError("create table t (a int primary key, b int primary key)", 8110,
            "Cannot add multiple PRIMARY KEY constraints to table 't'.");

    [TestMethod]
    public void PrimaryKey_Multiple_InlineAndTableLevel_RaisesMsg8110()
        => _ = new Simulation().AssertSqlError(
            "create table t (a int not null primary key, b int not null, constraint pk_t primary key (b))", 8110);

    [TestMethod]
    [DataRow("text")]
    [DataRow("ntext")]
    [DataRow("image")]
    public void PrimaryKey_OnLobType_RaisesMsg1919(string columnType)
        => new Simulation().AssertSqlError($"create table t (a {columnType} primary key)", 1919,
            "Column 'a' in table 't' is of a type that is invalid for use as a key column in an index.");

    [TestMethod]
    public void PrimaryKey_OnVarcharMax_RaisesMsg1919()
        => _ = new Simulation().AssertSqlError("create table t (a varchar(max) not null primary key)", 1919);

    [TestMethod]
    public void Unique_Inline_AllowsDistinctValues()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int unique);
            insert t values (1), (2), (3)
            """);
        Assert.AreEqual(3, RowCount(simulation, "a", "t"));
    }

    [TestMethod]
    public void Unique_Inline_DuplicateRaises2627WithUniqueKeyWord()
    {
        // SQL Server uses "UNIQUE KEY" (not "UNIQUE") in Msg 2627 wording.
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int constraint uq_t unique);
            insert t values (1)
            """);
        simulation.AssertSqlError("insert t values (1)", 2627,
            "Violation of UNIQUE KEY constraint 'uq_t'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (1).");
    }

    [TestMethod]
    public void Unique_Inline_NullableColumn_AllowsOneNull()
    {
        // Single NULL through single-column UNIQUE allowed (NULLs treated as equal — distinct from ANSI).
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int unique);
            insert t values (null)
            """);
        Assert.AreEqual(1, RowCount(simulation, "a", "t"));
    }

    [TestMethod]
    public void Unique_Inline_SecondNull_RaisesMsg2627WithNullDisplay()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int constraint uq_t unique);
            insert t values (null)
            """);
        simulation.AssertSqlError("insert t values (null)", 2627,
            "Violation of UNIQUE KEY constraint 'uq_t'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (<NULL>).");
    }

    [TestMethod]
    public void Unique_Composite_NullsTreatedAsEqual()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int, b int, constraint uq_t unique (a, b));
            insert t values (null, 1), (1, null), (null, null)
            """);
        simulation.AssertSqlError("insert t values (null, 1)", 2627,
            "Violation of UNIQUE KEY constraint 'uq_t'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (<NULL>, 1).");
    }

    [TestMethod]
    public void Unique_Composite_AllNullDuplicate_RaisesWithBothNullDisplay()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int, b int, constraint uq_t unique (a, b));
            insert t values (null, null)
            """);
        simulation.AssertSqlError("insert t values (null, null)", 2627,
            "Violation of UNIQUE KEY constraint 'uq_t'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (<NULL>, <NULL>).");
    }

    [TestMethod]
    public void Unique_TableLevelUnnamed_AutoNameMatchesShape()
    {
        // Auto-name shape: UQ__<table truncated>__<16 hex>. Hex is deterministic FNV but cosmetic.
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int, unique (a));
            insert t values (1)
            """);
        var ex = simulation.AssertSqlError("insert t values (1)", 2627);
        Assert.StartsWith("Violation of UNIQUE KEY constraint 'UQ__t__", ex.Message);
        Assert.Contains("'. Cannot insert duplicate key in object 'dbo.t'. The duplicate key value is (1).", ex.Message);
    }

    [TestMethod]
    public void PrimaryKey_TableLevelUnnamed_AutoNameStartsWithPK()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int not null, primary key (a));
            insert t values (1)
            """);
        var ex = simulation.AssertSqlError("insert t values (1)", 2627);
        Assert.StartsWith("Violation of PRIMARY KEY constraint 'PK__t__", ex.Message);
    }

    [TestMethod]
    public void PrimaryKey_Clustered_Accepted()
    {
        Assert.AreEqual(1, new Simulation().ExecuteScalar("""
            create table t (id int primary key clustered);
            insert t values (1);
            select id from t
            """));
    }

    [TestMethod]
    public void Unique_NonClustered_Accepted()
    {
        Assert.AreEqual(1, new Simulation().ExecuteScalar("""
            create table t (id int unique nonclustered);
            insert t values (1);
            select id from t
            """));
    }

    [TestMethod]
    public void PrimaryKey_TableLevel_AscDesc_Accepted()
    {
        // ASC/DESC parses; the catalog reports it as the key column's direction.
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int not null, b int not null, primary key (a asc, b desc));
            insert t values (1, 2)
            """);
        Assert.AreEqual(1, RowCount(simulation, "a", "t"));
    }

    [TestMethod]
    public void Unique_PreservesUserNamedConstraint_InMessage()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int, b int, constraint my_unique_x unique (a, b));
            insert t values (1, 2)
            """);
        var ex = simulation.AssertSqlError("insert t values (1, 2)", 2627);
        Assert.Contains("constraint 'my_unique_x'", ex.Message);
    }

    [TestMethod]
    public void PrimaryKey_AndUnique_OnSameTable_BothEnforced()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int constraint pk_t primary key, x int constraint uq_t unique);
            insert t values (1, 100)
            """);

        var pkEx = simulation.AssertSqlError("insert t values (1, 200)", 2627);
        Assert.Contains("PRIMARY KEY constraint 'pk_t'", pkEx.Message);

        var uqEx = simulation.AssertSqlError("insert t values (2, 100)", 2627);
        Assert.Contains("UNIQUE KEY constraint 'uq_t'", uqEx.Message);
    }

    // --- PK / UNIQUE on computed columns ---

    [TestMethod]
    public void PrimaryKey_OnNonPersistedComputed_RaisesMsg1711()
    {
        // Probe-confirmed: real SQL Server raises Msg 1711 at CREATE TABLE when
        // PK targets a non-persisted computed column.
        var ex = new Simulation().AssertSqlError(
            "create table t (a int not null, c as a + 1, primary key (c))", 1711);
        Assert.Contains("computed column has to be persisted", ex.Message);
        Assert.Contains("'c'", ex.Message);
    }

    [TestMethod]
    public void PrimaryKey_OnPersistedComputed_PromotesToNotNull()
    {
        // Probe-confirmed: a PERSISTED computed column named by a PRIMARY KEY
        // is promoted to NOT NULL exactly as a regular column is, even when
        // the expression's source column is nullable — so no Msg 8111, and a
        // row whose expression evaluates to NULL fails with Msg 515 instead.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (a int null, c as a + 1 persisted, primary key (c));
            insert t (a) values (1)
            """);
        Assert.AreEqual("NO", sim.ExecuteScalar(
            "select is_nullable from information_schema.columns where table_name = 't' and column_name = 'c'"));
        var ex = sim.AssertSqlError("insert t (a) values (null)", 515);
        Assert.Contains("column 'c'", ex.Message);
    }

    [TestMethod]
    public void PrimaryKey_OnPersistedComputed_Inline_PromotesToNotNull()
        => Assert.AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (a int null, c as a + 1 persisted primary key);
            insert t (a) values (1), (2);
            select count(*) from t
            """));

    [TestMethod]
    public void PrimaryKey_OnPersistedNotNullComputed_TableLevel_Succeeds()
        => Assert.AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (a int not null, c as a + 1 persisted not null, primary key (c));
            insert t(a) values (1), (2);
            select count(*) from t
            """));

    [TestMethod]
    public void PrimaryKey_OnPersistedNotNullComputed_Inline_Succeeds()
        => Assert.AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (a int not null, c as a + 1 persisted not null primary key);
            insert t(a) values (1), (2);
            select count(*) from t
            """));

    [TestMethod]
    public void PrimaryKey_OnPersistedComputed_EnforcesUniqueness()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int not null, c as a + 1 persisted not null, primary key (c));
            insert t(a) values (1), (2)
            """);
        // a=1 → c=2 collides with existing c=2 from a=1
        var ex = simulation.AssertSqlError("insert t(a) values (1)", 2627);
        Assert.Contains("PRIMARY KEY", ex.Message);
        Assert.Contains("(2)", ex.Message);
    }

    [TestMethod]
    public void PrimaryKey_OnPersistedComputed_Compound_Succeeds()
        => Assert.AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (a int not null, c as a + 1 persisted not null, x int not null,
                            primary key (a, c));
            insert t(a, x) values (1, 100), (2, 200);
            select count(*) from t
            """));

    [TestMethod]
    public void Unique_OnPersistedComputed_TableLevel_Succeeds()
        => Assert.AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (a int not null, c as a * 10 persisted, unique (c));
            insert t(a) values (1), (2);
            select count(*) from t
            """));

    [TestMethod]
    public void Unique_OnPersistedComputed_EnforcesUniqueness()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int not null, c as a * 10 persisted, unique (c));
            insert t(a) values (1), (2)
            """);
        var ex = simulation.AssertSqlError("insert t(a) values (1)", 2627);
        Assert.Contains("UNIQUE KEY", ex.Message);
        Assert.Contains("(10)", ex.Message);
    }

    /// <summary>
    /// A UNIQUE constraint keys on a non-persisted computed column, and is
    /// enforced — the value is evaluated per row rather than read from a
    /// storage slot it doesn't have. Msg 2627 names the computed value.
    /// </summary>
    [TestMethod]
    public void Unique_OnNonPersistedComputed_Enforced()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int not null, c as a * 10, constraint uq_t unique (c));
            insert t(a) values (1), (2)
            """);
        var ex = simulation.AssertSqlError("insert t(a) values (1)", 2627);
        Assert.Contains("UNIQUE KEY constraint 'uq_t'", ex.Message);
        Assert.Contains("(10)", ex.Message);
    }

    /// <summary>Two rows of one statement collide with each other, not only with what is already stored.</summary>
    [TestMethod]
    public void Unique_OnNonPersistedComputed_CollidesWithinOneStatement()
        => _ = new Simulation().AssertSqlError("""
            create table t (a int not null, c as a * 10, unique (c));
            insert t(a) values (1), (1)
            """, 2627);

    /// <summary>An UPDATE that moves the computed key onto another row's is refused.</summary>
    [TestMethod]
    public void Unique_OnNonPersistedComputed_UpdateIntoCollision_Raises2627()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int not null primary key, a int not null, c as a * 10, unique (c));
            insert t(id, a) values (1, 1), (2, 2)
            """);
        _ = simulation.AssertSqlError("update t set a = 1 where id = 2", 2627);
        // A key that stands still is not a collision with itself.
        _ = simulation.ExecuteNonQuery("update t set a = a where id = 2");
    }

    /// <summary>
    /// Real's two preconditions for keying on a non-persisted computed column:
    /// the expression must be deterministic (Msg 2729) and precise (Msg 2799).
    /// </summary>
    [TestMethod]
    public void Unique_OnNonPersistedComputed_NonDeterministic_Raises2729()
    {
        var ex = new Simulation().AssertSqlError("create table t (a int not null, c as getdate(), unique (c))", 2729);
        AreEqual("Column 'c' in table 't' cannot be used in an index or statistics or as a partition key because it is non-deterministic.", ex.Errors[0].Message);
        AreEqual((1750, 1), (ex.Errors[1].Number, ex.Errors[1].State));
    }

    [TestMethod]
    public void Unique_OnNonPersistedComputed_Imprecise_Raises2799()
    {
        var ex = new Simulation().AssertSqlError(
            "create table t (a float not null, c as a * 2, constraint uq_t unique (c))", 2799);
        Assert.Contains("'uq_t' on table 't' because the computed column 'c' is imprecise and not persisted", ex.Errors[0].Message);
        AreEqual((1750, 1), (ex.Errors[1].Number, ex.Errors[1].State));
    }

    [TestMethod]
    public void AlterTable_AddPrimaryKey_OnPersistedComputed_Succeeds()
        => Assert.AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (a int not null, c as a + 1 persisted not null);
            insert t(a) values (1), (2);
            alter table t add constraint pk_t primary key (c);
            select count(*) from t
            """));

    [TestMethod]
    public void AlterTable_AddPrimaryKey_OnPersistedComputed_RejectsExistingDuplicate()
        => _ = new Simulation().AssertSqlError("""
            create table t (a int not null, c as a + 1 persisted not null);
            insert t(a) values (1), (1);
            alter table t add constraint pk_t primary key (c)
            """, 1505);

    [TestMethod]
    public void AlterTable_AddPrimaryKey_OnNonPersistedComputed_RaisesMsg8111()
        => _ = new Simulation().AssertSqlError("""
            create table t (a int not null, c as a + 1);
            alter table t add constraint pk_t primary key (c)
            """, 8111);

    [TestMethod]
    public void AlterTable_AddUnique_OnPersistedComputed_Succeeds()
        => Assert.AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (a int not null, c as a + 1 persisted);
            insert t(a) values (1), (2);
            alter table t add unique (c);
            select count(*) from t
            """));

    /// <summary>
    /// The ALTER form takes the same key, and validates the rows already
    /// present — Msg 1505 when two of them share the computed value.
    /// </summary>
    [TestMethod]
    public void AlterTable_AddUnique_OnNonPersistedComputed_Enforced()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a int not null, c as a + 1);
            insert t(a) values (1), (2);
            alter table t add constraint uq_t unique (c)
            """);
        _ = simulation.AssertSqlError("insert t(a) values (1)", 2627);
    }

    [TestMethod]
    public void AlterTable_AddUnique_OnNonPersistedComputed_ExistingDuplicate_Raises1505()
        => _ = new Simulation().AssertSqlError("""
            create table t (a int not null, c as a + 1);
            insert t(a) values (5), (5);
            alter table t add unique (c)
            """, 1505);

    [TestMethod]
    public void MergeInsert_DuplicateKey_RaisesMsg2627()
    {
        // EF Core's batched MERGE-INSERT shape; key enforcement must fire on MERGE write path too.
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int not null constraint pk_t primary key, x int);
            insert t values (1, 100)
            """);
        var ex = simulation.AssertSqlError(
            "merge into t using (values (1, 200)) as src (id, x) on 1=0 when not matched then insert (id, x) values (src.id, src.x);", 2627);
        Assert.Contains("PRIMARY KEY constraint 'pk_t'", ex.Message);
    }

    /// <summary>
    /// A single CREATE TABLE may declare at most one CLUSTERED key. Real gives
    /// this its own <b>Msg 8112</b> rather than the Msg 1902 the CREATE INDEX
    /// and ALTER ADD CONSTRAINT paths raise — 1902 names the pre-existing
    /// clustered index, which doesn't exist yet when both constraints arrive in
    /// the same statement (probe-confirmed against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void TwoClusteredConstraints_InOneCreateTable_Raises8112()
    {
        var ex = new Simulation().AssertSqlError(
            "create table t (a int not null primary key clustered, b int not null unique clustered)", 8112);
        Assert.AreEqual("Cannot add more than one clustered index for constraints on table 't'.", ex.Message);
    }

    /// <summary>
    /// The multiple-PRIMARY-KEY check outranks the clustered check — two PKs
    /// are both clustered by default, and real reports Msg 8110 for them
    /// (probe-confirmed), so gate order is load-bearing here.
    /// </summary>
    [TestMethod]
    public void TwoPrimaryKeys_BothClusteredByDefault_StillRaises8110()
        => new Simulation().AssertSqlError("create table t (a int primary key, b int primary key)", 8110);

    /// <summary>
    /// The constraint paths carry the same one-clustered-per-table rule the
    /// CREATE INDEX path already enforced: real raises <b>Msg 1902 State 3</b>
    /// naming the existing clustered index, whether it arrived as a constraint
    /// or as a CREATE CLUSTERED INDEX.
    /// </summary>
    [TestMethod]
    [DataRow("alter table t add constraint pk_t primary key clustered (a)", "alter table t add constraint uq_t unique clustered (b)", "pk_t")]
    public void SecondClusteredConstraint_ViaAlter_Raises1902(string first, string second, string existingName)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int not null, b int not null)");
        _ = sim.ExecuteNonQuery(first);

        var ex = sim.AssertSqlError(second, 1902);
        Assert.AreEqual(
            $"Cannot create more than one clustered index on table 't'. Drop the existing clustered index '{existingName}' before creating another.",
            ex.Errors[0].Message);
        Assert.AreEqual(3, ex.State);
    }

    /// <summary>
    /// A clustered constraint added after a CREATE CLUSTERED INDEX hits the
    /// same rule from the other direction.
    /// </summary>
    [TestMethod]
    public void ClusteredConstraint_AfterClusteredIndex_Raises1902()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int not null, b int not null)");
        _ = sim.ExecuteNonQuery("create clustered index ix_t on t(a)");

        var ex = sim.AssertSqlError("alter table t add constraint pk_t primary key clustered (b)", 1902);
        Assert.AreEqual(
            "Cannot create more than one clustered index on table 't'. Drop the existing clustered index 'ix_t' before creating another.",
            ex.Errors[0].Message);
    }

    /// <summary>
    /// A single clustered key — the overwhelmingly common shape — is untouched
    /// by either gate, including alongside a nonclustered UNIQUE.
    /// </summary>
    [TestMethod]
    [DataRow("create table t (a int not null primary key clustered, b bit not null default (0))")]
    [DataRow("create table t (a int not null primary key clustered, b int not null unique)")]
    [DataRow("create table t (a int identity(1,1) not null constraint pk_t primary key clustered, b int not null)")]
    public void SingleClusteredKey_Accepted(string sql)
        => _ = new Simulation().ExecuteNonQuery(sql);

    /// <summary>
    /// How Msg 2627 renders the offending key, across every key-eligible type.
    /// Each expectation is the reference server's own text, captured
    /// type-by-type on 2026-08-08; the rendering is not one per-type table but
    /// three rules — a string raw, the opaque-identifier family lower case, and
    /// everything else the ordinary implicit string conversion.
    /// </summary>
    [TestMethod]
    // The implicit conversion, which is what CAST(<value> AS varchar) gives:
    // the legacy datetime pair at style 0 rather than an ISO layout, …
    [DataRow("datetime", "'2026-08-08 01:02:03.457'", "Aug  8 2026  1:02AM")]
    [DataRow("smalldatetime", "'2026-08-08 01:02:00'", "Aug  8 2026  1:02AM")]
    // … the modern temporal types trimmed to their declared precision, …
    [DataRow("date", "'2026-08-08'", "2026-08-08")]
    [DataRow("datetime2(0)", "'2026-08-08 01:02:03'", "2026-08-08 01:02:03")]
    [DataRow("datetime2(3)", "'2026-08-08 01:02:03.456'", "2026-08-08 01:02:03.456")]
    [DataRow("datetime2(7)", "'2026-08-08 01:02:03.4567891'", "2026-08-08 01:02:03.4567891")]
    [DataRow("time(0)", "'01:02:03'", "01:02:03")]
    [DataRow("time(2)", "'01:02:03.45'", "01:02:03.45")]
    [DataRow("time(7)", "'01:02:03.4567891'", "01:02:03.4567891")]
    [DataRow("datetimeoffset(0)", "'2026-08-08 01:02:03 +05:30'", "2026-08-08 01:02:03 +05:30")]
    [DataRow("datetimeoffset(1)", "'2026-08-08 01:02:03.4 +05:30'", "2026-08-08 01:02:03.4 +05:30")]
    [DataRow("datetimeoffset(7)", "'2026-08-08 01:02:03.4567891 -08:00'", "2026-08-08 01:02:03.4567891 -08:00")]
    // … money at two decimals rather than its stored four, and float at style 0.
    [DataRow("money", "12345.678", "12345.68")]
    [DataRow("smallmoney", "1234.5678", "1234.57")]
    [DataRow("decimal(10, 4)", "123.4500", "123.4500")]
    [DataRow("float", "1234567890", "1.23457e+009")]
    [DataRow("bit", "1", "1")]
    [DataRow("bigint", "9223372036854775807", "9223372036854775807")]
    // A string is raw — no quotes, and char's padding kept.
    [DataRow("char(5)", "'ab'", "ab   ")]
    [DataRow("nvarchar(10)", "N'caf'", "caf")]
    // The opaque-identifier family is lower case, where each type's own
    // conversion renders upper case on real.
    [DataRow("uniqueidentifier", "'0E984725-C51C-4BF4-9960-E1C80E27ABA0'", "0e984725-c51c-4bf4-9960-e1c80e27aba0")]
    [DataRow("varbinary(8)", "0xDEADBEEF", "0xdeadbeef")]
    // hierarchyid reports its OrdPath bytes, not its path text.
    [DataRow("hierarchyid", "hierarchyid::Parse('/1/2/')", "0x5b40")]
    public void DuplicateKeyValue_RenderingPerType(string columnType, string literal, string expected)
    {
        var ex = new Simulation().AssertSqlError(
            $"create table t (a {columnType} not null constraint pk_t primary key); insert t values ({literal}), ({literal})",
            2627);
        Assert.Contains($"The duplicate key value is ({expected}).", ex.Message);
    }

    /// <summary>A <c>sql_variant</c> key unwraps and its inner value takes the same rules.</summary>
    [TestMethod]
    [DataRow("cast(42 as int)", "42")]
    [DataRow("cast('2026-08-08 01:02:03.457' as datetime)", "Aug  8 2026  1:02AM")]
    public void DuplicateKeyValue_SqlVariantUnwraps(string literal, string expected)
    {
        var ex = new Simulation().AssertSqlError(
            $"create table t (a sql_variant not null constraint pk_t primary key); insert t values ({literal}), ({literal})",
            2627);
        Assert.Contains($"The duplicate key value is ({expected}).", ex.Message);
    }

    /// <summary>A duplicate key names its table under the table's own schema (probed 2026-09-26 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("insert s.p values (1, 'z')", "Violation of PRIMARY KEY constraint 'pk_p'. Cannot insert duplicate key in object 's.p'. The duplicate key value is (1).")]
    [DataRow("insert s.p values (2, 'a')", "Violation of UNIQUE KEY constraint 'uq_code'. Cannot insert duplicate key in object 's.p'. The duplicate key value is (a).")]
    public void ADuplicateKey_NamesTheTablesSchema(string insert, string message)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create schema s", "create table s.p (id int constraint pk_p primary key, code varchar(5) constraint uq_code unique); insert s.p values (1, 'a')");
        sim.AssertSqlError(insert, 2627, message);
    }

    /// <summary>
    /// A LOB key follows Msg 1919 with the constraint's Msg 1750 at state 0, in
    /// CREATE TABLE — constraint or inline index — and ALTER TABLE alike
    /// (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table t (a nvarchar(max) primary key nonclustered)")]
    [DataRow("create table t (a nvarchar(max) unique)")]
    [DataRow("create table t (a text primary key)")]
    [DataRow("create table t (a nvarchar(max), index ix (a))")]
    [DataRow("create table t (a xml, index ix (a))")]
    [DataRow("create table t (a xml); alter table t add constraint uq unique (a)")]
    public void LobKey_Msg1919ThenMsg1750(string sql)
    {
        var ex = new Simulation().AssertSqlError(sql, 1919);
        AreEqual((1, 1750, 0), (ex.Errors[0].State, ex.Errors[1].Number, ex.Errors[1].State));
    }

    /// <summary>
    /// A sparse key column: a UNIQUE constraint refuses it with Msg 1919 state
    /// 2, a PRIMARY KEY with state 3 — unless the column says NULL outright,
    /// when the PRIMARY KEY's Msg 8111 comes first (probed 2026-09-30 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table t (a int sparse unique)", 1919, 2, 0)]
    [DataRow("create table t (a int sparse, constraint u unique (a))", 1919, 2, 0)]
    [DataRow("create table t (a int sparse null); alter table t add constraint u unique (a)", 1919, 2, 0)]
    [DataRow("create table t (a int sparse primary key)", 1919, 3, 1)]
    [DataRow("create table t (a int sparse, constraint p primary key (a))", 1919, 3, 1)]
    [DataRow("create table t (a int sparse null, b int not null, constraint p primary key (b, a))", 8111, 1, 0)]
    public void SparseKey_Refusals(string sql, int number, int state, int trailerState)
    {
        var ex = new Simulation().AssertSqlError(sql, number);
        AreEqual((state, 1750, trailerState), (ex.Errors[0].State, ex.Errors[1].Number, ex.Errors[1].State));
    }

    /// <summary>
    /// CREATE INDEX judges each key and included column's type ahead of its
    /// name and the clustered-index check — the refusal Django's
    /// <c>TextField(db_index=True)</c> meets (probed 2026-09-30 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create index i on dbo.t (a)", 1919, "Column 'a' in table 'dbo.t' is of a type that is invalid for use as a key column in an index.")]
    [DataRow("create index i on t (im)", 1919, "Column 'im' in table 't' is of a type that is invalid for use as a key column in an index.")]
    [DataRow("create index i on t (id, a) where id > 0", 1919, "Column 'a' in table 't' is of a type that is invalid for use as a key column in an index.")]
    [DataRow("create clustered index i on t (a)", 1919, "Column 'a' in table 't' is of a type that is invalid for use as a key column in an index.")]
    [DataRow("create index ix on t (a)", 1919, "Column 'a' in table 't' is of a type that is invalid for use as a key column in an index.")]
    [DataRow("create index i on t (d)", 1977, "Could not create index 'i' on table 't'. Only XML Index can be created on XML column 'd'.")]
    [DataRow("create index i on t (g)", 1978, "Column 'g' in table 't' is of a type that is invalid for use as a key column in an index or statistics.")]
    [DataRow("create index i on t (id) include (n)", 1999, "Column 'n' in table 't' is of a type that is invalid for use as included column in an index.")]
    public void CreateIndex_InvalidColumnType(string createIndex, int number, string message)
        => new Simulation().AssertSqlError(
            $"create table t (id int primary key, a nvarchar(max), d xml, g geography, n ntext, im image); create index ix on t (id); {createIndex}",
            number, message);

    [TestMethod]
    public void CreateIndex_IncludedMaxAndXmlColumns_Pass()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table t (id int primary key, a nvarchar(max), d xml);
            create index i1 on t (id) include (a);
            create index i2 on t (id) include (d);
            select count(*) from sys.indexes where object_id = object_id('t') and name like 'i_'
            """));

    /// <summary>
    /// An index CREATE TABLE declares reports an xml or spatial key as Msg
    /// 1919 and every refusal with Msg 1750 after it (probed 2026-09-30
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table t (a nvarchar(max), index ix (a))", 1919)]
    [DataRow("create table t (id int, d xml, index ix (d))", 1919)]
    [DataRow("create table t (id int, g geography, index ix (g))", 1919)]
    [DataRow("create table t (id int, n ntext, index ix (id) include (n))", 1999)]
    public void InlineIndex_InvalidColumnType_FollowedByMsg1750(string sql, int number)
    {
        var ex = new Simulation().AssertSqlError(sql, number);
        AreEqual(1750, ex.Errors[1].Number);
    }

    /// <summary>
    /// An index whose key columns can together pass 900 bytes clustered or
    /// 1700 nonclustered is built with Msg 1945 (probed 2026-10-01 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table t (a varchar(1000) primary key)", 1)]
    [DataRow("create table t (a varchar(1800) primary key nonclustered)", 1)]
    [DataRow("create table t (a varchar(1000) unique)", 0)]
    [DataRow("create table t (a varchar(1000), b varchar(1000)); create clustered index ix on t(a, b)", 1)]
    [DataRow("create table t (a varchar(1000)); create index ix on t(a)", 0)]
    public void WideIndexKey_SendsMsg1945(string sql, int warnings)
    {
        using var connection = new Simulation().CreateOpenConnection();
        var messages = new List<int>();
        ((SimulatedDbConnection)connection).InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(error => error.Number));
        _ = connection.CreateCommand(sql).ExecuteNonQuery();
        Assert.AreEqual(warnings, messages.Count(number => number == 1945));
    }

    /// <summary>A temp table's constraint name shares tempdb's namespace with the session's other temp tables (probed 2026-10-01).</summary>
    [TestMethod]
    public void TempTableConstraintName_CollidesAcrossTempTables()
        => _ = new Simulation().AssertSqlError("create table #t (a int constraint pk_tmp primary key); create table #u (a int constraint pk_tmp primary key)", 2714);

    /// <summary>A column-level key may name its columns, keying on all of them (probed 2026-10-02).</summary>
    [TestMethod]
    public void ColumnLevelKey_WithColumnList_KeysOnTheList()
        => AreEqual("ux:a,b", new Simulation().ExecuteScalar("""
            create table t (a int not null, b bigint constraint ux unique (a, b));
            insert t values (1, 1), (1, 2);
            select i.name + ':' + string_agg(c.name, ',') within group (order by ic.key_ordinal)
            from sys.indexes i join sys.index_columns ic on ic.object_id = i.object_id and ic.index_id = i.index_id
            join sys.columns c on c.object_id = i.object_id and c.column_id = ic.column_id
            where i.object_id = object_id('t') group by i.name
            """));

    /// <summary>The column carrying a listed primary key stays nullable unless listed (probed 2026-10-02).</summary>
    [TestMethod]
    public void ColumnLevelPrimaryKey_WithColumnList_PromotesOnlyListedColumns()
        => AreEqual("x:0,y:1", new Simulation().ExecuteScalar("""
            create table t (x int, y int primary key (x));
            select string_agg(name + ':' + cast(is_nullable as varchar), ',') within group (order by column_id) from sys.columns where object_id = object_id('t')
            """));

    [TestMethod]
    public void ColumnLevelKey_ListNamingMissingColumn_IsMsg1911()
        => _ = new Simulation().AssertSqlError("create table t (x int not null, y int not null unique (zz))", 1911);

    [TestMethod]
    public void ColumnLevelKey_ListRepeatingColumn_IsMsg1909()
        => _ = new Simulation().AssertSqlError("create table t (x int not null, y int not null, z int unique (x, y, x))", 1909);

    [TestMethod]
    public void ColumnLevelKey_ListOnAddedColumn_ReachesExistingColumns()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            create table t (x int not null, y int not null);
            alter table t add z int not null constraint k unique (x, z);
            select count(*) from sys.index_columns where object_id = object_id('t') and index_id = indexproperty(object_id('t'), 'k', 'IndexID') and column_id = 1
            """));

    [TestMethod]
    public void ColumnLevelForeignKey_NamingTwoColumns_IsMsg8140()
        => _ = new Simulation().AssertSqlError("""
            create table p (x int not null, y int not null, primary key (x, y));
            create table c (x int, y int foreign key (x, y) references p (x, y))
            """, 8140);

    [TestMethod]
    public void ColumnLevelForeignKey_NamingAnotherColumn_KeysOnIt()
        => AreEqual("a", new Simulation().ExecuteScalar("""
            create table p (x int not null primary key);
            create table c (a int, y int foreign key (a) references p (x));
            select col_name(parent_object_id, parent_column_id) from sys.foreign_key_columns
            """));

    [TestMethod]
    public void SecondNullabilityMarker_IsMsg8150()
    {
        var simulation = new Simulation();
        simulation.AssertSqlError("create table t (y int null not null)", 8150, "Multiple NULL constraints were specified for column 'y', table 't'.");
        AreEqual(0, simulation.AssertSqlError("create table t (y int not null null)", 8150).State);
    }
}
