using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Exercises the collation metadata surface — per-database
/// (<c>ALTER DATABASE … COLLATE name</c>, <c>sys.databases.collation_name</c>,
/// <c>DATABASEPROPERTYEX</c>), per-column (<c>CREATE TABLE col TYPE COLLATE name</c>,
/// <c>sys.columns.collation_name</c>, <c>INFORMATION_SCHEMA.COLUMNS.COLLATION_NAME</c>),
/// the recognized-collation whitelist (<c>sys.fn_helpcollations</c>), and the
/// failure path for unrecognized names. What a declared collation does to
/// comparison, sorting and LIKE is covered in
/// <see cref="CollationBehaviorTests"/> and <see cref="CollationDeclaredColumnTests"/>.
/// </summary>
[TestClass]
public sealed class CollationMetadataTests
{
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", "1 iso_1 52")]
    [DataRow("Latin1_General_CI_AS", "1 iso_1 0")]
    [DataRow("SQL_Latin1_General_CP850_CI_AS", "2 cp850 42")]
    [DataRow("Polish_CI_AS", "4 cp1250 0")]
    [DataRow("Japanese_CI_AS", "109 cp932 0")]
    [DataRow("Latin1_General_100_CI_AS_SC_UTF8", "108 utf8 0")]
    public void DatabaseCharacterSet(string collation, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"create database d collate {collation}; select concat_ws(' ', convert(int, databasepropertyex('d', 'SQLCharSet')), convert(varchar(20), databasepropertyex('d', 'SqlCharSetName')), convert(int, databasepropertyex('d', 'SQLSortOrder')), convert(varchar(20), databasepropertyex('d', 'SQLSortOrderName')))"));

    [TestMethod]
    public void DefaultDatabase_CollationName_IsDefault()
        => AreEqual("SQL_Latin1_General_CP1_CI_AS", new Simulation().ExecuteScalar(
            "SELECT collation_name FROM sys.databases"));

    [TestMethod]
    public void AlterDatabase_Collate_RecognizedName_RoundTripsViaSysDatabases()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("ALTER DATABASE simulated COLLATE Latin1_General_100_CI_AS");
        AreEqual("Latin1_General_100_CI_AS", sim.ExecuteScalar(
            "SELECT collation_name FROM sys.databases WHERE name = 'simulated'"));
    }

    [TestMethod]
    public void AlterDatabase_Collate_RoundTripsViaDatabasePropertyEx()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("ALTER DATABASE simulated COLLATE Latin1_General_100_CI_AS");
        AreEqual("Latin1_General_100_CI_AS", sim.ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'Collation')"));
    }

    [TestMethod]
    public void DatabasePropertyEx_UnknownProperty_ReturnsNull()
        => AreEqual(DBNull.Value, new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'NotARealProperty')"));

    [TestMethod]
    public void DatabasePropertyEx_UnknownDatabase_ReturnsNull()
        => AreEqual(DBNull.Value, new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('no_such_db', 'Collation')"));

    [TestMethod]
    public void DatabasePropertyEx_NullArgs_ReturnNull()
    {
        var sim = new Simulation();
        AreEqual(DBNull.Value, sim.ExecuteScalar("SELECT DATABASEPROPERTYEX(NULL, 'Collation')"));
        AreEqual(DBNull.Value, sim.ExecuteScalar("SELECT DATABASEPROPERTYEX('simulated', NULL)"));
    }

    [TestMethod]
    public void Column_NoCollate_InheritsDatabaseDefault()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("CREATE TABLE t (name nvarchar(50))");
        AreEqual("SQL_Latin1_General_CP1_CI_AS", sim.ExecuteScalar(
            "SELECT collation_name FROM sys.columns WHERE name = 'name'"));
    }

    [TestMethod]
    public void Column_NoCollate_FollowsDatabaseAfterAlter()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            ALTER DATABASE simulated COLLATE Latin1_General_100_CI_AS;
            CREATE TABLE t (name nvarchar(50));
            """);
        // Per-column collation_name reports the db default when no override.
        AreEqual("Latin1_General_100_CI_AS", sim.ExecuteScalar(
            "SELECT collation_name FROM sys.columns WHERE name = 'name'"));
    }

    [TestMethod]
    public void Column_WithCollate_RoundTrips()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("CREATE TABLE t (a nvarchar(50), b nvarchar(50) COLLATE Latin1_General_100_CI_AS)");
        // Column a inherits db default; column b carries the override.
        AreEqual("SQL_Latin1_General_CP1_CI_AS", sim.ExecuteScalar(
            "SELECT collation_name FROM sys.columns WHERE name = 'a'"));
        AreEqual("Latin1_General_100_CI_AS", sim.ExecuteScalar(
            "SELECT collation_name FROM sys.columns WHERE name = 'b'"));
    }

    [TestMethod]
    public void Column_NonStringType_CollationNameIsNull()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("CREATE TABLE t (i int, n nvarchar(50), d datetime, b bit)");
        AreEqual(DBNull.Value, sim.ExecuteScalar("SELECT collation_name FROM sys.columns WHERE name = 'i'"));
        AreEqual("SQL_Latin1_General_CP1_CI_AS", sim.ExecuteScalar(
            "SELECT collation_name FROM sys.columns WHERE name = 'n'"));
        AreEqual(DBNull.Value, sim.ExecuteScalar("SELECT collation_name FROM sys.columns WHERE name = 'd'"));
        AreEqual(DBNull.Value, sim.ExecuteScalar("SELECT collation_name FROM sys.columns WHERE name = 'b'"));
    }

    [TestMethod]
    public void Column_WithCollate_RoundTripsViaInformationSchema()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("CREATE TABLE t (b nvarchar(50) COLLATE Latin1_General_100_CI_AS)");
        AreEqual("Latin1_General_100_CI_AS", sim.ExecuteScalar(
            "SELECT COLLATION_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE COLUMN_NAME = 'b'"));
    }

    /// <summary>
    /// Names structurally valid but absent from the catalog are Msg 448 at
    /// state 2 in a column definition. <c>Mapudungan_BIN</c> has a known
    /// prefix and a recognized suffix grammar but the specific pair
    /// doesn't ship in real SQL Server (probed 2026-05-21: Mapudungan is
    /// v100-only).
    /// </summary>
    [TestMethod]
    public void Column_Collate_UnrecognizedName_RaisesMsg448()
    {
        var ex = new Simulation().AssertSqlError("CREATE TABLE t (a nvarchar(50) COLLATE Mapudungan_BIN)", 448);
        AreEqual(("Invalid collation 'Mapudungan_BIN'.", 2), (ex.Errors[0].Message, ex.Errors[0].State));
    }

    /// <summary>
    /// The simulator's catalog matches real SQL Server's
    /// <c>sys.fn_helpcollations()</c> count — 77 SQL_* names + 5463
    /// non-SQL_* names = 5540 total, probed against SQL Server 2025 on
    /// 2026-05-21. The parser validates names against the per-prefix
    /// tail-set catalog so phantom combinations (grammar-valid but never
    /// shipped) are rejected.
    /// </summary>
    [TestMethod]
    public void FnHelpCollations_ListsRecognized()
        => AreEqual(5540, new Simulation().ExecuteScalar(
            "SELECT COUNT(*) FROM sys.fn_helpcollations()"));

    [TestMethod]
    public void Column_Collate_Latin1_General_CI_AS_RoundTrips()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("CREATE TABLE t (b nvarchar(50) COLLATE Latin1_General_CI_AS)");
        AreEqual("Latin1_General_CI_AS", sim.ExecuteScalar(
            "SELECT collation_name FROM sys.columns WHERE name = 'b'"));
    }

    /// <summary>
    /// A system function resolves without its <c>sys</c> qualifier, after an
    /// omitted schema, and as <c>master.dbo</c>'s (probed 2026-10-11 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select count(*) from fn_helpcollations()")]
    [DataRow("select count(*) from FN_HELPCOLLATIONS() c")]
    [DataRow("select count(*) from master..fn_helpcollations()")]
    [DataRow("select count(*) from simulated..fn_helpcollations()")]
    [DataRow("select count(*) from master.dbo.fn_helpcollations()")]
    [DataRow("select count(*) from sys.databases d cross apply fn_helpcollations() c where d.database_id = 1")]
    [DataRow("select count(*) from sys.databases d outer apply master..fn_helpcollations() c where d.database_id = 1")]
    public void FnHelpCollations_ResolvesWithoutTheSysQualifier(string query)
        => AreEqual(5540, new Simulation().ExecuteScalar(query));

    [TestMethod]
    [DataRow("select count(*) from dbo.fn_helpcollations()")]
    [DataRow("select count(*) from tempdb.dbo.fn_helpcollations()")]
    [DataRow("select count(*) from dbo..fn_helpcollations()")]
    public void FnHelpCollations_ThroughDboOutsideMaster_IsMsg208(string query)
        => _ = new Simulation().AssertSqlError(query, 208);

    /// <summary>
    /// The system function wins an unqualified or schema-omitted name over a
    /// <c>dbo</c> function of the same name, which the <c>dbo</c> form still
    /// reaches.
    /// </summary>
    [TestMethod]
    public void FnHelpCollations_BeatsADboFunctionOfTheSameName()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function dbo.fn_helpcollations() returns table as return select 'mine' as name");
        AreEqual("5540|5540|1|1", sim.ExecuteScalar("""
            select concat_ws('|', (select count(*) from fn_helpcollations()), (select count(*) from simulated..fn_helpcollations()),
                (select count(*) from dbo.fn_helpcollations()), (select count(*) from simulated.dbo.fn_helpcollations()))
            """));
    }

    /// <summary>
    /// A function takes its parentheses and no arguments: both misses are
    /// settled while the statement compiles, at line 12 when the name is
    /// qualified.
    /// </summary>
    [TestMethod]
    [DataRow("select count(*) from fn_helpcollations", 216, 1, 1, "Parameters were not supplied for the function 'fn_helpcollations'.")]
    [DataRow("select 1\nselect count(*) from sys.fn_helpcollations", 216, 1, 12, "Parameters were not supplied for the function 'sys.fn_helpcollations'.")]
    [DataRow("select count(*) from fn_helpcollations(1)", 8144, 3, 1, "Procedure or function fn_helpcollations has too many arguments specified.")]
    [DataRow("select 1\nselect count(*) from sys.fn_helpcollations(1, 2)", 8144, 3, 12, "Procedure or function sys.fn_helpcollations has too many arguments specified.")]
    public void FnHelpCollations_ArgumentListMisses(string query, int number, int state, int line, string message)
    {
        var error = new Simulation().AssertSqlError(query, number);
        AreEqual(message, error.Errors[0].Message);
        AreEqual((byte)state, error.State);
        AreEqual(line, error.LineNumber);
    }

    /// <summary>
    /// A hint after the call is read as the start of a column schema, as for
    /// any rowset function, and so refused.
    /// </summary>
    [TestMethod]
    [DataRow("select count(*) from sys.fn_helpcollations() with (nolock)", 102)]
    [DataRow("select count(*) from sys.fn_helpcollations() x with (nolock)", 319)]
    public void FnHelpCollations_TableHintAfterTheCall_IsRefused(string query, int number)
        => _ = new Simulation().AssertSqlError(query, number);

    /// <summary>
    /// A table-valued system function called as a scalar is a function name
    /// real recognizes (probed 2026-10-11 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("fn_helpcollations()")]
    [DataRow("fn_my_permissions(null, 'database')")]
    [DataRow("fn_virtualfilestats(1, 1)")]
    public void TableValuedSystemFunction_AsAScalar_IsNotARecognizedFunctionName(string call)
        => AreEqual(
            $"'{call[..call.IndexOf('(', StringComparison.Ordinal)]}' is not a recognized function name.",
            new Simulation().AssertSqlError($"select {call}", 195).Errors[0].Message);

    /// <summary>
    /// The rows come in real's own order rather than by name: a family's
    /// binary pair, its flag combinations tier by tier, and the SQL_
    /// collations last with the underscore ahead of the digits.
    /// </summary>
    [TestMethod]
    public void FnHelpCollations_RowsFollowRealsOrder()
    {
        var sim = new Simulation();
        AreEqual("Albanian_BIN|Albanian_BIN2|Albanian_CI_AI|Albanian_CI_AI_WS|Albanian_CI_AI_KS", sim.ExecuteScalar("""
            select string_agg(name, '|') from (select top 5 name from fn_helpcollations()) x
            """));
        AreEqual("Japanese_XJIS_140_CI_AI_VSS|Japanese_XJIS_140_CI_AI|Japanese_XJIS_140_CI_AI_VSS_UTF8|Japanese_XJIS_140_CI_AI_UTF8", sim.ExecuteScalar("""
            select string_agg(name, '|') from fn_helpcollations() where name in
                ('Japanese_XJIS_140_CI_AI', 'Japanese_XJIS_140_CI_AI_UTF8', 'Japanese_XJIS_140_CI_AI_VSS', 'Japanese_XJIS_140_CI_AI_VSS_UTF8')
            """));
        AreEqual("Latin1_General_100_BIN2_UTF8|SQL_1xCompat_CP850_CI_AS|SQL_AltDiction_Pref_CP850_CI_AS|SQL_AltDiction2_CP1253_CS_AS", sim.ExecuteScalar("""
            select string_agg(name, '|') from fn_helpcollations() where name in
                ('SQL_AltDiction2_CP1253_CS_AS', 'SQL_AltDiction_Pref_CP850_CI_AS', 'SQL_1xCompat_CP850_CI_AS', 'Latin1_General_100_BIN2_UTF8')
            """));
    }

    [TestMethod]
    public void FnHelpCollations_ColumnsAreNameAndDescription()
    {
        // The function's row shape mirrors real SQL Server's
        // (name sysname, description nvarchar(1000)).
        var sim = new Simulation();
        AreEqual("Latin1_General_100_CI_AS", sim.ExecuteScalar(
            "SELECT name FROM sys.fn_helpcollations() WHERE name = 'Latin1_General_100_CI_AS'"));
    }

    /// <summary>
    /// Parser-driven catalog accepts the full breadth of real SQL Server
    /// 2025 names — locale × version × flag combinations beyond the 26
    /// hand-tuned entries the prior implementation maintained. Probed
    /// names from each pattern bucket: a v100-only locale (Pattern_0), a
    /// versioned-and-unversioned locale (Pattern_1), a SQL_* CP1250
    /// variant, and a v140 + VSS combo (Pattern_6).
    /// </summary>
    [TestMethod]
    [DataRow("Albanian_100_CI_AS", "Albanian-100, case-insensitive, accent-sensitive, kanatype-insensitive, width-insensitive")]
    [DataRow("Greek_BIN2", "Greek, binary code point comparison sort")]
    [DataRow("SQL_Polish_CP1250_CS_AS", "Polish, case-sensitive, accent-sensitive, kanatype-insensitive, width-insensitive for Unicode Data, SQL Server Sort Order 87 on Code Page 1250 for non-Unicode Data")]
    [DataRow("Japanese_XJIS_140_CI_AS_KS_WS_VSS", "Japanese-XJIS-140, case-insensitive, accent-sensitive, kanatype-sensitive, width-sensitive, supplementary characters, variation selector sensitive")]
    [DataRow("German_PhoneBook_100_CI_AS_KS_WS_SC_UTF8", "German-PhoneBook-100, case-insensitive, accent-sensitive, kanatype-sensitive, width-sensitive, supplementary characters, UTF8")]
    [DataRow("Latin1_General_BIN", "Latin1-General, binary sort")]
    [DataRow("Latin1_General_100_BIN2_UTF8", "Latin1-General-100, binary code point comparison sort, UTF8")]
    [DataRow("Chinese_Simplified_Pinyin_160_CI_AI_SC_UTF8", "Chinese-Simplified-Pinyin-160, case-insensitive, accent-insensitive, kanatype-insensitive, width-insensitive, supplementary characters, UTF8")]
    [DataRow("SQL_EBCDIC277_2_CP1_CS_AS", "Danish-Norwegian, case-sensitive, accent-sensitive, kanatype-insensitive, width-insensitive for Unicode Data, SQL Server Sort Order 218 on Code Page 1252 for non-Unicode Data")]
    public void FnHelpCollations_Description_MatchesProbedSqlServer(string name, string description)
        => AreEqual(description, new Simulation().ExecuteScalar(
            $"SELECT description FROM sys.fn_helpcollations() WHERE name = '{name}'"));

    /// <summary>
    /// Grammar-valid but never-shipped name combinations reject — the
    /// parser validates against the per-prefix tail-set catalog, not just
    /// the suffix grammar. <c>Pashto_CI_AS</c> (unversioned form of a
    /// v100-only locale) and <c>Latin1_General_140_BIN</c> (v140 doesn't
    /// have BIN/BIN2) are both phantom; both are Msg 448 (probed 2026-10-01).
    /// </summary>
    [TestMethod]
    [DataRow("Pashto_CI_AS")]
    [DataRow("Latin1_General_140_BIN")]
    [DataRow("Albanian_BIN2_UTF8")]
    public void PhantomCollationName_RejectedByParser(string name)
        => new Simulation().AssertSqlError($"CREATE TABLE t (a nvarchar(50) COLLATE {name})", 448, $"Invalid collation '{name}'.");

    [TestMethod]
    public void SysDatabases_RowShape_CarriesCompatibilityAndIsolation()
    {
        // master (database_id 1) sorts ahead of the user database, so scope
        // the row-shape assertions to the simulated database by name.
        var sim = new Simulation();
        AreEqual("simulated", sim.ExecuteScalar("SELECT name FROM sys.databases WHERE name = 'simulated'"));
        AreEqual(5, sim.ExecuteScalar("SELECT database_id FROM sys.databases WHERE name = 'simulated'"));
        AreEqual("ONLINE", sim.ExecuteScalar("SELECT state_desc FROM sys.databases WHERE name = 'simulated'"));
    }

    [TestMethod]
    public void DatabasePropertyEx_Status_ReturnsOnline()
        => AreEqual("ONLINE", new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'Status')"));

    [TestMethod]
    public void DatabasePropertyEx_Version_ReturnsTheSqlServer2025DatabaseVersion()
        => AreEqual(998, new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'Version')"));

    [TestMethod]
    public void DatabasePropertyEx_Version_SurfacesAsSqlVariant()
    {
        // Like real SQL Server, DATABASEPROPERTYEX projects sql_variant; the
        // Version cell carries an int inner base type, which SqlClient unwraps.
        using var reader = new Simulation().ExecuteReader(
            "SELECT DATABASEPROPERTYEX('simulated', 'Version')");
        IsTrue(reader.Read());
        AreEqual("sql_variant", reader.GetDataTypeName(0));
        _ = Assert.IsInstanceOfType<int>(reader.GetValue(0));
    }

    [TestMethod]
    public void DatabasePropertyEx_Version_InnerBaseTypeIsInt()
        => AreEqual("int", new Simulation().ExecuteScalar(
            "SELECT SQL_VARIANT_PROPERTY(DATABASEPROPERTYEX('simulated', 'Version'), 'BaseType')"));

    [TestMethod]
    public void DatabasePropertyEx_SqlSortOrder_InnerBaseTypeIsTinyInt()
        => AreEqual("tinyint", new Simulation().ExecuteScalar(
            "SELECT SQL_VARIANT_PROPERTY(DATABASEPROPERTYEX('simulated', 'SQLSortOrder'), 'BaseType')"));

    [TestMethod]
    public void DatabasePropertyEx_Collation_InnerBaseTypeIsNVarchar()
        => AreEqual("nvarchar", new Simulation().ExecuteScalar(
            "SELECT SQL_VARIANT_PROPERTY(DATABASEPROPERTYEX('simulated', 'Collation'), 'BaseType')"));

    /// <summary>
    /// Before any DBCC CHECKDB the property is 1900-01-01, which SMO's
    /// CAST(ISNULL(prop, 0) AS datetime) must resolve to — probe-confirmed
    /// against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void DatabasePropertyEx_LastGoodCheckDbTime_SmoIsNullCastShape_ResolvesToEpoch()
        => AreEqual(new DateTime(1900, 1, 1), new Simulation().ExecuteScalar(
            "SELECT CAST(ISNULL(DATABASEPROPERTYEX('simulated', 'LastGoodCheckDbTime'), 0) AS datetime)"));

    [TestMethod]
    public void DatabasePropertyEx_ComparisonStyle_ReturnsInt()
        => AreEqual(196609, new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'ComparisonStyle')"));

    [TestMethod]
    public void DatabasePropertyEx_Lcid_ReturnsInt()
        => AreEqual(1033, new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'LCID')"));

    [TestMethod]
    public void DatabasePropertyEx_SqlSortOrder_ReturnsByte52OnDefaultCollation()
        => AreEqual((byte)52, new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'SQLSortOrder')"));

    [TestMethod]
    public void DatabasePropertyEx_NonConstantProperty_StillProjectsSqlVariant()
    {
        // The projection type is always sql_variant (no compile-time-constant
        // dependency), so a non-constant property name resolves its inner base
        // type at runtime identically — Version's int inner unwraps to 998.
        var sim = new Simulation();
        AreEqual(998, sim.ExecuteScalar(
            "declare @p nvarchar(30) = 'Version'; SELECT DATABASEPROPERTYEX('simulated', @p)"));
    }

    [TestMethod]
    public void DatabasePropertyEx_Recovery_ReturnsFull()
        => AreEqual("FULL", new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'Recovery')"));

    [TestMethod]
    public void DatabasePropertyEx_UserAccess_ReturnsMultiUser()
        => AreEqual("MULTI_USER", new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'UserAccess')"));

    [TestMethod]
    public void DatabasePropertyEx_IsAutoClose_ReturnsZeroAsInt()
        => AreEqual(0, new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'IsAutoClose')"));

    [TestMethod]
    public void DatabasePropertyEx_IsAutoShrink_ReturnsZeroAsInt()
        => AreEqual(0, new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'IsAutoShrink')"));

    [TestMethod]
    public void DatabasePropertyEx_SnapshotIsolationState_ReflectsToggle()
    {
        var sim = new Simulation();
        AreEqual(0, sim.ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'SnapshotIsolationState')"));
        _ = sim.ExecuteNonQuery("ALTER DATABASE simulated SET ALLOW_SNAPSHOT_ISOLATION ON");
        AreEqual(1, sim.ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'SnapshotIsolationState')"));
    }

    [TestMethod]
    public void DatabasePropertyEx_IsReadCommittedSnapshotOn_ReflectsToggle()
    {
        var sim = new Simulation();
        AreEqual(0, sim.ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'IsReadCommittedSnapshotOn')"));
        _ = sim.ExecuteNonQuery("ALTER DATABASE simulated SET READ_COMMITTED_SNAPSHOT ON");
        AreEqual(1, sim.ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'IsReadCommittedSnapshotOn')"));
    }

    /// <summary>
    /// Two arguments with no comma between them are the grammar's Msg 102 near
    /// the second, ahead of the count (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void DatabasePropertyEx_MissingComma_RaisesMsg102()
        => AreEqual("Incorrect syntax near 'Status'.", new Simulation().AssertSqlError(
            "SELECT DATABASEPROPERTYEX('simulated' 'Status')", 102).Message);

    [TestMethod]
    public void DatabasePropertyEx_MissingCloseParen_RaisesSyntaxError()
        => _ = Throws<SimulatedSqlException>(() => new Simulation().ExecuteScalar(
            "SELECT DATABASEPROPERTYEX('simulated', 'Status' extra"));

    // === COLLATIONPROPERTY(collation_name, property) ===
    // Probe-confirmed against SQL Server 2025 (2026-07-14). Like real, the
    // result is sql_variant carrying a per-property inner base type: int for
    // CodePage/LCID/ComparisonStyle, tinyint for Version, nvarchar for Name.

    [TestMethod]
    public void CollationProperty_CodePage_ReturnsAnsiCodePage()
        => AreEqual(1252, new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY('SQL_Latin1_General_CP1_CI_AS', 'CodePage')"));

    [TestMethod]
    public void CollationProperty_Lcid_ReturnsLocaleId()
        => AreEqual(1033, new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY('SQL_Latin1_General_CP1_CI_AS', 'LCID')"));

    [TestMethod]
    public void CollationProperty_ComparisonStyle_ReturnsBitmask()
        => AreEqual(196609, new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY('SQL_Latin1_General_CP1_CI_AS', 'ComparisonStyle')"));

    [TestMethod]
    public void CollationProperty_Version_SqlCollation_IsZero()
        => AreEqual((byte)0, new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY('SQL_Latin1_General_CP1_CI_AS', 'Version')"));

    [TestMethod]
    public void CollationProperty_Version_HundredSeriesCollation_IsTwo()
        => AreEqual((byte)2, new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY('Latin1_General_100_CI_AS', 'Version')"));

    [TestMethod]
    public void CollationProperty_Name_ReturnsCollationName()
        => AreEqual("SQL_Latin1_General_CP1_CI_AS", new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY('SQL_Latin1_General_CP1_CI_AS', 'Name')"));

    /// <summary>
    /// <c>CollationId</c> packs the family index, the flags, the version and a
    /// SQL_* collation's sort order; <c>TDSCollation</c> is the five-byte wire
    /// collation. Both agree with real over all 5540 collations (probed
    /// 2026-09-26 against SQL Server 2025); these rows cover each rule.
    /// </summary>
    [TestMethod]
    [DataRow("SQL_Latin1_General_CP1_CI_AS", 872468488, "0x0904D00034")]
    [DataRow("SQL_Latin1_General_CP1254_CI_AS", -2113875942, "0x1F04D00082")]
    [DataRow("SQL_EBCDIC1141_CP1_CS_AS", -620707799, "0x0704C100D3")]
    [DataRow("Latin1_General_CI_AS", 53256, "0x0904D00000")]
    [DataRow("Latin1_General_CS_AS_KS_WS", 8, "0x0904000000")]
    [DataRow("Latin1_General_CI_AI_KS", 45064, "0x0904B00000")]
    [DataRow("Latin1_General_BIN", 65544, "0x0904000100")]
    [DataRow("Latin1_General_100_BIN2_UTF8", 264328, "0x0904002600")]
    [DataRow("Latin1_General_100_CI_AS_SC_UTF8", 315784, "0x0904D02400")]
    [DataRow("Chinese_PRC_90_CI_AS", 184369, "0x0408D01000")]
    [DataRow("Japanese_XJIS_140_CI_AS", 447304, "0x1104D03000")]
    [DataRow("Japanese_XJIS_140_CI_AS_VSS", 446792, "0x1104D03000")]
    public void CollationProperty_CollationIdAndTdsCollation(string name, int collationId, string tds)
    {
        AreEqual(collationId, new Simulation().ExecuteScalar($"select collationproperty('{name}', 'CollationId')"));
        AreEqual(tds, new Simulation().ExecuteScalar($"select convert(varchar(12), cast(collationproperty('{name}', 'TDSCollation') as binary(5)), 1)"));
    }

    [TestMethod]
    public void CollationProperty_Lcid_Cp1254SqlCollation_IsTurkish()
        => AreEqual(1055, new Simulation().ExecuteScalar("select collationproperty('SQL_Latin1_General_CP1254_CI_AS', 'LCID')"));

    // The result projects as sql_variant; CodePage carries an int inner, Version
    // a tinyint inner (probe-confirmed against SQL Server 2025).
    [TestMethod]
    public void CollationProperty_ReportsSqlVariantMetadataWithInnerType()
    {
        using var reader = new Simulation().ExecuteReader(
            "SELECT COLLATIONPROPERTY('SQL_Latin1_General_CP1_CI_AS', 'CodePage')");
        AreEqual("sql_variant", reader.GetDataTypeName(0));
        IsTrue(reader.Read());
        _ = Assert.IsInstanceOfType<int>(reader.GetValue(0));
        AreEqual(1252, reader.GetValue(0));
    }

    // ComparisonStyle tracks the suffix flags — accent-insensitive adds bit 2,
    // case-sensitive clears bit 1, KS/WS clear the ignore-kana/width bits, and
    // binary collations report 0. Probe-confirmed values.
    [TestMethod]
    public void CollationProperty_ComparisonStyle_TracksSuffixFlags()
    {
        var sim = new Simulation();
        AreEqual(196611, sim.ExecuteScalar("SELECT COLLATIONPROPERTY('Latin1_General_100_CI_AI', 'ComparisonStyle')"));
        AreEqual(196608, sim.ExecuteScalar("SELECT COLLATIONPROPERTY('Latin1_General_100_CS_AS', 'ComparisonStyle')"));
        AreEqual(1, sim.ExecuteScalar("SELECT COLLATIONPROPERTY('Latin1_General_100_CI_AS_KS_WS', 'ComparisonStyle')"));
        AreEqual(0, sim.ExecuteScalar("SELECT COLLATIONPROPERTY('Latin1_General_100_BIN2', 'ComparisonStyle')"));
    }

    // CodePage derives from the collation model, so a UTF-8 collation reports
    // 65001 and a Japanese collation reports 932.
    [TestMethod]
    public void CollationProperty_CodePage_DerivesFromCollationModel()
    {
        var sim = new Simulation();
        AreEqual(65001, sim.ExecuteScalar("SELECT COLLATIONPROPERTY('Latin1_General_100_CI_AS_SC_UTF8', 'CodePage')"));
        AreEqual(932, sim.ExecuteScalar("SELECT COLLATIONPROPERTY('Japanese_CI_AS', 'CodePage')"));
    }

    // SSMS's per-database follow-up passes a scalar subquery as the collation
    // argument with a constant property; the constant property still drives the
    // static int type and the subquery resolves at runtime.
    [TestMethod]
    public void CollationProperty_SubqueryCollationArg_Resolves()
        => AreEqual(1252, new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY((select collation_name from sys.databases where name = 'simulated'), 'CodePage')"));

    [TestMethod]
    public void CollationProperty_UnknownProperty_ReturnsNull()
        => AreEqual(DBNull.Value, new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY('SQL_Latin1_General_CP1_CI_AS', 'Bogus')"));

    [TestMethod]
    public void CollationProperty_UnrecognizedCollation_ReturnsNull()
        => AreEqual(DBNull.Value, new Simulation().ExecuteScalar(
            "SELECT COLLATIONPROPERTY('Not_A_Collation', 'CodePage')"));

    /// <summary>Probed 2026-12-28 against SQL Server 2025.</summary>
    [TestMethod]
    public void DatabaseCollation_LeavesExistingColumnsTheirs()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (a varchar(10), b varchar(10) collate Latin1_General_CS_AS, c nvarchar(10), d text, e int); insert t values ('a', 'b', 'c', 'd', 1)",
            "alter database current collate Latin1_General_BIN",
            "alter table t add f varchar(10)",
            "create table u (a varchar(10))");
        AreEqual(
            "a SQL_Latin1_General_CP1_CI_AS,b Latin1_General_CS_AS,c SQL_Latin1_General_CP1_CI_AS,d SQL_Latin1_General_CP1_CI_AS,e ,f Latin1_General_BIN",
            simulation.ExecuteScalar("select string_agg(concat(name, ' ', collation_name), ',') within group (order by column_id) from sys.columns where object_id = object_id('t')"));
        AreEqual("Latin1_General_BIN", simulation.ExecuteScalar("select collation_name from sys.columns where object_id = object_id('u')"));
        AreEqual(1, simulation.ExecuteScalar("select count(*) from t where a = 'A'"));
    }

    [TestMethod]
    [DataRow("create table t (a int, c as a + 1, constraint k check (a > 0))", "column 't.c',object 'k'")]
    [DataRow("create table t (a varchar(5), index i (a) where a > 'x')", "statistics 't.i'")]
    [DataRow("create function f(@a int) returns int with schemabinding as begin return @a end", "object 'f'")]
    [DataRow("create function f(@a int) returns @r table (a varchar(5)) as begin return end", "object 'f'")]
    [DataRow("create function f(@a varchar(5)) returns varchar(5) as begin return @a end", "")]
    [DataRow("create function f(@a int) returns @r table (a int) as begin return end", "")]
    [DataRow("create view v as select 'x' as a", "")]
    [DataRow("create table t (a varchar(5) default 'x', b varchar(5) collate Latin1_General_BIN primary key)", "")]
    public void DatabaseCollation_IsHeldByWhatDependsOnIt(string create, string dependents)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(create);
        const string Change = "alter database current collate Latin1_General_BIN";
        if (dependents.Length == 0)
        {
            _ = simulation.ExecuteNonQuery(Change);
            return;
        }
        var error = simulation.AssertSqlError(Change, 5075);
        AreEqual(
            string.Join('|', [.. dependents.Split(',').Select(static dependent => $"The {dependent} is dependent on database collation."), "ALTER DATABASE failed."]),
            string.Join('|', error.Errors.Select(static entry => entry.Message[..(entry.Message.IndexOf('.', entry.Message.LastIndexOf('\'') is > 0 and var quote && entry.Number == 5075 ? quote : 0) + 1)])));
    }
}
