namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for column <c>DEFAULT</c> clauses on <c>CREATE TABLE</c>:
/// the default expression fires only when the column is omitted from the
/// INSERT's destination column list, and <c>NEWSEQUENTIALID()</c> is
/// restricted to that grammar position.
/// </summary>
[TestClass]
public sealed class DefaultClauseTests
{
    [TestMethod]
    public void Default_LiteralFiresWhenColumnOmitted()
        => Assert.AreEqual("unset", new Simulation().ExecuteScalar("""
            create table t (id int, label nvarchar(20) not null default N'unset');
            insert t (id) values (1);
            select label from t
            """));

    [TestMethod]
    public void Default_DoesNotFireWhenColumnIsListed()
        => Assert.AreEqual("explicit", new Simulation().ExecuteScalar("""
            create table t (id int, label nvarchar(20) not null default N'unset');
            insert t (id, label) values (1, N'explicit');
            select label from t
            """));

    // SQL Server treats an explicit NULL in the VALUES list as a real value, not an
    // "omit and use default" — defaults only fire when the column itself is absent
    // from the column list.
    [TestMethod]
    public void Default_ExplicitNullOverridesDefault()
        => Assert.AreEqual(DBNull.Value, new Simulation().ExecuteScalar("""
            create table t (id int, label nvarchar(20) null default N'unset');
            insert t (id, label) values (1, null);
            select label from t
            """));

    // Real SQL Server accepts column constraints in any order; common EF Core output
    // is `NOT NULL DEFAULT (...)`, so this ordering must parse cleanly.
    [TestMethod]
    public void Default_OrderingFlexible_NotNullThenDefault()
        => Assert.AreEqual("a", new Simulation().ExecuteScalar("""
            create table t (id int, label nvarchar(20) not null default N'a');
            insert t (id) values (1);
            select label from t
            """));

    [TestMethod]
    public void Default_OrderingFlexible_DefaultThenNotNull()
        => Assert.AreEqual("a", new Simulation().ExecuteScalar("""
            create table t (id int, label nvarchar(20) default N'a' not null);
            insert t (id) values (1);
            select label from t
            """));

    [TestMethod]
    public void Default_ParenthesizedExpression()
        => Assert.AreEqual(3, new Simulation().ExecuteScalar("""
            create table t (id int, n int not null default (1 + 2));
            insert t (id) values (1);
            select n from t
            """));

