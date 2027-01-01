using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// <c>ALTER TABLE</c> shapes beyond the ADD / DROP / ALTER COLUMN core:
/// <c>REBUILD</c>, the <c>ADD | DROP { ROWGUIDCOL | SPARSE }</c> column
/// attributes, a multi-element <c>ADD</c> constraint list, and <c>DROP PERIOD
/// FOR SYSTEM_TIME</c> — plus the Msg 4936 determinism gate a <c>PERSISTED</c>
/// computed column takes and the Msg 128 a DEFAULT expression's column
/// reference earns. Probed against SQL Server 2025 — see
/// <c>docs/alter-table.md</c>.
/// </summary>
[TestClass]
public sealed class AlterTableShapeTests
{
    // --- REBUILD ---

    [TestMethod]
    public void Rebuild_LeavesTheRowsAlone()
        => AreEqual(2, ExecuteScalar("""
            create table t (a int not null primary key, b int);
            insert t values (1, 1), (2, 2);
            alter table t rebuild;
            select count(*) from t
            """));

    /// <summary>
    /// A rebuild gives its options to the clustered index, or to a heap and
    /// every index it has, a non-unique one passing <c>IGNORE_DUP_KEY</c> over
    /// (probed 2026-12-27 against SQL Server 2025). Hangfire's installer sets
    /// that option so on two primary keys.
    /// </summary>
    [TestMethod]
    [DataRow("id int not null constraint pk primary key, a int, index ix (a), index ux unique (a)", "ignore_dup_key = on, fillfactor = 70, pad_index = on", "ix:0:0:0,pk:1:70:1,ux:0:0:0")]
    [DataRow("id int not null, a int, index cx clustered (id), index ux unique (a)", "ignore_dup_key = on, fillfactor = 70", "cx:0:70:0,ux:0:0:0")]
    [DataRow("id int not null constraint pk primary key nonclustered, a int, index ix (a), index ux unique (a) where a > 0", "ignore_dup_key = on, fillfactor = 70, pad_index = on", "heap:0:70:1,ix:0:70:1,pk:1:70:1,ux:1:70:1")]
    [DataRow("id int not null constraint pk primary key with (ignore_dup_key = on, fillfactor = 40), a int", "allow_row_locks = off", "pk:1:40:0")]
    [DataRow("id int not null constraint pk primary key with (ignore_dup_key = on), a int", "ignore_dup_key = off, online = on (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = self))", "pk:0:0:0")]
    public void Rebuild_GivesTheIndexItsOptions(string columns, string options, string expected)
    {
        const string State = "select string_agg(concat(isnull(name, 'heap'), ':', ignore_dup_key, ':', fill_factor, ':', is_padded), ',') within group (order by name) from sys.indexes where object_id = object_id('t')";
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        _ = connection.CreateCommand($"create table t ({columns})").ExecuteNonQuery();
        var before = connection.CreateCommand(State).ExecuteScalar();
        _ = connection.CreateCommand($"begin tran; alter table t rebuild with ({options}); rollback").ExecuteNonQuery();
        AreEqual(before, connection.CreateCommand(State).ExecuteScalar());
        _ = connection.CreateCommand($"alter table t rebuild with ({options})").ExecuteNonQuery();
        AreEqual(expected, connection.CreateCommand(State).ExecuteScalar());
    }

    [TestMethod]
    public void Rebuild_WithIgnoreDupKey_SkipsDuplicatesFromThenOn()
        => AreEqual(1, ExecuteScalar("create table t (id int not null primary key); alter table t rebuild with (ignore_dup_key = on); insert t values (1), (1); insert t values (1); select count(*) from t"));

    /// <summary>A table's rebuild brings the clustered index, or a heap's every index, back into service (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("id int not null constraint pk primary key, a int", "pk", "pk:0,ix:1")]
    [DataRow("id int not null, a int", "ix", "ix:0")]
    public void Rebuild_EnablesWhatItRebuilds(string columns, string disabled, string expected)
        => AreEqual(expected, ExecuteScalar($"create table t ({columns}); create index ix on t (a); alter index {disabled} on t disable; alter table t rebuild; select string_agg(concat(name, ':', is_disabled), ',') within group (order by index_id) from sys.indexes where object_id = object_id('t') and index_id > 0"));

