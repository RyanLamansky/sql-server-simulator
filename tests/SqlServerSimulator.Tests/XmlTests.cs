using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for the parse-and-store-but-no-search xml surface
/// (<c>xml</c> as a column type, <c>xml(schema_collection)</c> binding,
/// <c>CREATE/DROP XML SCHEMA COLLECTION</c>, <c>CREATE [PRIMARY] XML
/// INDEX</c>, plus <c>sys.xml_schema_collections</c> / <c>sys.xml_indexes</c>).
/// The XML method surface has its own homes: the path-evaluating methods are
/// exercised here alongside the DDL, and <c>.modify()</c> in
/// <see cref="XmlModifyTests"/>.
/// </summary>
[TestClass]
public sealed class XmlTests
{
    [TestMethod]
    public void XmlColumn_AcceptsAndRoundTrips()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, N'<root><child>hi</child></root>')");
        var read = sim.ExecuteScalar("select body from dbo.doc where id = 1");
        AreEqual("<root><child>hi</child></root>", read);
    }

    [TestMethod]
    public void XmlColumn_NullStoresAsNull()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml null)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, null)");
        AreEqual(DBNull.Value, sim.ExecuteScalar("select body from dbo.doc"));
    }

    [TestMethod]
    public void SysColumns_ReportsXmlTypeIdentity()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        AreEqual("xml", sim.ExecuteScalar(@"
            select t.name from sys.columns c
            join sys.types t on t.user_type_id = c.user_type_id
            where c.object_id = object_id('dbo.doc') and c.name = 'body'"));
    }

    [TestMethod]
    public void CreateXmlSchemaCollection_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(@"create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=""http://www.w3.org/2001/XMLSchema""><xsd:element name=""root"" type=""xsd:string"" /></xsd:schema>'");
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.xml_schema_collections where name = 'xsc1'"));
    }

    [TestMethod]
    public void CreateXmlSchemaCollection_QualifiedSchema_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create schema audit");
        _ = sim.ExecuteNonQuery("create xml schema collection audit.xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''/>'");
        var schemaId = sim.ExecuteScalar("select schema_id from sys.xml_schema_collections where name = 'xsc1'");
        var auditId = sim.ExecuteScalar("select schema_id from sys.schemas where name = 'audit'");
        AreEqual(auditId, schemaId);
    }

    [TestMethod]
    public void CreateXmlSchemaCollection_DuplicateName_Raises6348()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''/>'");
        sim.AssertSqlError("create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''/>'", 6348,
            "Specified collection 'xsc1' cannot be created because it already exists or you do not have permission.");
    }

    [TestMethod]
    public void CreateXmlSchemaCollection_NamedAsAnAliasOrTableType_Succeeds()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create type dbo.t1 from int;
            create type dbo.t2 as table (a int);
            create xml schema collection dbo.t1 as N'<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>';
            create xml schema collection dbo.t2 as N'<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>';
            select count(*) from sys.xml_schema_collections where name in ('t1', 't2')
            """));

    [TestMethod]
    public void CreateXmlSchemaCollection_InAMissingSchema_Raises208AndRollsBack()
    {
        using var connection = new Simulation().CreateOpenConnection();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "begin tran; create xml schema collection nosch.x as N'<xsd:schema xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"/>'").ExecuteNonQuery());
        AreEqual((208, (byte)121, "Invalid object name 'nosch'."), (ex.Number, ex.State, ex.Message));
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void XmlColumn_WithSchemaCollection_Binds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''><xsd:element name=''hi''/></xsd:schema>'");
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml(xsc1))");
        // The binding round-trips through INSERT/SELECT.
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, N'<hi/>')");
        AreEqual("<hi />", sim.ExecuteScalar("select body from dbo.doc"));
    }

    [TestMethod]
    public void TypedXmlColumn_SysColumnsXmlCollectionId_JoinsBackToCollection()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''/>'");
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml(xsc1))");
        // The typed column's sys.columns.xml_collection_id resolves to the
        // collection through sys.xml_schema_collections (the join DacFx's
        // reverse-engineering query relies on).
        AreEqual("xsc1", sim.ExecuteScalar("""
            select x.name from sys.columns c
              join sys.xml_schema_collections x on c.xml_collection_id = x.xml_collection_id
             where c.object_id = object_id('dbo.doc') and c.name = 'body'
            """));
        // The untyped id column reports the non-nullable 0 default.
        AreEqual(0, sim.ExecuteScalar("select xml_collection_id from sys.columns where object_id = object_id('dbo.doc') and name = 'id'"));
    }

    [TestMethod]
    public void XmlColumn_WithContentDiscriminator_Parses()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''/>'");
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml(content xsc1))");
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.tables where name = 'doc'"));
    }

    [TestMethod]
    public void XmlColumn_WithDocumentDiscriminator_Parses()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''/>'");
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml(document xsc1))");
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.tables where name = 'doc'"));
    }

    [TestMethod]
    public void XmlColumn_WithUnknownCollection_Raises6314()
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError("create table dbo.doc (id int, body xml(no_such_collection))", 6314);
    }

    [TestMethod]
    public void DropXmlSchemaCollection_Removes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''/>'");
        _ = sim.ExecuteNonQuery("drop xml schema collection xsc1");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.xml_schema_collections where name = 'xsc1'"));
    }

    [TestMethod]
    public void Nodes_OfAConditionalOverAttributes_ReadTheTakenBranch()
        => AreEqual(1, new Simulation().ExecuteScalar("declare @x xml = '<a x=\"1\"/>'; select t.c.value('.', 'int') from @x.nodes('if (1 = 1) then /a/@x else /a/@y') t(c)"));

    [TestMethod]
    public void CreatePrimaryXmlIndex_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int not null primary key, body xml)");
        _ = sim.ExecuteNonQuery("create primary xml index pxml_doc on dbo.doc(body)");
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.xml_indexes"));
        AreEqual("XML", sim.ExecuteScalar("select type_desc from sys.xml_indexes where name = 'pxml_doc'"));
    }

    /// <summary>
    /// A primary XML index needs a clustered primary key of fewer than 32
    /// columns and 128 declared bytes — a clustered unique index doesn't
    /// stand in — and every refusal of the statement ends the batch.
    /// </summary>
    [TestMethod]
    [DataRow("create table t (id int primary key nonclustered, x xml); create primary xml index px on t(x)", 6332, "Table 't' needs to have a clustered primary key with less than 32 columns in it in order to create a primary XML index on it.")]
    [DataRow("create table t (id int, x xml); create primary xml index px on t(x)", 6332, "Table 't' needs to have a clustered primary key with less than 32 columns in it in order to create a primary XML index on it.")]
    [DataRow("create table t (id int not null, x xml); create unique clustered index cu on t(id); create primary xml index px on t(x)", 6332, "Table 't' needs to have a clustered primary key with less than 32 columns in it in order to create a primary XML index on it.")]
    [DataRow("create table t (id int not null, k int, x xml, constraint pk primary key nonclustered (id)); create clustered index c on t(k); create primary xml index px on t(x)", 6332, "Table 't' needs to have a clustered primary key with less than 32 columns in it in order to create a primary XML index on it.")]
    [DataRow("create table #t (id int primary key nonclustered, x xml); create primary xml index px on #t(x)", 6332, "Table '#t' needs to have a clustered primary key with less than 32 columns in it in order to create a primary XML index on it.")]
    [DataRow("create table t (a char(129) not null primary key, x xml); create primary xml index px on t(x)", 6336, "Maximum size of primary index of table 't' is 129 bytes. CREATE XML INDEX requires that such size should be limited to 128 bytes")]
    [DataRow("create table t (a nvarchar(65) not null primary key, x xml); create primary xml index px on t(x)", 6336, "Maximum size of primary index of table 't' is 130 bytes. CREATE XML INDEX requires that such size should be limited to 128 bytes")]
    [DataRow("create table t (id int primary key nonclustered, x xml); create primary xml index px on t(y)", 1911, "Column name 'y' does not exist in the target table, index or view.")]
    [DataRow("create table t (id int primary key nonclustered, x int); create primary xml index px on t(x)", 6330, "Column 'x' on table 't' is not of type XML, which is required to create an XML index on it.")]
    [DataRow("create table t (id int primary key, x xml); create primary xml index px on t(x); create primary xml index px2 on t(x)", 6331, "Primary XML Index 'px' already exists on column 'x' on table 't', and multiple Primary XML Indexes per column are not allowed.")]
    [DataRow("create table t (id int primary key nonclustered, x xml); create xml index sx on t(x) using xml index nope for path", 6333, "Could not find PRIMARY XML index named 'nope' on table 't'")]
    [DataRow("create table t (id int primary key, x xml); create primary xml index px on t(x); create xml index sx on t(x) using xml index px for path; create xml index sx2 on t(x) using xml index sx for path", 6333, "Could not find PRIMARY XML index named 'sx' on table 't'")]
    public void CreateXmlIndex_Refusals_EndTheBatch(string setup, int number, string message)
    {
        var sim = new Simulation();
        sim.AssertSqlError(setup + "; create table after_refusal (a int)", number, message);
        AreEqual(DBNull.Value, sim.ExecuteScalar("select object_id('after_refusal')"));
    }

    /// <summary>A primary XML index on a 31-column or 128-byte clustered key is taken, and a rolled-back one leaves no index.</summary>
    [TestMethod]
    public void CreatePrimaryXmlIndex_AtTheKeyLimits_AndRolledBack()
    {
        var sim = new Simulation();
        var columns = string.Join(", ", Enumerable.Range(1, 31).Select(i => $"a{i.ToInvariantString()} tinyint"));
        var key = string.Join(", ", Enumerable.Range(1, 31).Select(i => $"a{i.ToInvariantString()}"));
        _ = sim.ExecuteNonQuery($"""
            create table w (a char(128) not null primary key, x xml); create primary xml index px on w(x);
            create table k ({columns}, x xml, primary key ({key})); create primary xml index px on k(x);
            create table r (id int primary key, x xml);
            begin tran; create primary xml index px on r(x); rollback
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from sys.xml_indexes"));
        _ = sim.AssertSqlError("begin tran; create primary xml index px on r(x); create primary xml index px2 on r(x)", 6331);
        AreEqual(0, sim.ExecuteScalar("select @@trancount + (select count(*) from sys.xml_indexes where object_id = object_id('r'))"));
    }

    /// <summary>
    /// An XML index's <c>WITH</c> list: the options it takes reach the
    /// catalog, a name no index takes is the XML INDEX's own refusal, and an
    /// option the statement can't take is refused once the list has read.
    /// </summary>
    [TestMethod]
    [DataRow("create xml index sx on t (x) using xml index px for path with (bogus = 1)", "155:'bogus' is not a recognized XML INDEX option.|153:Invalid usage of the option bogus in the XML INDEX statement.")]
    [DataRow("create xml index sx on t (x) using xml index px for path with (bogus = on)", "155:'bogus' is not a recognized XML INDEX option.|155:'bogus' is not a recognized CREATE XML INDEX option.")]
    [DataRow("create xml index sx on t (x) using xml index px for path with (bogus = 'x')", "155:'bogus' is not a recognized XML INDEX option.|102:Incorrect syntax near 'x'.")]
    [DataRow("create xml index sx on t (x) using xml index px for path with (online = on, bogus = 1)", "155:'bogus' is not a recognized XML INDEX option.|153:Invalid usage of the option bogus in the XML INDEX statement.")]
    [DataRow("create xml index sx on t (x) using xml index px for path with (Online = on)", "153:Invalid usage of the option ONLINE in the CREATE XML INDEX statement.")]
    [DataRow("create primary xml index p2 on t (y) with (resumable = on)", "153:Invalid usage of the option RESUMABLE in the CREATE PRIMARY XML INDEX statement.")]
    [DataRow("create primary xml index p2 on t (y) with (max_duration = 1)", "153:Invalid usage of the option MAX_DURATION in the CREATE PRIMARY XML INDEX statement.")]
    [DataRow("create primary xml index p2 on t (y) with (optimize_for_sequential_key = on)", "153:Invalid usage of the option OPTIMIZE_FOR_SEQUENTIAL_KEY in the CREATE PRIMARY XML INDEX statement.")]
    [DataRow("create primary xml index p2 on t (y) with (Ignore_Dup_Key = on)", "153:Invalid usage of the option ignore_dup_key in the CREATE PRIMARY XML INDEX statement.")]
    [DataRow("create primary xml index p2 on t (y) with (Data_Compression = page)", "155:'data_compression' is not a recognized CREATE PRIMARY XML INDEX option.")]
    [DataRow("create primary xml index p2 on t (y) with (Bucket_Count = 8)", "155:'Bucket_Count' is not a recognized CREATE PRIMARY XML INDEX option.")]
    [DataRow("create primary xml index p2 on t (y) with (statistics_only = 1)", "102:Incorrect syntax near 'statistics_only'.|153:Invalid usage of the option statistics_only in the CREATE PRIMARY XML INDEX statement.")]
    [DataRow("create xml index sx on t (x) using xml index px for path with (statistics_only = 1)", "102:Incorrect syntax near 'statistics_only'.")]
    [DataRow("create primary xml index p2 on t (y) with (fillfactor = 0)", "129:Fillfactor 0 is not a valid percentage; fillfactor must be between 1 and 100.")]
    [DataRow("create primary xml index p2 on t (y) with (drop_existing = on)", "6333:Could not find PRIMARY XML index named 'p2' on table 't'")]
    [DataRow("create primary xml index p2 on t (y) with (pad_index = on (1))", "102:Incorrect syntax near '('.")]
    [DataRow("create primary xml index p2 on t (y) with (sort_in_tempdb = on (1))", "102:Incorrect syntax near '('.")]
    [DataRow("create primary xml index p2 on t (y) with (fillfactor = 50 percent)", "156:Incorrect syntax near the keyword 'percent'.")]
    [DataRow("create primary xml index p2 on t (y) with (fillfactor = 50 foo bar, pad_index = on)", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (maxdop = 2 foo)", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (max_duration = 5 minute)", "102:Incorrect syntax near 'minute'.")]
    [DataRow("create primary xml index p2 on t (y) with (max_duration = 5 minutes (1))", "102:Incorrect syntax near '('.")]
    [DataRow("create primary xml index p2 on t (y) with (compression_delay = 5 foo)", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (compression_delay = 5 minutes minutes)", "102:Incorrect syntax near 'minutes'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on minutes)", "102:Incorrect syntax near 'minutes'.")]
    [DataRow("create primary xml index p2 on t (y) with (ignore_dup_key = on foo bar)", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (bucket_count = 5 (1))", "102:Incorrect syntax near '('.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = page (1))", "102:Incorrect syntax near '('.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = foo on partitions (1))", "102:Incorrect syntax near 'foo'.|155:'data_compression' is not a recognized CREATE PRIMARY XML INDEX option.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = page on partitions ())", "102:Incorrect syntax near ')'.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = page on partitions (1 to))", "102:Incorrect syntax near ')'.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = page on partitions (1 2))", "102:Incorrect syntax near '2'.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = page on foo (1))", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = page on partitions (1) foo)", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = page on)", "102:Incorrect syntax near ')'.")]
    [DataRow("create primary xml index p2 on t (y) with (data_compression = page on partitions (1 to 2, 5))", "155:'data_compression' is not a recognized CREATE PRIMARY XML INDEX option.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = none)))", "155:'WAIT_AT_LOW_PRIORITY' is not a recognized CREATE PRIMARY XML INDEX option.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = none)), fillfactor = 50)", "155:'WAIT_AT_LOW_PRIORITY' is not a recognized CREATE PRIMARY XML INDEX option.")]
    [DataRow("create primary xml index p2 on t (y) with (online = off (wait_at_low_priority (max_duration = 1, abort_after_wait = BLOCKERS)))", "155:'WAIT_AT_LOW_PRIORITY' is not a recognized CREATE PRIMARY XML INDEX option.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = none)), data_compression = page on partitions (1 to 2))", "155:'WAIT_AT_LOW_PRIORITY' is not a recognized CREATE PRIMARY XML INDEX option.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = none)) foo)", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = none)) (x))", "102:Incorrect syntax near '('.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = none)), pad_index = on (1))", "102:Incorrect syntax near '('.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (foo (max_duration = 1, abort_after_wait = none)))", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (foo (a = 1, b = 2)))", "102:Incorrect syntax near 'a'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (foo))", "102:Incorrect syntax near ')'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (1))", "102:Incorrect syntax near '1'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on ())", "102:Incorrect syntax near ')'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority))", "102:Incorrect syntax near ')'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = off (wait_at_low_priority (max_duration = 1 minutes)))", "102:Incorrect syntax near ')'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (max_duration = 1 minutes))", "102:Incorrect syntax near '='.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1 minute, abort_after_wait = none)))", "102:Incorrect syntax near 'minute'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (abort_after_wait = none, max_duration = 1 minutes)))", "102:Incorrect syntax near 'abort_after_wait'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1 minutes abort_after_wait = none)))", "102:Incorrect syntax near 'abort_after_wait'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = -1, abort_after_wait = none)))", "102:Incorrect syntax near '-'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1, abort_after_wait = foo)))", "102:Incorrect syntax near 'foo'.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1, abort_after_wait = none, x = 1)))", "102:Incorrect syntax near ','.")]
    [DataRow("create primary xml index p2 on t (y) with (online = on (wait_at_low_priority (max_duration = 1, )))", "102:Incorrect syntax near ')'.")]
    [DataRow("create xml index sx on t (x) using xml index px for path with (online = on (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = none)))", "155:'WAIT_AT_LOW_PRIORITY' is not a recognized CREATE XML INDEX option.")]
    [DataRow("create xml index sx on t (x) using xml index px for path with (drop_existing = on)", "6333:Could not find XML index named 'sx' on table 't'")]
    public void XmlIndexOptions_Refusals(string create, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int not null primary key, x xml, y xml); create primary xml index px on t (x)");
        var error = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery(create));
        AreEqual(expected, string.Join("|", error.Errors.Cast<SimulatedError>().Select(e => $"{e.Number}:{e.Message}")));
    }

    [TestMethod]
    public void XmlIndexOptions_ReachTheCatalog_AndDropExistingRebuilds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (a int not null primary key, x xml);
            create primary xml index px on t (x) with (pad_index = on, fillfactor = 50, fillfactor = 60, online = off, compression_delay = 5 minutes);
            create xml index sx on t (x) using xml index px for path with (allow_row_locks = off, allow_page_locks = off, xml_compression = on);
            create xml index sy on t (x) using xml index px for value;
            """);
        AreEqual("px:60:1:1:1,sx:0:0:0:0,sy:0:0:1:1", sim.ExecuteScalar("select string_agg(concat(name, ':', fill_factor, ':', cast(is_padded as int), ':', cast(allow_row_locks as int), ':', cast(allow_page_locks as int)), ',') within group (order by index_id) from sys.xml_indexes"));
        _ = sim.ExecuteNonQuery("create xml index sx on t (x) using xml index px for property with (drop_existing = on, fillfactor = 70)");
        AreEqual("px:256000:60,sy:256002:0,sx:256003:70", sim.ExecuteScalar("select string_agg(concat(name, ':', index_id, ':', fill_factor), ',') within group (order by index_id) from sys.indexes where type = 3"));
        _ = sim.ExecuteNonQuery("create primary xml index px on t (x) with (drop_existing = on, fillfactor = 40)");
        AreEqual("px:256000:40", sim.ExecuteScalar("select string_agg(concat(name, ':', index_id, ':', fill_factor), ',') within group (order by index_id) from sys.indexes where type = 3"));
    }

    [TestMethod]
    public void CreateSecondaryXmlIndex_PathValueProperty_Stores()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int not null primary key, body xml)");
        _ = sim.ExecuteNonQuery("create primary xml index pxml_doc on dbo.doc(body)");
        _ = sim.ExecuteNonQuery("create xml index sxml_path on dbo.doc(body) using xml index pxml_doc for path");
        _ = sim.ExecuteNonQuery("create xml index sxml_value on dbo.doc(body) using xml index pxml_doc for value");
        _ = sim.ExecuteNonQuery("create xml index sxml_property on dbo.doc(body) using xml index pxml_doc for property");
        AreEqual(4, sim.ExecuteScalar("select count(*) from sys.xml_indexes"));
        AreEqual("PATH", sim.ExecuteScalar("select secondary_type_desc from sys.xml_indexes where name = 'sxml_path'"));
        AreEqual("VALUE", sim.ExecuteScalar("select secondary_type_desc from sys.xml_indexes where name = 'sxml_value'"));
        AreEqual("PROPERTY", sim.ExecuteScalar("select secondary_type_desc from sys.xml_indexes where name = 'sxml_property'"));
    }

    /// <summary>
    /// sys.xml_indexes carries the full 26-column shape DacFx's XML-index
    /// reverse-engineering query reads. Primary indexes report xml_index_type 0
    /// / 'PRIMARY_XML'; secondary indexes report 1 / 'SECONDARY_XML'. The shared
    /// index-admin tail mirrors the fresh-index modeled defaults (is_hypothetical
    /// false so DacFx's `is_hypothetical = 0` filter matches, allow_row_locks /
    /// allow_page_locks true, fill_factor 0, has_filter false, path_id 0).
    /// </summary>
    [TestMethod]
    public void SysXmlIndexes_WidenedColumns_PrimaryAndSecondary()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int not null primary key, body xml)");
        _ = sim.ExecuteNonQuery("create primary xml index pxml_doc on dbo.doc(body)");
        _ = sim.ExecuteNonQuery("create xml index sxml_value on dbo.doc(body) using xml index pxml_doc for value");

        AreEqual((byte)0, sim.ExecuteScalar("select xml_index_type from sys.xml_indexes where name = 'pxml_doc'"));
        AreEqual("PRIMARY_XML", sim.ExecuteScalar("select xml_index_type_description from sys.xml_indexes where name = 'pxml_doc'"));
        AreEqual((byte)1, sim.ExecuteScalar("select xml_index_type from sys.xml_indexes where name = 'sxml_value'"));
        AreEqual("SECONDARY_XML", sim.ExecuteScalar("select xml_index_type_description from sys.xml_indexes where name = 'sxml_value'"));

        // The whole appended column tail resolves in one projection with the
        // fresh-index default values (a missing column would fail Msg 207).
        AreEqual(2, sim.ExecuteScalar<int>("""
            select count(*) from sys.xml_indexes where is_hypothetical = 0
                and allow_row_locks = 1 and allow_page_locks = 1
                and fill_factor = 0 and is_padded = 0 and is_disabled = 0
                and is_unique = 0 and is_unique_constraint = 0 and ignore_dup_key = 0
                and is_ignored_in_optimization = 0 and has_filter = 0
                and filter_definition is null and data_space_id = 1
                and path_id is null and auto_created = 0
            """));
    }

    /// <summary>
    /// XML indexes take their <c>index_id</c> from real's dedicated 256000+
    /// range, sequenced per table in creation order: a table's first XML index
    /// is 256000, its second 256001, and the first on a second table is 256000
    /// again (all probe-confirmed against SQL Server 2025). Ordinary indexes
    /// keep their small ids.
    /// </summary>
    [TestMethod]
    public void XmlIndexIds_StartAt256000_PerTable()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table dbo.doc (id int not null primary key, body xml, note xml);
            create table dbo.other (id int not null primary key, body xml)
            """);
        _ = sim.ExecuteNonQuery("create primary xml index pxml_doc on dbo.doc(body)");
        _ = sim.ExecuteNonQuery("create xml index sxml_doc on dbo.doc(body) using xml index pxml_doc for path");
        _ = sim.ExecuteNonQuery("create primary xml index pxml_note on dbo.doc(note)");
        _ = sim.ExecuteNonQuery("create primary xml index pxml_other on dbo.other(body)");
        AreEqual(256000, sim.ExecuteScalar("select index_id from sys.xml_indexes where name = 'pxml_doc'"));
        AreEqual(256001, sim.ExecuteScalar("select index_id from sys.xml_indexes where name = 'sxml_doc'"));
        AreEqual(256002, sim.ExecuteScalar("select index_id from sys.xml_indexes where name = 'pxml_note'"));
        AreEqual(256000, sim.ExecuteScalar("select index_id from sys.xml_indexes where name = 'pxml_other'"));
        // The table's own PRIMARY KEY index keeps the small id range.
        AreEqual(1, sim.ExecuteScalar("select min(index_id) from sys.indexes where object_id = object_id('dbo.doc')"));
    }

    /// <summary>
    /// <c>sys.index_columns</c> keys the XML index's row on the same 256000+
    /// id, and the primary's internal node table is named after it
    /// (<c>xml_index_nodes_&lt;table object_id&gt;_&lt;index_id&gt;</c>,
    /// probe-confirmed).
    /// </summary>
    [TestMethod]
    public void XmlIndexId_ReachesIndexColumnsAndTheNodeTableName()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int not null primary key, body xml)");
        _ = sim.ExecuteNonQuery("create primary xml index pxml_doc on dbo.doc(body)");
        AreEqual(1, sim.ExecuteScalar(
            "select count(*) from sys.index_columns where object_id = object_id('dbo.doc') and index_id = 256000"));
        AreEqual(1, sim.ExecuteScalar("""
            select count(*) from sys.objects
            where type = 'IT' and name = 'xml_index_nodes_' + cast(object_id('dbo.doc') as varchar(20)) + '_256000'
            """));
    }

    [TestMethod]
    public void SecondaryXmlIndex_UsingId_LinksToPrimary()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int not null primary key, body xml)");
        _ = sim.ExecuteNonQuery("create primary xml index pxml_doc on dbo.doc(body)");
        _ = sim.ExecuteNonQuery("create xml index sxml_path on dbo.doc(body) using xml index pxml_doc for path");
        var primaryId = sim.ExecuteScalar("select index_id from sys.xml_indexes where name = 'pxml_doc'");
        var secondaryUsingId = sim.ExecuteScalar("select using_xml_index_id from sys.xml_indexes where name = 'sxml_path'");
        AreEqual(primaryId, secondaryUsingId);
    }

    /// <summary>
    /// Each primary XML index owns an internal node table (sys.objects type
    /// 'IT') whose object_id carries one sys.stats row per XML index (named per
    /// index); every XML index also gets a sys.index_columns row. DacFx's
    /// XML-index export INNER JOINs all three, so their absence orphans the
    /// index elements (client-side NRE).
    /// </summary>
    [TestMethod]
    public void XmlIndex_InternalNodeTable_And_Stats_And_IndexColumns_Surface()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int not null primary key, body xml)");
        _ = sim.ExecuteNonQuery("create primary xml index pxml_doc on dbo.doc(body)");
        _ = sim.ExecuteNonQuery("create xml index sxml_path on dbo.doc(body) using xml index pxml_doc for path");

        // One INTERNAL_TABLE per primary, parented to the base table, ms-shipped.
        AreEqual(1, sim.ExecuteScalar("""
            select count(*) from sys.objects
            where type = 'IT' and type_desc = 'INTERNAL_TABLE'
              and parent_object_id = object_id('dbo.doc') and is_ms_shipped = 1
            """));
        // One stats row per XML index on the node table, named per index.
        AreEqual(2, sim.ExecuteScalar("""
            select count(*) from sys.stats s
            join sys.objects o on s.object_id = o.object_id
            where o.type = 'IT' and o.parent_object_id = object_id('dbo.doc')
              and s.name in ('pxml_doc', 'sxml_path')
            """));
        // One index_columns row per XML index, on the base table's object_id,
        // targeting the xml column (column_id 2), key_ordinal 0.
        AreEqual(2, sim.ExecuteScalar("""
            select count(*) from sys.index_columns ic
            join sys.xml_indexes xi on ic.object_id = xi.object_id and ic.index_id = xi.index_id
            where ic.object_id = object_id('dbo.doc') and ic.column_id = 2 and ic.key_ordinal = 0
            """));
    }

    [TestMethod]
    public void CreateXmlIndex_DuplicateName_Raises1913()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int not null primary key, body xml)");
        _ = sim.ExecuteNonQuery("create primary xml index pxml on dbo.doc(body)");
        AreEqual(201, sim.AssertSqlError("create primary xml index pxml on dbo.doc(body)", 1913).State);
    }

    [TestMethod]
    public void XmlValue_Method_ExtractsScalar()
        => AreEqual("hi", new Simulation().ExecuteScalar("""
            create table dbo.doc (id int, body xml);
            insert into dbo.doc values (1, N'<r><c>hi</c></r>');
            select body.value('(/r/c)[1]', 'nvarchar(50)') from dbo.doc
            """));

    [TestMethod]
    public void XmlQuery_Method_SerializesMatchedNodes()
        => AreEqual("<c>a</c><c>b</c>", new Simulation().ExecuteScalar("""
            create table dbo.doc (id int, body xml);
            insert into dbo.doc values (1, N'<r><c>a</c><c>b</c></r>');
            select cast(body.query('/r/c') as nvarchar(max)) from dbo.doc
            """));

    /// <summary>
    /// <c>//</c> expands to <c>descendant-or-self::node()</c>, which puts a node
    /// and its own descendants in the same context, so the step after it runs
    /// once per level. The union is still one document-ordered, duplicate-free
    /// sequence — the step-evaluation order that falls out instead would report
    /// the root's own <c>b</c> ahead of the ones nested under an earlier
    /// sibling. Every expected value here matches SQL Server 2025 (2026-08-02).
    /// </summary>
    [TestMethod]
    public void DescendantStep_SerializesInDocumentOrder()
        => AreEqual("<b>a1</b><b>c1</b><b>r1</b><b>a2</b>", new Simulation().ExecuteScalar("""
            select cast(cast(N'<r><a><b>a1</b><c><b>c1</b></c></a><b>r1</b><a><b>a2</b></a></r>' as xml)
                .query('//b') as nvarchar(max))
            """));

    [TestMethod]
    public void DescendantStep_UnderExplicitRoot_SerializesInDocumentOrder()
        => AreEqual("<b>a1</b><b>c1</b><b>r1</b><b>a2</b>", new Simulation().ExecuteScalar("""
            select cast(cast(N'<r><a><b>a1</b><c><b>c1</b></c></a><b>r1</b><a><b>a2</b></a></r>' as xml)
                .query('/r//b') as nvarchar(max))
            """));

    /// <summary>
    /// The ordering is load-bearing rather than cosmetic: a positional predicate
    /// over the descendant sequence picks the document-first node, so getting the
    /// order wrong returns the wrong value, not merely a reordered one.
    /// </summary>
    [TestMethod]
    public void DescendantStep_PositionalPredicate_TakesDocumentFirst()
        => AreEqual("a1", new Simulation().ExecuteScalar("""
            select cast(N'<r><a><b>a1</b><c><b>c1</b></c></a><b>r1</b><a><b>a2</b></a></r>' as xml)
                .value('(//b)[1]', 'nvarchar(10)')
            """));

    [TestMethod]
    public void DescendantStep_Nodes_ShredsInDocumentOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (body xml)");
        _ = sim.ExecuteNonQuery("insert dbo.doc values (N'<r><a><b>a1</b><c><b>c1</b></c></a><b>r1</b><a><b>a2</b></a></r>')");
        using var reader = sim.ExecuteReader("select n.value('.', 'nvarchar(10)') from dbo.doc cross apply body.nodes('//b') t(n)");
        var shredded = new List<string>();
        while (reader.Read())
            shredded.Add(reader.GetString(0));
        AreEqual("a1,c1,r1,a2", string.Join(",", shredded));
    }

    /// <summary>A descendant of a match is itself a match, and appears after it.</summary>
    [TestMethod]
    public void DescendantStep_NestedMatches_KeepsOuterThenInner()
        => AreEqual("""<b p="o"><b p="i">x</b></b><b p="i">x</b><b p="q"/>""", new Simulation().ExecuteScalar("""
            select cast(cast(N'<r><b p="o"><b p="i">x</b></b><q><b p="q"/></q></r>' as xml)
                .query('//b') as nvarchar(max))
            """));

    [TestMethod]
    public void DescendantStep_Attributes_CountedAndOrderedOnce()
    {
        var sim = new Simulation();
        AreEqual(3, sim.ExecuteScalar("""
            select cast(N'<r><b p="o"><b p="i">x</b></b><q><b p="q"/></q></r>' as xml).value('count(//@p)', 'int')
            """));
        AreEqual("o", sim.ExecuteScalar("""
            select cast(N'<r><b p="o"><b p="i">x</b></b><q><b p="q"/></q></r>' as xml).value('(//@p)[1]', 'nvarchar(10)')
            """));
    }

    /// <summary>
    /// <c>..</c> reaches the same parent once per child, and the step's output
    /// still holds it once.
    /// </summary>
    [TestMethod]
    public void ParentStep_SharedParent_ReportedOnce()
    {
        var sim = new Simulation();
        AreEqual(1, sim.ExecuteScalar("""
            select cast(N'<r><a id="1"/><a id="2"/></r>' as xml).value('count(/r/a/..)', 'int')
            """));
        AreEqual("""<r><a id="1"/><a id="2"/></r>""", sim.ExecuteScalar("""
            select cast(cast(N'<r><a id="1"/><a id="2"/></r>' as xml).query('/r/a/..') as nvarchar(max))
            """));
    }

    [TestMethod]
    public void XmlExist_Method_ReturnsBit()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, N'<r><c>x</c></r>')");
        IsTrue((bool)sim.ExecuteScalar("select body.exist('/r/c') from dbo.doc")!);
        IsFalse((bool)sim.ExecuteScalar("select body.exist('/r/missing') from dbo.doc")!);
    }

    [TestMethod]
    public void XmlExist_NullInstance_ReturnsNull()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, NULL)");
        AreEqual(DBNull.Value, sim.ExecuteScalar("select body.exist('/r') from dbo.doc"));
    }

    /// <summary>
    /// SQL Server's <c>xml</c> is CONTENT-typed, so an instance may hold several
    /// top-level elements and top-level text. A fragment's context item is its
    /// root node — real's document node — so <c>/a</c> reaches a top-level
    /// element and <c>/</c> serializes the whole content. Probed against SQL
    /// Server 2025.
    /// </summary>
    [TestMethod]
    [DataRow("<a/><b/>", "/*", "<a/><b/>")]
    [DataRow("<a/><b/>", "/", "<a/><b/>")]
    [DataRow("<a/><b/>", "/a", "<a/>")]
    [DataRow("<a/><b/>", "/a/..", "<a/><b/>")]
    [DataRow("<a>1</a><a>2</a>", "/a[2]", "<a>2</a>")]
    [DataRow("<a>1</a>tail", "/text()", "tail")]
    [DataRow("<r><a>1</a></r>", "/", "<r><a>1</a></r>")]
    public void XmlQuery_OverAFragment(string instance, string xquery, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar(
            $"declare @x xml = '{instance}'; select cast(@x.query('{xquery}') as nvarchar(max))"));

    /// <summary>
    /// The numeric aggregate functions over a written sequence, which is the
    /// shape that reaches the library's own sequence-numbering step. Values
    /// probed against SQL Server 2025.
    /// </summary>
    [TestMethod]
    [DataRow("sum((1,2,3))", "6")]
    [DataRow("max((1,5,3))", "5")]
    [DataRow("min((4,2,9))", "2")]
    [DataRow("avg((2,4,6))", "4")]
    [DataRow("count((1,2,3))", "3")]
    public void XmlQuery_NumericSequenceFunctions(string xquery, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar(
            $"declare @x xml = '<r/>'; select cast(@x.query('{xquery}') as nvarchar(max))"));

    [TestMethod]
    [DataRow("<a>1</a><a>2</a>", "(/a)[2]", "2")]
    [DataRow("<a>1</a>tail", "(/text())[1]", "tail")]
    public void XmlValue_OverAFragment(string instance, string xquery, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar(
            $"declare @x xml = '{instance}'; select @x.value('{xquery}', 'nvarchar(20)')"));

    [TestMethod]
    public void XmlExist_OverAFragment()
    {
        var sim = new Simulation();
        IsTrue((bool)sim.ExecuteScalar("declare @x xml = '<a/><b/>'; select @x.exist('/b')")!);
        IsFalse((bool)sim.ExecuteScalar("declare @x xml = '<a/><b/>'; select @x.exist('/c')")!);
    }

    [TestMethod]
    public void XmlNodes_OverAFragment_ShredsEachTopLevelElement()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (body xml)");
        _ = sim.ExecuteNonQuery("insert dbo.doc values (N'<a>1</a><b>2</b>')");
        using var reader = sim.ExecuteReader("select cast(n.query('.') as nvarchar(max)) from dbo.doc cross apply body.nodes('/*') t(n)");
        var shredded = new List<string>();
        while (reader.Read())
            shredded.Add(reader.GetString(0));
        AreEqual("<a>1</a>,<b>2</b>", string.Join(",", shredded));
    }

    /// <summary>An empty instance answers rather than failing to parse.</summary>
    [TestMethod]
    public void XmlQuery_OverAnEmptyInstance_SelectsNothing()
    {
        var sim = new Simulation();
        AreEqual(string.Empty, sim.ExecuteScalar("declare @x xml = ''; select cast(@x.query('/a') as nvarchar(max))"));
        IsFalse((bool)sim.ExecuteScalar("declare @x xml = ''; select @x.exist('/a')")!);
    }

    [TestMethod]
    public void XmlModify_InSelectList_Raises8137()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, N'<r/>')");
        sim.AssertSqlError(
            "select body.modify('insert <c/> into (/r)[1]') from dbo.doc",
            8137,
            "Incorrect use of the XML data type method 'modify'. A non-mutator method is expected in this context.");
    }

    [TestMethod]
    public void CreateViewWithXmlValue_ProjectsExtractedScalar()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, N'<r><c>hi</c></r>')");
        _ = sim.ExecuteNonQuery("create view dbo.v_doc as select body.value('(/r/c)[1]', 'nvarchar(50)') as v from dbo.doc");
        AreEqual("hi", sim.ExecuteScalar("select v from dbo.v_doc"));
    }

    [TestMethod]
    public void XmlNodes_CrossApply_ShredsRows()
    {
        // .nodes() as a CROSS APPLY rowset source, with relative .value()
        // against each shredded node — the AdventureWorks vJobCandidate* shape.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, N'<r><c>a</c><c>b</c><c>c</c></r>')");
        AreEqual(3, sim.ExecuteScalar("""
            select count(*) from dbo.doc
            cross apply body.nodes('/r/c') as n(ref)
            """));
        AreEqual("a|b|c", sim.ExecuteScalar("""
            select string_agg(n.ref.value('(.)[1]', 'nvarchar(10)'), '|') from dbo.doc
            cross apply body.nodes('/r/c') as n(ref)
            """));
    }

    /// <summary>A variable or parameter shreds through .nodes() as a FROM source or an APPLY's right side.</summary>
    [TestMethod]
    [DataRow("declare @x xml = '<r><a i=\"1\"/><a i=\"2\"/></r>'; select string_agg(t.c.value('@i', 'varchar(5)'), ',') from @x.nodes('/r/a') t(c)", "1,2")]
    [DataRow("declare @x xml = '<r><a i=\"1\"/></r>'; select string_agg(concat(v.n, ':', t.c.value('@i', 'int')), ',') from (values (1), (2)) v(n) cross apply @x.nodes('/r/a') as t(c)", "1:1,2:1")]
    [DataRow("declare @x xml = '<r/>'; select count(*) from (values (1)) v(n) outer apply @x.nodes('/r/zz') t(c)", "1")]
    public void XmlNodes_OverAVariable_ShredsRows(string sql, string expected)
        => AreEqual(expected, Convert.ToString(new Simulation().ExecuteScalar(sql), System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>
    /// A .nodes() column is readable only by the xml methods and IS [NOT] NULL
    /// (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select t.c", 493, "The column 'c' that was returned from the nodes() method cannot be used directly. It can only be used with one of the four XML data type methods, exist(), nodes(), query(), and value(), or in IS NULL and IS NOT NULL checks.")]
    [DataRow("select *", 493, null)]
    [DataRow("select t.c + 1", 493, null)]
    [DataRow("select cast(t.c as nvarchar(max))", 525, "The column that was returned from the nodes() method cannot be converted to the data type nvarchar(max). It can only be used with one of the four XML data type methods, exist(), nodes(), query(), and value(), or in IS NULL and IS NOT NULL checks.")]
    [DataRow("select convert(decimal(5, 2), t.c)", 525, "The column that was returned from the nodes() method cannot be converted to the data type decimal. It can only be used with one of the four XML data type methods, exist(), nodes(), query(), and value(), or in IS NULL and IS NOT NULL checks.")]
    public void XmlNodes_ColumnReadDirectly_IsRefused(string select, int number, string? message)
    {
        var ex = new Simulation().AssertSqlError($"declare @x xml = '<r><a/></r>'; {select} from @x.nodes('/r/a') t(c)", number);
        if (message is not null)
            AreEqual(message, ex.Errors[0].Message);
    }

    [TestMethod]
    public void XmlNodes_ColumnInAnIsNullTest_IsAccepted()
        => AreEqual(1, new Simulation().ExecuteScalar("declare @x xml = '<r><a/></r>'; select case when t.c is null then 0 else 1 end from @x.nodes('/r/a') t(c)"));

    [TestMethod]
    public void XmlNodes_OuterApply_NullXmlYieldsNoRows()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, NULL)");
        // OUTER APPLY null-fills the right side when the lateral plan is empty,
        // so the single left row survives with a NULL shredded value.
        AreEqual(1, sim.ExecuteScalar("""
            select count(*) from dbo.doc
            outer apply body.nodes('/r/c') as n(ref)
            """));
    }

    [TestMethod]
    public void XmlSchemaCollections_StartsAt65536()
    {
        // Probe-confirmed: SQL Server's first user xml_collection_id is 65536.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=''http://www.w3.org/2001/XMLSchema''/>'");
        AreEqual(65536, sim.ExecuteScalar("select xml_collection_id from sys.xml_schema_collections where name = 'xsc1'"));
    }

    [TestMethod]
    public void CastXmlToNvarchar_Succeeds()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.doc (id int, body xml)");
        _ = sim.ExecuteNonQuery("insert into dbo.doc values (1, N'<r/>')");
        AreEqual("<r/>", sim.ExecuteScalar("select cast(body as nvarchar(max)) from dbo.doc"));
    }

    [TestMethod]
    public void XmlSchemaNamespace_ReturnsCollectionXsdAsXml()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(@"create xml schema collection xsc1 as N'<xsd:schema xmlns:xsd=""http://www.w3.org/2001/XMLSchema""/>'");
        AreEqual(
            @"<xsd:schema xmlns:xsd=""http://www.w3.org/2001/XMLSchema""/>",
            sim.ExecuteScalar("select cast(XML_SCHEMA_NAMESPACE(N'dbo', N'xsc1') as nvarchar(max))"));
    }

    [TestMethod]
    public void XmlSchemaNamespace_DacFxCollectionScriptingQuery_Runs()
    {
        // The DacFx bacpac-export query shape over sys.xml_schema_collections;
        // with no user collections the function must still parse and type.
        var sim = new Simulation();
        AreEqual(DBNull.Value, sim.ExecuteScalar(
            "SELECT * FROM (SELECT XML_SCHEMA_NAMESPACE(SCHEMA_NAME([xsc].[schema_id]), [xsc].[name]) AS [Document] " +
            "FROM [sys].[xml_schema_collections] [xsc] WITH (NOLOCK) WHERE xsc.name <> N'sys') AS [_results]") ?? DBNull.Value);
    }

    [TestMethod]
    public void XmlSchemaNamespace_UnknownCollection_Raises6314()
    {
        // Probe-confirmed: real raises 6314 even for the built-in sys collection.
        var sim = new Simulation();
        _ = sim.AssertSqlError("select XML_SCHEMA_NAMESPACE(N'dbo', N'nope')", 6314);
        _ = sim.AssertSqlError("select XML_SCHEMA_NAMESPACE(N'sys', N'sys')", 6314);
    }

    [TestMethod]
    public void XmlSchemaNamespace_NullArgument_Raises8116()
    {
        var sim = new Simulation();
        _ = sim.AssertSqlError("select XML_SCHEMA_NAMESPACE(NULL, N'x')", 8116);
    }

    /// <summary>
    /// A leading byte-order mark is dropped whenever a string becomes
    /// <c>xml</c> — probe-confirmed against SQL Server 2025 (2026-07-30) for a
    /// literal INSERT, a parameter, an explicit CAST and <c>SqlBulkCopy</c>
    /// alike. An <c>nvarchar</c> column keeps the mark, so the rule belongs to
    /// the type conversion rather than to the input path.
    /// </summary>
    [TestMethod]
    public void LeadingBom_IsStrippedByXmlConversion()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int, x xml, nv nvarchar(max))");
        _ = sim.ExecuteNonQuery("insert t values (1, N'\uFEFF<a/>', N'\uFEFF<a/>')");
        _ = sim.ExecuteNonQuery("insert t values (2, cast(N'\uFEFF<a/>' as xml), N'-')");
        AreEqual("<a/>", sim.ExecuteScalar("select cast(x as nvarchar(max)) from t where id = 1"));
        AreEqual("<a/>", sim.ExecuteScalar("select cast(x as nvarchar(max)) from t where id = 2"));
        AreEqual("\uFEFF<a/>", sim.ExecuteScalar("select nv from t where id = 1"));
    }

    /// <inheritdoc cref="LeadingBom_IsStrippedByXmlConversion"/>
    [TestMethod]
    public void LeadingBom_IsStrippedFromAParameter()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (x xml)");
        using var connection = sim.CreateOpenConnection();
        using (var insert = connection.CreateCommand("insert t values (@x)"))
        {
            var parameter = insert.CreateParameter();
            parameter.ParameterName = "@x";
            parameter.Value = "\uFEFF<a/>";
            _ = insert.Parameters.Add(parameter);
            _ = insert.ExecuteNonQuery();
        }
        AreEqual("<a/>", connection.CreateCommand("select cast(x as nvarchar(max)) from t").ExecuteScalar());
    }

    /// <summary>A mark that isn't leading is content, not an encoding marker, and survives.</summary>
    [TestMethod]
    public void NonLeadingBom_Survives()
        => AreEqual("<a>x\uFEFFy</a>", new Simulation().ExecuteScalar(
            "create table t (x xml); insert t values (N'<a>x\uFEFFy</a>'); select cast(x as nvarchar(max)) from t"));

    /// <summary>
    /// A simulation holding the shapes the receiver-naming tests read through:
    /// two tables in different schemas, a view, and a synonym.
    /// </summary>
    private static Simulation ReceiverNamed()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create schema sx");
        _ = sim.ExecuteNonQuery("create table dbo.xr (id int, d xml)");
        _ = sim.ExecuteNonQuery("create table sx.xr2 (id int, d xml)");
        _ = sim.ExecuteNonQuery("create view dbo.vx as select id, d from dbo.xr");
        _ = sim.ExecuteNonQuery("create synonym dbo.syn for dbo.xr");
        return sim;
    }

    /// <summary>
    /// Asserts that <paramref name="sql"/> reports its XQuery syntax error
    /// under <paramref name="bracket"/> — the receiver name real prefixes the
    /// method with. Every expectation below was probed against SQL Server 2025
    /// on 2026-08-08.
    /// </summary>
    private static void AssertBracket(Simulation sim, string sql, string bracket) =>
        sim.AssertSqlError(sql, 2209, $"XQuery [{bracket}]: Syntax error near '<eof>'");

    /// <summary>
    /// A column receiver names the object the FROM clause wrote — qualifier
    /// included when it was written, and never the alias.
    /// </summary>
    [TestMethod]
    public void ReceiverName_NamesTheObjectAsWritten()
    {
        var sim = ReceiverNamed();
        AssertBracket(sim, "select d.value('(', 'int') from xr", "xr.d.value()");
        AssertBracket(sim, "select d.value('(', 'int') from dbo.xr", "dbo.xr.d.value()");
        AssertBracket(sim, "select d.value('(', 'int') from [dbo].[xr]", "dbo.xr.d.value()");
        AssertBracket(sim, "select d.value('(', 'int') from sx.xr2", "sx.xr2.d.value()");
        AssertBracket(sim, "select a.d.value('(', 'int') from dbo.xr as a", "dbo.xr.d.value()");
        AssertBracket(sim, "select d.value('(', 'int') from dbo.xr as a", "dbo.xr.d.value()");
    }

    /// <summary>
    /// A view is named by the view and a synonym by the synonym — the
    /// reference as written, not the object behind it.
    /// </summary>
    [TestMethod]
    public void ReceiverName_NamesTheReferenceNotItsBase()
    {
        var sim = ReceiverNamed();
        AssertBracket(sim, "select d.value('(', 'int') from dbo.vx", "dbo.vx.d.value()");
        AssertBracket(sim, "select d.value('(', 'int') from dbo.syn", "dbo.syn.d.value()");
        AssertBracket(sim, "select s.d.value('(', 'int') from dbo.syn as s", "dbo.syn.d.value()");
    }

    /// <summary>
    /// A source with no object name of its own is named by its alias — except
    /// a CTE, which is an object and reports its own name however the
    /// reference aliased it.
    /// </summary>
    [TestMethod]
    public void ReceiverName_FallsBackToTheAliasWithoutAnObjectName()
    {
        var sim = ReceiverNamed();
        AssertBracket(sim, "select dt.d.value('(', 'int') from (select d from dbo.xr) as dt", "dt.d.value()");
        AssertBracket(sim, "select dt.z.value('(', 'int') from (select d as z from dbo.xr) as dt", "dt.z.value()");
        AssertBracket(sim, "with c as (select d from dbo.xr) select d.value('(', 'int') from c", "c.d.value()");
        AssertBracket(sim, "with c as (select d from dbo.xr) select q.d.value('(', 'int') from c as q", "c.d.value()");
        AssertBracket(sim, "declare @t table (d xml); select d.value('(', 'int') from @t", "@t.d.value()");
        AssertBracket(sim, "create table #tt (d xml); select d.value('(', 'int') from #tt", "#tt.d.value()");
    }

    /// <summary>
    /// A <c>.nodes()</c> row column reports the receiver its rows came from,
    /// so a chain of them keeps naming the originating column — and one whose
    /// origin was a variable carries no prefix at all, like the variable.
    /// </summary>
    [TestMethod]
    public void ReceiverName_IsInheritedThroughNodes()
    {
        var sim = ReceiverNamed();
        AssertBracket(
            sim,
            "select n.c.value('(', 'int') from dbo.xr cross apply d.nodes('/r') as n(c)",
            "dbo.xr.d.value()");
        AssertBracket(
            sim,
            "select n2.c2.value('(', 'int') from dbo.xr cross apply d.nodes('/r') n(c) cross apply n.c.nodes('/a') n2(c2)",
            "dbo.xr.d.value()");
        AssertBracket(
            sim,
            "declare @x xml = '<r><a/></r>'; select n.c.value('(', 'int') from @x.nodes('/r') n(c)",
            "value()");
        AssertBracket(
            sim,
            "declare @x xml = '<r><a/></r>'; select n.c.value('(', 'int') from (values(@x)) v(z) cross apply v.z.nodes('/r') n(c)",
            "v.z.value()");
    }

    /// <summary>
    /// Every method carries its own name in the bracket, and a variable
    /// receiver contributes no prefix to any of them.
    /// </summary>
    [TestMethod]
    public void ReceiverName_CoversEveryMethodAndSkipsAVariable()
    {
        var sim = ReceiverNamed();
        AssertBracket(sim, "select d.query('(') from dbo.xr", "dbo.xr.d.query()");
        AssertBracket(sim, "select d.exist('(') from dbo.xr", "dbo.xr.d.exist()");
        AssertBracket(sim, "select id from dbo.xr where d.exist('(') = 1", "dbo.xr.d.exist()");
        AssertBracket(sim, "declare @x xml = '<r/>'; select @x.value('(', 'int')", "value()");
        AssertBracket(sim, "declare @x xml = '<r/>'; set @x.modify('(')", "modify()");
    }

    /// <summary>
    /// An UPDATE's mutator names its write target as the statement wrote it —
    /// the table-name form directly, and the alias form through the FROM
    /// clause the alias resolved against.
    /// </summary>
    [TestMethod]
    public void ReceiverName_OnAnUpdateMutatorNamesTheWriteTarget()
    {
        var sim = ReceiverNamed();
        AssertBracket(sim, "update dbo.xr set d.modify('(')", "dbo.xr.d.modify()");
        AssertBracket(sim, "update a set d.modify('(') from dbo.xr as a", "dbo.xr.d.modify()");
        AssertBracket(
            sim,
            "update a set d.modify('(') from dbo.xr as a join dbo.xr as b on a.id = b.id",
            "dbo.xr.d.modify()");
    }

    /// <summary>
    /// The bracket a subquery's receiver names is resolved in the subquery's
    /// own scope, not the enclosing statement's.
    /// </summary>
    [TestMethod]
    public void ReceiverName_ResolvesInTheEnclosingQuerysOwnScope()
    {
        var sim = ReceiverNamed();
        AssertBracket(
            sim,
            "select (select d.value('(', 'int') from dbo.xr) from dbo.xr as o",
            "dbo.xr.d.value()");
        AssertBracket(
            sim,
            "select b.d.value('(', 'int') from dbo.xr as a join sx.xr2 as b on a.id = b.id",
            "sx.xr2.d.value()");
    }

    // ---- method binding (probed 2026-10-02 against SQL Server 2025) ----

    [TestMethod]
    [DataRow("xml")]
    [DataRow("text")]
    [DataRow("ntext")]
    [DataRow("image")]
    [DataRow("sql_variant")]
    [DataRow("hierarchyid")]
    [DataRow("geometry")]
    [DataRow("nosuchtype")]
    [DataRow("int, 1")]
    public void Value_TargetTypeItCantProduce_IsMsg9500(string type)
        => new Simulation().AssertSqlError($"declare @x xml = '<a>1</a>'; select @x.value('(/a)[1]', '{type}')", 9500, $"The data type '{type}' used in the VALUE method is invalid.");

    [TestMethod]
    public void Value_CharacterTypeWithoutLength_IsOneCharacter()
        => AreEqual("h", ExecuteScalar("declare @x xml = '<a>hello</a>'; select @x.value('(/a)[1]', 'nvarchar')"));

    [TestMethod]
    public void Value_BinaryTarget_ReadsBase64()
    {
        var sim = new Simulation();
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, (byte[])sim.ExecuteScalar("declare @x xml = '<a>AQID</a>'; select @x.value('(/a)[1]', 'varbinary(10)')")!);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 0, 0, 0, 0, 0 }, (byte[])sim.ExecuteScalar("declare @x xml = '<a>AQID</a>'; select @x.value('(/a)[1]', 'timestamp')")!);
        _ = IsInstanceOfType<DBNull>(sim.ExecuteScalar("declare @x xml = '<a>Widget</a>'; select @x.value('(/a)[1]', 'varbinary(10)')"));
    }

    [TestMethod]
    [DataRow("select x.value('(/a)[1]') from t", "The value function requires 2 argument(s).")]
    [DataRow("select x.query('/a', 1) from t", "The query function requires 1 argument(s).")]
    [DataRow("select x.exist() from t", "The exist function requires 1 argument(s).")]
    public void Method_WrongArgumentCount_IsMsg174(string sql, string message)
        => new Simulation().AssertSqlError("create table t (x xml); " + sql, 174, message);

    [TestMethod]
    [DataRow("declare @x xml = '<a/>'; select @x.Query('/a')", "Query")]
    [DataRow("declare @x xml = '<a/>'; select @x.foo('/a')", "foo")]
    [DataRow("create table t (x xml); select x.Value('(/a)[1]', 'int') from t", "Value")]
    [DataRow("declare @x xml = '<a/>'; select @x.nodes('/a')", "nodes")]
    public void Method_XmlHasNoSuchScalarMethod_IsMsg227(string sql, string name)
        => new Simulation().AssertSqlError(sql, 227, $"\"{name}\" is not a valid function, property, or field.");

    [TestMethod]
    public void Method_OnAThreePartReceiver_IsMsg344()
        => new Simulation().AssertSqlError("create table t (x xml); select dbo.t.x.value('count(/a)', 'int') from dbo.t", 344, "Remote function reference 'dbo.t.x.value' is not allowed, and the column name 'dbo' could not be found or is ambiguous.");

    [TestMethod]
    public void Nodes_WithoutColumnAlias_IsMsg318_AndWithTwoMsg8159()
    {
        var sim = new Simulation();
        var error = sim.AssertSqlError("declare @x xml = '<a/>'; select 1 from @x.nodes('/a') t", 318);
        AreEqual((byte)15, error.Errors[0].Class);
        sim.AssertSqlError("declare @x xml = '<a/>'; select 1 from @x.nodes('/a') t(c, d)", 8159, "'t' has fewer columns than were specified in the column list.");
    }

    [TestMethod]
    public void Nodes_OfAColumn_TakesABareColumnList_NamingTheTableEmpty()
    {
        var sim = new Simulation();
        AreEqual("1,2", sim.ExecuteScalar("""
            select string_agg(c.value('.', 'int'), ',') from (select cast('<r><i>1</i><i>2</i></r>' as xml) x) d cross apply x.nodes('/r/i') (c)
            """));
        sim.AssertSqlError("select 1 from (select cast('<r/>' as xml) x) d cross apply x.nodes('/r') (c) cross apply c.nodes('.') (e)", 1011,
            "The correlation name '' is specified multiple times in a FROM clause.");
        sim.AssertSqlError("select 1 from (select cast('<r/>' as xml) x) d cross apply x.nodes('/r') (c, e)", 8159,
            "'' has fewer columns than were specified in the column list.");
        sim.AssertSqlError("select 1 from (select cast('<r/>' as xml) x) d cross apply x.nodes('/r') as (c)", 102, "Incorrect syntax near '('.");
        _ = sim.AssertSqlError("declare @x xml = '<a/>'; select 1 from @x.nodes('/a') (c)", 318);
    }

    [TestMethod]
    public void Nodes_OfAColumnWithoutAColumnList_ReadsAsAMissingObject()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "select 'a'; select 1 from (select cast('<r/>' as xml) x) d cross apply d.x.nodes('/r') t";
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("a", reader.GetString(0));
        AreEqual("Invalid object name 'd.x.nodes'.", ThrowsExactly<SimulatedSqlException>(() => reader.NextResult()).Message);
    }

    [TestMethod]
    [DataRow("select 1 from (select cast('<r/>' as xml) x) d cross apply x.nodes('/r') t c)", "c")]
    [DataRow("select 1 from (select cast('<r/>' as xml) x) d cross apply x.nodes('/r') zzz t (c)", "t")]
    [DataRow("declare @x xml = '<r/>'; select 1 from @x.nodes('/r') t t (c)", "t")]
    public void Nodes_ANameAfterTheAlias_IsTheSyntaxErrorAtIt(string statement, string near)
        => new Simulation().AssertSqlError(statement, 102, $"Incorrect syntax near '{near}'.");

    [TestMethod]
    [DataRow("1")]
    [DataRow("(1, 2)")]
    [DataRow("data(/a)")]
    public void Nodes_OverAtomicValues_IsMsg2374(string xquery)
        => new Simulation().AssertSqlError($"declare @x xml = '<a/>'; select c.query('.') from @x.nodes('{xquery}') t(c)", 2374, "XQuery [nodes()]: A node or set of nodes is required for 'nodes()'");

    [TestMethod]
    public void Nodes_InAPlainFromOfASubquery_ShredsTheOuterColumn()
        => AreEqual("<row id=\"1\"><item v=\"1\"/><item v=\"2\"/></row>", new Simulation().ExecuteScalar("""
            create table t (id int, x xml); insert t values (1, '<r><i v="1"/><i v="2"/></r>');
            select (select id as [@id], (select i.c.value('@v', 'int') as [@v] from t.x.nodes('/r/i') i(c) for xml path('item'), type) from t for xml path('row'))
            """));

    [TestMethod]
    public void WithXmlNamespaces_BindsTheStatementsXmlMethods()
    {
        var sim = new Simulation();
        AreEqual(1, sim.ExecuteScalar("declare @x xml = '<r xmlns=\"urn:a\"><v>1</v></r>'; with xmlnamespaces ('urn:a' as p) select @x.value('(/p:r/p:v)[1]', 'int')"));
        AreEqual(1, sim.ExecuteScalar("declare @x xml = '<r xmlns=\"urn:a\"><v>1</v></r>'; with xmlnamespaces (default 'urn:a') select @x.value('(/r/v)[1]', 'int')"));
    }

    [TestMethod]
    public void NameTest_AnyNamespaceAndAnyLocalName()
    {
        var sim = new Simulation();
        AreEqual(1, sim.ExecuteScalar("declare @x xml = '<r xmlns=\"urn:a\"><v>1</v></r>'; select @x.value('(/*:r/*:v)[1]', 'int')"));
        AreEqual(2, sim.ExecuteScalar("declare @x xml = '<r xmlns:p=\"urn:p\"><p:a/><p:b/><c/></r>'; select @x.value('declare namespace q=\"urn:p\"; count(/r/q:*)', 'int')"));
    }

    [TestMethod]
    [DataRow("xs:double(\"1e400\")", "1e400")]
    [DataRow("xs:double(\"NaN\")", "NaN")]
    [DataRow("xs:float(\"1e40\")", "1e40")]
    public void ApproximateConstructor_OutOfRangeOrNaN_IsMsg9319(string expression, string value)
        => new Simulation().AssertSqlError($"declare @x xml = '<a/>'; select @x.value('{expression}', 'nvarchar(30)')", 9319, $"XQuery [value()]: Static simple type validation: Invalid simple type value '{value}'.");

    [TestMethod]
    public void ApproximateConstructor_Infinity_IsAccepted()
        => AreEqual("-INF", ExecuteScalar("declare @x xml = '<a/>'; select @x.value('xs:double(\"-INF\")', 'nvarchar(30)')"));

    [TestMethod]
    [DataRow("concat(\"a\", 1)", "xs:integer", "xs:string")]
    [DataRow("concat(\"a\", true())", "xs:boolean", "xs:string")]
    [DataRow("upper-case(1)", "xs:integer", "xs:string")]
    [DataRow("contains(\"1\", 1)", "xs:integer", "xs:string")]
    [DataRow("string-length(12)", "xs:integer", "xs:string")]
    [DataRow("substring(\"123\", \"1\")", "xs:string", "xs:decimal")]
    public void StringFunction_TypedArgumentOfTheWrongKind_IsMsg2364(string expression, string source, string target)
        => new Simulation().AssertSqlError($"declare @x xml = '<a/>'; select @x.value('{expression}', 'nvarchar(20)')", 2364, $"XQuery [value()]: Cannot implicitly convert from '{source}' to '{target}'");

    [TestMethod]
    public void StringFunction_UntypedArgument_Converts()
        => AreEqual("a1", ExecuteScalar("declare @x xml = '<a x=\"1\"/>'; select @x.value('concat(\"a\", (/a/@x)[1])', 'nvarchar(20)')"));

    [TestMethod]
    [DataRow("a&b<", 2283, "XQuery [query()]: The character '<' may not be part of an entity reference")]
    [DataRow("a&b c", 2283, "XQuery [query()]: The character ' ' may not be part of an entity reference")]
    [DataRow("a&b;", 2282, "XQuery [query()]: Invalid entity reference")]
    [DataRow("a&1;", 2282, "XQuery [query()]: Invalid entity reference")]
    [DataRow("a&#zz;", 2285, "XQuery [query()]: Invalid numeric entity reference")]
    public void StringLiteral_MalformedEntityReference(string literal, int number, string message)
        => new Simulation().AssertSqlError($"declare @x xml = '<a/>'; select @x.query('\"{literal}\"')", number, message);

    [TestMethod]
    public void Modify_OnNull_EndsTheBatchAndRollsBack()
    {
        var sim = new Simulation();
        using var connection = sim.CreateOpenConnection();
        var error = Throws<SimulatedSqlException>(() => connection.CreateCommand("begin tran; declare @y xml; set @y.modify('delete /a'); select 1").ExecuteScalar());
        AreEqual(5302, error.Number);
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
        AreEqual((short)-1, connection.CreateCommand("declare @y xml; begin tran; begin try set @y.modify('delete /a'); end try begin catch select xact_state() end catch; rollback").ExecuteScalar());
    }

    [TestMethod]
    public void IsNullOverXml_IsNullable()
        => IsTrue(new Simulation().ColumnNullability("declare @x xml; select isnull(@x, '<b/>')")[0]);

    /// <summary>
    /// A primary XML index's node table lists its columns — the primary key
    /// copied as pk1, pk2 — its clustered index under the primary's name, keyed
    /// on the key columns then the node id, and a nonclustered one per
    /// secondary, numbered within the node table (probed 2026-10-20 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void PrimaryXmlIndex_NodeTableCatalog()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (a varchar(20) not null, b datetime2(3) not null, x xml, constraint pk primary key (b, a));
            create primary xml index xp on t (x);
            create xml index xv on t (x) using xml index xp for value;
            create xml index xr on t (x) using xml index xp for property;
            create xml index xh on t (x) using xml index xp for path;
            drop index xr on t;
            """);
        AreEqual("id:varbinary:900,nid:int:4,tagname:nvarchar:8000,taguri:nvarchar:8000,tid:int:4,value:sql_variant:8016,lvalue:nvarchar:-1,lvaluebin:varbinary:-1,hid:varchar:900,xsinil:bit:1,xsitype:bit:1,pk1:datetime2:7,pk2:varchar:20",
            simulation.ExecuteScalar("""
                select string_agg(concat_ws(':', c.name collate database_default, type_name(c.user_type_id), c.max_length), ',') within group (order by c.column_id)
                from sys.columns c join sys.internal_tables it on it.object_id = c.object_id where it.parent_id = object_id('t')
                """));
        AreEqual("xp:1:1:1/3,12/1,13/2;xv:2:0:6/1,9/2;xh:4:0:9/1,6/2", simulation.ExecuteScalar("""
            select string_agg(concat(x.name, ':', x.index_id, ':', x.u, ':', x.keys), ';') within group (order by x.index_id)
            from (
                select i.name collate database_default name, i.index_id, cast(i.is_unique as int) u,
                    (select string_agg(concat(ic.column_id, '/', ic.key_ordinal), ',') within group (order by ic.index_column_id) from sys.index_columns ic where ic.object_id = i.object_id and ic.index_id = i.index_id) keys
                from sys.indexes i join sys.internal_tables it on it.object_id = i.object_id where it.parent_id = object_id('t')) x
            """));
        AreEqual("1:41878:20:943:14,2:9857:8:2648:14,4:9857:8:2648:14", simulation.ExecuteScalar("""
            select string_agg(concat_ws(':', p.index_id, p.max_leaf_length, p.min_leaf_length, p.max_internal_length, p.min_internal_length), ',') within group (order by p.index_id)
            from sys.system_internals_partitions p join sys.internal_tables it on it.object_id = p.object_id where it.parent_id = object_id('t')
            """));
        AreEqual("xp:1,xv:2,xh:4", simulation.ExecuteScalar("""
            select string_agg(concat(s.name collate database_default, ':', s.stats_id), ',') within group (order by s.stats_id)
            from sys.stats s join sys.internal_tables it on it.object_id = s.object_id where it.parent_id = object_id('t')
            """));
    }

    /// <summary>
    /// A value that won't convert to a number is the empty sequence to
    /// XQuery's arithmetic and numeric functions, number() included, and an
    /// aggregate passes over it (probed 2026-10-20 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("(/r/i)[2] + 1", null)]
    [DataRow("(/r/i)[3] + 1", null)]
    [DataRow("-(/r/i)[2]", null)]
    [DataRow("(/r/i)[1] div (/r/i)[3]", null)]
    [DataRow("floor((/r/i)[2])", null)]
    [DataRow("number((/r/i)[2])", null)]
    [DataRow("sum(/r/i)", 15d)]
    [DataRow("avg(/r/i)", 7.5)]
    [DataRow("min(/r/i)", 5d)]
    [DataRow("sum(/r/i[2])", 0d)]
    [DataRow("avg(/r/i[2])", null)]
    [DataRow("count((/r/i)[2] + 1)", 0d)]
    public void UnconvertibleNumbers_AreTheEmptySequence(string expression, double? expected)
    {
        var value = new Simulation().ExecuteScalar($"declare @x xml = N'<r><i>10</i><i>20boldtail</i><i/><i>5</i></r>'; select @x.value('{expression}', 'float')");
        AreEqual(expected, value is DBNull ? null : (double?)value);
    }

    /// <summary>
    /// A direct constructor the text ends inside an element of, or whose end
    /// tag names another element, is Msg 2267 naming the innermost element
    /// left open; one the text ends inside the start tag of, Msg 2222 (probed
    /// 2026-10-20 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("<a>text", 2267, "Expected end tag 'a'")]
    [DataRow("<a><b></b>", 2267, "Expected end tag 'a'")]
    [DataRow("<a><b></a>", 2267, "Expected end tag 'b'")]
    [DataRow("<a></b>", 2267, "Expected end tag 'a'")]
    [DataRow("<a", 2222, "Invalid source character 0x1a found in an identifier near '<none>'.")]
    [DataRow("<a b=\"1\"", 2222, "Invalid source character 0x1a found in an identifier near '='.")]
    public void UnterminatedConstructor_RefusesAsReal(string constructor, int number, string message) =>
        new Simulation().AssertSqlError($"declare @x xml = N'<r/>'; select @x.query('{constructor}')", number, $"XQuery [query()]: {message}");
    [TestMethod]
    [DataRow("<!DOCTYPE a [<!ENTITY e \"v\">]><a>&e;</a>", 2, "<a>v</a>")]
    [DataRow("<!DOCTYPE a [<!ATTLIST a k CDATA \"d\">]><a/>", 2, "<a k=\"d\"/>")]
    [DataRow("<!DOCTYPE a [<!ENTITY e \"x&f;y\"><!ENTITY f \"F\">]><a t=\"&e;\">&e;</a>", 2, "<a t=\"xFy\">xFy</a>")]
    [DataRow("<!DOCTYPE a [<!ENTITY e \"<b>in</b>\">]><a>&e;</a>", 2, "<a><b>in</b></a>")]
    [DataRow("<!DOCTYPE a SYSTEM \"x.dtd\"><a/>", 2, "<a/>")]
    [DataRow("<!DOCTYPE a [<!ENTITY e SYSTEM \"x.txt\">]><a>&e;</a>", 2, "<a/>")]
    [DataRow("<!DOCTYPE a [<!ATTLIST a k CDATA #FIXED \"f\">]><a k=\"g\"/>", 2, "<a k=\"g\"/>")]
    [DataRow("<!DOCTYPE a [<!ATTLIST a k NMTOKENS #IMPLIED>]><a k=\"  x   y \"/>", 2, "<a k=\"x y\"/>")]
    [DataRow("<!DOCTYPE a [<!ENTITY e \"v\">]><a>  &e;  <b/> </a>", 3, "<a>  v  <b/>&#x20;</a>")]
    public void ConvertStyle2_ProcessesTheInternalSubset(string text, int style, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select convert(nvarchar(max), convert(xml, '{text}', {style}))"));

    [TestMethod]
    public void ConvertStyle2_ParseError_IsFollowedByTheStrippedNote()
    {
        var ex = new Simulation().AssertSqlError("select convert(xml, '<!DOCTYPE a [<!ENTITY e \"v\">]><a>&undefined;</a>', 2)", 9448);
        AreEqual("XML parsing: line 1, character 44, well formed check: undeclared entity", ex.Errors[0].Message);
        AreEqual(6338, ex.Errors[^1].Number);
        AreEqual(9448, new Simulation().ExecuteScalar("declare @n int; begin try declare @x xml = convert(xml, '<!DOCTYPE a [<!ENTITY e \"v\">]><a>&undefined;</a>', 2) end try begin catch set @n = error_number() end catch; select @n"));
    }

    [TestMethod]
    [DataRow("cast('<!DOCTYPE r [<!ENTITY e \"v&#233;\">]><r a=\"&e;\">&e;</r>' as varbinary(max))", "<r a=\"vé\">vé</r>")]
    [DataRow("0xFFFE + cast(N'<!DOCTYPE r [<!ENTITY e \"x\">]><r>&e;</r>' as varbinary(max))", "<r>x</r>")]
    [DataRow("cast('<?xml version=\"1.0\" encoding=\"windows-1252\"?><!DOCTYPE r [<!ENTITY e \"' + char(233) + '\">]><r>&e;</r>' as varbinary(max))", "<r>é</r>")]
    public void ConvertStyle2_ReadsABinaryValuesInternalSubset(string source, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"select convert(nvarchar(max), convert(xml, {source}, 2))"));

    [TestMethod]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"x\">]>' + char(10) + '<r>&e;</q>", 9436, "XML parsing: line 2, character 10, end tag does not match start tag")]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"<b>\">]><r>&e;</r>", 9447, "XML parsing: line 1, character 3, entity content not well formed")]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"</r>\">]><r>&e;</r>", 9447, "XML parsing: line 1, character 4, entity content not well formed")]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"abc\">]><r a=\"&e;\" a=\"1\"/>", 9437, "XML parsing: line 1, character 50, duplicate attribute")]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"&e;\">]><r>&e;</r>", 9446, "XML parsing: line 1, character 0, well formed check: no recursion")]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"a<b\">]><r a=\"&e;\"/>", 9415, "XML parsing: line 1, character 42, well formed check: no '<' in attribute value")]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"x\"]><r>&e;</r>", 9412, "XML parsing: line 1, character 28, '>' expected")]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"x\" >' + char(10) + '<!ENTITY f \"y&#1;\">]><r>&f;</r>", 9420, "XML parsing: line 2, character 17, illegal xml character")]
    public void ConvertStyle2_ParseError_ReadsTheSubsetsEntities(string text, int number, string message)
    {
        var ex = new Simulation().AssertSqlError($"select convert(xml, '{text}', 2)", number);
        AreEqual(message, ex.Errors[0].Message);
        AreEqual(6338, ex.Errors[^1].Number);
    }

    /// <summary>What random XML method calls found wrong (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("declare @x xml = '<a id=\"1\"><b>t</b></a>'; select @x.value('(/a/./b/.)[1]', 'varchar(9)')", "t")]
    [DataRow("declare @x xml = '<a id=\"1\"><b>t</b></a>'; select @x.value('(a//./@id)[1]', 'varchar(9)')", "1")]
    [DataRow("declare @x xml = '<a id=\"1\"><b>t</b></a>'; select cast(@x.query('/.') as nvarchar(max))", "<a id=\"1\"><b>t</b></a>")]
    [DataRow("declare @x xml = '<a>&lt;q&gt;</a>'; select cast(@x.query('string(/a[1])') as nvarchar(max))", "&lt;q&gt;")]
    [DataRow("select cast((select '' b, 1 c for xml path('r'), type) as nvarchar(max))", "<r><b/><c>1</c></r>")]
    [DataRow("select cast((select '' [@a], '' [b/c], 'x' d for xml path('r'), type) as nvarchar(max))", "<r a=\"\"><b><c/></b><d>x</d></r>")]
    [DataRow("select char(9) [data()] for xml path('')", "&#x09;")]
    [DataRow("select '  ' x for xml path('')", "<x> &#x20;</x>")]
    [DataRow("select char(9) + 'a' x for xml path('')", "<x>\ta</x>")]
    public void Call_Answers(string batch, string expected) => Assert.AreEqual(expected, new Simulation().ExecuteScalar(batch));

    /// <summary>A date or time read out of XML is the text's UTC instant (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("2024-01-02T00:30:05+01:00", "datetime", "2024-01-01 23:30:05.000")]
    [DataRow("2024-01-02T00:30:05+01:00", "datetime2(0)", "2024-01-01 23:30:05")]
    [DataRow("2024-01-02T00:30:05+01:00", "date", "2024-01-01")]
    [DataRow("2024-01-02T00:30:05+01:00", "smalldatetime", "2024-01-01 23:30:00.000")]
    [DataRow("2024-01-02T00:30:05+01:00", "datetimeoffset(0)", "2024-01-02 00:30:05 +01:00")]
    [DataRow("2024-01-02T00:30:05", "datetime", "2024-01-02 00:30:05.000")]
    [DataRow("23:30:00+01:00", "time(0)", "22:30:00")]
    public void DateOutOfXml_IsTheUtcInstant(string text, string type, string expected)
    {
        var simulation = new Simulation();
        Assert.AreEqual(expected, simulation.ExecuteScalar($"declare @x xml = '<a>{text}</a>'; select convert(varchar(50), @x.value('(/a)[1]', '{type}'), 121)"));
        Assert.AreEqual(expected, simulation.ExecuteScalar($"declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>{text}</a></r>'; select convert(varchar(50), v, 121) from openxml(@h, '/r/a') with (v {type} '.')"));
        _ = simulation.AssertSqlError("declare @x xml = '<a>2.5-3</a>'; select @x.value('(/a)[1]', 'datetime')", 241);
    }

    /// <summary>White space an instance kept as a reference survives its methods, and FOR XML's TYPE leaves markup inside a comment alone (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select cast(cast(N'<r>&#xD;</r>' as xml).query('/r') as nvarchar(max))", "<r>&#x0D;</r>")]
    [DataRow("select cast(cast(N'<r>&#x20;<a/>&#x9;</r>' as xml).query('.') as nvarchar(max))", "<r>&#x20;<a/>&#x09;</r>")]
    [DataRow("select '[' + cast(N'<r>&#x20;&#x20;</r>' as xml).value('(/r)[1]', 'varchar(9)') + ']'", "[  ]")]
    [DataRow("declare @x xml = N'<r>&#x20;<a/></r>'; set @x.modify('insert <b/> after (/r/a)[1]'); select cast(@x as nvarchar(max))", "<r>&#x20;<a/><b/></r>")]
    [DataRow("select cast((select cast(N'<r><!-- <b></b> --><?p <b></b> ?></r>' as xml) v, '' e for xml path(''), type) as nvarchar(max))", "<v><r><!-- <b></b> --><?p <b></b> ?></r></v><e/>")]
    public void Whitespace_AndMarkupInComments_AreKept(string batch, string expected) => Assert.AreEqual(expected, new Simulation().ExecuteScalar(batch));
}
