using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a table's declaration or an addition to it may say, found by playing
/// random declarations beside SQL Server 2025 on 2026-12-30, whose answer each
/// expectation is.
/// </summary>
[TestClass]
public sealed class TableDeclarationTests
{
    private static string Numbers(SimulatedSqlException ex) => string.Join(' ', ex.Errors.Select(static error => error.Number));

    /// <summary>A table-level key or foreign key may name a column the list declares after it.</summary>
    [TestMethod]
    [DataRow("create table t (x int, primary key (y), y int not null, unique (z), z as x + 1)", "y z")]
    [DataRow("create table t (unique (b, a), a int, b int)", "b a")]
    [DataRow("create table t (constraint fk foreign key (b) references p (id), a int primary key, b int)", "a")]
    public void AKey_NamesAColumnDeclaredLater(string create, string keyed)
        => AreEqual(keyed, new Simulation().ExecuteScalar($"""
            create table p (id int primary key);
            {create};
            select string_agg(col_name(object_id, column_id), ' ') within group (order by index_id, key_ordinal) from sys.index_columns where object_id = object_id('t')
            """));

    [TestMethod]
    public void AKeyOverALaterColumn_WorksInATableVariableAndAType()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create type tt as table (primary key (y), y int not null)");
        AreEqual(3, sim.ExecuteScalar("""
            declare @t table (primary key (y), y int not null);
            declare @u tt;
            insert @t values (1), (2);
            insert @u values (1);
            select (select count(*) from @t) + (select count(*) from @u)
            """));
    }

    /// <summary>A primary key takes a computed column that isn't persisted where its expression can't be NULL.</summary>
    [TestMethod]
    [DataRow("create table t (x int, c as isnull(x * 2, 0) primary key)")]
    [DataRow("create table t (x int, c as isnull(x * 2, 0), primary key (c))")]
    [DataRow("create table t (x int); alter table t add c as isnull(x * 2, 0) primary key")]
    [DataRow("create table t (x int not null, c as case when x > 1 then x else 0 end, constraint k primary key (c))")]
    public void PrimaryKeyOverAComputedColumn_IsEnforced(string create)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(create);
        _ = sim.ExecuteNonQuery("insert t (x) values (2), (3)");
        _ = sim.AssertSqlError("insert t (x) values (2)", 2627);
        IsFalse((bool)sim.ExecuteScalar("select is_persisted from sys.computed_columns")!);
    }

    /// <summary>A key added with its column to a table that has a clustered index is nonclustered.</summary>
    [TestMethod]
    [DataRow("create clustered index ci on t (x)")]
    [DataRow("alter table t add constraint ci unique clustered (x)")]
    public void KeyAddedWithItsColumn_LeavesTheClusteredIndex(string index)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (x int not null); {index}; alter table t add z int not null constraint pk primary key");
        AreEqual("ci 1, pk 2", sim.ExecuteScalar("select string_agg(concat(name, ' ', type), ', ') within group (order by index_id) from sys.indexes where object_id = object_id('t')"));
        AreEqual("1902 1750", Numbers(Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("alter table t add w int not null unique clustered"))));
    }

    [TestMethod]
    [DataRow("add default getdate() for g", "206")]
    [DataRow("add default getdate() for f", "257")]
    [DataRow("add default 5 for dt", "206")]
    [DataRow("add default 1 for s", "1791 1750")]
    [DataRow("add default 1 for r", "1755 1750")]
    [DataRow("add default 1 for c", "1752 1750")]
    [DataRow("add r2 rowversion", "2738")]
    [DataRow("add n int check (i > 0)", "8141 1750")]
    [DataRow("add n int, m int check (n > 0)", "8141 1750")]
    [DataRow("add n sysname sparse", "1731")]
    [DataRow("add n int sparse identity", "1731")]
    [DataRow("add n as concat(cs, vc)", "451")]
    [DataRow("rebuild with (data_compression = page)", "10622")]
    [DataRow("add constraint q unique (i) with (data_compression = page)", "10622 1750")]
    public void AnAddition_IsRefusedForWhatADeclarationIs(string addition, string numbers)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (i int, g uniqueidentifier, f float, s int sparse, r rowversion, c as i + 1, dt date, cs varchar(5) collate Latin1_General_CS_AS, vc varchar(5))");
        AreEqual(numbers, Numbers(Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery($"alter table t {addition}"))));
    }

    [TestMethod]
    [DataRow("r rowversion default 1", "1755 1750")]
    [DataRow("r rowversion sparse null", "1731")]
    [DataRow("x int, index i clustered (x) where x > 1", "1900")]
    [DataRow("s varchar(9), index i (s) where s = 5", "10611 1750")]
    [DataRow("f float, c as f * f, index i (c)", "2799 1750")]
    [DataRow("d datetime, c as datename(month, d), index i (c)", "2729 1750")]
    [DataRow("v sql_variant, c as convert(varchar(9), v, 121) persisted", "4936")]
    [DataRow("s varchar(9), c as year(s) persisted", "4936")]
    [DataRow("s varchar(9), d date, c as datediff(day, d, s) persisted", "4936")]
    [DataRow("i int, c as power(i, 2) unique", "2799 1750")]
    [DataRow("a int sparse, b int unique with (data_compression = page)", "10622 1750")]
    [DataRow("a int sparse, b int, index i (b) with (data_compression = row)", "10622 1750")]
    [DataRow("a int null sparse", "102")]
    [DataRow("a int unique sparse", "102")]
    [DataRow("a varchar(5) not null collate Latin1_General_CI_AS", "156")]
    [DataRow("a varchar(5) sparse collate Latin1_General_CI_AS", "156")]
    public void ADeclaration_IsRefused(string columns, string numbers)
        => AreEqual(numbers, Numbers(Throws<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery($"create table t ({columns})"))));

    [TestMethod]
    [DataRow("x int, index i (x) where x is not null, y int not null")]
    [DataRow("x int, index i (x) where x > 1, y varchar(5) not null check (y like 'a%' or y = 'b')")]
    [DataRow("x int, index i (x) where x in (1, 2), primary key (y), y int not null")]
    [DataRow("s varchar(20), c as abs(s) unique")]
    [DataRow("d date, i int, c as dateadd(day, i, d) persisted")]
    [DataRow("s varchar(9), c as year(convert(date, s, 112)) persisted")]
    [DataRow("a varchar(5) collate Latin1_General_CI_AS sparse null")]
    [DataRow("a varchar(5) default 'x' collate Latin1_General_CI_AS")]
    [DataRow("a int not null identity(1, 1) not for replication")]
    public void ADeclaration_IsAccepted(string columns)
        => AreEqual(1, new Simulation().ExecuteScalar($"create table t ({columns}); select count(*) from sys.tables"));

    [TestMethod]
    [DataRow("where g = 5", 206)]
    [DataRow("where b = 3", 10611)]
    [DataRow("where d = 'x'", 10612)]
    [DataRow("where i in (1, 'x')", 10612)]
    [DataRow("where dt = '20201301'", 10612)]
    public void AFiltersConstant_MustSuitItsColumn(string filter, int number)
        => _ = new Simulation().AssertSqlError($"create table t (i int, g uniqueidentifier, b varbinary(16), d decimal(9, 2), dt date); create index ix on t (i) {filter}", number);

    [TestMethod]
    [DataRow("where i = '5'")]
    [DataRow("where dt = '20200101'")]
    [DataRow("where i = 5000000000")]
    [DataRow("where b = 0x01")]
    public void AFiltersConstant_ThatConverts_IsAccepted(string filter)
        => IsTrue((bool)new Simulation().ExecuteScalar($"create table t (i int, dt date, b varbinary(16)); create index ix on t (i) {filter}; select has_filter from sys.indexes where name = 'ix'")!);

    /// <summary>A filter ends where the next statement begins, with no semicolon between them.</summary>
    [TestMethod]
    [DataRow("create index ix on t (i) where i > 0")]
    [DataRow("create statistics st on t (i) where i > 0")]
    [DataRow("create index ix on t (i) where i in (1, 2) with (fillfactor = 80)")]
    [DataRow("create table u (a int, index ix (a) where a is not null)")]
    [DataRow("declare @t table (a int, index ix (a) where a > 0)")]
    public void AFilter_EndsAtTheNextStatement(string statement)
    {
        foreach (var next in (string[])["if not exists (select 1 from t) select 1", "drop table if exists nosuch select 1", "create table v (a int not null) select 1", "select 1 where 1 not in (2)", "while not exists (select 1 from t) break select 1", "select 1 where 'a' like 'a' or 1 = 2"])
            AreEqual(1, new Simulation().ExecuteScalar($"create table t (i int);\n{statement}\n{next}"), next);
    }

    [TestMethod]
    [DataRow("where i > 0 or i < 5", 156)]
    [DataRow("where not i > 0", 156)]
    [DataRow("where i not in (1)", 102)]
    [DataRow("where i between 1 and 5", 156)]
    public void AFilter_TakesOnlyAnAndOfComparisons(string filter, int number)
        => _ = new Simulation().AssertSqlError($"create table t (i int); create index ix on t (i) {filter} select 1", number);

    /// <summary>The names in a declaration compare by the database the table goes in.</summary>
    [TestMethod]
    public void ADeclarationIntoAnotherDatabase_ComparesNamesAsThatDatabaseDoes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create database cs collate Latin1_General_CS_AS");
        _ = sim.ExecuteNonQuery("create table cs.dbo.t (a int, A int, constraint C1 check (a > 0), constraint c1 check (A > 0), index ix (a), index IX (A), unique (a, A))");
        AreEqual(2, sim.ExecuteScalar("select count(*) from cs.sys.columns where object_id = object_id('cs.dbo.t')"));
        _ = sim.AssertSqlError("create table t (a int, A int)", 2705);
    }

    [TestMethod]
    [DataRow("a int primary key (a, b), b int not null", "a b")]
    [DataRow("a int unique (b, a), b int", "b a")]
    public void AColumnsKeyList_NamesALaterColumn(string columns, string keyed)
        => AreEqual(keyed, new Simulation().ExecuteScalar($"create table t ({columns}); select string_agg(col_name(object_id, column_id), ' ') within group (order by key_ordinal) from sys.index_columns where object_id = object_id('t')"));

    [TestMethod]
    [DataRow("on delete cascade")]
    [DataRow("on update cascade")]
    [DataRow("on delete set null")]
    [DataRow("on update set default")]
    public void ACascadingForeignKey_FromAnIdentity_IsMsg1788(string action)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (id int primary key)");
        sim.AssertSqlError(
            $"create table c (i int identity constraint fk references p {action})",
            1788,
            "Cascading foreign key 'fk' cannot be created where the referencing column 'c.i' is an identity column.");
        _ = sim.ExecuteNonQuery("create table c (i int identity references p)");
    }

    /// <summary>An identity column stays NOT NULL whatever type it takes, where another column a change says nothing of becomes nullable.</summary>
    [TestMethod]
    [DataRow("bigint")]
    [DataRow("decimal(9, 0)")]
    public void AlteringAnIdentitysType_KeepsItNotNull(string type)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (i int identity, j int not null); alter table t alter column i {type}; alter table t alter column j bigint; insert t (j) values (5)");
        AreEqual("01", sim.ExecuteScalar("select string_agg(cast(is_nullable as int), '') within group (order by column_id) from sys.columns where object_id = object_id('t')"));
        AreEqual(1, sim.ExecuteScalar("select cast(i as int) from t"));
        AreEqual((byte)2, sim.AssertSqlError("alter table t alter column i int null", 8147).State);
    }

    /// <summary>Each existing row draws its own random default, where one RAND() or clock reading is the statement's (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("uniqueidentifier not null default newid()", 3)]
    [DataRow("uniqueidentifier null default newid() with values", 3)]
    [DataRow("uniqueidentifier null default newid()", 0)]
    [DataRow("uniqueidentifier not null default newsequentialid()", 3)]
    [DataRow("float not null default rand(checksum(newid()))", 3)]
    [DataRow("varbinary(8) not null default crypt_gen_random(8)", 3)]
    [DataRow("float not null default rand()", 1)]
    [DataRow("datetime2 not null default sysdatetime()", 1)]
    [DataRow("uniqueidentifier not null default newid() primary key", 3)]
    public void AnAddedColumnsDefault_FillsExistingRows(string column, int distinct)
        => AreEqual(distinct, new Simulation().ExecuteScalar($"create table t (a int); insert t values (1), (2), (3); alter table t add g {column}; select count(distinct g) from t"));

    [TestMethod]
    [DataRow("alter table t add b int constraint df default 2", "2714 1750")]
    [DataRow("alter table t add x int, constraint u unique clustered (a), constraint v unique clustered (a)", "8112")]
    [DataRow("create table z (a ty collate Latin1_General_CS_AS)", "452")]
    [DataRow("alter table t add c as current_timezone_id() persisted", "4936")]
    public void ADeclarationOrAddition_IsRefused(string statement, string numbers)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create type ty from varchar(9)");
        _ = sim.ExecuteNonQuery("create table t (a int constraint df default 1)");
        AreEqual(numbers, Numbers(Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery(statement))));
    }

    /// <summary>A default waits for a row to be converted, one a table's deleted rows leave behind included (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("datetime not null constraint d default '0001-01-01T00:00:00.000'")]
    [DataRow("int not null default 'y'")]
    [DataRow("tinyint not null default 300")]
    [DataRow("varchar(2) not null default 'abc'")]
    public void AnAddedColumnsDefault_IsNotConvertedForATableWithoutRows(string column)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int); insert t values (1); truncate table t");
        _ = sim.ExecuteNonQuery($"alter table t add x {column}");
        AreEqual(2, sim.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
        _ = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("insert t (a) values (1)"));
    }

    /// <summary>A constant is computed as the statement compiles, rows or none, where only its conversion waits (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("1 / 0", "8134 1750")]
    [DataRow("cast('z' as int)", "245 1750")]
    public void AnAddedColumnsDefault_MustCompute(string constant, string numbers)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        AreEqual(numbers, Numbers(Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery($"alter table t add b int not null default {constant}"))));
        _ = sim.ExecuteNonQuery("insert t values (1)");
        AreEqual(numbers, Numbers(Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery($"alter table t add b int not null default {constant}"))));
        _ = sim.ExecuteNonQuery($"alter table t add b int null default {constant}");
    }

    /// <summary>An insert that failed at its second row leaves no row to refuse a NULL for (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    public void AnAddedColumnsNull_IsJudgedByTheRowsThereAre()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int check (a > 0))");
        _ = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("insert t values (1), (0)"));
        _ = sim.ExecuteNonQuery("alter table t add b int not null default null");
        AreEqual(0, sim.ExecuteScalar("select count(b) from t"));
    }

    [TestMethod]
    [DataRow("x int not null default 'y'", 245)]
    [DataRow("x datetime not null default '0001-01-01T00:00:00.000'", 242)]
    [DataRow("x tinyint not null default 300", 220)]
    [DataRow("x tinyint not null default -1", 220)]
    [DataRow("x smallint not null default 70000", 220)]
    [DataRow("x varchar(2) not null default 'abc'", 2628)]
    [DataRow("x varchar(2) null default 'abc' with values", 2628)]
    [DataRow("x varbinary(2) not null default 0x010203", 2628)]
    [DataRow("x int not null default null", 515)]
    [DataRow("x as a + 1 persisted not null", 515)]
    public void AnAddedColumn_ThatAnExistingRowCannotHold_IsRefused(string column, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int); insert t values (null), (1)");
        AreEqual(number, Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery($"alter table t add {column}")).Number);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.columns where object_id = object_id('t')"));
    }

    [TestMethod]
    public void AnAlterOfAnotherDatabasesTable_ComparesNamesAsThatDatabaseDoes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create database cs collate Latin1_General_CS_AS");
        _ = sim.ExecuteNonQuery("create table cs.dbo.t (a int, A int, constraint C1 check (a > 0), constraint c1 check (A > 0))");
        _ = sim.ExecuteNonQuery("alter table cs.dbo.t add constraint u unique (A, a); alter table cs.dbo.t drop constraint C1, c1");
        AreEqual(0, sim.ExecuteScalar("select count(*) from cs.sys.check_constraints"));
    }

    /// <summary>A computed column has a value for every row, so one that can't be NULL joins a table with rows.</summary>
    [TestMethod]
    [DataRow("c as isnull(a, 0) persisted")]
    [DataRow("c as concat(a, 'x') persisted, d as concat(a, 'y')")]
    public void AddingANonNullComputedColumn_ToAPopulatedTable(string column)
        => AreEqual(1, new Simulation().ExecuteScalar($"create table t (a int); insert t values (1); alter table t add {column}; select count(*) from t where c is not null"));

    [TestMethod]
    [DataRow("create table t (a int sparse, index i clustered (a))", "1919 1750")]
    [DataRow("create table t (a int sparse, b int); create clustered index i on t (a)", "1919")]
    public void AClusteredKey_TakesNoSparseColumn(string script, string numbers)
        => AreEqual(numbers, Numbers(Throws<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery(script))));

    [TestMethod]
    public void AKeyedNvarcharColumn_BecomesASysname()
        => AreEqual("sysname", new Simulation().ExecuteScalar("create table t (n nvarchar(30) not null unique); alter table t alter column n sysname not null; select type_name(user_type_id) from sys.columns where name = 'n' and object_id = object_id('t')"));

    [TestMethod]
    public void DateFunctions_ReadARowVersionAsTheDatetimeItConvertsTo()
        => AreEqual(2001, new Simulation().ExecuteScalar("select datepart(year, cast(0x0000901A00000000 as rowversion))"));

    /// <summary>An added <c>sysname</c> column is nullable; a declared one and an alias type's aren't.</summary>
    [TestMethod]
    public void AnAddedSysname_IsNullable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create type tnn from int not null");
        _ = sim.ExecuteNonQuery("create table t (a sysname, b tnn); alter table t add a2 sysname, b2 tnn");
        AreEqual("0010", sim.ExecuteScalar("select string_agg(cast(is_nullable as int), '') within group (order by column_id) from sys.columns where object_id = object_id('t')"));
    }

    [TestMethod]
    [DataRow("isnull(v, 0)", true)]
    [DataRow("isnull(v, getdate())", true)]
    [DataRow("isnull(v, N'x')", false)]
    [DataRow("isnull(s, 0)", false)]
    [DataRow("isnull(b, 1)", true)]
    [DataRow("isnull(b, 0x01)", false)]
    public void IsNull_OverAMaxColumn_IsNullableWhereItConverts(string expression, bool nullable)
        => AreEqual(nullable, new Simulation().ExecuteScalar($"create table t (v varchar(max), s varchar(9), b varbinary(max), c as {expression}); select is_nullable from sys.columns where name = 'c'"));

    /// <summary>A string function reads a <c>rowversion</c> as the <c>varchar(40)</c> it converts to, and <c>SUBSTRING</c> as its bytes.</summary>
    [TestMethod]
    [DataRow("upper(r)", "varchar", (short)40)]
    [DataRow("left(r, 3)", "varchar", (short)3)]
    [DataRow("replicate(r, 2)", "varchar", (short)80)]
    [DataRow("substring(r, 1, 3)", "varbinary", (short)3)]
    [DataRow("concat(r, '-', r)", "varchar", (short)81)]
    [DataRow("concat(b, N'x')", "nvarchar", (short)18)]
    [DataRow("concat(b5, N'x')", "nvarchar", (short)8)]
    public void StringFunctions_OverBinaries_AreTyped(string expression, string type, short length)
    {
        using var reader = new Simulation().ExecuteReader($"create table t (r rowversion, b varbinary(16), b5 binary(5), c as {expression}); insert t default values; select type_name(user_type_id), max_length from sys.columns where name = 'c'; select c from t");
        IsTrue(reader.Read());
        AreEqual(type, reader.GetString(0));
        AreEqual(length, reader.GetInt16(1));
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
    }

    [TestMethod]
    [DataRow("translate(0x41620063FF, 'A', 'B')", 5)]
    [DataRow("replace(cast(0x4100 as varbinary(10)), 0x41, 0x42)", 2)]
    [DataRow("replace(0x4142, N'A', N'C')", 2)]
    [DataRow("replace(N'A' + nchar(0), N'A', N'B')", 4)]
    [DataRow("replace(N'A' + nchar(0) + N'B', N'AB', N'x')", 2)]
    [DataRow("substring(cast(0x4142434445464748 as rowversion), 2, 10)", 7)]
    public void AReplacement_KeepsEveryByteItDoesNotMatch(string expression, int length)
        => AreEqual(length, new Simulation().ExecuteScalar($"select datalength({expression})"));

    [TestMethod]
    [DataRow("ltrim('ab', N'a')")]
    [DataRow("rtrim('ab', N'b')")]
    [DataRow("trim(N'a' from 'ab')")]
    public void TrimmingNvarcharCharacters_AnswersNvarchar(string expression)
        => AreEqual("nvarchar", new Simulation().ExecuteScalar($"select sql_variant_property({expression}, 'BaseType')"));

    /// <summary>A position in a MAX string counts in bigint (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("substring(s, 5000000000, 1)", "")]
    [DataRow("left(s, 5000000000)", "abc")]
    [DataRow("right(s, cast(5000000000 as bigint))", "abc")]
    [DataRow("stuff(s, 2, 5000000000, 'x')", "ax")]
    [DataRow("cast(charindex('c', s, 5000000000) as varchar(9))", "0")]
    public void APositionInAMaxString_MayPassInt(string expression, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"declare @s varchar(max) = 'abc'; select {expression.Replace("s,", "@s,", StringComparison.Ordinal)}"));

    [TestMethod]
    public void Concat_OfARowVersionAndNvarchar_IsMsg206()
        => new Simulation().AssertSqlError("create table t (r rowversion); select concat(r, N'x') from t", 206, "Operand type clash: timestamp is incompatible with nvarchar");

    /// <summary>A row too wide and a persisted column that isn't deterministic are refused as the statement runs, so a TRY catches them and an untaken branch holds them.</summary>
    [TestMethod]
    [DataRow("create table t (a char(5000), b char(5000))", 1701)]
    [DataRow("create table t (a int, b as getdate() persisted)", 4936)]
    [DataRow("create table #t (a char(5000), b char(5000))", 1701)]
    [DataRow("create type tt as table (a char(5000), b char(5000))", 1701)]
    [DataRow("create type tt as table (a int, b as getdate() persisted)", 4936)]
    public void ARunsRefusal_IsCaught(string create, int number)
    {
        var simulation = new Simulation();
        AreEqual(number, simulation.ExecuteScalar($"begin try {create} end try begin catch select error_number() end catch"));
        AreEqual(1, simulation.ExecuteScalar($"if 1 = 0 {create}; select 1"));
        AreEqual((short)-1, simulation.ExecuteScalar($"begin tran; begin try {create} end try begin catch select xact_state() end catch; rollback"));
        _ = simulation.ExecuteNonQuery($"exec ('create procedure p as {create.Replace("'", "''", StringComparison.Ordinal)}')");
    }

    /// <summary>A table variable's are its batch's compile's.</summary>
    [TestMethod]
    [DataRow("declare @t table (a char(5000), b char(5000))", 1701)]
    [DataRow("declare @t table (a int, b as rand() persisted)", 4936)]
    public void ATableVariablesRefusal_EndsTheBatch(string declare, int number)
        => new Simulation().AssertSqlError($"if 1 = 0 begin {declare} end; select 1", number);

    /// <summary>The table's name is looked at first, and its constraints' names last.</summary>
    [TestMethod]
    [DataRow("create table taken (a char(5000), b char(5000))", 2714)]
    [DataRow("create table taken (a int, b as rand() persisted)", 2714)]
    [DataRow("create table nosuch.t (a char(5000), b char(5000))", 2760)]
    [DataRow("create table t (a char(5000), b char(5000), constraint taken check (a > 'a'))", 1701)]
    [DataRow("create table t (a char(5000), b char(5000), c as rand() persisted)", 4936)]
    [DataRow("create table t (a int, b as rand() persisted, c as b)", 1759)]
    public void ARunsRefusal_StandsInOrder(string create, int number)
        => new Simulation().AssertSqlError($"create table taken (a int); exec ('{create.Replace("'", "''", StringComparison.Ordinal)}')", number);

    /// <summary>
    /// A table variable, a table type, a function's return table and a CREATE
    /// DEFAULT call no function of a user's and no method of a CLR type.
    /// </summary>
    [TestMethod]
    [DataRow("declare @t table (a int default dbo.f(1))", "4105")]
    [DataRow("declare @t table (a int default 1 + dbo.missing(1))", "4105")]
    [DataRow("declare @t table (a int, b as dbo.f(a))", "2785")]
    [DataRow("declare @t table (a int check (dbo.f(a) = 1))", "2785 1750")]
    [DataRow("declare @t table (a int, b as dbo.missing(a))", "207")]
    [DataRow("declare @t table (a int, b as $partition.pf(1))", "4105")]
    [DataRow("declare @t table (g geography, b as g.STAsText())", "2785")]
    [DataRow("declare @t table (g geography check (g.STSrid = 4326))", "2785 1750")]
    [DataRow("declare @t table (h hierarchyid default hierarchyid::GetRoot())", "2785 1750")]
    [DataRow("declare @t table (a varchar(10) default sys.fn_varbintohexstr(0x01))", "4105")]
    [DataRow("declare @t table (a int, b as other.a)", "4104")]
    [DataRow("declare @t table (a int, b as null)", "2715")]
    [DataRow("create type tt as table (a int default dbo.f(1))", "4105")]
    [DataRow("create type tt as table (a int, b as dbo.f(a))", "2785")]
    [DataRow("create type tt as table (a int check (dbo.f(a) = 1))", "2785 1750")]
    [DataRow("create type tt as table (a int, b as other.a)", "4104")]
    [DataRow("create function g () returns @t table (a int default dbo.f(1)) as begin return end", "4105")]
    [DataRow("create function g () returns @t table (a int, b as dbo.f(a)) as begin return end", "2785")]
    [DataRow("create default d as dbo.f(1)", "4105")]
    public void ATableVariable_CallsNoUserFunction(string declare, string numbers)
    {
        var simulation = WithFunction();
        AreEqual(numbers, Numbers(simulation.AssertSqlError(declare, int.Parse(numbers.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture))));
    }

    /// <summary>A table's own functions are its database's, so a temporary table's are tempdb's; none is written with its database.</summary>
    [TestMethod]
    [DataRow("create table #t (a int default dbo.f(1))", "342")]
    [DataRow("create table #t (a int, b as dbo.f(a))", "4121")]
    [DataRow("create table #t (a int check (dbo.f(a) = 1))", "4121")]
    [DataRow("create table #t (a int); alter table #t add b int default dbo.f(1)", "342")]
    [DataRow("create table #t (a int); alter table #t add b as dbo.f(a)", "4121")]
    [DataRow("create table #t (a int); alter table #t add check (dbo.f(a) = 1)", "4121")]
    [DataRow("create table #t (a int); alter table #t add default dbo.f(1) for a", "342")]
    [DataRow("create table t (a int default dbo.missing(1))", "342")]
    [DataRow("create table t (a int, b as dbo.missing(a))", "4121")]
    [DataRow("create table t (a int, b as simulated.dbo.f(a))", "4120")]
    [DataRow("create table t (a int check (simulated.dbo.f(a) = 1))", "4120 1750")]
    [DataRow("create table t (a int default simulated.dbo.f(1))", "128")]
    [DataRow("create table t (a int, b as dbo.missing)", "4104")]
    [DataRow("create table t (a int, b as dbo.t.a)", "4104")]
    [DataRow("create table t (a int, b as t.missing)", "207")]
    public void ATable_CallsItsOwnDatabasesFunctions(string sql, string numbers)
    {
        var simulation = WithFunction();
        AreEqual(numbers, Numbers(simulation.AssertSqlError(sql, int.Parse(numbers.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture))));
    }

    [TestMethod]
    public void ATemporaryTable_CallsTempdbsFunction()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("use tempdb").ExecuteNonQuery();
        _ = connection.CreateCommand("create function dbo.f (@a int) returns int as begin return @a + 1 end").ExecuteNonQuery();
        _ = connection.CreateCommand("use simulated").ExecuteNonQuery();
        AreEqual(12, connection.CreateCommand("create table #t (a int default dbo.f(5), b as dbo.f(a), check (dbo.f(a) > 0)); insert #t default values; select a + (select b - 1 from #t) from #t").ExecuteScalar());
    }

    /// <summary>A function an earlier statement of the batch makes is found once the table is created.</summary>
    [TestMethod]
    public void AComputedColumn_CallsAFunctionTheBatchCreates()
        => AreEqual(2, new Simulation().ExecuteScalar("exec ('create function f (@a int) returns int as begin return @a + 1 end'); create table t (a int, b as dbo.f(a)); insert t (a) values (1); select b from t"));

    private static Simulation WithFunction()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create function f (@a int) returns int as begin return @a + 1 end");
        return simulation;
    }
}