    [TestMethod]
    [DataRow("(optimize_for_sequential_key = on)", 155, "'optimize_for_sequential_key' is not a recognized ALTER TABLE REBUILD option.")]
    [DataRow("(ignore_dup_key = 1)", 102, "Incorrect syntax near '1'.")]
    [DataRow("(allow_row_locks = 1)", 153, "Invalid usage of the option allow_row_locks in the INDEX statement.")]
    [DataRow("(fillfactor = 101)", 129, "Fillfactor 101 is not a valid percentage; fillfactor must be between 1 and 100.")]
    [DataRow("(maxdop = 70000)", 304, "'70000' is out of range for index/statistics option 'maxdop'. See sp_configure option 'max degree of parallelism' for valid values.")]
    [DataRow("(online = off (wait_at_low_priority (max_duration = 1, abort_after_wait = none)))", 155, "'WAIT_AT_LOW_PRIORITY' is not a recognized ALTER TABLE REBUILD option.")]
    [DataRow("(wait_at_low_priority (max_duration = 1, abort_after_wait = none))", 102, "Incorrect syntax near 'wait_at_low_priority'.")]
    [DataRow("(statistics_incremental = on)", 9108, "This type of statistics is not supported to be incremental.")]
    [DataRow("(data_compression = columnstore)", 10798, "This is not a valid data compression setting for this object. It can only be used with columnstore indexes. Please choose NONE, PAGE, or ROW compression.")]
    public void Rebuild_RefusesWhatItDoesNotTake(string options, int number, string message)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int not null primary key)");
        AreEqual(message, simulation.AssertSqlError("alter table t rebuild with " + options, number).Message);
    }

    [TestMethod]
    public void Rebuild_OfOnePartition_TakesNoIndexOption()
        => new Simulation().AssertSqlError("alter table t rebuild partition = 1 with (fillfactor = 50)", 155, "'fillfactor' is not a recognized ALTER TABLE REBUILD PARTITION option.");

    [TestMethod]
    public void Rebuild_PartitionAll_Succeeds()
        => AreEqual(1, ExecuteScalar("create table t (a int); insert t values (1); alter table t rebuild partition = all; select count(*) from t"));

    [TestMethod]
    public void Rebuild_WithOptions_Succeeds()
        => AreEqual(1, ExecuteScalar("""
            create table t (a int);
            insert t values (1);
            alter table t rebuild partition = all with (data_compression = page, maxdop = 2, online = off);
            select count(*) from t
            """));

    [TestMethod]
    public void Rebuild_UnrecognizedOption_ReportsMsg155()
        => AssertSqlError(
            "create table t (a int); alter table t rebuild with (nope = on)",
            155,
            "'nope' is not a recognized ALTER TABLE option.");

    [TestMethod]
    public void Rebuild_BadCompressionLevel_IsASyntaxError()
        => AssertSqlError("create table t (a int); alter table t rebuild with (data_compression = bogus)", 102);

    [TestMethod]
    public void Rebuild_EmptyOptionList_IsASyntaxError()
        => AssertSqlError("create table t (a int); alter table t rebuild with ()", 102);

    [TestMethod]
    public void Rebuild_PartitionNumber_OnAKeyedTable_ReportsMsg7729NamingTheKeyIndex()
        => AssertSqlError(
            "create table t (a int not null, constraint pk_t primary key (a)); alter table t rebuild partition = 1",
            7729,
            "Cannot specify partition number in the alter index statement as the index 'pk_t' is not partitioned.");

    [TestMethod]
    public void Rebuild_PartitionNumber_OnAHeap_ReportsMsg7735NamingTheTable()
        => AssertSqlError(
            "create table t (a int); alter table t rebuild partition = 1",
            7735,
            "Cannot specify partition number in alter table statement to rebuild or reorganize a partition of table 't' as table is not partitioned.");

    [TestMethod]
    public void Rebuild_OnPartitions_ReportsMsg7729NamingTheTable()
        => AssertSqlError(
            "create table t (a int); alter table t rebuild partition = all with (data_compression = page on partitions (1))",
            7729,
            "Cannot specify partition number in the alter table statement as the table 't' is not partitioned.");

    [TestMethod]
    public void Rebuild_MissingTable_ReportsMsg4902()
        => AssertSqlError("alter table nope rebuild", 4902);

    // --- ALTER COLUMN ADD | DROP ROWGUIDCOL ---

    [TestMethod]
    public void AddRowGuidCol_SetsIsRowGuidCol()
        => IsTrue((bool)ExecuteScalar("""
            create table t (a int, g uniqueidentifier);
            alter table t alter column g add rowguidcol;
            select is_rowguidcol from sys.columns where object_id = object_id('t') and name = 'g'
            """)!);

    [TestMethod]
    public void DropRowGuidCol_ClearsIt()
        => IsFalse((bool)ExecuteScalar("""
            create table t (a int, g uniqueidentifier);
            alter table t alter column g add rowguidcol;
            alter table t alter column g drop rowguidcol;
            select is_rowguidcol from sys.columns where object_id = object_id('t') and name = 'g'
            """)!);

    [TestMethod]
    public void AddRowGuidCol_WhenOneExists_ReportsMsg4925()
        => AssertSqlError(
            """
            create table t (a int, g uniqueidentifier, h uniqueidentifier);
            alter table t alter column g add rowguidcol;
            alter table t alter column h add rowguidcol
            """,
            4925,
            "ALTER TABLE ALTER COLUMN ADD ROWGUIDCOL failed because a column already exists in table 't' with ROWGUIDCOL property.");

    [TestMethod]
    public void AddRowGuidCol_OnANonGuidColumn_ReportsMsg2761()
        => AssertSqlError("create table t (a int, g uniqueidentifier); alter table t alter column a add rowguidcol", 2761);

    [TestMethod]
    public void DropRowGuidCol_WhenNoneExists_ReportsMsg4926()
        => AssertSqlError(
            "create table t (a int, g uniqueidentifier); alter table t alter column g drop rowguidcol",
            4926,
            "ALTER TABLE ALTER COLUMN DROP ROWGUIDCOL failed because a column does not exist in table 't' with ROWGUIDCOL property.");

    [TestMethod]
    public void AlterColumnAttribute_MissingColumn_ReportsMsg4924()
        => AssertSqlError("create table t (a int); alter table t alter column nosuch add rowguidcol", 4924);

    // --- ALTER COLUMN ADD | DROP SPARSE ---

    [TestMethod]
    public void AddSparse_SetsIsSparse()
        => IsTrue((bool)ExecuteScalar("""
            create table t (a int, b int);
            alter table t alter column b add sparse;
            select is_sparse from sys.columns where object_id = object_id('t') and name = 'b'
            """)!);

    [TestMethod]
    public void DropSparse_ClearsIt()
        => IsFalse((bool)ExecuteScalar("""
            create table t (a int, b int);
            alter table t alter column b add sparse;
            alter table t alter column b drop sparse;
            select is_sparse from sys.columns where object_id = object_id('t') and name = 'b'
            """)!);

    [TestMethod]
    public void AddSparse_LeavesTheDataReadable()
        => AreEqual(2, ExecuteScalar("""
            create table t (a int, b int);
            insert t values (1, 10), (2, null);
            alter table t alter column b add sparse;
            select count(*) from t
            """));

    [TestMethod]
    public void AddSparse_OnANotNullColumn_ReportsMsg1731()
        => AssertSqlError("create table t (a int, c varchar(10) not null); alter table t alter column c add sparse", 1731);

    [TestMethod]
    public void AddSparse_OnAnIdentityColumn_ReportsMsg1731()
        => AssertSqlError("create table t (a int, d int identity); alter table t alter column d add sparse", 1731);

    [TestMethod]
    public void AddSparse_OnAGeographyColumn_ReportsMsg1731()
        => AssertSqlError("create table t (a int, b geography); alter table t alter column b add sparse", 1731);

    [TestMethod]
    public void AddSparse_OnAComputedColumn_ReportsMsg4928()
        => AssertSqlError("create table t (a int, b as a + 1); alter table t alter column b add sparse", 4928);

    [TestMethod]
    public void AddSparse_OnAColumnCarryingADefault_ReportsMsg11410()
        => AssertSqlError("create table t (a int, b int default 3); alter table t alter column b add sparse", 11410);

    [TestMethod]
    public void AlterColumnAddPersisted_StoresTheColumn()
        => IsTrue((bool)ExecuteScalar("create table t (a int, b as a + 1); alter table t alter column b add persisted; select is_persisted from sys.computed_columns")!);

    // --- multi-element ADD ---

    [TestMethod]
    public void MultiConstraintAdd_CreatesEveryElement()
        => AreEqual(3, ExecuteScalar("""
            create table t (a int not null, b int, c int);
            alter table t add constraint pk1 primary key (a), constraint ck1 check (b > 0), check (c > 0);
            select count(*) from sys.objects where parent_object_id = object_id('t')
            """));

    [TestMethod]
    public void MultiConstraintAdd_TakesAKeyAndAForeignKey()
        => AreEqual(3, ExecuteScalar("""
            create table t (a int not null, b int not null);
            alter table t add constraint pk6 primary key (a), constraint uq6 unique (b), constraint fk6 foreign key (b) references t(a);
            select count(*) from sys.objects where parent_object_id = object_id('t')
            """));

    [TestMethod]
    public void MultiConstraintAdd_ABinderErrorRollsTheEarlierElementBack()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int not null, b int); insert t values (1, 1)");
        _ = simulation.AssertSqlError("alter table t add constraint pk2 primary key (a), constraint ckbad check (nosuch > 0)", 207);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.objects where parent_object_id = object_id('t')"));
    }

    [TestMethod]
    public void MultiConstraintAdd_AViolatedCheckRollsTheEarlierElementBack()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int not null, b int); insert t values (1, -1)");
        _ = simulation.AssertSqlError("alter table t add constraint pk3 primary key (a), constraint ck3 check (b > 0)", 547);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.objects where parent_object_id = object_id('t')"));
    }

    [TestMethod]
    public void MultiConstraintAdd_ADefaultElementIsRolledBackToo()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int not null, b int); insert t values (1, 1)");
        _ = simulation.AssertSqlError("alter table t add constraint df1 default 7 for b, constraint ckbad check (nosuch > 0)", 207);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.default_constraints where parent_object_id = object_id('t')"));
    }

    // A list may mix column definitions and constraint elements in any order:
    // real adds every column first, so a constraint can name a column the
    // list defines after it (probed 2026-09-25 against SQL Server 2025).
    [TestMethod]
    public void MixedAdd_CreatesColumnsAndConstraintsInAnyOrder()
        => AreEqual("a,x,y,z|CK__t__z,ck_x,DF__t__y,uq_x", ExecuteScalar("""
            create table t (a int);
            alter table t add check (z > 0), x int, constraint ck_x check (x > 0), y int not null default 5, constraint uq_x unique (x), z int;
            select concat((select string_agg(name, ',') within group (order by column_id) from sys.columns where object_id = object_id('t')), '|',
                (select string_agg(left(name, iif(name like '%[_][_]%[_][_]%', len(name) - charindex('_', reverse(name)) - 1, len(name))), ',') within group (order by name) from sys.objects where parent_object_id = object_id('t')))
            """));

    [TestMethod]
    public void MixedAdd_APrimaryKeyMakesItsAddedColumnNotNull()
        => AreEqual("0|PRIMARY_KEY_CONSTRAINT", ExecuteScalar("""
            create table t (a int);
            alter table t add primary key (z), z int;
            select concat(columnproperty(object_id('t'), 'z', 'AllowsNull'), '|', (select type_desc from sys.key_constraints where parent_object_id = object_id('t')))
            """));

    [TestMethod]
    public void MixedAdd_APrimaryKeyOverAnAddedColumnOfANonEmptyTable_Raises4901()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int); insert t values (1)");
        _ = simulation.AssertSqlError("alter table t add x int, primary key (x)", 4901);
        AreEqual(1, simulation.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
    }

    [TestMethod]
    [DataRow("alter table t add x int, constraint ck check (nosuch > 0), y int", 207)]
    [DataRow("alter table t add x int default 1 with values, constraint ck check (x > 5)", 547)]
    [DataRow("alter table t add x int, y int, constraint fk foreign key (x) references missing(id)", 1767)]
    public void MixedAdd_AFailingElementLeavesNoColumnBehind(string sql, int number)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int); insert t values (-1)");
        _ = simulation.AssertSqlError(sql, number);
        AreEqual("a|-1|0", simulation.ExecuteScalar(
            "select concat((select string_agg(name, ',') from sys.columns where object_id = object_id('t')), '|', (select a from t), '|', (select count(*) from sys.objects where parent_object_id = object_id('t')))"));
    }

    [TestMethod]
    public void MixedAdd_ABareIdentityMayEndTheList()
        => AreEqual(2, ExecuteScalar("""
            create table t (a int not null); insert t values (7), (8);
            alter table t add x int, primary key (a), y int identity;
            select max(y) from t
            """));

    [TestMethod]
    [DataRow("alter table t add a int", "Column names in each table must be unique. Column name 'a' in table 't' is specified more than once.", 4)]
    [DataRow("alter table dbo.T add a int", "Column names in each table must be unique. Column name 'a' in table 'dbo.T' is specified more than once.", 4)]
    [DataRow("alter table t add a int constraint taken default 0", "Column names in each table must be unique. Column name 'a' in table 't' is specified more than once.", 4)]
    [DataRow("alter table t add x int, x int", "Column names in each table must be unique. Column name 'x' in table 't' is specified more than once.", 3)]
    public void AddColumn_RepeatedName_IsMsg2705(string sql, string message, int state)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int constraint taken default 1)");
        var ex = simulation.AssertSqlError(sql, 2705);
        AreEqual(message, ex.Message);
        AreEqual((byte)state, ex.State);
    }

    // --- DROP PERIOD FOR SYSTEM_TIME ---

    private const string Versioned = """
        create table dbo.tt (a int primary key, b int,
          vf datetime2 generated always as row start not null,
          vt datetime2 generated always as row end not null,
          period for system_time (vf, vt))
        with (system_versioning = on (history_table = dbo.tt_hist))
        """;

    [TestMethod]
    public void DropPeriod_WhileVersioned_ReportsMsg13592()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Versioned);
        _ = simulation.AssertSqlError("alter table dbo.tt drop period for system_time", 13592);
    }

    [TestMethod]
    public void DropPeriod_AfterVersioningOff_EmptiesSysPeriods()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Versioned);
        _ = simulation.ExecuteNonQuery("alter table dbo.tt set (system_versioning = off)");
        _ = simulation.ExecuteNonQuery("alter table dbo.tt drop period for system_time");
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.periods where object_id = object_id('dbo.tt')"));
        AreEqual((byte)0, simulation.ExecuteScalar("select temporal_type from sys.tables where object_id = object_id('dbo.tt')"));
    }

    [TestMethod]
    public void DropPeriod_LeavesThePeriodColumnsAsOrdinaryColumns()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Versioned);
        _ = simulation.ExecuteNonQuery("alter table dbo.tt set (system_versioning = off)");
        _ = simulation.ExecuteNonQuery("alter table dbo.tt drop period for system_time");
        AreEqual(0, simulation.ExecuteScalar("""
            select count(*) from sys.columns
            where object_id = object_id('dbo.tt') and generated_always_type <> 0
            """));
        AreEqual(4, simulation.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('dbo.tt')"));
    }

    [TestMethod]
    public void DropPeriod_Twice_ReportsMsg13593()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Versioned);
        _ = simulation.ExecuteNonQuery("alter table dbo.tt set (system_versioning = off)");
        _ = simulation.ExecuteNonQuery("alter table dbo.tt drop period for system_time");
        _ = simulation.AssertSqlError("alter table dbo.tt drop period for system_time", 13593);
    }

    [TestMethod]
    public void DropPeriod_OnATableThatNeverHadOne_ReportsMsg13593()
        => AssertSqlError("create table t (a int); alter table t drop period for system_time", 13593);

    // --- Msg 4936: a PERSISTED computed column must be deterministic ---

    [TestMethod]
    public void PersistedComputedColumn_Nondeterministic_ReportsMsg4936AtCreate()
        => AssertSqlError(
            "create table t (a int, e as cast(getdate() as date) persisted)",
            4936,
            "Computed column 'e' in table 't' cannot be persisted because the column is non-deterministic.");

    [TestMethod]
    public void PersistedComputedColumn_Newid_ReportsMsg4936()
        => AssertSqlError("create table t (a int); alter table t add e as newid() persisted", 4936);

    [TestMethod]
    public void PersistedComputedColumn_Deterministic_IsAccepted()
        => AreEqual(1, ExecuteScalar("""
            create table t (a int, e as a * 2 persisted);
            insert t (a) values (5);
            select count(*) from t where e = 10
            """));

    [TestMethod]
    public void PersistedComputedColumn_ConvertWithADeterministicStyle_IsAccepted()
        => AreEqual(1, ExecuteScalar("""
            create table t (a datetime, e as convert(varchar(20), a, 112) persisted);
            insert t (a) values ('2026-08-06');
            select count(*) from t
            """));

    [TestMethod]
    public void PersistedComputedColumn_ConvertWithANondeterministicStyle_ReportsMsg4936()
        => AssertSqlError("create table t (a datetime, e as convert(varchar(20), a, 0) persisted)", 4936);

    [TestMethod]
    public void NonPersistedComputedColumn_MayBeNondeterministic()
        => AreEqual(1, ExecuteScalar("create table t (a int, e as cast(getdate() as date)); insert t (a) values (1); select count(*) from t"));

    // --- Msg 128: a DEFAULT expression has no column scope ---

    [TestMethod]
    public void DefaultExpression_NamingAColumn_ReportsMsg128()
        => AssertSqlError(
            "create table t (v int); insert t values (1); alter table t add w int not null default (v)",
            128,
            "The name \"v\" is not permitted in this context. Valid expressions are constants, constant expressions, and (in some contexts) variables. Column names are not permitted.");

    [TestMethod]
    public void DefaultExpression_OverAnEmptyTable_ReportsMsg128Too()
        => AssertSqlError("create table t (v int); alter table t add w int not null default (v)", 128);

    [TestMethod]
    public void DefaultExpression_NamingNothing_ReportsMsg128()
        => AssertSqlError("create table t (v int); alter table t add w int default (nosuchcol)", 128);

    [TestMethod]
    public void DefaultExpression_InlineAtCreate_ReportsMsg128()
        => AssertSqlError("create table t (v int, w int default (v))", 128);

    [TestMethod]
    public void DefaultExpression_InTheNamedConstraintForm_ReportsMsg128()
        => AssertSqlError("create table t (v int, w int); alter table t add constraint df1 default (v) for w", 128);

    [TestMethod]
    public void DefaultExpression_Subquery_ReportsMsg1046()
        => AssertSqlError("create table t (v int); alter table t add w int default ((select 1))", 1046);

    [TestMethod]
    public void DefaultExpression_AConstantExpressionIsStillFine()
        => AreEqual(7, ExecuteScalar("create table t (v int, w int default (3 + 4)); insert t (v) values (1); select w from t"));

    /// <summary>
    /// <c>SPARSE</c> in a column definition marks the column (nullable by
    /// default), with the same refusals <c>ALTER COLUMN … ADD SPARSE</c> has,
    /// Msg 1919 for a key over it and Msg 1791 for a DEFAULT on it (probed
    /// 2026-09-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SparseColumn_InCreateTable()
        => AreEqual("0|1|1|1", new Simulation().ExecuteScalar("""
            create table t (id int primary key, v varchar(10) sparse null, w int sparse);
            select concat_ws('|',
                columnproperty(object_id('t'), 'id', 'IsSparse'),
                columnproperty(object_id('t'), 'v', 'IsSparse'),
                (select is_sparse from sys.columns where object_id = object_id('t') and name = 'w'),
                columnproperty(object_id('t'), 'w', 'AllowsNull'))
            """));

    [TestMethod]
    [DataRow("create table t (id int, v int sparse not null)", 1731)]
    [DataRow("create table t (id int, v text sparse)", 1731)]
    [DataRow("create table t (id int sparse primary key)", 1919)]
    [DataRow("create table t (id int, v int sparse default 1)", 1791)]
    [DataRow("create table t (id int, v int identity sparse)", 102)]
    [DataRow("create table t (id int); alter table t add v int sparse not null", 1731)]
    public void SparseColumn_Refusals(string sql, int number)
        => _ = new Simulation().AssertSqlError(sql, number);

    [TestMethod]
    public void AddConstraint_TrailingWhere_IsMsg156()
        => new Simulation().AssertSqlError("create table t (w int); alter table t add constraint uq unique (w) where w > 0", 156, "Incorrect syntax near the keyword 'where'.");

    // An ADD against a table that doesn't exist defers to run time whole, so
    // the batch runs up to it and its column errors wait behind Msg 4902;
    // against an existing table they are compile errors (probed 2026-09-25
    // against SQL Server 2025).
    [TestMethod]
    public void AddColumn_ToAMissingTable_DefersPastItsColumnErrors()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var reader = connection.CreateCommand("select 1; alter table missing add c decimal(39, 0)").ExecuteReader();
        IsTrue(reader.Read());
        var ex = Throws<SimulatedSqlException>(() => reader.NextResult());
        AreEqual(4902, ex.Number);
    }

    [TestMethod]
    public void AddColumn_ToAnExistingTable_ChecksItsColumnsBeforeTheBatchRuns()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (a int)");
        simulation.AssertSqlError("select 1; alter table t add c decimal(39, 0)", 2750,
            "Column or parameter #2: Specified column precision 39 is greater than the maximum precision of 38.");
    }

    [TestMethod]
    public void Rebuild_ThatIsRefused_LeavesADisabledIndex()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int not null, a int); create index ix on t (a); alter index ix on t disable");
        _ = simulation.AssertSqlError("alter table t rebuild with (data_compression = columnstore)", 10798);
        AreEqual("0", simulation.ExecuteScalar("select string_agg(index_id, ',') from sys.partitions where object_id = object_id('t')"));
    }
}
