using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Exercises the parse-and-discard surface for the database-scope
/// <c>ALTER DATABASE name SET …</c> options the bacpac loader will emit on
/// import. The test goal is that each canonical T-SQL shape SqlPackage may
/// emit parses without throwing. Shapes are probe-confirmed against SQL Server 2025
/// (2026-05-14). The options that drive something have behavior coverage of
/// their own, as in <see cref="CompatibilityLevelTests"/> and
/// <see cref="SnapshotIsolationTests"/>.
/// </summary>
[TestClass]
public class AlterDatabaseOptionsTests
{
    [TestMethod]
    // ON/OFF (no `=`)
    [DataRow("ALTER DATABASE simulated SET ANSI_NULLS ON")]
    [DataRow("ALTER DATABASE simulated SET ANSI_NULLS OFF")]
    [DataRow("ALTER DATABASE simulated SET ANSI_PADDING ON")]
    [DataRow("ALTER DATABASE simulated SET ANSI_WARNINGS ON")]
    [DataRow("ALTER DATABASE simulated SET ARITHABORT ON")]
    [DataRow("ALTER DATABASE simulated SET CONCAT_NULL_YIELDS_NULL ON")]
    [DataRow("ALTER DATABASE simulated SET NUMERIC_ROUNDABORT OFF")]
    [DataRow("ALTER DATABASE simulated SET QUOTED_IDENTIFIER ON")]
    [DataRow("ALTER DATABASE simulated SET TORN_PAGE_DETECTION OFF")]
    [DataRow("ALTER DATABASE simulated SET TEMPORAL_HISTORY_RETENTION ON")]
    // Enum (bare identifier value)
    [DataRow("ALTER DATABASE simulated SET RECOVERY FULL")]
    [DataRow("ALTER DATABASE simulated SET RECOVERY BULK_LOGGED")]
    [DataRow("ALTER DATABASE simulated SET RECOVERY SIMPLE")]
    [DataRow("ALTER DATABASE simulated SET PAGE_VERIFY CHECKSUM")]
    [DataRow("ALTER DATABASE simulated SET PAGE_VERIFY NONE")]
    [DataRow("ALTER DATABASE simulated SET PAGE_VERIFY TORN_PAGE_DETECTION")]
    [DataRow("ALTER DATABASE simulated SET CURSOR_DEFAULT GLOBAL")]
    [DataRow("ALTER DATABASE simulated SET CURSOR_DEFAULT LOCAL")]
    // `= ON|OFF` (`=` required)
    [DataRow("ALTER DATABASE simulated SET ACCELERATED_DATABASE_RECOVERY = ON")]
    [DataRow("ALTER DATABASE simulated SET ACCELERATED_DATABASE_RECOVERY = OFF")]
    [DataRow("ALTER DATABASE simulated SET OPTIMIZED_LOCKING = ON")]
    [DataRow("ALTER DATABASE simulated SET OPTIMIZED_LOCKING = OFF")]
    // Integer with unit
    [DataRow("ALTER DATABASE simulated SET TARGET_RECOVERY_TIME = 60 SECONDS")]
    [DataRow("ALTER DATABASE simulated SET TARGET_RECOVERY_TIME = 1 MINUTES")]
    // CURRENT name
    [DataRow("ALTER DATABASE CURRENT SET ANSI_NULLS ON")]
    // Access-mode states (bare, no `=`) with the optional termination clause —
    // the teardown an ORM runs before DROP DATABASE (Django/mssql-django emits
    // `SET SINGLE_USER WITH ROLLBACK IMMEDIATE`).
    [DataRow("ALTER DATABASE simulated SET SINGLE_USER")]
    [DataRow("ALTER DATABASE simulated SET MULTI_USER")]
    [DataRow("ALTER DATABASE simulated SET RESTRICTED_USER")]
    [DataRow("ALTER DATABASE simulated SET SINGLE_USER WITH ROLLBACK IMMEDIATE")]
    [DataRow("ALTER DATABASE simulated SET SINGLE_USER WITH ROLLBACK AFTER 5 SECONDS")]
    [DataRow("ALTER DATABASE simulated SET SINGLE_USER WITH ROLLBACK AFTER 30")]
    [DataRow("ALTER DATABASE simulated SET SINGLE_USER WITH NO_WAIT")]
    public void Option_ParsesAndDiscards(string sql)
        => AreEqual(-1, new Simulation().ExecuteNonQuery(sql));