    [TestMethod]
    public void Default_NewIdProducesDistinctValues()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, g uniqueidentifier not null default newid());
            insert t (id) values (1);
            insert t (id) values (2)
            """);
        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("select g from t order by id").ExecuteReader();
        Assert.IsTrue(reader.Read());
        var first = reader.GetGuid(0);
        Assert.IsTrue(reader.Read());
        var second = reader.GetGuid(0);
        Assert.AreNotEqual(first, second);
    }

    [TestMethod]
    public void NewSequentialId_DefaultFiresMonotonicGuids()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int, g uniqueidentifier not null default newsequentialid());
            insert t (id) values (0), (1), (2), (3), (4), (5), (6), (7), (8), (9)
            """);

        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("select g from t order by id").ExecuteReader();
        var guids = new List<Guid>();
        while (reader.Read())
            guids.Add(reader.GetGuid(0));

        Assert.HasCount(10, guids);
        for (var i = 1; i < guids.Count; i++)
            Assert.IsGreaterThan(guids[i - 1], guids[i], $"Guid at {i} was not greater than its predecessor");
    }

    // If the user supplies an explicit value for the GUID column, the default
    // expression must not fire — otherwise NEWSEQUENTIALID would burn a counter
    // slot per ignored row.
    [TestMethod]
    public void NewSequentialId_DoesNotAdvanceWhenColumnExplicitlyProvided()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int, g uniqueidentifier not null default newsequentialid())");
        var explicitGuid = Guid.NewGuid();

        using var connection = simulation.CreateOpenConnection();
        using (var insert = connection.CreateCommand("insert t (id, g) values (1, @g)", ("@g", explicitGuid)))
            _ = insert.ExecuteNonQuery();
        _ = simulation.ExecuteNonQuery("""
            insert t (id) values (2);
            insert t (id) values (3)
            """);

        using var reader = connection.CreateCommand("select g from t order by id").ExecuteReader();
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(explicitGuid, reader.GetGuid(0));
        Assert.IsTrue(reader.Read());
        var second = reader.GetGuid(0);
        Assert.IsTrue(reader.Read());
        var third = reader.GetGuid(0);
        Assert.IsGreaterThan(second, third);
    }

    [TestMethod]
    public void NewSequentialId_BareSelect_RaisesMsg302()
    {
        var ex = Assert.Throws<SimulatedSqlException>(() => new Simulation().ExecuteScalar("select newsequentialid()"));
        Assert.AreEqual("The newsequentialid() built-in function can only be used in a DEFAULT expression for a column of type 'uniqueidentifier' in a CREATE TABLE or ALTER TABLE statement. It cannot be combined with other operators to form a complex scalar expression.", ex.Message);
        Assert.AreEqual(302, ex.Number);
    }

    [TestMethod]
    public void NewSequentialId_InsertValuesList_RaisesMsg302()
        => _ = new Simulation().AssertSqlError("""
            create table t (g uniqueidentifier not null);
            insert t (g) values (newsequentialid())
            """, 302);

    [TestMethod]
    [DataRow("create table t (g uniqueidentifier not null default newsequentialid(1))")]
    [DataRow("select newsequentialid(null)")]
    [DataRow("select 1 + newsequentialid(1, 2)")]
    public void NewSequentialId_WithArguments_RaisesMsg174(string sql)
        => new Simulation().AssertSqlError(sql, 174, "The newsequentialid function requires 0 argument(s).");

    // SSMS-emitted DDL scripts wrap the DEFAULT body in parens around a
    // named constraint: `ALTER TABLE t ADD CONSTRAINT df DEFAULT
    // (newsequentialid()) FOR col`. Real SQL Server accepts both the bare
    // and parenthesized forms here. Probed against a generated
    // starting-database script on 2026-05-17.
    [TestMethod]
    public void NewSequentialId_AlterTableAddNamedDefault_Accepted()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, g uniqueidentifier not null);
            alter table t add constraint df_t_g default (newsequentialid()) for g;
            insert t (id) values (1)
            """);
        using var connection = sim.CreateOpenConnection();
        using var reader = connection.CreateCommand("select g from t").ExecuteReader();
        Assert.IsTrue(reader.Read());
        Assert.AreNotEqual(Guid.Empty, reader.GetGuid(0));
    }

    // sys.default_constraints.definition holds the default expression in SQL
    // Server's canonical form (probed 2026-09-26 against SQL Server 2025).
    [TestMethod]
    [DataRow("qty int default 0", "((0))")]
    [DataRow("created datetime default getdate()", "(getdate())")]
    [DataRow("code int default (1 + 2)", "((1)+(2))")]
    [DataRow("nm varchar(5) default 'x'", "('x')")]
    public void DefaultConstraint_Definition_HoldsTheCanonicalForm(string column, string expected)
        => Assert.AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table t (id int not null primary key, {column});
            select definition from sys.default_constraints
            """));

    [TestMethod]
    public void DefaultConstraint_AlterAddDefault_Definition_HoldsTheCanonicalForm()
        => Assert.AreEqual("((-1))", new Simulation().ExecuteScalar("""
            create table t (id int not null primary key, b int);
            alter table t add constraint df default (-1) for b;
            select definition from sys.default_constraints where name = 'df'
            """));

    /// <summary>An aggregate in a default is refused as one in a WHERE is (probed 2026-12-29 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create table t (a int default sum(1))")]
    [DataRow("create table t (a int default 1 + isnull(max(1), 0))")]
    [DataRow("declare @t table (a int default count(*))")]
    [DataRow("create type tt as table (a int default sum(1))")]
    [DataRow("create table t (a int); alter table t add constraint d default sum(1) for a")]
    public void Aggregate_Raises147(string statement) => _ = new Simulation().AssertSqlError(statement, 147);
}
