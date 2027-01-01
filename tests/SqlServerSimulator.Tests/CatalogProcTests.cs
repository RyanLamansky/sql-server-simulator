using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Tests for the ODBC/JDBC catalog stored procedures <c>sp_tables</c>
/// (SQLTables) and <c>sp_columns_100</c> (SQLColumns). All asserted values are
/// probe-confirmed against SQL Server 2025 (2026-07-23).
/// </summary>
[TestClass]
public sealed class CatalogProcTests
{
    // Fixture mirroring the probe table: an identity PK, a nullable nvarchar,
    // a decimal with a DEFAULT, a scaled datetime2, and a spread of other
    // types plus a computed column and a view over two columns.
    private static Simulation NewFixture()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table fixt (
                id int identity(1,1) not null primary key,
                name nvarchar(50) null,
                price decimal(9,2) not null default (0),
                created datetime2(3) null,
                qty smallint not null,
                code char(5) null,
                flag bit null,
                total money null,
                descr varchar(max) null,
                computed as (qty * 2)
            )
            """,
            "create view vfixt as select id, name from fixt");
        return sim;
    }

    private static List<Dictionary<string, object?>> Run(Simulation sim, string sql)
    {
        var rows = new List<Dictionary<string, object?>>();
        using var reader = sim.ExecuteReader(sql);
        while (reader.Read())
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }

        return rows;
    }

    private static Dictionary<string, object?> Column(Simulation sim, string table, string column)
        => Run(sim, $"exec sp_columns_100 @table_name='{table}', @column_name='{column}'").Single();

    // ===== sp_tables =====

    [TestMethod]
    public void SpTables_ListsTablesAndViews()
    {
        var rows = Run(NewFixture(), "exec sp_tables @table_owner='dbo'");
        CollectionAssert.AreEqual(
            new[] { ("fixt", "TABLE"), ("vfixt", "VIEW") },
            rows.Select(r => ((string?)r["TABLE_NAME"], (string?)r["TABLE_TYPE"])).ToArray());
        AreEqual("simulated", rows[0]["TABLE_QUALIFIER"]);
        AreEqual("dbo", rows[0]["TABLE_OWNER"]);
        IsNull(rows[0]["REMARKS"]);
    }

    [TestMethod]
    public void SpTables_TableTypeFilter_SelectsViewsOnly()
    {
        // @table_type is the ODBC quoted comma-list; the value string here is
        // literally 'VIEW' (embedded single quotes), which the proc strips.
        var rows = Run(NewFixture(), "exec sp_tables @table_owner='dbo', @table_type=N'''VIEW'''");
        HasCount(1, rows);
        AreEqual("vfixt", rows[0]["TABLE_NAME"]);
        AreEqual("VIEW", rows[0]["TABLE_TYPE"]);
    }

    /// <summary>
    /// ODBC's enumerations: a qualifier of % with an empty name and owner
    /// lists the databases but model, an owner of % with an empty name and
    /// qualifier the owners, a type of % with the rest empty the three table
    /// types, and an empty qualifier otherwise lists nothing (probed
    /// 2026-10-18 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec sp_tables '', '', '%'", "master|||;msdb|||;other|||;simulated|||;tempdb|||")]
    [DataRow("exec sp_tables @table_name = '', @table_owner = '', @table_qualifier = '%', @table_type = \"'VIEW'\"", "master|||;msdb|||;other|||;simulated|||;tempdb|||")]
    [DataRow("exec sp_tables '', '%', ''", "|dbo||;|INFORMATION_SCHEMA||;|sys||")]
    [DataRow("exec sp_tables '', '', '', '%'", "|||SYSTEM TABLE;|||TABLE;|||VIEW")]
    [DataRow("exec sp_tables 'fixt', 'dbo', ''", "")]
    [DataRow("exec sp_tables '', '%', 'simulated'", "")]
    public void SpTables_OdbcEnumerations(string sql, string expected)
    {
        var sim = NewFixture();
        _ = sim.ExecuteNonQuery("create database other");
        AreEqual(expected, string.Join(";", Run(sim, sql).Select(r => $"{r["TABLE_QUALIFIER"]}|{r["TABLE_OWNER"]}|{r["TABLE_NAME"]}|{r["TABLE_TYPE"]}")));
    }

    [TestMethod]
    public void SpTables_NameLikePattern()
    {
        var rows = Run(NewFixture(), "exec sp_tables @table_name='fi%', @table_owner='dbo'");
        HasCount(1, rows);
        AreEqual("fixt", rows[0]["TABLE_NAME"]);
    }

    /// <summary>
    /// A qualifier other than the current database's name — a pattern
    /// included, its own name in another case not — is Msg 15250 in every
    /// ODBC catalog procedure (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec sp_tables @table_qualifier = 'otherdb'")]
    [DataRow("exec sp_tables 'fixt', 'dbo', 'simulat%'")]
    [DataRow("exec sp_columns 'fixt', 'dbo', 'master'")]
    [DataRow("exec sp_columns_100 'fixt', 'dbo', 'master'")]
    [DataRow("exec sp_pkeys 'fixt', 'dbo', 'master'")]
    [DataRow("exec sp_stored_procedures 'p', 'dbo', 'master'")]
    [DataRow("exec sp_sproc_columns 'p', 'dbo', 'master'")]
    [DataRow("exec sp_statistics 'fixt', 'dbo', 'master'")]
    [DataRow("exec sp_special_columns 'fixt', 'dbo', 'master'")]
    [DataRow("exec sp_table_privileges 'fixt', 'dbo', 'master'")]
    [DataRow("exec sp_column_privileges 'fixt', 'dbo', 'master'")]
    public void CatalogProcedures_ForeignQualifier_Msg15250(string sql)
    {
        var sim = NewFixture();
        _ = sim.AssertSqlError(sql, 15250);
        HasCount(1, Run(sim, "exec sp_tables 'fixt', 'dbo', 'SIMULATED'"));
    }

    // ===== sp_columns_100: per-type values (probe-confirmed) =====

    [TestMethod]
    public void SpColumns_IntIdentity()
    {
        var c = Column(NewFixture(), "fixt", "id");
        AreEqual((short)4, c["DATA_TYPE"]);
        AreEqual("int identity", c["TYPE_NAME"]);
        AreEqual(10, c["PRECISION"]);
        AreEqual(4, c["LENGTH"]);
        AreEqual((short)0, c["SCALE"]);
        AreEqual((short)10, c["RADIX"]);
        AreEqual((short)0, c["NULLABLE"]);
        AreEqual((short)4, c["SQL_DATA_TYPE"]);
        IsNull(c["SQL_DATETIME_SUB"]);
        IsNull(c["CHAR_OCTET_LENGTH"]);
        AreEqual("NO", c["IS_NULLABLE"]);
        AreEqual((short)1, c["SS_IS_IDENTITY"]);
        AreEqual((short)0, c["SS_IS_COMPUTED"]);
        AreEqual((byte)56, c["SS_DATA_TYPE"]);
        AreEqual(1, c["ORDINAL_POSITION"]);
    }

    [TestMethod]
    public void SpColumns_NVarchar()
    {
        var c = Column(NewFixture(), "fixt", "name");
        AreEqual((short)-9, c["DATA_TYPE"]);
        AreEqual("nvarchar", c["TYPE_NAME"]);
        AreEqual(50, c["PRECISION"]);
        AreEqual(100, c["LENGTH"]);
        IsNull(c["SCALE"]);
        IsNull(c["RADIX"]);
        AreEqual((short)1, c["NULLABLE"]);
        AreEqual((short)-9, c["SQL_DATA_TYPE"]);
        AreEqual(100, c["CHAR_OCTET_LENGTH"]);
        AreEqual("YES", c["IS_NULLABLE"]);
        AreEqual((byte)39, c["SS_DATA_TYPE"]);
    }

    [TestMethod]
    public void SpColumns_Decimal_WithDefault()
    {
        var c = Column(NewFixture(), "fixt", "price");
        AreEqual((short)3, c["DATA_TYPE"]);
        AreEqual("decimal", c["TYPE_NAME"]);
        AreEqual(9, c["PRECISION"]);
        AreEqual(11, c["LENGTH"]);
        AreEqual((short)2, c["SCALE"]);
        AreEqual((short)10, c["RADIX"]);
        AreEqual((short)0, c["NULLABLE"]);
        AreEqual("((0))", c["COLUMN_DEF"]);
        AreEqual((byte)55, c["SS_DATA_TYPE"]);
    }

    [TestMethod]
    public void SpColumns_DateTime2_V2Codes()
    {
        var c = Column(NewFixture(), "fixt", "created");
        AreEqual((short)11, c["DATA_TYPE"]);
        AreEqual("datetime2", c["TYPE_NAME"]);
        AreEqual(23, c["PRECISION"]);
        AreEqual(16, c["LENGTH"]);
        AreEqual((short)3, c["SCALE"]);
        AreEqual((short)9, c["SQL_DATA_TYPE"]);
        AreEqual((short)3, c["SQL_DATETIME_SUB"]);
        AreEqual((byte)0, c["SS_DATA_TYPE"]);
    }

    [TestMethod]
    public void SpColumns_DateTime2_V3CodeShift()
    {
        // @ODBCVer >= 3 shifts the temporal DATA_TYPE to the verbatim 93 code,
        // exactly as sp_datatype_info_100 does; SQL_DATA_TYPE stays 9.
        var c = Run(NewFixture(),
            "exec sp_columns_100 @table_name='fixt', @column_name='created', @ODBCVer=3").Single();
        AreEqual((short)93, c["DATA_TYPE"]);
        AreEqual((short)9, c["SQL_DATA_TYPE"]);
    }

    [TestMethod]
    public void SpColumns_Money()
    {
        var c = Column(NewFixture(), "fixt", "total");
        AreEqual((short)3, c["DATA_TYPE"]);
        AreEqual("money", c["TYPE_NAME"]);
        AreEqual(19, c["PRECISION"]);
        AreEqual(21, c["LENGTH"]);
        AreEqual((short)4, c["SCALE"]);
        AreEqual((short)10, c["RADIX"]);
        AreEqual((byte)110, c["SS_DATA_TYPE"]);
    }

    [TestMethod]
    public void SpColumns_Char()
    {
        var c = Column(NewFixture(), "fixt", "code");
        AreEqual((short)1, c["DATA_TYPE"]);
        AreEqual("char", c["TYPE_NAME"]);
        AreEqual(5, c["PRECISION"]);
        AreEqual(5, c["LENGTH"]);
        AreEqual(5, c["CHAR_OCTET_LENGTH"]);
        AreEqual((byte)39, c["SS_DATA_TYPE"]);
    }

    [TestMethod]
    public void SpColumns_Bit()
    {
        var c = Column(NewFixture(), "fixt", "flag");
        AreEqual((short)-7, c["DATA_TYPE"]);
        AreEqual("bit", c["TYPE_NAME"]);
        AreEqual(1, c["PRECISION"]);
        AreEqual(1, c["LENGTH"]);
        IsNull(c["SCALE"]);
        IsNull(c["RADIX"]);
        AreEqual((byte)50, c["SS_DATA_TYPE"]);
    }

    [TestMethod]
    public void SpColumns_VarcharMax()
    {
        var c = Column(NewFixture(), "fixt", "descr");
        AreEqual((short)12, c["DATA_TYPE"]);
        AreEqual("varchar", c["TYPE_NAME"]);
        AreEqual(0, c["PRECISION"]);
        AreEqual(0, c["LENGTH"]);
        AreEqual(0, c["CHAR_OCTET_LENGTH"]);
    }

    [TestMethod]
    public void SpColumns_ComputedColumn()
    {
        var c = Column(NewFixture(), "fixt", "computed");
        AreEqual((short)4, c["DATA_TYPE"]);
        AreEqual("int", c["TYPE_NAME"]);
        AreEqual((short)1, c["SS_IS_COMPUTED"]);
        AreEqual((short)0, c["SS_IS_IDENTITY"]);
    }

    [TestMethod]
    public void SpColumns_AllColumnsInOrdinalOrder()
    {
        var rows = Run(NewFixture(), "exec sp_columns_100 @table_name='fixt'");
        CollectionAssert.AreEqual(
            new[] { "id", "name", "price", "created", "qty", "code", "flag", "total", "descr", "computed" },
            rows.Select(r => (string?)r["COLUMN_NAME"]).ToArray());
        CollectionAssert.AreEqual(
            Enumerable.Range(1, 10).Cast<object?>().ToArray(),
            rows.Select(r => r["ORDINAL_POSITION"]).ToArray());
    }

    [TestMethod]
    public void SpColumns_ViewColumns()
    {
        var rows = Run(NewFixture(), "exec sp_columns_100 @table_name='vfixt'");
        CollectionAssert.AreEqual(
            new[] { "id", "name" },
            rows.Select(r => (string?)r["COLUMN_NAME"]).ToArray());
        // A view column passing its table's identity straight through reads as
        // identity (probed 2026-09-26 against SQL Server 2025).
        AreEqual((short)1, rows[0]["SS_IS_IDENTITY"]);
    }

    [TestMethod]
    public void SpColumns_TwentyNineColumnShape()
    {
        using var reader = NewFixture().ExecuteReader("exec sp_columns_100 @table_name='fixt'");
        AreEqual(29, reader.FieldCount);
        AreEqual("TABLE_QUALIFIER", reader.GetName(0));
        AreEqual("SS_DATA_TYPE", reader.GetName(28));
    }

    // Fixture with a composite (unnamed) clustered PRIMARY KEY, a unique
    // nonclustered index, a non-unique DESC nonclustered index, three rows,
    // and a stored procedure — the shapes sp_pkeys / sp_statistics_100 /
    // sp_stored_procedures project.
    private static Simulation NewIndexedFixture()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table cust (
                custid int not null,
                regionid int not null,
                name nvarchar(50) null,
                primary key (custid, regionid)
            )
            """,
            "create unique nonclustered index ux_cust_region on cust (regionid)",
            "create nonclustered index ix_cust_name on cust (name desc)",
            "create procedure myproc @a int, @b int output as select 1");
        _ = sim.ExecuteNonQuery("insert cust (custid, regionid, name) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null)");
        return sim;
    }

    // ===== sp_pkeys =====

    [TestMethod]
    public void SpPkeys_ReturnsKeyColumnsInOrder()
    {
        var rows = Run(NewIndexedFixture(), "exec sp_pkeys @table_name='cust'");
        HasCount(2, rows);
        AreEqual("simulated", rows[0]["TABLE_QUALIFIER"]);
        AreEqual("dbo", rows[0]["TABLE_OWNER"]);
        AreEqual("cust", rows[0]["TABLE_NAME"]);
        CollectionAssert.AreEqual(
            new (string?, short?)[] { ("custid", 1), ("regionid", 2) },
            rows.Select(r => ((string?)r["COLUMN_NAME"], (short?)r["KEY_SEQ"])).ToArray());
        // The auto-generated PK name is PK__<table8>__<hex>; real's is
        // object-id-derived, so assert the shape, not the exact hex.
        StartsWith("PK__", (string)rows[0]["PK_NAME"]!);
        AreEqual(rows[0]["PK_NAME"], rows[1]["PK_NAME"]);
    }

    [TestMethod]
    public void SpPkeys_NoPrimaryKey_ReturnsEmpty()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table nopk (a int null)");
        IsEmpty(Run(sim, "exec sp_pkeys @table_name='nopk'"));
    }

    [TestMethod]
    public void SpPkeys_ExactMatch_WildcardMatchesNothing()
        => IsEmpty(Run(NewIndexedFixture(), "exec sp_pkeys @table_name='cus%'"));

    // ===== sp_statistics_100 =====

    [TestMethod]
    public void SpStatistics_SummaryRowFirst()
    {
        var rows = Run(NewIndexedFixture(), "exec sp_statistics_100 @table_name='cust'");
        var summary = rows[0];
        AreEqual((short)0, summary["TYPE"]);                 // SQL_TABLE_STAT
        IsNull(summary["NON_UNIQUE"]);
        IsNull(summary["INDEX_QUALIFIER"]);
        IsNull(summary["INDEX_NAME"]);
        IsNull(summary["SEQ_IN_INDEX"]);
        IsNull(summary["COLUMN_NAME"]);
        IsNull(summary["COLLATION"]);
        AreEqual(3, summary["CARDINALITY"]);                 // live row count
        IsNotNull(summary["PAGES"]);
    }

    [TestMethod]
    public void SpStatistics_NullIndexName_SummaryRowOnly()
    {
        // @index_name is a LIKE pattern defaulting to '%': an explicit NULL
        // yields the summary row alone, an omitted one every index (probed
        // 2026-09-25 against SQL Server 2025).
        var rows = Run(NewIndexedFixture(), "exec sp_statistics_100 @table_name='cust', @index_name = null");
        HasCount(1, rows);
        AreEqual((short)0, rows[0]["TYPE"]);
        HasCount(5, Run(NewIndexedFixture(), "exec sp_statistics_100 @table_name='cust'"));
        HasCount(5, Run(NewIndexedFixture(), "exec sp_statistics 'cust'"));
    }

    [TestMethod]
    public void SpStatistics_IndexRows()
    {
        // JDBC getIndexInfo passes @index_name='%' to get every index.
        var rows = Run(NewIndexedFixture(), "exec sp_statistics_100 @table_name='cust', @index_name='%'");
        // Summary row + two clustered-PK columns + one unique NC + one non-unique NC.
        HasCount(5, rows);

        var pkCustid = rows[1];
        AreEqual((short)0, pkCustid["NON_UNIQUE"]);          // PK is unique
        AreEqual("cust", pkCustid["INDEX_QUALIFIER"]);       // table name, not schema
        StartsWith("PK__", (string)pkCustid["INDEX_NAME"]!);
        AreEqual((short)1, pkCustid["TYPE"]);                // SQL_INDEX_CLUSTERED
        AreEqual((short)1, pkCustid["SEQ_IN_INDEX"]);
        AreEqual("custid", pkCustid["COLUMN_NAME"]);
        AreEqual("A", pkCustid["COLLATION"]);
        AreEqual(3, pkCustid["CARDINALITY"]);                // clustered carries table cardinality
        AreEqual(rows[0]["PAGES"], pkCustid["PAGES"]);       // same page count as the summary

        var pkRegion = rows[2];
        AreEqual((short)2, pkRegion["SEQ_IN_INDEX"]);
        AreEqual("regionid", pkRegion["COLUMN_NAME"]);

        var uxRegion = rows[3];
        AreEqual((short)0, uxRegion["NON_UNIQUE"]);          // unique index
        AreEqual("ux_cust_region", uxRegion["INDEX_NAME"]);
        AreEqual((short)3, uxRegion["TYPE"]);                // SQL_INDEX_OTHER (nonclustered)
        AreEqual("regionid", uxRegion["COLUMN_NAME"]);
        AreEqual("A", uxRegion["COLLATION"]);
        IsNull(uxRegion["CARDINALITY"]);                     // nonclustered: no stats
        IsNull(uxRegion["PAGES"]);

        var ixName = rows[4];
        AreEqual((short)1, ixName["NON_UNIQUE"]);            // non-unique index
        AreEqual("ix_cust_name", ixName["INDEX_NAME"]);
        AreEqual((short)3, ixName["TYPE"]);
        AreEqual("name", ixName["COLUMN_NAME"]);
        AreEqual("D", ixName["COLLATION"]);                  // DESC key column
    }

    [TestMethod]
    public void SpStatistics_IsUniqueY_ExcludesNonUnique()
    {
        var rows = Run(NewIndexedFixture(), "exec sp_statistics_100 @table_name='cust', @index_name='%', @is_unique='Y'");
        // Summary + clustered PK (2 cols) + unique NC index; the non-unique
        // ix_cust_name is dropped.
        HasCount(4, rows);
        DoesNotContain("ix_cust_name", rows.Select(r => (string?)r["INDEX_NAME"]));
    }

    [TestMethod]
    public void SpStatistics_IndexNameFilter()
    {
        var rows = Run(NewIndexedFixture(), "exec sp_statistics_100 @table_name='cust', @index_name='ix_cust_name'");
        // Summary row plus only the LIKE-matched index's one key column.
        HasCount(2, rows);
        AreEqual("ix_cust_name", rows[1]["INDEX_NAME"]);
    }

    [TestMethod]
    public void SpStatistics_IndexNameLikePrefix()
    {
        var rows = Run(NewIndexedFixture(), "exec sp_statistics_100 @table_name='cust', @index_name='ix%'");
        // Summary row plus only ix_cust_name (ux_cust_region and the PK are
        // excluded by the LIKE prefix).
        HasCount(2, rows);
        AreEqual("ix_cust_name", rows[1]["INDEX_NAME"]);
    }

    [TestMethod]
    public void SpStatistics_ThirteenColumnShape()
    {
        using var reader = NewIndexedFixture().ExecuteReader("exec sp_statistics_100 @table_name='cust'");
        AreEqual(13, reader.FieldCount);
        AreEqual("TABLE_QUALIFIER", reader.GetName(0));
        AreEqual("FILTER_CONDITION", reader.GetName(12));
    }

    // ===== sp_stored_procedures =====

    [TestMethod]
    public void SpStoredProcedures_ListsUserProc()
    {
        var rows = Run(NewIndexedFixture(), "exec sp_stored_procedures @sp_name='myproc'");
        HasCount(1, rows);
        var r = rows[0];
        AreEqual("simulated", r["PROCEDURE_QUALIFIER"]);
        AreEqual("dbo", r["PROCEDURE_OWNER"]);
        AreEqual("myproc;1", r["PROCEDURE_NAME"]);           // trailing ;1 group number
        AreEqual(-1, r["NUM_INPUT_PARAMS"]);
        AreEqual(-1, r["NUM_OUTPUT_PARAMS"]);
        AreEqual(-1, r["NUM_RESULT_SETS"]);
        IsNull(r["REMARKS"]);
        AreEqual((short)2, r["PROCEDURE_TYPE"]);             // SQL_PT_PROCEDURE
    }

    [TestMethod]
    public void SpStoredProcedures_NameLikePattern()
    {
        var rows = Run(NewIndexedFixture(), "exec sp_stored_procedures @sp_name='my%'");
        HasCount(1, rows);
        AreEqual("myproc;1", rows[0]["PROCEDURE_NAME"]);
    }

    /// <summary>
    /// <c>@fUsePattern = 0</c> matches the name and owner exactly, case-blind
    /// under the database's collation (probed 2026-10-17 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec sp_stored_procedures @sp_name='my%', @fUsePattern = 0", 0)]
    [DataRow("exec sp_stored_procedures 'MYPROC', @fUsePattern = 0", 1)]
    [DataRow("exec sp_stored_procedures 'myproc', 'dbo', @fUsePattern = 0", 1)]
    [DataRow("exec sp_stored_procedures 'myproc', 'd%', @fUsePattern = 0", 0)]
    public void SpStoredProcedures_WithoutPatterns_MatchesExactly(string sql, int count) => HasCount(count, Run(NewIndexedFixture(), sql));

    /// <summary>
    /// Several matches come back ordered by owner then name, which is the
    /// order real returns them in (probed against SQL Server 2025) — the
    /// ODBC <c>SQLProcedures</c> contract a one-row filter never exercises.
    /// </summary>
    [TestMethod]
    public void SpStoredProcedures_SeveralMatches_OrderedByOwnerThenName()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create schema other",
            "create procedure zproc as select 1",
            "create procedure aproc as select 1",
            "create procedure other.mproc as select 1");
        var rows = Run(sim, "exec sp_stored_procedures @sp_name='%proc'");
        CollectionAssert.AreEqual(
            new[] { "dbo|aproc;1", "dbo|zproc;1", "other|mproc;1" },
            rows.ConvertAll(r => $"{r["PROCEDURE_OWNER"]}|{r["PROCEDURE_NAME"]}"));
    }

    [TestMethod]
    public void SpStoredProcedures_EightColumnShape()
    {
        using var reader = NewIndexedFixture().ExecuteReader("exec sp_stored_procedures @sp_name='myproc'");
        AreEqual(8, reader.FieldCount);
        AreEqual("PROCEDURE_QUALIFIER", reader.GetName(0));
        AreEqual("PROCEDURE_TYPE", reader.GetName(7));
    }

    private static Simulation NewForeignKeyFixture()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table fkp (a int, b int, u int unique, constraint pk_fkp primary key (a, b));
            create table fkc (id int, x int, y int, z int,
                constraint fk_c1 foreign key (x, y) references fkp (a, b) on delete cascade on update set null,
                constraint fk_c2 foreign key (z) references fkp (u));
            create table fkc2 (q int constraint fk_q references fkp (u) on delete set default);
            """);
        return sim;
    }

    private static string FkeysSummary(List<Dictionary<string, object?>> rows) => string.Join(";", rows.ConvertAll(r =>
        string.Create(CultureInfo.InvariantCulture, $"{r["FKTABLE_NAME"]}.{r["FKCOLUMN_NAME"]}>{r["PKTABLE_NAME"]}.{r["PKCOLUMN_NAME"]}:{r["KEY_SEQ"]}:{r["UPDATE_RULE"]}:{r["DELETE_RULE"]}:{r["FK_NAME"]}")));

    [TestMethod]
    public void SpFkeys_ByPrimaryKeyTable_SortsByForeignKeyTableAndMapsEveryRule()
        => AreEqual(
            "fkc.x>fkp.a:1:2:0:fk_c1;fkc.z>fkp.u:1:1:1:fk_c2;fkc.y>fkp.b:2:2:0:fk_c1;fkc2.q>fkp.u:1:1:3:fk_q",
            FkeysSummary(Run(NewForeignKeyFixture(), "exec sp_fkeys @pktable_name = 'fkp'")));

    [TestMethod]
    public void SpFkeys_ByForeignKeyTableOnly_ReadsOnlyCascade()
        => AreEqual(
            "fkc.x>fkp.a:1:1:0:fk_c1;fkc.z>fkp.u:1:1:1:fk_c2;fkc.y>fkp.b:2:1:0:fk_c1",
            FkeysSummary(Run(NewForeignKeyFixture(), "exec sp_fkeys @fktable_name = 'fkc'")));

    [TestMethod]
    public void SpFkeys_NamesTheReferencedKeyAndMatchesNamesExactly()
    {
        var sim = NewForeignKeyFixture();
        var rows = Run(sim, "exec sp_fkeys 'FKP', 'DBO', @fktable_name = 'fkc2'");
        HasCount(1, rows);
        StartsWith("UQ__fkp__", (string)rows[0]["PK_NAME"]!);
        AreEqual((short)7, rows[0]["DEFERRABILITY"]);
        IsEmpty(Run(sim, "exec sp_fkeys @pktable_name = 'fk%'"));
    }

    [TestMethod]
    public void SpFkeys_NeedsATableName()
        => TestHelpers.AssertSqlError("exec sp_fkeys", 15252, "The primary or foreign key table name must be given.");

    [TestMethod]
    public void SpServerInfo_ListsTheAttributesInOrder()
    {
        var rows = Run(new Simulation(), "exec sp_server_info");
        HasCount(29, rows);
        AreEqual("DBMS_NAME=Microsoft SQL Server", $"{rows[0]["attribute_name"]}={rows[0]["attribute_value"]}");
        AreEqual("IDENTIFIER_CASE=MIXED", $"{rows[8]["attribute_name"]}={rows[8]["attribute_value"]}");
        AreEqual(500, rows[^1]["attribute_id"]);
        var collationSequence = Run(new Simulation(), "exec sp_server_info @attribute_id = 18");
        HasCount(1, collationSequence);
        AreEqual("charset=iso_1 sort_order=nocase_iso charset_num=1 sort_order_num=52", collationSequence[0]["attribute_value"]);
    }

    [TestMethod]
    public void SpDatabases_ListsEachDatabaseWithItsSizeInKilobytes()
    {
        var sim = new Simulation();
        var rows = Run(sim, "exec sp_databases");
        CollectionAssert.AreEqual(
            new[] { "master", "model", "msdb", "simulated", "tempdb" },
            rows.ConvertAll(r => (string)r["DATABASE_NAME"]!));
        var simulated = rows.Find(r => (string)r["DATABASE_NAME"]! == "simulated")!;
        AreEqual(sim.ExecuteScalar("select sum(size) * 8 from sys.master_files where database_id = db_id()"), simulated["DATABASE_SIZE"]);
        IsNull(simulated["REMARKS"]);
    }

    private static Simulation NewClrAndMaxFixture()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table clrs (g geography, h hierarchyid not null, v sql_variant not null, c char(2) not null,
                b binary(8) not null, n sysname, d datetime2(3), x xml, vm varchar(max), nm nvarchar(max), bm varbinary(max))
            """);
        return sim;
    }

    [TestMethod]
    public void SpColumns100_ReportsClrTypesAsUdts()
    {
        var sim = NewClrAndMaxFixture();
        var g = Column(sim, "clrs", "g");
        AreEqual((short)-151, g["DATA_TYPE"]);
        AreEqual("geography", g["TYPE_NAME"]);
        AreEqual(0, g["PRECISION"]);
        AreEqual("sys", g["SS_UDT_SCHEMA_NAME"]);
        StartsWith("Microsoft.SqlServer.Types.SqlGeography, Microsoft.SqlServer.Types, Version=11.0.0.0", (string)g["SS_UDT_ASSEMBLY_TYPE_NAME"]!);
        AreEqual((byte)23, g["SS_DATA_TYPE"]);
        var h = Column(sim, "clrs", "h");
        AreEqual(892, h["LENGTH"]);
        AreEqual(892, h["CHAR_OCTET_LENGTH"]);
    }

    [TestMethod]
    public void SpColumns100_ReportsRealsLegacyStorageTokens()
    {
        // Fixed-length char / binary read 47 / 45 NOT NULL, sql_variant 39;
        // a bare sysname column is NOT NULL and keeps its own type name.
        var sim = NewClrAndMaxFixture();
        AreEqual((byte)39, Column(sim, "clrs", "v")["SS_DATA_TYPE"]);
        AreEqual(0, Column(sim, "clrs", "v")["PRECISION"]);
        AreEqual((byte)47, Column(sim, "clrs", "c")["SS_DATA_TYPE"]);
        AreEqual((byte)45, Column(sim, "clrs", "b")["SS_DATA_TYPE"]);
        var n = Column(sim, "clrs", "n");
        AreEqual("sysname", n["TYPE_NAME"]);
        AreEqual("NO", n["IS_NULLABLE"]);
    }

    [TestMethod]
    public void SpColumns_ReportsTheNewerTypesDownlevel()
    {
        var sim = NewClrAndMaxFixture();
        var rows = Run(sim, "exec sp_columns 'clrs'");
        HasCount(19, rows[0]);
        string Summary(string column)
        {
            var r = rows.Single(row => (string)row["COLUMN_NAME"]! == column);
            return string.Create(CultureInfo.InvariantCulture, $"{r["DATA_TYPE"]}:{r["TYPE_NAME"]}:{r["PRECISION"]}:{r["LENGTH"]}:{r["SCALE"] ?? "-"}:{r["CHAR_OCTET_LENGTH"] ?? "-"}");
        }

        AreEqual("-9:datetime2:23:46:-:-", Summary("d"));
        AreEqual("-10:xml:1073741823:2147483646:-:2147483646", Summary("x"));
        AreEqual("-1:text:2147483647:2147483647:-:2147483647", Summary("vm"));
        AreEqual("-10:ntext:1073741823:2147483646:-:2147483646", Summary("nm"));
        AreEqual("-4:image:2147483647:2147483647:-:2147483647", Summary("bm"));
        AreEqual("-4:geography:2147483647:2147483647:-:2147483647", Summary("g"));
        AreEqual("-4:hierarchyid:892:892:-:892", Summary("h"));
    }

    /// <summary>
    /// sp_sproc_columns / sp_sproc_columns_100 — ODBC's SQLProcedureColumns
    /// (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static Simulation RoutineFixture()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create type tvt as table (k int)",
            "create procedure pr @a int = 5, @b nvarchar(10) output, @dt datetime2(3), @t tvt readonly as select @a",
            "create function fs (@x decimal(5,1)) returns varchar(20) as begin return 'a' end",
            "create function ft (@x int) returns table as return select 1 a");
        return sim;
    }

    private static string Describe(List<Dictionary<string, object?>> rows)
        => string.Join(",", rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r["PROCEDURE_NAME"]}/{r["COLUMN_NAME"]}/{r["COLUMN_TYPE"]}/{r["DATA_TYPE"]}/{r["TYPE_NAME"]}/{r["LENGTH"]}/{r["SCALE"]}/{r["NULLABLE"]}/{r["ORDINAL_POSITION"]}")));

    [TestMethod]
    [DataRow("exec sp_sproc_columns 'pr'", "pr;1/@RETURN_VALUE/5/4/int/4/0/0/0,pr;1/@a/1/4/int/4/0/1/1,pr;1/@b/2/-9/nvarchar/20//1/2,pr;1/@dt/1/-9/datetime2/46/3/1/3,pr;1/@t/1/-153/tvt/2147483647//1/4")]
    [DataRow("exec sp_sproc_columns 'fs'", "fs;0/@RETURN_VALUE/5/12/varchar/20//1/0,fs;0/@x/1/3/decimal/7/1/1/1")]
    [DataRow("exec sp_sproc_columns 'ft'", "ft;0/@TABLE_RETURN_VALUE/3//table/0/0/0/0,ft;0/@x/1/4/int/4/0/1/1")]
    [DataRow("exec sp_sproc_columns 'pr', @column_name = '@b'", "pr;1/@b/2/-9/nvarchar/20//1/2")]
    [DataRow("exec sp_sproc_columns 'p%', @fUsePattern = 0", "")]
    public void SpSprocColumns_DescribesReturnValueAndParameters(string sql, string expected)
        => AreEqual(expected, Describe(Run(RoutineFixture(), sql)));

    [TestMethod]
    public void SpSprocColumns100_UsesTheNativeTypes()
    {
        var row = Run(RoutineFixture(), "exec sp_sproc_columns_100 'pr', @column_name = '@dt'").Single();
        AreEqual((short)11, row["DATA_TYPE"]);
        AreEqual(16, row["LENGTH"]);
        IsTrue(row.ContainsKey("SS_TYPE_CATALOG_NAME"));
    }

    [TestMethod]
    public void SpColumns_NamesAliasTypesAndViewIdentity()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create type phone from varchar(20)", "create table p (id int identity primary key, ph phone)", "create view v as select id from p");
        AreEqual("phone", Run(sim, "exec sp_columns 'p', @column_name = 'ph'").Single()["TYPE_NAME"]);
        AreEqual("int identity", Run(sim, "exec sp_columns 'v'").Single()["TYPE_NAME"]);
    }

    [TestMethod]
    public void SpStoredProcedures_ListsFunctionsAsVersionZero()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create function fs () returns int as begin return 1 end", "create procedure pp as select 1");
        AreEqual("fs;0,pp;1", string.Join(",", Run(sim, "exec sp_stored_procedures @sp_owner = 'dbo'").Select(r => r["PROCEDURE_NAME"])));
    }

    /// <summary>
    /// The listing holds the system procedures and functions the simulator
    /// models, under the database's name and owned by sys after the database's
    /// own — a procedure numbered 1, a function 0, an extended procedure never —
    /// and a name brings them in only when it begins as sp_, xp_ or fn_ do
    /// (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SpStoredProcedures_ListsTheModeledSystemRoutines()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure sp_mine as select 1", "create procedure dm_mine as select 1");
        var all = Run(sim, "exec sp_stored_procedures");
        AreEqual("dbo.dm_mine;1|dbo.sp_mine;1", string.Join("|", all.Take(2).Select(static r => $"{r["PROCEDURE_OWNER"]}.{r["PROCEDURE_NAME"]}")));
        var names = all.Select(static r => (string)r["PROCEDURE_NAME"]!).ToHashSet();
        IsTrue(names.IsSupersetOf(["sp_help;1", "sp_who;1", "dm_exec_sql_text;0", "fn_varbintohexstr;0", "fn_listextendedproperty;0"]));
        DoesNotContain("sp_executesql;1", names);
        IsTrue(all.All(r => (string)r["PROCEDURE_QUALIFIER"]! == "simulated"));
        AreEqual("sys.sp_help;1", string.Join("|", Run(sim, "exec sp_stored_procedures 'sp_help'").Select(static r => $"{r["PROCEDURE_OWNER"]}.{r["PROCEDURE_NAME"]}")));
        AreEqual("sys.fn_varbintohexstr;0", string.Join("|", Run(sim, "exec sp_stored_procedures 'FN_VARBINTOHEXSTR'").Select(static r => $"{r["PROCEDURE_OWNER"]}.{r["PROCEDURE_NAME"]}")));
        IsEmpty(Run(sim, "exec sp_stored_procedures 'dm_exec_sql_text'"));
        AreEqual("dbo.dm_mine;1", string.Join("|", Run(sim, "exec sp_stored_procedures 'dm%'").Select(static r => $"{r["PROCEDURE_OWNER"]}.{r["PROCEDURE_NAME"]}")));
        AreEqual("dbo.sp_mine;1", string.Join("|", Run(sim, "exec sp_stored_procedures 's%'").Select(static r => $"{r["PROCEDURE_OWNER"]}.{r["PROCEDURE_NAME"]}")));
        IsGreaterThan(100, Run(sim, "exec sp_stored_procedures 'sp%'").Count);
    }

    /// <summary>
    /// A session that can't see a database routine doesn't list it, where
    /// every system routine lists (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void SpStoredProcedures_ListsOnlyTheRoutinesTheSessionSees()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create user lo without login", "create procedure pp as select 1");
        var rows = Run(sim, "execute as user = 'lo'; exec sp_stored_procedures");
        IsTrue(rows.All(static r => (string)r["PROCEDURE_OWNER"]! == "sys"));
        IsGreaterThan(100, rows.Count);
    }

    private static Simulation SpecialColumnsFixture()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int identity not null constraint pk_p primary key, code char(3) not null constraint uq_p unique, n int, ts rowversion);
            create table k2 (b varchar(5) not null, a int not null, constraint pk2 primary key (b, a));
            create table u (a int null, b int not null, c int not null, constraint u1 unique (a), constraint u2 unique (b), constraint u3 unique (c));
            create table w (k varbinary(8) not null, a int, d date not null);
            create unique index iw on w (k) include (d);
            create table nk (a int)
            """);
        return sim;
    }

    private static string SpecialColumns(List<Dictionary<string, object?>> rows)
        => string.Join(",", rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r["SCOPE"]}/{r["COLUMN_NAME"]}/{r["DATA_TYPE"]}/{r["TYPE_NAME"]}/{r["PRECISION"]}/{r["LENGTH"]}/{r["SCALE"]}/{r["PSEUDO_COLUMN"]}")));

    [TestMethod]
    [DataRow("exec sp_special_columns 'p'", "1/id/4/int identity/10/4/0/1")]
    [DataRow("exec sp_special_columns 'p', @scope = 'C'", "0/id/4/int identity/10/4/0/1")]
    [DataRow("exec sp_special_columns 'p', @col_type = 'V'", "/ts/-2/timestamp/8/8//1")]
    [DataRow("exec sp_special_columns 'k2'", "1/b/12/varchar/5/5//1,1/a/4/int/10/4/0/1")]
    [DataRow("exec sp_special_columns 'u'", "1/c/4/int/10/4/0/1")]
    [DataRow("exec sp_special_columns 'u', @nullable = 'O'", "1/b/4/int/10/4/0/1")]
    [DataRow("exec sp_special_columns 'p', @nullable = 'O'", "1/code/1/char/3/3//1")]
    [DataRow("exec sp_special_columns 'w'", "1/k/-3/varbinary/8/8//1,1/d/-9/date/10/20//1")]
    [DataRow("exec sp_special_columns_100 'w'", "1/k/-3/varbinary/8/8//1")]
    [DataRow("exec sp_special_columns_100 'w', @ODBCVer = 3", "1/k/-3/varbinary/8/8//1,1/k/-156/vector/8/8//1")]
    [DataRow("exec sp_special_columns 'nk'", "")]
    [DataRow("exec sp_special_columns 'p', ''", "")]
    [DataRow("exec sp_special_columns 'missing'", "")]
    public void SpSpecialColumns_FollowsRealsProcedure(string sql, string expected)
        => AreEqual(expected, SpecialColumns(Run(SpecialColumnsFixture(), sql)));

    [TestMethod]
    [DataRow("exec sp_special_columns 'p', @col_type = 'x'", 15251, 21, "Invalid 'col_type' specified. It must be 'R' or 'V'.")]
    [DataRow("exec sp_special_columns_100 'p', @scope = null", 15251, 31, "Invalid 'scope' specified. It must be 'C' or 'T'.")]
    [DataRow("exec sp_special_columns 'p', @nullable = 'x'", 15251, 37, "Invalid 'nullable' specified. It must be 'U' or 'O'.")]
    [DataRow("exec sp_special_columns 'p', null, 'elsewhere'", 15250, 45, "The database name component of the object qualifier must be the name of the current database.")]
    public void SpSpecialColumns_RefusesAsRealsProcedureDoes(string sql, int number, int line, string message)
    {
        var error = new Simulation().AssertSqlError(sql, number).Errors[0];
        AreEqual(message, error.Message);
        AreEqual(line, error.LineNumber);
        StartsWith("sp_special_columns", error.Procedure);
    }

    [TestMethod]
    public void SpTablePrivileges_ListsOwnerAndGrants()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (a int, b int);
            create user u without login;
            grant select on t to u with grant option;
            grant update (b) on t to u
            """);
        AreEqual(
            "dbo>dbo:DELETE:YES,dbo>dbo:INSERT:YES,dbo>dbo:REFERENCES:YES,dbo>dbo:SELECT:YES,dbo>u:SELECT:YES,dbo>dbo:UPDATE:YES,dbo>u:UPDATE:NO",
            string.Join(",", Run(sim, "exec sp_table_privileges 't'").Select(r => $"{r["GRANTOR"]}>{r["GRANTEE"]}:{r["PRIVILEGE"]}:{r["IS_GRANTABLE"]}")));
        AreEqual(
            "a:INSERT:dbo,a:REFERENCES:dbo,a:SELECT:dbo,a:SELECT:u,a:UPDATE:dbo,b:INSERT:dbo,b:REFERENCES:dbo,b:SELECT:dbo,b:SELECT:u,b:UPDATE:dbo,b:UPDATE:u",
            string.Join(",", Run(sim, "exec sp_column_privileges 't'").Select(r => $"{r["COLUMN_NAME"]}:{r["PRIVILEGE"]}:{r["GRANTEE"]}")));
    }

    [TestMethod]
    public void SpColumns_NumericKeepsItsSpelling_AndAnExactNumericIdentityReadsEmptyParentheses()
    {
        // Probed 2026-10-02 against SQL Server 2025.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a numeric(10,0) identity, b decimal(5,2) not null, c numeric(5,2) not null, d numeric(9,1))");
        Assert.AreEqual("a:2:numeric() identity:63,b:3:decimal:55,c:2:numeric:63,d:2:numeric:108",
            string.Join(",", Run(sim, "exec sp_columns 't'").Select(r => $"{r["COLUMN_NAME"]}:{r["DATA_TYPE"]}:{r["TYPE_NAME"]}:{r["SS_DATA_TYPE"]}")));
        var decimalIdentity = new Simulation();
        _ = decimalIdentity.ExecuteNonQuery("create table t (a decimal(10,0) identity not null)");
        Assert.AreEqual("decimal() identity", Run(decimalIdentity, "exec sp_columns 't'")[0]["TYPE_NAME"]);
    }

    [TestMethod]
    public void SpSprocColumns_NumericKeepsItsSpelling_AndJsonOrVectorParametersAreOmitted()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create procedure p @a numeric(5,1), @b decimal(5,1), @j json, @v vector(3) as select 1",
            "create function f (@a int, @j json) returns json as begin return @j; end");
        Assert.AreEqual("@RETURN_VALUE:int,@a:numeric,@b:decimal",
            string.Join(",", Run(sim, "exec sp_sproc_columns 'p'").Select(r => $"{r["COLUMN_NAME"]}:{r["TYPE_NAME"]}")));
        Assert.AreEqual("@a:int", string.Join(",", Run(sim, "exec sp_sproc_columns 'f'").Select(r => $"{r["COLUMN_NAME"]}:{r["TYPE_NAME"]}")));
    }

    [TestMethod]
    public void SpStatistics_ReadsAConstraintKeysDirection_AndNoFilterCondition()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (a int not null, b int not null, c int, constraint pk primary key (b desc, a))",
            "create unique index ux on t (c) where c is not null");
        Assert.AreEqual("pk:b:D:,pk:a:A:,ux:c:A:",
            string.Join(",", Run(sim, "exec sp_statistics 't'").Skip(1).Select(r => $"{r["INDEX_NAME"]}:{r["COLUMN_NAME"]}:{r["COLLATION"]}:{r["FILTER_CONDITION"] as string}")));
    }

    [TestMethod]
    public void SpSpecialColumns_AClusteredKeyListsInColumnOrder_ANonclusteredOneInKeyOrder()
    {
        // A table (z, x, y) keyed (y, z) lists z first when the key is
        // clustered (probed 2026-10-02 against SQL Server 2025).
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table c (z int not null, x int not null, y int not null, constraint pkc primary key (y, z));
            create table n (z int not null, x int not null, y int not null, constraint pkn primary key nonclustered (y, z))
            """);
        Assert.AreEqual("z,y", string.Join(",", Run(sim, "exec sp_special_columns 'c'").Select(r => r["COLUMN_NAME"])));
        Assert.AreEqual("y,z", string.Join(",", Run(sim, "exec sp_special_columns 'n'").Select(r => r["COLUMN_NAME"])));
    }

    [TestMethod]
    public void CatalogProcs_DescribeRealsNotNullColumns()
    {
        // Probed 2026-10-02 against SQL Server 2025.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (id int primary key, rv rowversion); create table c (pid int references p (id))");
        static string NotNull(bool[] nullability) =>
            string.Join(",", nullability.Select((nullable, i) => (nullable, i)).Where(static c => !c.nullable).Select(static c => c.i));
        Assert.AreEqual("8", NotNull(sim.ColumnNullability("exec sp_fkeys @pktable_name = 'p'")));
        Assert.AreEqual("2,6", NotNull(sim.ColumnNullability("exec sp_statistics 'p'")));
        Assert.AreEqual("", NotNull(sim.ColumnNullability("exec sp_special_columns 'p'")));
        Assert.AreEqual("3", NotNull(sim.ColumnNullability("exec sp_special_columns 'p', @col_type = 'V'")));
        Assert.AreEqual("", NotNull(sim.ColumnNullability("exec sp_special_columns 'missing', @col_type = 'V'")));
    }

    private static string Names(Simulation simulation, string sql, string column) =>
        string.Join(',', Run(simulation, sql).Where(row => row[column] is not null).Select(row => $"{row.GetValueOrDefault("TABLE_OWNER") ?? row.GetValueOrDefault("PROCEDURE_OWNER") ?? row.GetValueOrDefault("FKTABLE_OWNER")}.{row[column]}"));

    /// <summary>
    /// A name without an owner means dbo's object where dbo holds one, and
    /// every schema's where it doesn't and the procedure takes patterns
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("sp_tables 't'", "TABLE_NAME", "dbo.t")]
    [DataRow("sp_tables 'only1'", "TABLE_NAME", "s1.only1")]
    [DataRow("sp_tables 't%', 's_'", "TABLE_NAME", "s1.t,s2.t")]
    [DataRow("sp_tables 't', '%'", "TABLE_NAME", "dbo.t,s1.t,s2.t")]
    [DataRow("sp_tables 't', @fUsePattern = 0", "TABLE_NAME", "dbo.t")]
    [DataRow("sp_tables 'only1', @fUsePattern = 0", "TABLE_NAME", "")]
    [DataRow("sp_tables 't', ''", "TABLE_NAME", "dbo.t")]
    [DataRow("sp_tables 'only1', ''", "TABLE_NAME", "")]
    [DataRow("sp_tables '%', ''", "TABLE_NAME", "")]
    [DataRow("sp_columns 't'", "COLUMN_NAME", "dbo.c")]
    [DataRow("sp_columns 't', '%'", "COLUMN_NAME", "dbo.c")]
    [DataRow("sp_columns 't', 's_'", "COLUMN_NAME", "s1.a,s1.x,s2.b")]
    [DataRow("sp_columns 'only1'", "COLUMN_NAME", "s1.a")]
    [DataRow("sp_pkeys 't'", "PK_NAME", "dbo.p3")]
    [DataRow("sp_pkeys 'only1'", "PK_NAME", "")]
    [DataRow("sp_pkeys 'only1', 's1'", "PK_NAME", "s1.p4")]
    [DataRow("sp_statistics 't', null, null, 'p_'", "INDEX_NAME", "dbo.p3")]
    [DataRow("sp_stored_procedures 'pr'", "PROCEDURE_NAME", "dbo.pr;1")]
    [DataRow("sp_stored_procedures 'pr%', 's_'", "PROCEDURE_NAME", "s1.pr;1,s2.pr;1")]
    [DataRow("sp_sproc_columns 'pr'", "COLUMN_NAME", "dbo.@RETURN_VALUE,dbo.@c")]
    [DataRow("sp_sproc_columns 'pr', null, null, '%'", "COLUMN_NAME", "dbo.@RETURN_VALUE,dbo.@c")]
    [DataRow("sp_sproc_columns_100 'pr', null, null, '%'", "COLUMN_NAME", "dbo.@c")]
    [DataRow("sp_sproc_columns_100 'pr', null, null, '@RETURN_VALUE'", "COLUMN_NAME", "dbo.@RETURN_VALUE")]
    [DataRow("sp_sproc_columns_100 'pr', null, null, '@TABLE_RETURN_VALUE '", "COLUMN_NAME", "dbo.@RETURN_VALUE")]
    [DataRow("sp_sproc_columns 'pr', null, null, '@RETURN_VALUE '", "COLUMN_NAME", "dbo.@RETURN_VALUE")]
    [DataRow("sp_sproc_columns_100 'pr', null, null, '@c '", "COLUMN_NAME", "dbo.@c")]
    [DataRow("sp_sproc_columns_100 'pr'", "COLUMN_NAME", "dbo.@RETURN_VALUE,dbo.@c")]
    public void ANameWithoutAnOwner(string call, string column, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create schema s1",
            "create schema s2",
            "create table s1.t (a int constraint p1 primary key, x int); create table s2.t (b int constraint p2 primary key); create table dbo.t (c int constraint p3 primary key); create table s1.only1 (a int constraint p4 primary key)",
            "create procedure s1.pr @a int as select 1",
            "create procedure s2.pr @b int as select 1",
            "create procedure dbo.pr @c int as select 1");
        AreEqual(expected, Names(simulation, "exec " + call, column));
    }

    /// <summary>
    /// Each type is looked for between its quotes, whatever stands around it:
    /// JDBC's driver sends the list with every quote doubled (probed 2027-01-01
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("'TABLE','VIEW'", "TABLE,VIEW")]
    [DataRow("'''TABLE'',''VIEW'''", "TABLE,VIEW")]
    [DataRow("'VIEW''TABLE'", "TABLE,VIEW")]
    [DataRow("['table']", "TABLE")]
    [DataRow("'SYSTEM TABLE'", "")]
    [DataRow("'TABLE '", "")]
    [DataRow("TABLE", "")]
    [DataRow("", "")]
    [DataRow(null, "TABLE,VIEW")]
    public void SpTables_LooksForEachQuotedType(string? types, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table x1 (a int)", "create view x2 as select 1 a");
        AreEqual(expected, string.Join(',', Run(simulation, $"exec sp_tables 'x_', null, null, {(types is null ? "null" : $"'{types.Replace("'", "''", StringComparison.Ordinal)}'")}").Select(row => row["TABLE_TYPE"])));
    }

    /// <summary>Names compare under the database's collation (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("sp_tables 'TestEntity'", "TABLE_NAME", "dbo.TestEntity")]
    [DataRow("sp_tables 'testentity'", "TABLE_NAME", "")]
    [DataRow("sp_tables 'Test%', 'DBO'", "TABLE_NAME", "")]
    [DataRow("sp_columns 'testentity'", "COLUMN_NAME", "")]
    [DataRow("sp_columns 'TestEntity', 'dbo', null, 'I%'", "COLUMN_NAME", "dbo.Id")]
    [DataRow("sp_columns 'TestEntity', 'dbo', null, 'i%'", "COLUMN_NAME", "")]
    [DataRow("sp_pkeys 'testentity'", "PK_NAME", "")]
    [DataRow("sp_fkeys 'TestEntity'", "FK_NAME", "dbo.fk1")]
    [DataRow("sp_fkeys 'testentity'", "FK_NAME", "")]
    [DataRow("sp_fkeys 'sy'", "FK_NAME", "")]
    [DataRow("sp_statistics 'TestEntity', 'dbo', null, 'Ix'", "INDEX_NAME", "dbo.Ix")]
    [DataRow("sp_statistics 'TestEntity', 'dbo', null, 'ix'", "INDEX_NAME", "")]
    [DataRow("sp_stored_procedures 'pr'", "PROCEDURE_NAME", "")]
    [DataRow("sp_sproc_columns 'Pr', null, null, '@A'", "COLUMN_NAME", "dbo.@A")]
    [DataRow("sp_sproc_columns 'Pr', null, null, '@a'", "COLUMN_NAME", "")]
    public void NamesInACaseSensitiveDatabase(string call, string column, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create database cs collate SQL_Latin1_General_CP1_CS_AS",
            "use cs; create table TestEntity (Id int constraint PkT primary key, n int); create index Ix on TestEntity (n); create table child (p int constraint fk1 references TestEntity (Id)); create synonym sy for TestEntity",
            "use cs; exec('create procedure Pr @A int as select 1')");
        AreEqual(expected, Names(simulation, "use cs; exec " + call, column));
    }

    [TestMethod]
    [DataRow("cs", 1)]
    [DataRow("master", 0)]
    public void SpDatatypeInfo_MarksCharacterTypesAsTheDatabaseComparesThem(string database, int expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create database cs collate SQL_Latin1_General_CP1_CS_AS");
        var types = Run(simulation, $"use {database}; exec sp_datatype_info_100").Where(row => row["TYPE_NAME"] is "varchar" or "nchar" or "int").ToDictionary(row => row["TYPE_NAME"]!, row => Convert.ToInt32(row["CASE_SENSITIVE"], CultureInfo.InvariantCulture));
        AreEqual(expected, types["varchar"]);
        AreEqual(expected, types["nchar"]);
        AreEqual(0, types["int"]);
    }
}