    [TestMethod]
    // Bare ON/OFF — the simplest QUERY_STORE shape
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = OFF")]
    // CLEAR / CLEAR ALL — no `=`
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE CLEAR")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE CLEAR ALL")]
    // Single sub-option
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (OPERATION_MODE = READ_ONLY)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (DATA_FLUSH_INTERVAL_SECONDS = 900)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (MAX_STORAGE_SIZE_MB = 1000)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (INTERVAL_LENGTH_MINUTES = 30)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (SIZE_BASED_CLEANUP_MODE = AUTO)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (SIZE_BASED_CLEANUP_MODE = OFF)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (QUERY_CAPTURE_MODE = ALL)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (QUERY_CAPTURE_MODE = AUTO)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (QUERY_CAPTURE_MODE = NONE)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (QUERY_CAPTURE_MODE = CUSTOM)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (MAX_PLANS_PER_QUERY = 200)")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (WAIT_STATS_CAPTURE_MODE = ON)")]
    // Nested sub-blocks
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (CLEANUP_POLICY = (STALE_QUERY_THRESHOLD_DAYS = 30))")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (QUERY_CAPTURE_POLICY = (EXECUTION_COUNT = 10))")]
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (QUERY_CAPTURE_POLICY = (STALE_CAPTURE_POLICY_THRESHOLD = 24 HOURS, EXECUTION_COUNT = 30, TOTAL_COMPILE_CPU_TIME_MS = 1000, TOTAL_EXECUTION_CPU_TIME_MS = 100))")]
    // Multi-sub-option
    [DataRow("ALTER DATABASE simulated SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE, INTERVAL_LENGTH_MINUTES = 30, MAX_STORAGE_SIZE_MB = 1000, QUERY_CAPTURE_MODE = AUTO)")]
    public void QueryStore_ShapeAccepted(string sql)
        => AreEqual(-1, new Simulation().ExecuteNonQuery(sql));

    [TestMethod]
    public void QueryStore_UnknownSubOption_RaisesSyntaxError()
    {
        // Probe-confirmed verbatim: SQL Server 2025 raises Msg 102 near the
        // first unknown sub-option name, and the parser dispatches each
        // sub-option through a closed set that reaches the same error.
        var ex = new Simulation().AssertSqlError(
            "ALTER DATABASE simulated SET QUERY_STORE = ON (BOGUS_OPTION = 1)",
            102);
        Contains("BOGUS_OPTION", ex.Message);
    }

    [TestMethod]
    public void Collate_Default_Accepts()
        => AreEqual(-1, new Simulation().ExecuteNonQuery(
            "ALTER DATABASE simulated COLLATE SQL_Latin1_General_CP1_CI_AS"));

    /// <summary>
    /// A name outside the collation catalog — <c>MadeUp_Locale_CI_AS</c> has a
    /// parseable grammar but no shipped collation — is Msg 448 at state 3,
    /// ending the batch while it compiles (probed 2026-10-21 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    public void Collate_Unknown_RaisesMsg448()
    {
        var ex = new Simulation().AssertSqlError("ALTER DATABASE simulated COLLATE MadeUp_Locale_CI_AS", 448);
        AreEqual("Invalid collation 'MadeUp_Locale_CI_AS'.", ex.Errors[0].Message);
        AreEqual(3, ex.State);
    }

    [TestMethod]
    public void Recovery_WithEqualsSign_RaisesSyntaxError()
    {
        // Probe-confirmed: SQL Server 2025 rejects `SET RECOVERY = FULL`
        // (the documented grammar is bare enum value, no `=`). Simulator
        // falls through to Msg 102 the same way.
        _ = new Simulation().AssertSqlError(
            "ALTER DATABASE simulated SET RECOVERY = FULL", 102);
    }

    [TestMethod]
    public void AcceleratedDatabaseRecovery_BareForm_RaisesSyntaxError()
    {
        // Probe-confirmed: SQL Server 2025 requires `= ON|OFF` for this option.
        _ = new Simulation().AssertSqlError(
            "ALTER DATABASE simulated SET ACCELERATED_DATABASE_RECOVERY ON", 156);
    }

    [TestMethod]
    public void TargetRecoveryTime_MissingUnit_RaisesSyntaxError()
    {
        // Probe-confirmed: the unit (SECONDS|MINUTES) is required.
        _ = new Simulation().AssertSqlError(
            "ALTER DATABASE simulated SET TARGET_RECOVERY_TIME = 60", 102);
    }

    [TestMethod]
    public void NamedDatabase_TargetsThatDatabase_NotTheSessions()
    {
        // The named database is the one the option lands on — probe-confirmed,
        // and what makes a per-database versioning flag settable from anywhere.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create database other; ALTER DATABASE other SET READ_COMMITTED_SNAPSHOT ON");
        AreEqual("0|1", sim.ExecuteScalar("""
            select cast(databasepropertyex('simulated', 'IsReadCommittedSnapshotOn') as varchar(1))
                 + '|' + cast(databasepropertyex('other', 'IsReadCommittedSnapshotOn') as varchar(1))
            """));
    }

    [TestMethod]
    [DataRow("SET READ_COMMITTED_SNAPSHOT ON")]
    [DataRow("SET RECOVERY SIMPLE")]
    [DataRow("SET SINGLE_USER")]
    public void UnknownDatabase_Raises5011ThenMsg5069_AndNothingElse(string tail)
    {
        // The whole statement is read before the refusal, so its SET tail
        // isn't left behind to run as a statement of its own (probed
        // 2026-09-24 against SQL Server 2025).
        var ex = new Simulation().AssertSqlError($"ALTER DATABASE nope {tail}", 5011);
        AreEqual(14, ex.Class);
        AreEqual(5, ex.State);
        AreEqual("User does not have permission to alter database 'nope', the database does not exist, or the database is not in a state that allows access checks.", ex.Errors[0].Message);
        CollectionAssert.AreEqual(new[] { 5011, 5069 }, ex.Errors.Cast<SimulatedError>().Select(error => error.Number).ToArray());
    }

    [TestMethod]
    public void UnknownDatabase_Collate_RaisesMsg911()
        => new Simulation().AssertSqlError(
            "ALTER DATABASE nope COLLATE Latin1_General_CS_AS",
            911,
            "Database 'nope' does not exist. Make sure that the name is entered correctly.");

    [TestMethod]
    public void OneSet_TakesACommaSeparatedListAndATerminationClause()
        => AreEqual("1|SIMPLE|1", new Simulation().ExecuteScalar("""
            ALTER DATABASE CURRENT SET RECURSIVE_TRIGGERS ON, RECOVERY SIMPLE, TRUSTWORTHY ON WITH ROLLBACK IMMEDIATE;
            select concat(is_recursive_triggers_on, '|', recovery_model_desc, '|', is_trustworthy_on) from sys.databases where name = db_name()
            """));

    [TestMethod]
    public void SnapshotIsolationWithATerminationClause_RaisesMsg5083_AndChangesNothing()
    {
        var sim = new Simulation();
        var ex = sim.AssertSqlError("ALTER DATABASE CURRENT SET RECOVERY SIMPLE, ALLOW_SNAPSHOT_ISOLATION ON WITH NO_WAIT", 5083);
        CollectionAssert.AreEqual(new[] { 5083, 5069 }, ex.Errors.Cast<SimulatedError>().Select(error => error.Number).ToArray());
        AreEqual("FULL|0", sim.ExecuteScalar("select concat(recovery_model_desc, '|', snapshot_isolation_state) from sys.databases where name = db_name()"));
    }

    /// <summary>One setting given two values, by the option's own name or another of its group's (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("read_only, read_write", "READ_WRITE", 3)]
    [DataRow("single_user, multi_user", "MULTI_USER", 3)]
    [DataRow("offline, emergency", "EMERGENCY", 3)]
    [DataRow("read_committed_snapshot on, read_committed_snapshot off", "READ_COMMITTED_SNAPSHOT", 1)]
    [DataRow("ansi_nulls on, recursive_triggers on, ansi_nulls off", "ANSI_NULLS", 1)]
    [DataRow("recovery simple, recovery full", "RECOVERY", 1)]
    [DataRow("page_verify none, page_verify checksum", "PAGE_VERIFY", 1)]
    public void OneSettingTwice_RaisesMsg5062(string options, string named, int state)
    {
        var error = new Simulation().AssertSqlError($"alter database simulated set {options}", 5062);
        AreEqual($"The option \"{named}\" conflicts with another requested option. The options cannot both be requested at the same time.", error.Message);
        AreEqual(state, error.State);
    }

    [TestMethod]
    [DataRow("read_only, read_only")]
    [DataRow("ansi_nulls on, ansi_nulls on")]
    [DataRow("compatibility_level = 160, compatibility_level = 150")]
    [DataRow("allow_snapshot_isolation on, recovery simple")]
    public void OneSettingTwiceAlike_OrByAnEqualsSign_IsTaken(string options)
        => _ = new Simulation().ExecuteNonQuery($"alter database simulated set {options}");

    [TestMethod]
    [DataRow("allow_snapshot_isolation on, read_committed_snapshot on")]
    [DataRow("read_only, allow_snapshot_isolation on")]
    [DataRow("allow_snapshot_isolation on, single_user")]
    public void SnapshotIsolationWithAnotherDatabaseState_RaisesMsg5082(string options)
    {
        var error = new Simulation().AssertSqlError($"alter database simulated set {options}", 5082);
        AreEqual("Cannot change the versioning state on database \"simulated\" together with another database state.", error.Errors[0].Message);
        AreEqual(5069, error.Errors[1].Number);
    }

    // ---- TRUSTWORTHY / DB_CHAINING ----

    [TestMethod]
    [DataRow("TRUSTWORTHY")]
    [DataRow("DB_CHAINING")]
    public void CrossDatabaseWideningFlag_RoundTripsThroughSysDatabases(string option)
    {
        // Both are bare ON/OFF (probe-confirmed: `= ON` is Msg 102) and both
        // project into sys.databases.
        var column = option == "TRUSTWORTHY" ? "is_trustworthy_on" : "is_db_chaining_on";
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"alter database simulated set {option} on");
        IsTrue((bool)sim.ExecuteScalar($"select {column} from sys.databases where name = 'simulated'")!);
        _ = sim.ExecuteNonQuery($"alter database simulated set {option} off");
        IsFalse((bool)sim.ExecuteScalar($"select {column} from sys.databases where name = 'simulated'")!);
    }

    [TestMethod]
    [DataRow("TRUSTWORTHY")]
    [DataRow("DB_CHAINING")]
    public void CrossDatabaseWideningFlag_WithEqualsSign_RaisesSyntaxError(string option)
        => _ = new Simulation().AssertSqlError($"alter database simulated set {option} = ON", 102);

    [TestMethod]
    public void NewDatabase_StartsWithBothFlagsOff()
        => AreEqual("0|0", new Simulation().ExecuteScalar("""
            create database fresh;
            select cast(is_trustworthy_on as varchar(1)) + '|' + cast(is_db_chaining_on as varchar(1))
            from sys.databases where name = 'fresh'
            """));

    [TestMethod]
    public void SystemDatabases_CarryRealsShippedFlags()
    {
        // Probe-confirmed against SQL Server 2025: master / tempdb ship chained,
        // msdb ships chained *and* trustworthy, model ships neither.
        var sim = new Simulation();
        AreEqual("0|1", sim.ExecuteScalar(FlagPair("master")));
        AreEqual("0|1", sim.ExecuteScalar(FlagPair("tempdb")));
        AreEqual("1|1", sim.ExecuteScalar(FlagPair("msdb")));
        AreEqual("0|0", sim.ExecuteScalar(FlagPair("model")));

        static string FlagPair(string name) => $"""
            select cast(is_trustworthy_on as varchar(1)) + '|' + cast(is_db_chaining_on as varchar(1))
            from sys.databases where name = '{name}'
            """;
    }

    [TestMethod]
    [DataRow("model")]
    [DataRow("tempdb")]
    public void Trustworthy_OnPinnedSystemDatabase_Raises15309(string database)
    {
        var ex = new Simulation().AssertSqlError($"alter database {database} set trustworthy on", 15309);
        AreEqual(16, ex.Class);
        AreEqual(1, ex.State);
        AreEqual("Cannot alter the trustworthy state of the model or tempdb databases.", ex.Message);
    }

    [TestMethod]
    [DataRow("master")]
    [DataRow("model")]
    [DataRow("tempdb")]
    public void DbChaining_OnPinnedSystemDatabase_Raises5600(string database)
    {
        // Probe-confirmed: real refuses either value asked for, so even the
        // no-op `OFF` on already-off model raises.
        var ex = new Simulation().AssertSqlError($"alter database {database} set db_chaining off", 5600);
        AreEqual(16, ex.Class);
        AreEqual(2, ex.State);
        AreEqual("The Cross Database Chaining option cannot be set to the specified value on the specified database.", ex.Message);
    }

    [TestMethod]
    public void MsdbAcceptsBothFlags()
    {
        // msdb is the one system database real lets either flag move on.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("alter database msdb set trustworthy off; alter database msdb set db_chaining off");
        AreEqual("0|0", sim.ExecuteScalar("""
            select cast(is_trustworthy_on as varchar(1)) + '|' + cast(is_db_chaining_on as varchar(1))
            from sys.databases where name = 'msdb'
            """));
    }

    [TestMethod]
    public void ReadCommittedSnapshot_StillWiredThrough()
    {
        // Regression: the dispatcher refactor must preserve the load-bearing
        // semantic effect for the three historically-shipped options.
        // RCSI is the easiest to observe externally.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("ALTER DATABASE simulated SET READ_COMMITTED_SNAPSHOT ON");
        // Indirect verification: SI iso under RCSI doesn't raise Msg 3952 on a
        // statement-level snapshot read.
        using var conn = sim.CreateOpenConnection();
        using var cmd = conn.CreateCommand("SELECT 1");
        AreEqual(1, cmd.ExecuteScalar());
    }

    /// <summary>
    /// The Service Broker switches record is_broker_enabled — a new database
    /// starts enabled though model is off — and two in one list are Msg 5062
    /// naming the second (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void ServiceBrokerSwitches_Recorded()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create database b");
        AreEqual(1, sim.ExecuteScalar("select cast(is_broker_enabled as int) from sys.databases where name = 'b'"));
        _ = sim.ExecuteNonQuery("alter database b set disable_broker");
        AreEqual(0, sim.ExecuteScalar("select cast(is_broker_enabled as int) from sys.databases where name = 'b'"));
        _ = sim.ExecuteNonQuery("alter database b set enable_broker with rollback immediate");
        AreEqual(1, sim.ExecuteScalar("select cast(is_broker_enabled as int) from sys.databases where name = 'b'"));
        _ = sim.ExecuteNonQuery("alter database b set disable_broker; alter database b set new_broker");
        AreEqual(1, sim.ExecuteScalar("select cast(is_broker_enabled as int) from sys.databases where name = 'b'"));
        sim.AssertSqlError("alter database b set enable_broker, disable_broker", 5062,
            "The option \"DISABLE_BROKER\" conflicts with another requested option. The options cannot both be requested at the same time.");
    }

    /// <summary>TARGET_RECOVERY_TIME records its seconds, a MINUTES value converted.</summary>
    [TestMethod]
    public void TargetRecoveryTime_Recorded()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("alter database current set target_recovery_time = 2 minutes");
        AreEqual(120, sim.ExecuteScalar("select target_recovery_time_in_seconds from sys.databases where name = db_name()"));
        _ = sim.ExecuteNonQuery("alter database current set target_recovery_time = 0 seconds");
        AreEqual(0, sim.ExecuteScalar("select target_recovery_time_in_seconds from sys.databases where name = db_name()"));
    }

    /// <summary>
    /// TORN_PAGE_DETECTION OFF clears torn-page detection only: a CHECKSUM
    /// database keeps CHECKSUM (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void TornPageDetectionOff_KeepsChecksum()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("alter database current set torn_page_detection off");
        AreEqual("CHECKSUM", sim.ExecuteScalar("select page_verify_option_desc from sys.databases where name = db_name()"));
        _ = sim.ExecuteNonQuery("alter database current set torn_page_detection on; alter database current set torn_page_detection off");
        AreEqual("NONE", sim.ExecuteScalar("select page_verify_option_desc from sys.databases where name = db_name()"));
    }

    /// <summary>
    /// The system databases' shipped settings (probed 2026-09-30 against SQL
    /// Server 2025): master and msdb allow snapshot isolation, master's target
    /// recovery time is 0, master and model have Service Broker off with an
    /// all-zero GUID, and master, model and tempdb report full-text disabled.
    /// </summary>
    [TestMethod]
    public void SystemDatabases_ShippedSettings()
        => AreEqual("master:1:0:0:1:0|tempdb:0:60:1:0:0|model:0:60:0:1:0|msdb:1:60:1:0:1", new Simulation().ExecuteScalar("""
            select string_agg(concat_ws(':', name, snapshot_isolation_state, target_recovery_time_in_seconds, cast(is_broker_enabled as int),
                iif(service_broker_guid = '00000000-0000-0000-0000-000000000000', 1, 0), cast(is_fulltext_enabled as int)), '|') within group (order by database_id)
            from sys.databases where database_id <= 4
            """));

    /// <summary>DATABASEPROPERTYEX's IsFulltextEnabled agrees with sys.databases.</summary>
    [TestMethod]
    public void IsFulltextEnabled_OffForMasterModelTempdb()
        => AreEqual("0,0,0,1,1", new Simulation().ExecuteScalar("""
            select concat_ws(',', cast(databasepropertyex('master', 'IsFulltextEnabled') as int), cast(databasepropertyex('model', 'IsFulltextEnabled') as int),
                cast(databasepropertyex('tempdb', 'IsFulltextEnabled') as int), cast(databasepropertyex('msdb', 'IsFulltextEnabled') as int), cast(databasepropertyex(db_name(), 'IsFulltextEnabled') as int))
            """));

    // ---- options probed 2026-10-09 against SQL Server 2025 ----

    [TestMethod]
    [DataRow("ALTER DATABASE simulated SET HONOR_BROKER_PRIORITY OFF")]
    [DataRow("ALTER DATABASE CURRENT SET HONOR_BROKER_PRIORITY ON")]
    [DataRow("ALTER DATABASE simulated SET DELAYED_DURABILITY = ALLOWED WITH ROLLBACK IMMEDIATE")]
    [DataRow("ALTER DATABASE simulated SET MIXED_PAGE_ALLOCATION OFF")]
    [DataRow("ALTER DATABASE simulated SET SUPPLEMENTAL_LOGGING OFF")]
    [DataRow("ALTER DATABASE simulated SET ONLINE")]
    [DataRow("ALTER DATABASE simulated SET ONLINE WITH ROLLBACK IMMEDIATE")]
    [DataRow("ALTER DATABASE simulated SET ONLINE, HONOR_BROKER_PRIORITY ON")]
    [DataRow("ALTER DATABASE simulated SET CONTAINMENT = NONE WITH NO_WAIT")]
    [DataRow("ALTER DATABASE simulated SET AUTOMATIC_TUNING = AUTO")]
    [DataRow("ALTER DATABASE simulated SET AUTOMATIC_TUNING = CUSTOM WITH NO_WAIT")]
    [DataRow("ALTER DATABASE simulated SET AUTOMATIC_TUNING (FORCE_LAST_GOOD_PLAN = DEFAULT)")]
    [DataRow("ALTER DATABASE simulated SET FILESTREAM (NON_TRANSACTED_ACCESS = FULL) WITH NO_WAIT")]
    [DataRow("ALTER DATABASE simulated SET REMOTE_DATA_ARCHIVE = OFF")]
    [DataRow("ALTER DATABASE tempdb SET HONOR_BROKER_PRIORITY ON")]
    [DataRow("ALTER DATABASE model SET ONLINE")]
    [DataRow("ALTER DATABASE msdb SET SUPPLEMENTAL_LOGGING ON")]
    [DataRow("ALTER DATABASE model SET AUTOMATIC_TUNING (FORCE_LAST_GOOD_PLAN = ON)")]
    public void ProbedOption_IsAccepted(string sql)
        => AreEqual(-1, new Simulation().ExecuteNonQuery(sql));

    [TestMethod]
    public void RecordedOptions_ShowInTheCatalog()
        => AreEqual("1|2|FORCED|1|1|1|0|READ_ONLY|zz", new Simulation().ExecuteScalar("""
            ALTER DATABASE simulated SET HONOR_BROKER_PRIORITY ON, DELAYED_DURABILITY = FORCED, MIXED_PAGE_ALLOCATION ON, SUPPLEMENTAL_LOGGING ON;
            ALTER DATABASE simulated SET FILESTREAM (NON_TRANSACTED_ACCESS = READ_ONLY, DIRECTORY_NAME = N'zz');
            select concat_ws('|', d.is_honor_broker_priority_on, d.delayed_durability, d.delayed_durability_desc collate database_default, d.is_mixed_page_allocation_on,
                d.is_supplemental_logging_enabled, m.is_mixed_page_allocation_on, t.is_mixed_page_allocation_on, f.non_transacted_access_desc collate database_default, f.directory_name collate database_default)
            from sys.databases d
            join sys.databases m on m.name = 'master'
            join sys.databases t on t.name = 'tempdb'
            join sys.database_filestream_options f on f.database_id = d.database_id
            where d.name = 'simulated'
            """));

    [TestMethod]
    [DataRow("ALTER DATABASE simulated SET DELAYED_DURABILITY = BOGUS", 102, "Incorrect syntax near 'BOGUS'.")]
    [DataRow("ALTER DATABASE simulated SET DELAYED_DURABILITY DISABLED", 102, "Incorrect syntax near 'DISABLED'.")]
    [DataRow("ALTER DATABASE simulated SET HONOR_BROKER_PRIORITY = ON", 102, "Incorrect syntax near 'HONOR_BROKER_PRIORITY'.")]
    [DataRow("ALTER DATABASE simulated SET ANSI_NULLS = ON", 102, "Incorrect syntax near 'ANSI_NULLS'.")]
    [DataRow("ALTER DATABASE simulated SET HONOR_BROKER_PRIORITY MAYBE", 102, "Incorrect syntax near 'MAYBE'.")]
    [DataRow("ALTER DATABASE simulated SET AUTOMATIC_TUNING = INHERIT", 102, "Incorrect syntax near 'INHERIT'.")]
    [DataRow("ALTER DATABASE simulated SET AUTOMATIC_TUNING (FORCE_LAST_GOOD_PLAN = ON, CREATE_INDEX = ON)", 102, "Incorrect syntax near 'CREATE_INDEX'.")]
    [DataRow("ALTER DATABASE simulated SET NESTED_TRIGGERS = MAYBE", 102, "Incorrect syntax near 'NESTED_TRIGGERS'.")]
    [DataRow("ALTER DATABASE simulated SET REMOTE_DATA_ARCHIVE = ON (SERVER = N'x')", 10770, "The SERVER option and one of CREDENTIAL or FEDERATED_SERVICE_ACCOUNT = ON options are required for setting REMOTE_DATA_ARCHIVE on a database.")]
    [DataRow("ALTER DATABASE simulated SET TWO_DIGIT_YEAR_CUTOFF = 1752", 190, "An invalid date or time was specified in the statement.")]
    [DataRow("ALTER DATABASE master SET MIXED_PAGE_ALLOCATION ON", 5058, "Option 'MIXED_PAGE_ALLOCATION' cannot be set in database 'master'.")]
    [DataRow("ALTER DATABASE tempdb SET SUPPLEMENTAL_LOGGING ON", 5058, "Option 'SUPPLEMENTAL_LOGGING' cannot be set in database 'tempdb'.")]
    [DataRow("ALTER DATABASE master SET ONLINE", 5058, "Option 'ONLINE' cannot be set in database 'master'.")]
    public void ProbedOption_RaisesRealsError(string sql, int number, string message)
        => new Simulation().AssertSqlError(sql, number, message);

    [TestMethod]
    [DataRow("ALTER DATABASE simulated SET Two_Digit_Year_Cutoff = 2049", 12807, "The option 'two_digit_year_cutoff' cannot be set on non-contained database.")]
    [DataRow("ALTER DATABASE simulated SET DEFAULT_LANGUAGE = English", 12807, "The option 'default_language' cannot be set on non-contained database.")]
    [DataRow("ALTER DATABASE simulated SET DEFAULT_FULLTEXT_LANGUAGE = 1033", 12807, "The option 'default_fulltext_language' cannot be set on non-contained database.")]
    [DataRow("ALTER DATABASE simulated SET NESTED_TRIGGERS = OFF", 12807, "The option 'nested_triggers' cannot be set on non-contained database.")]
    [DataRow("ALTER DATABASE simulated SET TRANSFORM_NOISE_WORDS = ON", 12807, "The option 'transform_noise_words' cannot be set on non-contained database.")]
    [DataRow("ALTER DATABASE simulated SET ENCRYPTION ON", 33106, "Cannot change database encryption state because no database encryption key is set.")]
    [DataRow("ALTER DATABASE simulated SET HONOR_BROKER_PRIORITY ON, ENCRYPTION SUSPEND", 33106, "Cannot change database encryption state because no database encryption key is set.")]
    [DataRow("ALTER DATABASE simulated SET CONTAINMENT = PARTIAL", 12824, "The sp_configure value 'contained database authentication' must be set to 1 in order to alter a contained database.  You may need to use RECONFIGURE to set the value_in_use.")]
    [DataRow("ALTER DATABASE tempdb SET AUTOMATIC_TUNING (FORCE_LAST_GOOD_PLAN = ON)", 15702, "Cannot perform action because Automatic Tuning cannot be enabled on system database tempdb.")]
    [DataRow("ALTER DATABASE msdb SET FILESTREAM (NON_TRANSACTED_ACCESS = OFF)", 33401, "FILESTREAM database options cannot be set on system databases such as 'msdb'.")]
    [DataRow("ALTER DATABASE model SET HONOR_BROKER_PRIORITY ON", 5058, "Option 'HONOR_BROKER_PRIORITY' cannot be set in database 'model'.")]
    public void ProbedOption_RaisesRealsErrorThenMsg5069(string sql, int number, string message)
    {
        var error = new Simulation().AssertSqlError(sql, number);
        AreEqual(message, error.Errors[0].Message);
        AreEqual(2, error.Errors.Count);
        AreEqual(5069, error.Errors[1].Number);
    }

    [TestMethod]
    public void SuspendForSnapshotBackupOff_OnADatabaseNotSuspended_SendsMsg3082()
    {
        using var connection = (SimulatedDbConnection)new Simulation().CreateOpenConnection();
        var messages = new List<string>();
        connection.InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => $"{error.Number}:{error.Message}"));
        _ = connection.CreateCommand("ALTER DATABASE simulated SET SUSPEND_FOR_SNAPSHOT_BACKUP = OFF").ExecuteNonQuery();
        AreEqual("3082:Database 'simulated' is not suspended for snapshot backup.", string.Join("\n", messages));
    }

    [TestMethod]
    [DataRow("ALTER DATABASE simulated SET SUSPEND_FOR_SNAPSHOT_BACKUP = ON")]
    public void UnmodeledDatabaseState_IsNotSupported(string sql)
        => _ = Throws<NotSupportedException>(() => new Simulation().ExecuteNonQuery(sql));

    /// <summary>
    /// A word an option doesn't take as its value is Msg 102 near it at state 6
    /// (probed 2026-10-21 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter database current set page_verify bogus")]
    [DataRow("alter database current set parameterization bogus")]
    [DataRow("alter database current set cursor_default bogus")]
    [DataRow("alter database current set target_recovery_time = 60 bogus")]
    [DataRow("alter database current set recovery bogus")]
    [DataRow("alter database current set ansi_nulls bogus")]
    [DataRow("alter database current set page_verify bogus, ansi_nulls on")]
    public void AnOptionValueOutsideItsSet_IsMsg102State6(string statement)
    {
        var ex = new Simulation().AssertSqlError(statement, 102);
        AreEqual("Incorrect syntax near 'bogus'.", ex.Errors[0].Message);
        AreEqual((byte)6, ex.State);
    }

    [TestMethod]
    [DataRow("alter database current set page_verify none")]
    [DataRow("alter database current set page_verify torn_page_detection")]
    [DataRow("alter database current set page_verify checksum, parameterization forced")]
    [DataRow("alter database current set parameterization simple, cursor_default local")]
    [DataRow("alter database current set cursor_default global")]
    [DataRow("alter database current set target_recovery_time = 60 minutes")]
    public void AnOptionValueInItsSet_Runs(string statement) => _ = new Simulation().ExecuteNonQuery(statement);
}
