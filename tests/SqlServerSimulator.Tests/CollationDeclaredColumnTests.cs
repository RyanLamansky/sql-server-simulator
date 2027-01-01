using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Public-surface coverage for per-column declared collation: ORDER BY /
/// equality / LIKE / GROUP BY honor the column's pinned collation; cross-
/// collation operand pairs raise Msg 468 (comparison / set ops / LIKE) and
/// Msg 457 (concat); the <c>COLLATE</c> postfix overrides; ALTER COLUMN
/// preserves declared collation when no clause is specified; and <c>#temp</c>
/// inherits the active database's default. Counterpart to
/// <see cref="CollationBehaviorTests"/> which covers only the
/// <c>SQL_Latin1_General_CP1_CI_AS</c> default.
/// </summary>
[TestClass]
public sealed class CollationDeclaredColumnTests
{
    /// <summary>
    /// <c>Latin1_General_BIN</c> sorts by codepoint, so uppercase precedes
    /// lowercase. Demonstrates that ORDER BY routes through the column's
    /// declared collation rather than the database default's case-insensitive
    /// rules.
    /// </summary>
    [TestMethod]
    public void OrderBy_BinaryColumn_SortsByCodepoint()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20) collate Latin1_General_BIN);
            insert t values ('Apple'), ('apple'), ('Banana'), ('banana')
            """);
        using var reader = sim.CreateCommand("select s from t order by s").ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(reader.GetString(0));
        CollectionAssert.AreEqual(new[] { "Apple", "Banana", "apple", "banana" }, rows);
    }

    /// <summary>
    /// <c>Latin1_General_CS_AS</c> is case-sensitive, so <c>'A' = 'a'</c>
    /// returns false (column-vs-literal goes through coercibility resolution:
    /// the Implicit column wins, literal coerces to the column's collation).
    /// </summary>
    [TestMethod]
    public void Equality_CaseSensitiveColumn_DistinguishesCase()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20) collate Latin1_General_CS_AS);
            insert t values ('Apple'), ('apple')
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s = 'Apple'"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s = 'apple'"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from t where s = 'APPLE'"));
    }

    /// <summary>
    /// <c>Latin1_General_BIN2</c> equality is pure codepoint: <c>'é' = 'e'</c>
    /// returns false (no accent folding), unlike the database default which
    /// folds accents.
    /// </summary>
    [TestMethod]
    public void Equality_BinaryColumn_DoesNotFoldAccents()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s nvarchar(20) collate Latin1_General_BIN2);
            insert t values (N'café')
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s = N'café'"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from t where s = N'cafe'"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from t where s = N'CAFÉ'"));
    }

    /// <summary>
    /// GROUP BY and DISTINCT bucket through the column's collation. A
    /// case-sensitive column produces distinct buckets per case; the
    /// default (case-insensitive) column collapses them.
    /// </summary>
    [TestMethod]
    public void GroupBy_CaseSensitiveColumn_PreservesCaseDistinctions()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table cs (v varchar(20) collate Latin1_General_CS_AS);
            insert cs values ('A'), ('a'), ('A'), ('a');
            create table ci (v varchar(20));
            insert ci values ('A'), ('a'), ('A'), ('a')
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from (select distinct v from cs) d"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from (select distinct v from ci) d"));
    }

    /// <summary>
    /// LIKE consults the operand types' collation: a CS_AS column rejects
    /// case-mismatched patterns even when the literal would coerce to the
    /// column's collation (Implicit beats CoercibleDefault).
    /// </summary>
    [TestMethod]
    public void Like_CaseSensitiveColumn_RejectsCaseMismatch()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20) collate Latin1_General_CS_AS);
            insert t values ('Apple')
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s like 'App%'"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from t where s like 'app%'"));
    }

    /// <summary>
    /// Cross-collation column-to-column comparison (both Implicit, different
    /// collations) raises Msg 468 with the verbatim wording probed against
    /// SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void Equality_CrossCollation_RaisesMsg468()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS);
            insert a values ('x'); insert b values ('x')
            """);
        var ex = sim.AssertSqlError("select count(*) from a join b on a.s = b.s", 468);
        AreEqual((byte)9, ex.State);
        AreEqual(
            "Cannot resolve the collation conflict between \"Latin1_General_CS_AS\" and \"Latin1_General_CI_AS\" in the equal to operation.",
            ex.Message);
    }

    /// <summary>
    /// Msg 468 also fires for <c>&lt;&gt;</c>, <c>&lt;</c>, etc. — the operator
    /// name in the message reflects the actual operator, not just "equal to".
    /// </summary>
    [TestMethod]
    [DataRow("=", "equal to")]
    [DataRow("<>", "not equal to")]
    [DataRow("<", "less than")]
    [DataRow(">", "greater than")]
    public void CrossCollation_OperatorNameInMsg468(string op, string opName)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS);
            insert a values ('x'); insert b values ('x')
            """);
        var ex = sim.AssertSqlError($"select count(*) from a, b where a.s {op} b.s", 468);
        Contains($"in the {opName} operation", ex.Message);
    }

    /// <summary>
    /// LIKE across cross-collation operands raises Msg 468 with operator
    /// name "like" (lowercase, matching probed wording).
    /// </summary>
    [TestMethod]
    public void Like_CrossCollation_RaisesMsg468()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS);
            insert a values ('x'); insert b values ('x')
            """);
        var ex = sim.AssertSqlError("select count(*) from a, b where a.s like b.s", 468);
        Contains("in the like operation", ex.Message);
    }

    /// <summary>
    /// String concat (<c>+</c>) across cross-collation operands raises
    /// Msg 457 ("Implicit conversion ... unresolved collation conflict").
    /// Distinct error path from comparison's Msg 468.
    /// </summary>
    [TestMethod]
    public void Concat_CrossCollation_RaisesMsg457()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS);
            insert a values ('x'); insert b values ('y')
            """);
        var ex = sim.AssertSqlError("select a.s + b.s from a, b", 457);
        // Verbatim from SQL Server 2025 for this exact pair — the message names
        // the conflicting collations (right operand's first) and the operator.
        AreEqual(
            "Implicit conversion of varchar value to varchar cannot be performed because the collation of the value is unresolved due to a collation conflict between \"Latin1_General_CS_AS\" and \"Latin1_General_CI_AS\" in add operator.",
            ex.Message);
    }

    /// <summary>
    /// <c>CONCAT</c> resolves its operands' collations the same way <c>+</c>
    /// does, so the result carries a column's collation rather than the
    /// database default: comparing the concatenation against a literal sorts
    /// under the column's rules. Probe-confirmed against SQL Server 2025.
    /// </summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CS_AS", 0)]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", 1)]
    public void Concat_ResultCarriesOperandCollation(string collation, int expectedMatches)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (s varchar(20) collate {collation}); insert t values ('x')");
        AreEqual(expectedMatches, sim.ExecuteScalar("select count(*) from t where concat(s, 'y') = 'XY'"));
    }

    /// <summary>
    /// A view's body binds at CREATE, so a projection whose operands can't
    /// agree on a collation fails there rather than at first read.
    /// </summary>
    [TestMethod]
    public void Concat_CrossCollationInViewBody_RaisesMsg451AtCreate()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS)
            """);
        sim.AssertSqlError(
            "create view v as select concat(a.s, b.s) as r from a, b",
            451,
            "Cannot resolve collation conflict between \"Latin1_General_CS_AS\" and \"Latin1_General_CI_AS\" in concat operator occurring in SELECT statement column 1.");
    }

    /// <summary>
    /// Coercibility precedence: a column reference (Implicit) compared to a
    /// literal (CoercibleDefault) coerces the literal to the column's
    /// collation. No 468 raised even though the column's collation differs
    /// from the simulator's database default.
    /// </summary>
    [TestMethod]
    public void Coercibility_LiteralCoercesToColumnCollation()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20) collate Latin1_General_BIN);
            insert t values ('Apple'), ('apple')
            """);
        // No Msg 468: literal coerces to column's BIN collation. BIN compare
        // is codepoint-strict, so only the exact-case literal matches.
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s = 'Apple'"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from t where s = 'APPLE'"));
    }

    /// <summary>
    /// <c>COLLATE</c> postfix on the operand overrides the column's
    /// declared collation (Explicit beats Implicit). The override applies
    /// the new collation at Explicit rank — overriding one side with the
    /// same name as the other resolves the conflict.
    /// </summary>
    [TestMethod]
    public void CollatePostfix_ResolvesCrossCollationConflict()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS);
            insert a values ('Apple'); insert b values ('apple')
            """);
        // Force both to CI_AS via explicit COLLATE; case-insensitive match.
        AreEqual(1, sim.ExecuteScalar(
            "select count(*) from a, b where a.s = b.s collate Latin1_General_CI_AS"));
        // Force both to CS_AS; case-sensitive mismatch → 0 rows.
        AreEqual(0, sim.ExecuteScalar(
            "select count(*) from a, b where a.s collate Latin1_General_CS_AS = b.s"));
    }

    /// <summary>
    /// <c>COLLATE</c> postfix on a non-string operand raises Msg 447 while
    /// compiling — over an empty table, and ahead of an unknown collation's
    /// Msg 448 (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select 5 collate Latin1_General_CI_AS", "int")]
    [DataRow("select 1 collate nosuch", "int")]
    [DataRow("select null collate Latin1_General_CI_AS", "NULL")]
    [DataRow("select cast(null as int) collate Latin1_General_CI_AS", "int")]
    [DataRow("select cast('<a/>' as xml) collate Latin1_General_CI_AS", "xml")]
    [DataRow("create table t (a int); select 1 from t where a collate Latin1_General_CI_AS = 1", "int")]
    [DataRow("create table t (a int); select a from t order by a collate nosuch", "int")]
    public void CollatePostfix_OnNonString_RaisesMsg447(string sql, string type)
        => new Simulation().AssertSqlError(sql, 447, $"Expression type {type} is invalid for COLLATE clause.");

    [TestMethod]
    public void CollatePostfix_UnknownCollationOverAString_RaisesMsg448()
        => new Simulation().AssertSqlError("create table t (b varchar(5)); select 1 from t where b collate nosuch = 'x'", 448, "Invalid collation 'nosuch'.");

    /// <summary>
    /// <c>COLLATE</c> postfix on a NULL operand returns NULL of the
    /// rewrapped type — no Msg 447 since the inner is NULL-of-string.
    /// </summary>
    [TestMethod]
    public void CollatePostfix_OnTypedNullString_ReturnsNullNotError()
        => IsNull(new Simulation().ExecuteScalar(
            "select cast(null as varchar(10)) collate Latin1_General_BIN"));

    /// <summary>
    /// ALTER COLUMN with no COLLATE clause resets the column to the database
    /// default, as real does: the declared collation is part of the column's
    /// definition, which the restatement replaces.
    /// </summary>
    [TestMethod]
    public void AlterColumn_WithoutCollateClause_ResetsToDatabaseDefault()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20) collate Latin1_General_CS_AS);
            insert t values ('Apple');
            alter table t alter column s varchar(50);
            insert t values ('apple')
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from t where s = 'Apple'"));
        AreEqual("SQL_Latin1_General_CP1_CI_AS", sim.ExecuteScalar(
            "select collation_name from sys.columns where name = 's'"));
    }

    /// <summary>
    /// ALTER COLUMN with an explicit COLLATE clause changes the column's
    /// pinned collation — subsequent compares use the new rules.
    /// </summary>
    [TestMethod]
    public void AlterColumn_WithCollateClause_ChangesPinnedCollation()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20) collate Latin1_General_CS_AS);
            insert t values ('Apple');
            alter table t alter column s varchar(20) collate Latin1_General_CI_AS
            """);
        // Was CS_AS, now CI_AS — case-insensitive match returns 1.
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s = 'APPLE'"));
        AreEqual("Latin1_General_CI_AS", sim.ExecuteScalar(
            "select collation_name from sys.columns where name = 's'"));
    }

    /// <summary>
    /// Hash agrees with equality under the declared collation: a
    /// case-sensitive column's DISTINCT preserves case distinctions, which
    /// requires the hash code path to also respect collation (matching the
    /// equality path).
    /// </summary>
    [TestMethod]
    public void DistinctHashContract_AgreesWithCaseSensitiveEquality()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (v varchar(20) collate Latin1_General_CS_AS);
            insert t values ('Apple'), ('apple'), ('APPLE'), ('Apple')
            """);
        // CS_AS distinct: 'Apple', 'apple', 'APPLE' → 3 buckets.
        AreEqual(3, sim.ExecuteScalar("select count(*) from (select distinct v from t) d"));
    }

    /// <summary>
    /// IN-list cross-collation raises Msg 468 — InExpression flows through
    /// the same CompareValuesPromoted entry point.
    /// </summary>
    [TestMethod]
    public void InList_CrossCollation_RaisesMsg468()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS);
            insert a values ('x'); insert b values ('x')
            """);
        _ = sim.AssertSqlError("select count(*) from a where s in (select b.s from b)", 468);
    }

    /// <summary>
    /// Each non-Latin1 locale collation registered in the catalog is
    /// recognized at parse time (CREATE TABLE accepts the COLLATE clause)
    /// and round-trips through <c>sys.columns.collation_name</c>.
    /// </summary>
    [TestMethod]
    [DataRow("Japanese_XJIS_140_CI_AS")]
    [DataRow("Chinese_PRC_CI_AS")]
    [DataRow("Turkish_CI_AS")]
    [DataRow("Latin1_General_CI_AS_KS_WS")]
    [DataRow("SQL_Latin1_General_CP437_CS_AS")]
    public void NewCollation_AcceptedAndRoundTripsThroughSysColumns(string collationName)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (s nvarchar(20) collate {collationName})");
        AreEqual(collationName, sim.ExecuteScalar(
            "select collation_name from sys.columns where name = 's'"));
    }

    /// <summary>
    /// Turkish collation honors the dotted/dotless i distinction: ASCII 'i'
    /// uppercases to Turkish 'İ' (dotted, U+0130), not 'I' (dotless). Under
    /// the Turkish case-fold, <c>'istanbul' = 'ISTANBUL'</c> is FALSE (the
    /// i's don't fold to each other). Same query under the database default
    /// (invariant culture) returns TRUE — demonstrating the comparer is
    /// actually wired through the Turkish culture, not silently falling
    /// back to the default.
    /// </summary>
    [TestMethod]
    public void TurkishCollation_HonorsDottedDotlessIRule()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table tr (s nvarchar(20) collate Turkish_CI_AS);
            create table dflt (s nvarchar(20));
            insert tr values (N'istanbul');
            insert dflt values (N'istanbul')
            """);
        // Turkish: i ≠ I under case-fold → 0 rows.
        AreEqual(0, sim.ExecuteScalar("select count(*) from tr where s = N'ISTANBUL'"));
        // Default (invariant CI_AS): i = I under case-fold → 1 row.
        AreEqual(1, sim.ExecuteScalar("select count(*) from dflt where s = N'ISTANBUL'"));
        // Turkish: 'istanbul' = 'istanbul' still works (same dotted-i on both sides).
        AreEqual(1, sim.ExecuteScalar("select count(*) from tr where s = N'istanbul'"));
    }

    /// <summary>
    /// An unknown collation name in a column definition is real's Msg 448 at
    /// state 2 (probed 2026-10-01 against SQL Server 2025). <c>Pashto_CI_AS</c>
    /// doesn't ship (only the v100 form does): the prefix is known, the suffix
    /// grammar is valid, but the specific combination is absent from the
    /// per-prefix tail-set catalog.
    /// </summary>
    [TestMethod]
    public void UnknownCollationName_RaisesMsg448()
        => new Simulation().AssertSqlError("create table t (s varchar(20) collate Pashto_CI_AS)", 448, "Invalid collation 'Pashto_CI_AS'.");

    /// <summary>
    /// Cross-database-default collation: when the active database has a
    /// non-default declared collation, newly created columns without an
    /// explicit COLLATE clause inherit that database default (rather than
    /// always defaulting to <c>SQL_Latin1_General_CP1_CI_AS</c>).
    /// </summary>
    [TestMethod]
    public void NewColumn_InheritsDatabaseDefaultCollation()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("alter database simulated collate Latin1_General_CS_AS");
        _ = sim.ExecuteNonQuery("create table t (s varchar(20))");
        AreEqual("Latin1_General_CS_AS", sim.ExecuteScalar(
            "select collation_name from sys.columns where name = 's'"));
        // Behavior matches metadata: column is now case-sensitive.
        _ = sim.ExecuteNonQuery("insert t values ('Apple')");
        AreEqual(0, sim.ExecuteScalar("select count(*) from t where s = 'apple'"));
    }

    /// <summary>
    /// A temporary table's string columns take tempdb's collation whatever
    /// database the session is in, so one joined to a table of a database
    /// with another collation is Msg 468 until its column says
    /// <c>COLLATE database_default</c>, while a table variable's take the
    /// session database's (probed 2026-10-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void TempTable_TakesTempdbsCollation()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("alter database simulated collate Latin1_General_CS_AS").ExecuteNonQuery();
        _ = conn.CreateCommand("""
            create table u (s varchar(20)); insert u values ('Apple');
            create table #t (s varchar(20)); insert #t values ('Apple');
            create table #d (s varchar(20) collate database_default); insert #d values ('Apple')
            """).ExecuteNonQuery();
        AreEqual(468, Throws<SimulatedSqlException>(() => conn.CreateCommand("select count(*) from u join #t on u.s = #t.s").ExecuteScalar()).Number);
        AreEqual(1, conn.CreateCommand("select count(*) from u join #d on u.s = #d.s").ExecuteScalar());
        AreEqual(1, conn.CreateCommand("select count(*) from #t where s = 'apple'").ExecuteScalar());
        AreEqual(0, conn.CreateCommand("declare @t table (s varchar(20)); insert @t values ('Apple'); select count(*) from @t where s = 'apple'").ExecuteScalar());
    }

    /// <summary>
    /// A table created through a three-part name compares by its target
    /// database's collation, as its catalog row says (probed 2026-10-25
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void CrossDatabaseCreate_TakesTheTargetsCollation()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create database cs collate Latin1_General_CS_AS",
            "create table cs.dbo.t (a nvarchar(10), b varchar(10)); insert cs.dbo.t values (N'abc', 'abc')");
        AreEqual(0, simulation.ExecuteScalar("select count(*) from cs.dbo.t where a = N'ABC' or b = 'ABC'"));
    }

    /// <summary>
    /// <c>COLLATE database_default</c> in a table-variable column definition
    /// resolves to the active database's collation at bind time. SSMS's Disk
    /// Usage report declares <c>nvarchar(...) COLLATE database_default</c>
    /// table variables; before this the keyword was rejected as an
    /// unrecognized collation. Probe-confirmed against SQL Server 2025:
    /// <c>SQL_VARIANT_PROPERTY(..., 'Collation')</c> reports the active
    /// database's collation.
    /// </summary>
    [TestMethod]
    public void TableVariable_CollateDatabaseDefault_ResolvesToActiveDatabaseCollation()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("alter database simulated collate Latin1_General_CS_AS").ExecuteNonQuery();
        var coll = conn.CreateCommand(
            "declare @tv table (c nvarchar(10) collate database_default); insert @tv values (N'a'); " +
            "select convert(sysname, sql_variant_property(cast(c as sql_variant), 'Collation')) from @tv").ExecuteScalar();
        AreEqual("Latin1_General_CS_AS", coll);
    }

    /// <summary>
    /// <c>COLLATE database_default</c> on a <c>#temp</c> column resolves to the
    /// *session* database's collation — probe-confirmed the real server uses
    /// the connection's active database, not tempdb's, so the resolved value
    /// matches an ordinary column's.
    /// </summary>
    [TestMethod]
    public void TempTable_CollateDatabaseDefault_ResolvesToSessionDatabaseCollation()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("alter database simulated collate Latin1_General_CS_AS").ExecuteNonQuery();
        _ = conn.CreateCommand("create table #t (c nvarchar(10) collate database_default); insert #t values (N'a')").ExecuteNonQuery();
        var coll = conn.CreateCommand(
            "select convert(sysname, sql_variant_property(cast(c as sql_variant), 'Collation')) from #t").ExecuteScalar();
        AreEqual("Latin1_General_CS_AS", coll);
    }

    /// <summary>
    /// <c>COLLATE database_default</c> in a regular <c>CREATE TABLE</c> column
    /// records the resolved database collation in
    /// <c>sys.columns.collation_name</c> (matching real), and the keyword is
    /// case-insensitive.
    /// </summary>
    [TestMethod]
    public void CreateTable_CollateDatabaseDefault_RecordsResolvedCollationCaseInsensitive()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("alter database simulated collate Latin1_General_CS_AS").ExecuteNonQuery();
        _ = conn.CreateCommand("create table t (a nvarchar(10) collate DATABASE_DEFAULT)").ExecuteNonQuery();
        AreEqual("Latin1_General_CS_AS", conn.CreateCommand(
            "select collation_name from sys.columns where object_id = object_id('t') and name = 'a'").ExecuteScalar());
    }

    /// <summary>
    /// Expression-level <c>expr COLLATE database_default</c> resolves to the
    /// active database's collation (probe-confirmed), sharing the same
    /// keyword-resolution seam as the column-definition sites.
    /// </summary>
    [TestMethod]
    public void Expression_CollateDatabaseDefault_ResolvesToActiveDatabaseCollation()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("alter database simulated collate Latin1_General_CS_AS").ExecuteNonQuery();
        AreEqual("Latin1_General_CS_AS", conn.CreateCommand(
            "select convert(sysname, sql_variant_property(N'x' collate database_default, 'Collation'))").ExecuteScalar());
    }

    /// <summary>
    /// LIKE consults the column's collation's <c>CaseSensitive</c> flag —
    /// covers the <c>CultureCollation.CaseSensitive</c> property path the
    /// locale collations expose. The locale set is all case-insensitive
    /// (Japanese / Chinese / Turkish CI_AS), so LIKE matches a
    /// case-mismatched pattern.
    /// </summary>
    [TestMethod]
    public void Like_ThroughLocaleCollation_HonorsCaseInsensitivity()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s nvarchar(20) collate Chinese_PRC_CI_AS);
            insert t values (N'Hello')
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s like N'HEL%'"));
    }

    /// <summary>
    /// Exercises the Compare path through each non-default collation via
    /// ORDER BY — picks up the comparer wiring that wasn't reachable when
    /// columns silently fell back to the database default. Each collation's
    /// per-name sort parity with real SQL Server isn't asserted (deferred
    /// to per-name probes); the test only proves the comparer runs without
    /// throwing.
    /// </summary>
    [TestMethod]
    [DataRow("Latin1_General_100_CI_AS")]
    [DataRow("Latin1_General_CI_AS")]
    [DataRow("Latin1_General_CS_AS")]
    [DataRow("Latin1_General_BIN")]
    [DataRow("Latin1_General_BIN2")]
    [DataRow("Latin1_General_CI_AS_KS_WS")]
    [DataRow("SQL_Latin1_General_CP437_CS_AS")]
    [DataRow("Japanese_XJIS_140_CI_AS")]
    [DataRow("Chinese_PRC_CI_AS")]
    [DataRow("Turkish_CI_AS")]
    public void OrderBy_AnyDeclaredCollation_ExecutesWithoutError(string collationName)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"""
            create table t (s nvarchar(20) collate {collationName});
            insert t values (N'banana'), (N'apple'), (N'cherry')
            """);
        using var reader = sim.CreateCommand("select s from t order by s").ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(reader.GetString(0));
        HasCount(3, rows);
    }

    /// <summary>
    /// Same coverage motivation but for the hash path (DISTINCT bucketing).
    /// Three identical rows under any case-insensitive collation should
    /// collapse to one bucket; case-sensitive / binary collations preserve
    /// distinct case variants.
    /// </summary>
    [TestMethod]
    [DataRow("Latin1_General_100_CI_AS", 1)]
    [DataRow("Latin1_General_CI_AS", 1)]
    [DataRow("Latin1_General_CS_AS", 3)]
    [DataRow("Latin1_General_BIN", 3)]
    [DataRow("Latin1_General_BIN2", 3)]
    [DataRow("Latin1_General_CI_AS_KS_WS", 1)]
    [DataRow("SQL_Latin1_General_CP437_CS_AS", 3)]
    [DataRow("Japanese_XJIS_140_CI_AS", 1)]
    [DataRow("Chinese_PRC_CI_AS", 1)]
    [DataRow("Turkish_CI_AS", 1)]
    public void Distinct_ExercisesHashContractPerCollation(string collationName, int expectedDistinctCount)
    {
        var sim = new Simulation();
        // Pure-ASCII inputs avoid the Turkish-i edge case while still
        // exercising case-fold semantics for the CI collations. Three rows
        // differ only in case, so CI collapses to 1 bucket and CS / binary
        // keeps all 3.
        _ = sim.ExecuteNonQuery($"""
            create table t (s nvarchar(20) collate {collationName});
            insert t values (N'Apple'), (N'apple'), (N'APPLE')
            """);
        AreEqual(expectedDistinctCount, sim.ExecuteScalar(
            "select count(*) from (select distinct s from t) d"));
    }

    /// <summary>
    /// <c>varchar Latin1_General_BIN2</c> sorts by CP1252 byte order — which
    /// diverges from Unicode codepoint order in the 0x80-0x9F window. The
    /// euro sign U+20AC encodes to CP1252 byte 0x80, so it sorts BEFORE
    /// NBSP (U+00A0, CP1252 byte 0xA0). Probe-confirmed against SQL Server
    /// 2025 — order matches byte order across the test fixture.
    /// </summary>
    [TestMethod]
    public void OrderBy_VarcharBin2_UsesCp1252ByteOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(2) collate Latin1_General_BIN2);
            insert t values (nchar(161)), (nchar(8364)), (nchar(402)), (nchar(376)), (nchar(160))
            """);
        using var reader = sim.CreateCommand("select ascii(s) from t order by s").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read())
            rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 0x80, 0x83, 0x9F, 0xA0, 0xA1 }, rows);
    }

    /// <summary>
    /// <c>nvarchar Latin1_General_BIN2</c> sorts by UTF-16 code unit
    /// (16-bit big-endian value), <em>not</em> code point. The Microsoft
    /// docs say "BIN2 = code point sort" but the empirical behavior on
    /// SQL Server 2025 is code-unit — probe-confirmed with the
    /// supplementary char U+1F600 (emoji, encoded as surrogate pair
    /// D83D DE00) sorting BEFORE U+E000, which can only happen if the
    /// compare is code-unit (D83D &lt; E000) and not code-point
    /// (U+1F600 &gt; U+E000). For the BMP-only inputs here the two
    /// orderings happen to agree, so the assertion is the same either
    /// way — what's exercised is that nvarchar BIN2 sorts by something
    /// other than the varchar BIN2 CP1252 byte order. See
    /// <c>docs/collations.md</c> "Microsoft-docs-vs-real-behavior
    /// gap" for the contrast and citations.
    /// </summary>
    [TestMethod]
    public void OrderBy_NvarcharBin2_UsesCodeUnitOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s nvarchar(2) collate Latin1_General_BIN2);
            insert t values (nchar(161)), (nchar(8364)), (nchar(402)), (nchar(376)), (nchar(160))
            """);
        using var reader = sim.CreateCommand("select unicode(s) from t order by s").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read())
            rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 160, 161, 376, 402, 8364 }, rows);
    }

    /// <summary>
    /// <c>nvarchar Latin1_General_BIN2</c> with a supplementary character
    /// (U+1F600, 😀, encoded as surrogate pair D83D DE00) sorts BEFORE
    /// the high BMP char U+E000 because D83D &lt; E000 as 16-bit code
    /// units. Under a hypothetical code-point compare (which the docs
    /// claim) the supplementary U+1F600 would sort AFTER U+E000.
    /// Probe-confirmed against SQL Server 2025. This test catches any
    /// regression that would introduce "code-point fixing" logic into
    /// the binary collation body.
    /// </summary>
    [TestMethod]
    public void OrderBy_NvarcharBin2_SupplementaryCharSortsByCodeUnit()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int identity primary key, s nvarchar(4) collate Latin1_General_BIN2);
            insert t (s) values
                (nchar(57344)),                      -- U+E000
                (nchar(55357) + nchar(56832))        -- surrogate pair for U+1F600 (😀)
            """);
        // ORDER BY s should give: emoji (D83D…) before U+E000.
        // We project the first code unit's UNICODE() value to make the
        // assertion source-encoding-independent.
        using var reader = sim.CreateCommand("select unicode(s) from t order by s").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read())
            rows.Add(reader.GetInt32(0));
        // 55357 = 0xD83D (high surrogate of emoji, sorts first).
        // 57344 = 0xE000 (sorts second).
        CollectionAssert.AreEqual(new[] { 55357, 57344 }, rows);
    }

    /// <summary>
    /// <c>varchar Latin1_General_BIN</c> uses the same CP1252 byte body as
    /// BIN2 at the simulator's value layer — the BIN-vs-BIN2 code-page-
    /// prefix asymmetry isn't observable through a single-codepage value
    /// stack. Confirms the substitution wires up symmetrically for BIN.
    /// </summary>
    [TestMethod]
    public void OrderBy_VarcharBin_UsesCp1252ByteOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(2) collate Latin1_General_BIN);
            insert t values (nchar(8364)), (nchar(160)), (nchar(402))
            """);
        using var reader = sim.CreateCommand("select ascii(s) from t order by s").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read())
            rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 0x80, 0x83, 0xA0 }, rows);
    }

    /// <summary>
    /// DISTINCT hash on a varchar BIN2 column agrees with the CP1252
    /// byte-equality contract — duplicates collapse and CP1252-distinct
    /// values stay in separate buckets. Covers the GetHashCode path on
    /// <c>Cp1252BinaryCollation</c>.
    /// </summary>
    [TestMethod]
    public void Distinct_VarcharBin2_HashRespectsCp1252Bytes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(2) collate Latin1_General_BIN2);
            insert t values (N'€'), (N'€'), (N'ƒ')
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from (select distinct s from t) d"));
    }

    /// <summary>
    /// <c>char(N) Latin1_General_BIN2</c> picks up the CP1252 substitution
    /// through the same <c>CharSqlType.WithCollation</c> hook as varchar.
    /// Same input characters produce the same byte-order ranking.
    /// </summary>
    [TestMethod]
    public void OrderBy_CharBin2_UsesCp1252ByteOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s char(2) collate Latin1_General_BIN2);
            insert t values (nchar(8364)), (nchar(160)), (nchar(402))
            """);
        using var reader = sim.CreateCommand("select ascii(s) from t order by s").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read())
            rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 0x80, 0x83, 0xA0 }, rows);
    }

    /// <summary>
    /// Pre-SQL-Server-2005 <c>Latin1_General_BIN</c> on nvarchar has an
    /// asymmetric sort rule: position 0 is a 16-bit code-unit compare
    /// (matches BIN2), but position 1+ combines surrogate pairs into
    /// 32-bit scalars and code-point-compares. So <c>'Z' + N'😀'</c>
    /// (after the shared <c>'Z'</c>, the supplementary U+1F600 vs the
    /// high BMP U+E000) sorts as <c>0x1F600 &gt; 0xE000</c> — emoji-row
    /// LAST. Under BIN2 with the same data the comparison is code-unit
    /// (0xD83D &lt; 0xE000), so emoji-row sorts FIRST — see
    /// <see cref="OrderBy_NvarcharBin2_Position1Plus_KeepsCodeUnitOrder"/>
    /// for the companion contrast.
    /// </summary>
    [TestMethod]
    public void OrderBy_NvarcharBin_Position1Plus_UsesCodePointOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int identity primary key, s nvarchar(4) collate Latin1_General_BIN);
            insert t (s) values
                (N'Z' + nchar(55357) + nchar(56832)),  -- 'Z' + emoji U+1F600
                (N'Z' + nchar(57344))                  -- 'Z' + U+E000
            """);
        using var reader = sim.CreateCommand("select id from t order by s").ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
            ids.Add(reader.GetInt32(0));
        // 'Z'+U+E000 (id=2) sorts first; 'Z'+emoji (id=1) sorts second.
        CollectionAssert.AreEqual(new[] { 2, 1 }, ids);
    }

    /// <summary>
    /// Contrast to <see cref="OrderBy_NvarcharBin_Position1Plus_UsesCodePointOrder"/>:
    /// the same data under BIN2 sorts the opposite way because BIN2 is
    /// code-unit throughout (0xD83D &lt; 0xE000 at position 1).
    /// </summary>
    [TestMethod]
    public void OrderBy_NvarcharBin2_Position1Plus_KeepsCodeUnitOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int identity primary key, s nvarchar(4) collate Latin1_General_BIN2);
            insert t (s) values
                (N'Z' + nchar(55357) + nchar(56832)),
                (N'Z' + nchar(57344))
            """);
        using var reader = sim.CreateCommand("select id from t order by s").ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
            ids.Add(reader.GetInt32(0));
        // 'Z'+emoji (id=1) sorts first under code-unit; 'Z'+U+E000 (id=2) second.
        CollectionAssert.AreEqual(new[] { 1, 2 }, ids);
    }

    /// <summary>
    /// <c>Latin1_General_CI_AS_KS_WS</c> with <em>KS</em> (kanatype-
    /// sensitive) and <em>WS</em> (width-sensitive) flips active: the
    /// full-width katakana ア, hiragana あ, and half-width katakana ｱ
    /// all compare distinct. Under plain CI_AS (no KS/WS) the same trio
    /// folds together. Probe-confirmed against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void Equality_Latin1KsWs_DistinguishesKanaTypeAndWidth()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s nvarchar(2) collate Latin1_General_CI_AS_KS_WS);
            insert t values (N'ア'), (N'あ'), (N'ｱ')
            """);
        // Each value is distinct under KS+WS — DISTINCT preserves all three.
        AreEqual(3, sim.ExecuteScalar("select count(*) from (select distinct s from t) d"));
        // Equality also distinguishes: each value only matches itself.
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s = N'ア'"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s = N'あ'"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where s = N'ｱ'"));
    }

    /// <summary>
    /// Contrast to <see cref="Equality_Latin1KsWs_DistinguishesKanaTypeAndWidth"/>:
    /// under a plain CI_AS collation (no KS/WS), the same kana trio
    /// folds together — kanatype-insensitive + width-insensitive are
    /// the SQL Server defaults for "*_CI_AS" / "*_CS_AS" variants
    /// without explicit KS/WS markers.
    /// </summary>
    [TestMethod]
    public void Equality_PlainCiAs_FoldsKanaTypeAndWidth()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s nvarchar(2) collate Latin1_General_100_CI_AS);
            insert t values (N'ア'), (N'あ'), (N'ｱ')
            """);
        // All three fold together — DISTINCT collapses to one bucket.
        AreEqual(1, sim.ExecuteScalar("select count(*) from (select distinct s from t) d"));
        // Equality picks up all three regardless of which kana variant is on the right side.
        AreEqual(3, sim.ExecuteScalar("select count(*) from t where s = N'ア'"));
    }

    /// <summary>
    /// <c>varchar Latin1_General_100_BIN2_UTF8</c> sorts by UTF-8 byte order
    /// — which equals Unicode codepoint order. So {Z (U+005A), NBSP (U+00A0),
    /// ƒ (U+0192), € (U+20AC)} sorts in that codepoint order. Diverges from
    /// the CP1252-byte order of plain <c>varchar BIN2</c>, where € (CP1252
    /// 0x80) sorts BEFORE NBSP (CP1252 0xA0). Probe-confirmed against
    /// SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void OrderBy_VarcharBin2Utf8_UsesCodepointOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int identity primary key, s varchar(10) collate Latin1_General_100_BIN2_UTF8);
            insert t (s) values (N'€'), (nchar(160)), (N'ƒ'), ('Z')
            """);
        using var reader = sim.CreateCommand("select id from t order by s").ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
            ids.Add(reader.GetInt32(0));
        // Inserted as €(1), NBSP(2), ƒ(3), Z(4); codepoint order is Z, NBSP, ƒ, €.
        CollectionAssert.AreEqual(new[] { 4, 2, 3, 1 }, ids);
    }

    /// <summary>
    /// Contrast to <see cref="OrderBy_VarcharBin2Utf8_UsesCodepointOrder"/>:
    /// the same data on a plain <c>varchar BIN2</c> column sorts in CP1252
    /// byte order — Z, €, ƒ, NBSP — because under CP1252 storage € maps to
    /// byte 0x80 (before NBSP's 0xA0). UTF-8 storage flips €'s first byte
    /// to 0xE2 (after NBSP's 0xC2), inverting the relationship.
    /// </summary>
    [TestMethod]
    public void OrderBy_VarcharBin2_VsBin2Utf8_DifferAtCp1252HoleWindow()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int identity primary key, s varchar(10) collate Latin1_General_BIN2);
            insert t (s) values (N'€'), (nchar(160)), (N'ƒ'), ('Z')
            """);
        using var reader = sim.CreateCommand("select id from t order by s").ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
            ids.Add(reader.GetInt32(0));
        // Inserted as €(1), NBSP(2), ƒ(3), Z(4); CP1252 byte order is Z(0x5A), €(0x80), ƒ(0x83), NBSP(0xA0).
        CollectionAssert.AreEqual(new[] { 4, 1, 3, 2 }, ids);
    }

    /// <summary>
    /// <c>nvarchar Latin1_General_100_BIN2_UTF8</c> is a no-op on the UTF-8
    /// suffix — nvarchar storage stays UTF-16, and the sort body is
    /// <see cref="StringComparer.Ordinal"/> (UTF-16 code-unit), identical to
    /// plain <c>nvarchar BIN2</c>. Demonstrates that the codepoint-order
    /// dispatch happens only when the collation is pinned on a varchar /
    /// char column.
    /// </summary>
    [TestMethod]
    public void OrderBy_NvarcharBin2Utf8_MatchesNvarcharBin2CodeUnitOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int identity primary key, s nvarchar(4) collate Latin1_General_100_BIN2_UTF8);
            insert t (s) values
                (N'Z' + nchar(55357) + nchar(56832)),  -- 'Z' + emoji U+1F600 (high surrogate D83D)
                (N'Z' + nchar(57344))                  -- 'Z' + U+E000
            """);
        using var reader = sim.CreateCommand("select id from t order by s").ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
            ids.Add(reader.GetInt32(0));
        // Code-unit order on nvarchar: 0xD83D < 0xE000, so emoji-row (id=1) sorts first.
        CollectionAssert.AreEqual(new[] { 1, 2 }, ids);
    }

    /// <summary>
    /// <c>DATALENGTH</c> on a <c>varchar *_UTF8</c> column reflects UTF-8
    /// byte counts — `café` is 5 bytes (c=1, a=1, f=1, é=2), not 4
    /// characters. Probe-confirmed against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void Datalength_VarcharCiAsScUtf8_ReturnsUtf8ByteCount()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20) collate Latin1_General_100_CI_AS_SC_UTF8);
            insert t values (N'café')
            """);
        AreEqual(5, sim.ExecuteScalar("select datalength(s) from t"));
    }

    /// <summary>
    /// Same data through the BIN2_UTF8 sibling — UTF-8 storage is shared
    /// across all three <c>*_UTF8</c> collations, so the byte count
    /// matches. Distinct test catches a regression where only one of the
    /// three UTF-8 collations was wired correctly.
    /// </summary>
    [TestMethod]
    public void Datalength_VarcharBin2Utf8_ReturnsUtf8ByteCount()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20) collate Latin1_General_100_BIN2_UTF8);
            insert t values (N'café')
            """);
        AreEqual(5, sim.ExecuteScalar("select datalength(s) from t"));
    }

    /// <summary>
    /// Contrast: the same `café` literal on a default-collation
    /// <c>varchar</c> column stores 4 CP1252 bytes (é → 0xE9). Pins down
    /// the per-collation storage dispatch — the same .NET string produces
    /// different byte widths depending on the column's collation.
    /// </summary>
    [TestMethod]
    public void Datalength_VarcharDefault_ReturnsCp1252ByteCount()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(20));
            insert t values (N'café')
            """);
        AreEqual(4, sim.ExecuteScalar("select datalength(s) from t"));
    }

    /// <summary>
    /// <c>nvarchar *_UTF8</c> still uses UTF-16 storage — the _UTF8 suffix
    /// is varchar-only at the storage layer. `café` on
    /// <c>nvarchar(20) BIN2_UTF8</c> is 8 bytes (4 chars × 2 UTF-16 code
    /// units). Lock-in test for the "nvarchar ignores StorageEncoding" rule.
    /// </summary>
    [TestMethod]
    public void Datalength_NvarcharBin2Utf8_StaysUtf16()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s nvarchar(20) collate Latin1_General_100_BIN2_UTF8);
            insert t values (N'café')
            """);
        AreEqual(8, sim.ExecuteScalar("select datalength(s) from t"));
    }

    /// <summary>
    /// <c>char(N)</c> with a UTF-8 collation pads to N <em>bytes</em>, not
    /// N characters: real SQL Server stores `é` (2 UTF-8 bytes) in
    /// <c>char(5)</c> as `é` + 3 space bytes = 5 bytes total. Probe-
    /// confirmed against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void CharN_Utf8_PadsToNBytesNotChars()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s char(5) collate Latin1_General_100_CI_AS_SC_UTF8);
            insert t values (N'é')
            """);
        AreEqual(5, sim.ExecuteScalar("select datalength(s) from t"));
    }

    /// <summary>
    /// <c>varchar(N)</c> under a UTF-8 collation budgets N <em>bytes</em>:
    /// `é` (2 UTF-8 bytes) fits in <c>varchar(2)</c> exactly; adding any
    /// further byte overflows. Locks in <c>EnforceMaxLength</c>'s use of
    /// the column collation's <c>StorageEncoding</c>.
    /// </summary>
    [TestMethod]
    public void VarcharN_Utf8_BudgetIsBytesNotChars()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(2) collate Latin1_General_100_CI_AS_SC_UTF8);
            insert t values (N'é')
            """);
        AreEqual(2, sim.ExecuteScalar("select datalength(s) from t"));
        // 'éA' is 2 UTF-8 bytes + 1 byte = 3 bytes; exceeds varchar(2).
        // Default session raises the verbose Msg 2628 form (with table/
        // column/value), not the legacy 8152.
        _ = sim.AssertSqlError("insert t values (N'éA')", 2628);
    }

    /// <summary>
    /// Same value `é` on a default-collation <c>varchar(2)</c> stores 1
    /// CP1252 byte (0xE9), and there's room left for another ASCII byte:
    /// <c>'éA'</c> stores as 2 CP1252 bytes, fits exactly. Demonstrates
    /// the storage-encoding-driven budget difference between defaults and
    /// UTF-8 collations.
    /// </summary>
    [TestMethod]
    public void VarcharN_Default_BudgetIsCp1252Bytes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(2));
            insert t values (N'é'), (N'éA')
            """);
        AreEqual(1, sim.ExecuteScalar("select datalength(s) from t where s = N'é'"));
        AreEqual(2, sim.ExecuteScalar("select datalength(s) from t where s = N'éA'"));
    }

    /// <summary>
    /// DISTINCT hash on a <c>varchar BIN2_UTF8</c> column agrees with the
    /// UTF-8 byte-equality contract — duplicates collapse and codepoint-
    /// distinct values stay in separate buckets. Covers the GetHashCode
    /// path on <c>Utf8CodepointBinaryCollation</c>.
    /// </summary>
    [TestMethod]
    public void Distinct_VarcharBin2Utf8_HashRespectsUtf8Bytes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (s varchar(10) collate Latin1_General_100_BIN2_UTF8);
            insert t values (N'€'), (N'€'), (N'ƒ')
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from (select distinct s from t) d"));
    }

    /// <summary>
    /// <c>CAST(... AS char(N)) COLLATE …UTF8</c>: the postfix COLLATE swaps
    /// to a UTF-8 storage encoding after the CAST has already normalized
    /// the .NET string under the default CP1252 byte budget. Without re-
    /// normalization the encoder would overflow when the new UTF-8 byte
    /// count exceeds N. <c>CollateExpression.Run</c> re-routes char(N)
    /// values through <c>FromString</c> when the storage encoding changes,
    /// triggering <c>NormalizeFixedLengthStringToByteCount</c> under the
    /// new encoding. Four probe-confirmed shapes (SQL Server 2025,
    /// 2026-05-21).
    /// </summary>
    [TestMethod]
    [DataRow("N'é'", 1, "20", DisplayName = "N'é' -> char(1) UTF8 → 0x20 (é dropped, 1 space)")]
    [DataRow("N'éA'", 2, "C3A9", DisplayName = "N'éA' -> char(2) UTF8 → 0xC3A9 (é exact)")]
    [DataRow("N'Aé'", 2, "4120", DisplayName = "N'Aé' -> char(2) UTF8 → 0x4120 (A + space)")]
    [DataRow("N'AéB'", 3, "41C3A9", DisplayName = "N'AéB' -> char(3) UTF8 → 0x41C3A9 (Aé)")]
    public void CastAsCharN_WithPostfixCollateUtf8_MatchesByteBudget(string input, int n, string expectedHex)
    {
        var sim = new Simulation();
        var actualHex = Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(
            (string)sim.ExecuteScalar(
                $"select cast({input} as char({n})) collate Latin1_General_100_CI_AS_SC_UTF8")!));
        AreEqual(expectedHex, actualHex);
    }

    /// <summary>
    /// Scalar functions switch indexing semantics on the input value's
    /// collation: code-unit semantics under non-<c>_SC_</c>, codepoint
    /// semantics under <c>_SC_</c>. All eight affected functions
    /// probe-confirmed against SQL Server 2025 (2026-05-21) using a single
    /// supplementary character (😀 = U+1F600) as the test fixture.
    /// </summary>
    [TestMethod]
    [DataRow("len(N'😀' collate Latin1_General_100_CI_AS)", "2", DisplayName = "LEN non-SC = 2 code units")]
    [DataRow("len(N'😀' collate Latin1_General_100_CI_AS_SC_UTF8)", "1", DisplayName = "LEN SC = 1 codepoint")]
    [DataRow("len(N'a😀b' collate Latin1_General_100_CI_AS)", "4", DisplayName = "LEN non-SC a😀b = 4")]
    [DataRow("len(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8)", "3", DisplayName = "LEN SC a😀b = 3")]
    [DataRow("charindex(N'X', N'😀X' collate Latin1_General_100_CI_AS)", "3", DisplayName = "CHARINDEX non-SC = position 3")]
    [DataRow("charindex(N'X', N'😀X' collate Latin1_General_100_CI_AS_SC_UTF8)", "2", DisplayName = "CHARINDEX SC = position 2")]
    [DataRow("patindex(N'%X%', N'😀X' collate Latin1_General_100_CI_AS)", "3", DisplayName = "PATINDEX non-SC = 3")]
    [DataRow("patindex(N'%X%', N'😀X' collate Latin1_General_100_CI_AS_SC_UTF8)", "2", DisplayName = "PATINDEX SC = 2")]
    [DataRow("unicode(N'😀' collate Latin1_General_100_CI_AS)", "55357", DisplayName = "UNICODE non-SC = 55357 high surrogate")]
    [DataRow("unicode(N'😀' collate Latin1_General_100_CI_AS_SC_UTF8)", "128512", DisplayName = "UNICODE SC = 128512 codepoint")]
    public void SupplementaryCharFunctions_PositionAndLengthDispatch(string expression, string expectedScalar)
        => AreEqual(int.Parse(expectedScalar), new Simulation().ExecuteScalar($"select {expression}"));

    /// <summary>
    /// SUBSTRING / LEFT / RIGHT / REVERSE / STUFF return string results
    /// whose UTF-16 byte content differs between SC and non-SC. Compares
    /// the .NET string char-by-char to the expected UTF-16 LE byte hex —
    /// lone surrogates that real SQL Server preserves under non-SC are
    /// also preserved by the simulator (the nvarchar Encode/Decode path
    /// byte-copies directly, bypassing <c>Encoding.Unicode</c>'s lone-
    /// surrogate replacement).
    /// </summary>
    [TestMethod]
    [DataRow("substring(N'😀X' collate Latin1_General_100_CI_AS, 1, 1)", "3DD8", DisplayName = "SUBSTRING non-SC pos 1 len 1 = lone high surrogate")]
    [DataRow("substring(N'😀X' collate Latin1_General_100_CI_AS_SC_UTF8, 1, 1)", "3DD800DE", DisplayName = "SUBSTRING SC pos 1 len 1 = full emoji")]
    [DataRow("substring(N'😀X' collate Latin1_General_100_CI_AS, 2, 1)", "00DE", DisplayName = "SUBSTRING non-SC pos 2 len 1 = lone low surrogate")]
    [DataRow("substring(N'😀X' collate Latin1_General_100_CI_AS_SC_UTF8, 2, 1)", "5800", DisplayName = "SUBSTRING SC pos 2 len 1 = X")]
    [DataRow("left(N'😀X' collate Latin1_General_100_CI_AS, 1)", "3DD8", DisplayName = "LEFT non-SC")]
    [DataRow("left(N'😀X' collate Latin1_General_100_CI_AS_SC_UTF8, 1)", "3DD800DE", DisplayName = "LEFT SC")]
    [DataRow("right(N'X😀' collate Latin1_General_100_CI_AS, 1)", "00DE", DisplayName = "RIGHT non-SC")]
    [DataRow("right(N'X😀' collate Latin1_General_100_CI_AS_SC_UTF8, 1)", "3DD800DE", DisplayName = "RIGHT SC")]
    [DataRow("reverse(N'😀X' collate Latin1_General_100_CI_AS)", "580000DE3DD8", DisplayName = "REVERSE non-SC tears surrogate pair")]
    [DataRow("reverse(N'😀X' collate Latin1_General_100_CI_AS_SC_UTF8)", "58003DD800DE", DisplayName = "REVERSE SC keeps emoji intact")]
    [DataRow("stuff(N'😀X' collate Latin1_General_100_CI_AS, 1, 1, N'Y')", "590000DE5800", DisplayName = "STUFF non-SC replaces 1 code unit (high surrogate)")]
    [DataRow("stuff(N'😀X' collate Latin1_General_100_CI_AS_SC_UTF8, 1, 1, N'Y')", "59005800", DisplayName = "STUFF SC replaces 1 codepoint (whole emoji)")]
    public void SupplementaryCharFunctions_ResultByteContent(string expression, string expectedHex)
    {
        var result = (string)new Simulation().ExecuteScalar($"select {expression}")!;
        var actualHex = AsUtf16LeHex(result);
        AreEqual(expectedHex, actualHex);
    }

    /// <summary>Renders a .NET string as UTF-16 LE byte hex, preserving lone surrogates.</summary>
    private static string AsUtf16LeHex(string s)
    {
        var bytes = new byte[s.Length * 2];
        for (var i = 0; i < s.Length; i++)
        {
            bytes[i * 2] = (byte)(s[i] & 0xFF);
            bytes[(i * 2) + 1] = (byte)((s[i] >> 8) & 0xFF);
        }
        return Convert.ToHexString(bytes);
    }

    private static void IsNull(object? value) => Microsoft.VisualStudio.TestTools.UnitTesting.Assert.IsNull(value is DBNull ? null : value);

    /// <summary>
    /// Cross-collation set-op branches must resolve to one output collation.
    /// Value-comparing operators raise <b>Msg 468 State 9</b>; <c>UNION ALL</c>
    /// only concatenates but still has to name one collation for the output
    /// column, so it raises <b>Msg 457 State 1</b> instead. All wording
    /// verbatim from SQL Server 2025 — note the set operator is upper-cased
    /// where the comparison / <c>add</c> names are lower-cased, and that 468
    /// says "operation" where 457 says "operator".
    /// </summary>
    [TestMethod]
    [DataRow("union", 468, "Cannot resolve the collation conflict between \"Latin1_General_CS_AS\" and \"Latin1_General_CI_AS\" in the UNION operation.")]
    [DataRow("intersect", 468, "Cannot resolve the collation conflict between \"Latin1_General_CS_AS\" and \"Latin1_General_CI_AS\" in the INTERSECT operation.")]
    [DataRow("except", 468, "Cannot resolve the collation conflict between \"Latin1_General_CS_AS\" and \"Latin1_General_CI_AS\" in the EXCEPT operation.")]
    [DataRow("union all", 457, "Implicit conversion of varchar value to varchar cannot be performed because the collation of the value is unresolved due to a collation conflict between \"Latin1_General_CS_AS\" and \"Latin1_General_CI_AS\" in UNION ALL operator.")]
    public void SetOp_CrossCollation_Raises(string setOp, int errorNumber, string message)
    {
        var sim = SeededCrossCollationTables();
        var ex = sim.AssertSqlError($"select s from a {setOp} select s from b", errorNumber);
        AreEqual(message, ex.Message);
    }

    /// <summary>
    /// The conflict binds at compile time, so it fires with no rows to compare
    /// — probe-confirmed against SQL Server 2025, which rejects the statement
    /// on empty tables (and uncatchably, as a batch-aborting bind error).
    /// </summary>
    [TestMethod]
    public void SetOp_CrossCollation_RaisesOnEmptyTables()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS)
            """);
        _ = sim.AssertSqlError("select s from a union select s from b", 468);
    }

    /// <summary>
    /// The resolution paths stay clean: an explicit <c>COLLATE</c> on one
    /// branch outranks its partner, a literal branch is coercible-default and
    /// yields, matching collations never conflict, and non-string columns are
    /// untouched by the check.
    /// </summary>
    [TestMethod]
    [DataRow("select s collate Latin1_General_CS_AS from a union select s from b")]
    [DataRow("select s from a union select 'literal'")]
    [DataRow("select s from a union select s from a")]
    [DataRow("select 1 union select 2")]
    public void SetOp_ResolvableCollations_Succeed(string sql)
    {
        var sim = SeededCrossCollationTables();
        using var reader = sim.ExecuteReader(sql);
        while (reader.Read())
        {
            // Draining is the assertion — the statement must bind and run.
        }
    }

    private static Simulation SeededCrossCollationTables()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (s varchar(20) collate Latin1_General_CI_AS);
            create table b (s varchar(20) collate Latin1_General_CS_AS);
            insert a values ('x'); insert b values ('y')
            """);
        return sim;
    }

    /// <summary>
    /// A procedure's, a function's and a dynamic batch's parameters, and a
    /// function's result, are in the database's collation as a variable is,
    /// not the server's (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec pr 'abc', 'ABC'")]
    [DataRow("exec aliased 'abc', 'ABC'")]
    [DataRow("select dbo.f('abc', 'ABC')")]
    [DataRow("select r from i('abc', 'ABC')")]
    [DataRow("select r from m('abc', 'ABC')")]
    [DataRow("select case when dbo.same('abc') = dbo.same('ABC') then 'equal' else 'differ' end")]
    [DataRow("exec sp_executesql N'select case when @p = @q then ''equal'' else ''differ'' end', N'@p nvarchar(9), @q varchar(9)', 'abc', 'ABC'")]
    public void ModuleParameters_TakeTheDatabaseCollation(string query)
    {
        const string Compared = "case when @p = @q then 'equal' else 'differ' end";
        using var connection = new Simulation().CreateOpenConnection();
        foreach (var batch in new[]
        {
            "create database cs collate Latin1_General_CS_AS",
            "use cs",
            "create type al from nvarchar(9)",
            $"create procedure pr @p nvarchar(9), @q varchar(9) as select {Compared}",
            $"create procedure aliased @p al, @q al as select {Compared}",
            $"create function f(@p nvarchar(9), @q nvarchar(9)) returns varchar(9) as begin return {Compared} end",
            "create function same(@p nvarchar(9)) returns nvarchar(9) as begin return @p end",
            $"create function i(@p nvarchar(9), @q nvarchar(9)) returns table as return select {Compared} r",
            $"create function m(@p nvarchar(9), @q nvarchar(9)) returns @t table (r varchar(9)) as begin insert @t values ({Compared}); return end",
        })
        {
            _ = connection.CreateCommand(batch).ExecuteNonQuery();
        }
        AreEqual("differ", connection.CreateCommand(query).ExecuteScalar());
        // They follow the database's when it changes, which the multi-statement function holds back.
        if (query.Contains(" m(", StringComparison.Ordinal))
            return;
        _ = connection.CreateCommand("drop function m").ExecuteNonQuery();
        _ = connection.CreateCommand("alter database cs collate Latin1_General_CI_AS").ExecuteNonQuery();
        AreEqual("equal", connection.CreateCommand(query).ExecuteScalar());
    }
}
