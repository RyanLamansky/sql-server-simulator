using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for <c>OPENXML</c> and the
/// <c>sp_xml_preparedocument</c> / <c>sp_xml_removedocument</c> pair that
/// stocks the session's document store. Every expectation is probe-confirmed
/// against SQL Server 2025; the deep-dive is in <c>docs/xml.md</c>.
/// </summary>
[TestClass]
public sealed class OpenXmlTests
{
    /// <summary>A two-element document reused by the mapping tests.</summary>
    private const string PrepareTwoRows = """
        declare @h int;
        exec sp_xml_preparedocument @h output,
            '<root p="P"><a id="1" nm="x"><b>bb</b></a><a id="2" nm="y"><b>cc</b></a></root>';
        """;

    private static List<string?[]> ReadRows(DbDataReader reader)
    {
        var rows = new List<string?[]>();
        while (reader.Read())
        {
            var row = new string?[reader.FieldCount];
            for (var i = 0; i < row.Length; i++)
                row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i).ToString();
            rows.Add(row);
        }
        return rows;
    }

    private static List<string?[]> Query(Simulation simulation, string commandText)
    {
        using var reader = simulation.ExecuteReader(commandText);
        return ReadRows(reader);
    }

    private static void AssertRows(List<string?[]> actual, params string?[][] expected)
    {
        HasCount(expected.Length, actual, "row count");
        for (var i = 0; i < expected.Length; i++)
            CollectionAssert.AreEqual(expected[i], actual[i], $"row {i}");
    }

    // ---- handle lifecycle ----

    [TestMethod]
    public void Prepare_FirstHandleIsOne_AndReturnCodeIsZero()
        => AssertRows(Query(new Simulation(), """
            declare @h int, @rc int;
            exec @rc = sp_xml_preparedocument @h output, '<r/>';
            select @h, @rc
            """), ["1", "0"]);

    /// <summary>
    /// Real hands out odd handles two apart and never recycles a released one
    /// (probe-confirmed: removing handle 3 still leaves the next allocation at
    /// 7).
    /// </summary>
    [TestMethod]
    public void Prepare_HandlesAdvanceByTwo_AndAreNeverReused()
        => AssertRows(Query(new Simulation(), """
            declare @h1 int, @h2 int, @h3 int, @h4 int;
            exec sp_xml_preparedocument @h1 output, '<r/>';
            exec sp_xml_preparedocument @h2 output, '<r/>';
            exec sp_xml_preparedocument @h3 output, '<r/>';
            exec sp_xml_removedocument @h2;
            exec sp_xml_preparedocument @h4 output, '<r/>';
            select @h1, @h2, @h3, @h4
            """), ["1", "3", "5", "7"]);

    [TestMethod]
    public void PrepareSelectRemove_RoundTrips()
        => AreEqual(2, new Simulation().ExecuteScalar($"""
            {PrepareTwoRows}
            select count(*) from openxml(@h, '/root/a') with (id int)
            """));

    /// <summary>A handle outlives the batch that made it, on the same session.</summary>
    [TestMethod]
    public void Handle_SurvivesBatchBoundary()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("declare @h int; exec sp_xml_preparedocument @h output, '<r><a id=\"7\"/></r>'").ExecuteNonQuery();
        using var reader = connection.CreateCommand("declare @h int = 1; select id from openxml(@h, '/r/a') with (id int)").ExecuteReader();
        AssertRows(ReadRows(reader), ["7"]);
    }

    /// <summary>A rollback doesn't release a prepared document — the store isn't transactional.</summary>
    [TestMethod]
    public void Handle_SurvivesRollback()
        => AreEqual(7, new Simulation().ExecuteScalar("""
            declare @h int;
            begin tran;
            exec sp_xml_preparedocument @h output, '<r><a id="7"/></r>';
            rollback;
            select id from openxml(@h, '/r/a') with (id int)
            """));

    /// <summary>Another session's handle is invisible, exactly as its <c>#temp</c> tables are.</summary>
    [TestMethod]
    public void Handle_IsInvisibleToAnotherSession()
    {
        var simulation = new Simulation();
        using var owner = simulation.CreateOpenConnection();
        _ = owner.CreateCommand("declare @h int; exec sp_xml_preparedocument @h output, '<r><a id=\"7\"/></r>'").ExecuteNonQuery();

        using var other = simulation.CreateOpenConnection();
        using var command = other.CreateCommand("declare @h int = 1; select id from openxml(@h, '/r/a') with (id int)");
        var exception = Throws<SimulatedSqlException>(command.ExecuteScalar);
        AreEqual(8179, exception.Number);
        AreEqual("Could not find prepared statement with handle 1.", exception.Message);
    }

    [TestMethod]
    public void UnknownHandle_RaisesMsg8179()
    {
        var exception = new Simulation().AssertSqlError(
            "declare @h int = 99; select * from openxml(@h, '/r/a') with (id int)", 8179);
        AreEqual("Could not find prepared statement with handle 99.", exception.Message);
        AreEqual(5, exception.State);
    }

    /// <summary>A NULL handle reports handle <c>0</c> — real coerces before the lookup.</summary>
    [TestMethod]
    public void NullHandle_ReportsHandleZero()
        => new Simulation().AssertSqlError(
            "declare @h int; select * from openxml(@h, '/r/a') with (id int)", 8179,
            "Could not find prepared statement with handle 0.");

    [TestMethod]
    public void RemoveTwice_RaisesMsg8179()
    {
        var exception = new Simulation().AssertSqlError("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<r/>';
            exec sp_xml_removedocument @h;
            exec sp_xml_removedocument @h;
            select 1
            """, 8179);
        AreEqual("Could not find prepared statement with handle 1.", exception.Message);
    }

    /// <summary>A removed handle is gone from <c>OPENXML</c>'s view too.</summary>
    [TestMethod]
    public void RemovedHandle_NoLongerReadable()
        => new Simulation().AssertSqlError("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<r><a id="1"/></r>';
            exec sp_xml_removedocument @h;
            select * from openxml(@h, '/r/a') with (id int)
            """, 8179);

    /// <summary>
    /// A document that won't parse is Msg 6602 state 2, attributed to the
    /// procedure, quoting MSXML's description of the failure.
    /// </summary>
    [TestMethod]
    public void MalformedDocument_RaisesMsg6602()
    {
        var exception = new Simulation().AssertSqlError(
            "declare @h int; exec sp_xml_preparedocument @h output, '<r><a></r>'; select 1", 6602);
        AreEqual(2, exception.State);
        AreEqual("sp_xml_preparedocument", exception.Procedure);
        AreEqual("The error description is 'End tag 'r' does not match the start tag 'a'.'.", exception.Errors.Single(static error => error.Number == 6602).Message);
    }

    /// <summary>
    /// Msg 6601 accompanies Msg 6602, ahead of it on the wire, naming MSXML's
    /// error code, the line the parser stopped on and that line's text — line
    /// 0 and no text for a failure found at the end of the document (probed
    /// 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("<a>\n<b>\n</c></a>", "0xc00ce56d occurred on line number 3, near the XML text \"</c></a>\"", "End tag 'c' does not match the start tag 'b'.")]
    [DataRow("<a><b>", "0xc00ce553 occurred on line number 0, near the XML text \"\"", "The following tags were not closed: a, b.")]
    [DataRow("<?xml version='1.0'?><a>", "0xc00ce553 occurred on line number 0, near the XML text \"\"", "The following tags were not closed: a.")]
    [DataRow("<a", "0xc00ce55e occurred on line number 1, near the XML text \"<a\"", "Element was not closed.")]
    [DataRow("junk", "0xc00ce556 occurred on line number 1, near the XML text \"junk\"", "Invalid at the top level of the document.")]
    [DataRow(" ", "0xc00ce558 occurred on line number 0, near the XML text \"\"", "XML document must have a top level element.")]
    [DataRow("<a x=1/>", "0xc00ce502 occurred on line number 1, near the XML text \"<a x=1/>\"", "A string literal was expected, but no opening quote character was found.")]
    [DataRow("<a\n b='1'\n c='1'\n b='2'/>", "0xc00ce554 occurred on line number 4, near the XML text \" b='2'/>\"", "Duplicate attribute.")]
    [DataRow("<p:a/>", "0xc00ce01d occurred on line number 1, near the XML text \"<p:a/>\"", "Reference to undeclared namespace prefix: 'p'.")]
    [DataRow("<a>&foo;</a>", "0xc00ce002 occurred on line number 1, near the XML text \"<a>&foo;</a>\"", "Reference to undefined entity 'foo'.")]
    public void MalformedDocument_SendsMsg6601AheadOfMsg6602(string document, string notice, string description)
    {
        using var connection = (SimulatedDbConnection)new Simulation().CreateOpenConnection();
        var messages = new List<SimulatedError>();
        connection.InfoMessage += (_, e) => messages.AddRange(e.Errors);
        var sql = $"declare @h int; exec sp_xml_preparedocument @h output, N'{document.Replace("'", "''", StringComparison.Ordinal)}'";
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(sql).ExecuteNonQuery());
        var all = messages.Concat(ex.Errors).ToList();
        var info = all.Single(static e => e.Number == 6601);
        AreEqual($"The XML parse error {notice}.", info.Message);
        AreEqual((byte)0, info.Class);
        AreEqual("sp_xml_preparedocument", info.Procedure);
        AreEqual($"The error description is '{description}'.", all.Single(static e => e.Number == 6602).Message);
    }

    /// <summary>
    /// Where no reader raises Msg 6601 as an info message on its own, it
    /// rides the exception after Msg 6602, as SqlClient lists them over the
    /// wire (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void MalformedDocument_ExecuteNonQuery_ListsTheNoticeAfterTheError()
    {
        var ex = Throws<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery("declare @h int; exec sp_xml_preparedocument @h output, N'<a><b></a>'"));
        CollectionAssert.AreEqual(new[] { 6602, 6601 }, ex.Errors.Select(static error => error.Number).ToArray());
    }

    /// <summary>An empty document, like a NULL one, allocates a handle.</summary>
    [TestMethod]
    public void EmptyDocument_StillAllocatesHandle()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            declare @h int, @rc int;
            exec @rc = sp_xml_preparedocument @h output, N'';
            select @rc
            """));

    /// <summary>
    /// An uncaught Msg 6602 or Msg 8179 returns 1 (probed 2026-10-17 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec @rc = sp_xml_preparedocument @h output, '<r>'")]
    [DataRow("exec @rc = sp_xml_removedocument 77")]
    public void FailedCall_Uncaught_ReturnsOne(string call)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table rc (v int)").ExecuteNonQuery();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand($"declare @h int, @rc int; {call}; insert rc values (@rc)").ExecuteNonQuery());
        AreEqual(1, connection.CreateCommand("select v from rc").ExecuteScalar());
    }

    /// <summary>
    /// A caught Msg 6602 leaves both the handle and the return code unwritten
    /// — probe-confirmed.
    /// </summary>
    [TestMethod]
    public void MalformedDocument_LeavesHandleAndReturnCodeUnwritten()
        => AssertRows(Query(new Simulation(), """
            declare @h int, @rc int;
            begin try exec @rc = sp_xml_preparedocument @h output, '<r><a></r>'; end try begin catch end catch;
            select @rc, @h
            """), new string?[] { null, null });

    /// <summary>
    /// An omitted or NULL document still allocates a handle (probe-confirmed rc
    /// 0) over a document with no nodes, so every rowpattern answers zero rows.
    /// </summary>
    [TestMethod]
    public void NullDocument_StillAllocatesHandle()
    {
        var simulation = new Simulation();
        AssertRows(Query(simulation, """
            declare @h int, @rc int;
            exec @rc = sp_xml_preparedocument @h output, null;
            select @h, @rc
            """), ["1", "0"]);
        AreEqual(0, simulation.ExecuteScalar("""
            declare @h int;
            exec sp_xml_preparedocument @h output, null;
            select count(*) from openxml(@h, '//*') with (id int)
            """));
        AreEqual(0, simulation.ExecuteScalar("""
            declare @h int;
            exec sp_xml_preparedocument @h output, null;
            select count(*) from openxml(@h, '/')
            """));
    }

    // ---- flags ----

    private const string FlagsDocument = """
        declare @h int;
        exec sp_xml_preparedocument @h output,
            '<root><a id="1" nm="x"><b>bb</b><nm>elemnm</nm></a></root>';
        """;

    /// <summary>
    /// The default flags (0) and flags 1 are both attribute-centric, 2 is
    /// element-centric, and 3 reads an attribute first and falls back to a
    /// child element. Bit 8 changes none of the mapping.
    /// </summary>
    [TestMethod]
    public void Flags_DriveTheDefaultColumnMapping()
    {
        var simulation = new Simulation();
        string?[] Map(string flags) => Query(simulation, $"""
            {FlagsDocument}
            select * from openxml(@h, '/root/a'{flags}) with (id int, nm varchar(20), b varchar(20))
            """)[0];

        CollectionAssert.AreEqual(new[] { "1", "x", null }, Map(string.Empty));
        CollectionAssert.AreEqual(new[] { "1", "x", null }, Map(", 1"));
        CollectionAssert.AreEqual(new[] { null, "elemnm", "bb" }, Map(", 2"));
        CollectionAssert.AreEqual(new[] { "1", "x", "bb" }, Map(", 3"));
        CollectionAssert.AreEqual(new[] { "1", "x", null }, Map(", 8"));
        CollectionAssert.AreEqual(new[] { "1", "x", null }, Map(", 9"));
        CollectionAssert.AreEqual(new[] { null, "elemnm", "bb" }, Map(", 10"));
        CollectionAssert.AreEqual(new[] { "1", "x", "bb" }, Map(", 11"));
    }

    [TestMethod]
    public void Flags_MayComeFromAVariable()
        => AreEqual("bb", new Simulation().ExecuteScalar($"""
            {FlagsDocument}
            declare @f int = 2;
            select b from openxml(@h, '/root/a', @f) with (id int, b varchar(20))
            """));

    private const string OverflowDocument = """
        declare @h int;
        exec sp_xml_preparedocument @h output,
            '<r><a id="1" nm="x" o="o"><b>bb</b><c>cc</c></a></r>';
        """;

    /// <summary>
    /// Without bit 8, <c>@mp:xmltext</c> is the row node's whole outer XML;
    /// with it, every node another column consumed is subtracted.
    /// </summary>
    [TestMethod]
    public void MetaProperty_XmlText_HonoursTheNotConsumedFlag()
    {
        var simulation = new Simulation();
        AreEqual("""<a id="1" nm="x" o="o"><b>bb</b><c>cc</c></a>""", simulation.ExecuteScalar($"""
            {OverflowDocument}
            select xt from openxml(@h, '/r/a', 1) with (id int, xt ntext '@mp:xmltext')
            """));
        AreEqual("""<a nm="x" o="o"><c>cc</c></a>""", simulation.ExecuteScalar($"""
            {OverflowDocument}
            select xt from openxml(@h, '/r/a', 11) with (id int, b varchar(9), xt ntext '@mp:xmltext')
            """));
    }

    // ---- colpatterns ----

    /// <summary>
    /// A colpattern is XPath 1.0 relative to the row node: an attribute step, a
    /// child path, <c>text()</c>, a parent step, a descendant step, and the
    /// context node itself (whose value is the concatenated descendant text).
    /// A pattern that matches nothing is NULL, not an error.
    /// </summary>
    [TestMethod]
    public void ColPatterns_SelectRelativeToTheRowNode()
        => AssertRows(Query(new Simulation(), """
            declare @h int;
            exec sp_xml_preparedocument @h output,
                '<root p="P"><a id="1"><b>bb</b><c><d>dd</d></c>txtA</a></root>';
            select * from openxml(@h, '/root/a') with (
                attr int '@id',
                child varchar(20) 'b',
                grand varchar(20) 'c/d',
                own varchar(20) 'text()',
                up varchar(20) '../@p',
                gone varchar(20) 'nosuch',
                deep varchar(20) './/d',
                self varchar(30) '.')
            """), ["1", "bb", "dd", "txtA", "P", null, "dd", "bbddtxtA"]);

    /// <summary>A colpattern matching several nodes takes the first.</summary>
    [TestMethod]
    public void ColPattern_MultipleMatches_TakesTheFirst()
        => AreEqual("b1", new Simulation().ExecuteScalar("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root><a><b>b1</b><b>b2</b></a></root>';
            select v from openxml(@h, '/root/a') with (v varchar(20) 'b')
            """));

    /// <summary>The selected text routes through the ordinary string-to-type coercion.</summary>
    [TestMethod]
    public void ColumnType_CoercionFailure_RaisesMsg245()
        => new Simulation().AssertSqlError("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root><a id="zz"/></root>';
            select id from openxml(@h, '/root/a') with (id int '@id')
            """, 245);

    [TestMethod]
    public void MetaProperties_ProjectNodeIdentity()
        => AssertRows(Query(new Simulation(), """
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root><a id="1"/><a id="2"/></root>';
            select * from openxml(@h, '/root/a') with (
                mid int '@mp:id',
                loc varchar(20) '@mp:localname',
                par int '@mp:parentid',
                pl varchar(20) '@mp:parentlocalname',
                pfx varchar(20) '@mp:prefix',
                prv int '@mp:prev')
            """),
            ["2", "a", "0", "root", null, null],
            ["4", "a", "0", "root", null, "2"]);

    // ---- WITH table ----

    [TestMethod]
    public void WithTable_TakesTheTablesColumnShape()
        => AssertRows(Query(new Simulation(), """
            create table oxm_t (id int, nm varchar(20), extra date null);
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root><a id="1" nm="x"/><a id="2" nm="y"/></root>';
            select * from openxml(@h, '/root/a') with oxm_t
            """),
            ["1", "x", null],
            ["2", "y", null]);

    [TestMethod]
    public void WithTable_UnknownName_RaisesMsg208()
        => new Simulation().AssertSqlError("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root><a id="1"/></root>';
            select * from openxml(@h, '/root/a') with oxm_nosuch
            """, 208);

    // ---- edge table ----

    /// <summary>
    /// The no-<c>WITH</c> edge table's nine columns, probe-confirmed against
    /// SQL Server 2025: <c>id</c> / <c>parentid</c> / <c>prev</c> are
    /// <c>bigint</c>, <c>nodetype</c> <c>int</c>, the four name columns
    /// <c>nvarchar(4000)</c>, and <c>text</c> is <c>ntext</c>.
    /// </summary>
    [TestMethod]
    public void EdgeTable_ColumnShape()
    {
        using var reader = new Simulation().ExecuteReader("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root><a id="1">txt</a></root>';
            select * from openxml(@h, '/root/a')
            """);
        var names = new string[reader.FieldCount];
        var types = new string[reader.FieldCount];
        for (var i = 0; i < reader.FieldCount; i++)
        {
            names[i] = reader.GetName(i);
            types[i] = reader.GetDataTypeName(i);
        }
        CollectionAssert.AreEqual(
            new[] { "id", "parentid", "nodetype", "localname", "prefix", "namespaceuri", "datatype", "prev", "text" },
            names);
        CollectionAssert.AreEqual(
            new[] { "bigint", "bigint", "int", "nvarchar", "nvarchar", "nvarchar", "nvarchar", "bigint", "ntext" },
            types);
    }

    /// <summary>
    /// The edge table is the matched nodes' whole subtrees in document order,
    /// with real's own numbering: the document element is <c>0</c> and still
    /// consumes a counter slot (so the next node is <c>2</c>), an element's
    /// attributes come before its children, and attribute value text nodes are
    /// numbered last. Probe-pinned against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void EdgeTable_PinnedRows()
        => AssertRows(Query(new Simulation(), """
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root x="9"><a id="1">txt</a><a id="2"/></root>';
            select id, parentid, nodetype, localname, prev, cast(text as varchar(20))
            from openxml(@h, '/root')
            """),
            ["0", null, "1", "root", null, null],
            ["2", "0", "2", "x", null, null],
            ["8", "2", "3", "#text", null, "9"],
            ["3", "0", "1", "a", null, null],
            ["4", "3", "2", "id", null, null],
            ["9", "4", "3", "#text", null, "1"],
            ["5", "3", "3", "#text", null, "txt"],
            ["6", "0", "1", "a", "3", null],
            ["7", "6", "2", "id", null, null],
            ["10", "7", "3", "#text", null, "2"]);

    /// <summary>
    /// A text node opening its parent element's content is numbered one slot
    /// late, behind whichever node the walk reaches next — real's quirk, not
    /// document order.
    /// </summary>
    [TestMethod]
    public void EdgeTable_FirstChildTextIsNumberedLate()
        => AssertRows(Query(new Simulation(), """
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root>t1<b/>t2<c/></root>';
            select id, localname, prev from openxml(@h, '/root')
            """),
            ["0", "root", null],
            ["3", "#text", null],
            ["2", "b", "3"],
            ["4", "#text", "2"],
            ["5", "c", "4"]);

    /// <summary>The edge table carries only the matched subtree, not the whole document.</summary>
    [TestMethod]
    public void EdgeTable_CoversOnlyTheMatchedSubtree()
        => AssertRows(Query(new Simulation(), """
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root><z/><a id="1"/></root>';
            select id, parentid, localname from openxml(@h, '/root/a')
            """),
            ["3", "0", "a"],
            ["4", "3", "id"],
            ["5", "4", "#text"]);

    /// <summary>
    /// A rowpattern of <c>/</c> matches the document node: the edge table
    /// reports the document element's subtree with no wrapper row, and a
    /// <c>WITH</c> schema gets one all-NULL row, since the document node
    /// carries neither attributes nor a name.
    /// </summary>
    [TestMethod]
    public void DocumentNodeRowPattern()
    {
        var simulation = new Simulation();
        const string Prepare = """
            declare @h int;
            exec sp_xml_preparedocument @h output, '<root a1="9"><a id="1"/></root>';
            """;
        AssertRows(Query(simulation, $"""
            {Prepare}
            select id, parentid, nodetype, localname from openxml(@h, '/')
            """),
            ["0", null, "1", "root"],
            ["2", "0", "2", "a1"],
            ["5", "2", "3", "#text"],
            ["3", "0", "1", "a"],
            ["4", "3", "2", "id"],
            ["6", "4", "3", "#text"]);
        AssertRows(Query(simulation, $"""
            {Prepare}
            select * from openxml(@h, '/') with (a1 int, x varchar(9) '@mp:localname')
            """), new string?[] { null, null });
    }

    /// <summary>Comments and processing instructions carry nodetype 8 / 7 with their content in <c>text</c>.</summary>
    [TestMethod]
    public void EdgeTable_CommentsAndProcessingInstructions()
        => AssertRows(Query(new Simulation(), """
            declare @h int;
            exec sp_xml_preparedocument @h output, '<r><!--CM--><?PI PD?><a>tt</a></r>';
            select id, nodetype, localname, cast(text as varchar(20)) from openxml(@h, '/r')
            """),
            ["0", "1", "r", null],
            ["2", "8", "#comment", "CM"],
            ["3", "7", "PI", "PD"],
            ["4", "1", "a", null],
            ["5", "3", "#text", "tt"]);

    // ---- namespaces ----

    /// <summary>
    /// The third argument is a wrapper element whose <c>xmlns</c> attributes
    /// declare the prefixes the rowpattern and colpatterns may use — they need
    /// not be the prefixes the document itself wrote.
    /// </summary>
    [TestMethod]
    public void XPathNamespaces_DeclarePatternPrefixes()
        => AssertRows(Query(new Simulation(), """
            declare @h int;
            exec sp_xml_preparedocument @h output,
                '<r xmlns:p="urn:x"><p:a p:id="1"/><p:a p:id="2"/></r>',
                '<root xmlns:q="urn:x"/>';
            select id from openxml(@h, '/r/q:a') with (id int '@q:id')
            """),
            ["1"],
            ["2"]);

    /// <summary>A default namespace in the document is reached through a prefix bound to the same URI.</summary>
    [TestMethod]
    public void XPathNamespaces_ReachADefaultNamespacedDocument()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            declare @h int;
            exec sp_xml_preparedocument @h output,
                '<r xmlns="urn:d"><a id="1"/></r>',
                '<root xmlns:d="urn:d"/>';
            select id from openxml(@h, '/d:r/d:a') with (id int '@id')
            """));

    /// <summary>A namespace declaration surfaces in the edge table as an attribute with prefix <c>xmlns</c> and no URI.</summary>
    [TestMethod]
    public void EdgeTable_NamespaceDeclarations()
        => AssertRows(Query(new Simulation(), """
            declare @h int;
            exec sp_xml_preparedocument @h output, '<r xmlns:p="urn:x"><p:a/></r>';
            select id, nodetype, localname, prefix, namespaceuri from openxml(@h, '/')
            """),
            ["0", "1", "r", null, null],
            ["2", "2", "p", "xmlns", null],
            ["4", "3", "#text", null, null],
            ["3", "1", "a", "p", "urn:x"]);

    // ---- rowpattern dialect ----

    private const string AxisDocument = """
        declare @h int;
        exec sp_xml_preparedocument @h output,
            '<root><a id="1" t="p"/><a id="2" t="q"/><z><a id="3"/></z></root>';
        """;

    /// <summary>
    /// The rowpattern is XPath 1.0 — descendant shorthand, predicates,
    /// positional predicates, named axes and a relative path all work, because
    /// the pattern runs straight through the DOM's own engine.
    /// </summary>
    [TestMethod]
    public void RowPattern_IsXPath1()
    {
        var simulation = new Simulation();
        List<string?[]> Match(string pattern) => Query(simulation, $"""
            {AxisDocument}
            select id from openxml(@h, '{pattern}') with (id int)
            """);

        AssertRows(Match("//a"), ["1"], ["2"], ["3"]);
        AssertRows(Match("/root//a"), ["1"], ["2"], ["3"]);
        AssertRows(Match("/root/a[@t=\"p\"]"), ["1"]);
        AssertRows(Match("/root/a[1]"), ["1"]);
        AssertRows(Match("/root/descendant::a"), ["1"], ["2"], ["3"]);
        AssertRows(Match("/root/child::a"), ["1"], ["2"]);
        AssertRows(Match("root/a"), ["1"], ["2"]);
    }

    /// <summary>An attribute rowpattern makes each attribute a row; its own value is <c>'.'</c>.</summary>
    [TestMethod]
    public void RowPattern_MayMatchAttributes()
        => AssertRows(Query(new Simulation(), $"""
            {AxisDocument}
            select v from openxml(@h, '/root/a/@id') with (v varchar(9) '.')
            """), ["1"], ["2"]);

    [TestMethod]
    public void RowPattern_MayComeFromAVariable()
        => AreEqual(2, new Simulation().ExecuteScalar($"""
            {AxisDocument}
            declare @p varchar(50) = '/root/a';
            select count(*) from openxml(@h, @p) with (id int)
            """));

    /// <summary>A pattern the XPath engine refuses is Msg 6603 state 2 — rowpattern and colpattern alike.</summary>
    [TestMethod]
    public void BadRowPattern_RaisesMsg6603()
    {
        var exception = new Simulation().AssertSqlError("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<r><a/></r>';
            select * from openxml(@h, '/r/[[') with (id int)
            """, 6603);
        AreEqual(2, exception.State);
        StartsWith("XML parsing error: ", exception.Message);
    }

    [TestMethod]
    public void BadColPattern_RaisesMsg6603()
        => new Simulation().AssertSqlError("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<r><a/></r>';
            select * from openxml(@h, '/r/a') with (id int '[[')
            """, 6603);

    /// <summary>
    /// A pattern is read as MSXML reads it, its complaint naming the token it
    /// stopped at — marked, or the end marked after the whole pattern — and a
    /// column's pattern is read whatever the rows (probed 2026-10-20).
    /// </summary>
    [TestMethod]
    [DataRow("'/r/o['", "Expression expected.\r\n\n/r/o[<--")]
    [DataRow("'/r/o)'", "Expected token 'eof' found ')'.\r\n\n/r/o-->)<--")]
    [DataRow("'/r/o[1 2]'", "Expected token ']' found 'NUMBER'.\r\n\n/r/o[1 -->2<--]")]
    [DataRow("'/r/@'", "NodeTest expected here.\r\n\n/r/@<--")]
    [DataRow("'/r/o[@id=''1]'", "A string literal was not closed.\r\n\n/r/o[@id=-->'1]<--")]
    [DataRow("'/r/zz:o'", "Reference to undeclared namespace prefix: 'zz'.")]
    [DataRow("'/r/o[nosuch()]'", "Unknown method.\r\n\n/r/o[-->nosuch()<--]")]
    [DataRow("'/r/o[last(1)]'", "Expected token ')' found 'NUMBER'.\r\n\n/r/o[last(-->1<--)]")]
    [DataRow("'/r/o[substring(''a'')]'", "Expected token ',' found ')'.\r\n\n/r/o[substring('a'-->)<--]")]
    [DataRow("'/r/o[concat(''a'')]'", "Invalid number of arguments.\r\n\n/r/o[concat(-->'a')<--]")]
    [DataRow("'/r/o[not()]'", "Boolean parameter expected.\r\n\n/r/o[-->not()<--]")]
    [DataRow("'$x'", "x may not appear to the right of / or // or be used with |.")]
    [DataRow("'-/r'", "Expected token 'eof' found '-'.\r\n\n-->-<--/r")]
    [DataRow("'/r/o', 1) with (id int, c varchar(5) 'count(l)'", "Expression does not return a DOM node.\r\n\n-->count(l)<--")]
    [DataRow("'/r/zz', 1) with (id int, c varchar(5) '@id + 1'", "Expected token 'eof' found '+'.\r\n\n@id -->+<-- 1")]
    [DataRow("'/r/o[1/c]'", "Expression does not return a DOM node.\r\n\n/r/o[-->1/<--c]")]
    public void Patterns_RefuseAsMsxmlReadsThem(string arguments, string message)
    {
        var withClause = arguments.Contains("with", StringComparison.Ordinal) ? "" : ", 1) with (id int";
        new Simulation().AssertSqlError($"declare @h int; exec sp_xml_preparedocument @h output, '<r><o id=\"1\"/></r>'; select * from openxml(@h, {arguments}{withClause})", 6603, "XML parsing error: " + message);
    }

    /// <summary>
    /// The edge table hands MSXML its row pattern followed by the steps
    /// reaching every node beneath a row, which is what a refusal quotes, so
    /// a predicate left open swallows them (probed 2026-10-26).
    /// </summary>
    [TestMethod]
    [DataRow("/r/o[", "Expected token ']' found 'eof'.\r\n\n/r/o[/descendant-or-self::node()|/r/o[//@*|/r/o[//@*/child::text()<--")]
    [DataRow("/r/o[1", "Expression does not return a DOM node.\r\n\n/r/o[-->1/<--descendant-or-self::node()|/r/o[1//@*|/r/o[1//@*/child::text()")]
    [DataRow("/r//", "Expected token 'eof' found '/'.\r\n\n/r//descendant-or-self::node()|/r//-->/<--@*|/r///@*/child::text()")]
    public void EdgeTablePatterns_RefuseAsMsxmlReadsThem(string pattern, string message)
        => new Simulation().AssertSqlError($"declare @h int; exec sp_xml_preparedocument @h output, '<r><o id=\"1\"/></r>'; select * from openxml(@h, '{pattern}')", 6603, "XML parsing error: " + message);

    /// <summary>A path ending in <c>//</c> reads the nodes beneath and including its last step (probed 2026-10-20).</summary>
    [TestMethod]
    public void TrailingDoubleSlash_ReadsTheSubtree() =>
        AreEqual(2, new Simulation().ExecuteScalar("declare @h int; exec sp_xml_preparedocument @h output, '<r><o id=\"1\"/></r>'; select count(*) from openxml(@h, '/r//', 1) with (id int)"));

    /// <summary>A failed prepare uses up its handle (probed 2026-10-20).</summary>
    [TestMethod]
    public void FailedPrepare_UsesUpItsHandle() =>
        AreEqual(5, new Simulation().ExecuteScalar("""
            declare @h int;
            exec sp_xml_preparedocument @h output, '<r/>';
            begin try exec sp_xml_preparedocument @h output, '<r>' end try begin catch end catch;
            exec sp_xml_preparedocument @h output, '<r/>';
            select @h
            """));

    // ---- grammar ----

    /// <summary>
    /// The handle argument must be a variable — real reports Msg 102 on a
    /// literal, and on any expression combiner in the argument list.
    /// </summary>
    [TestMethod]
    public void LiteralHandle_RaisesMsg102()
        => new Simulation().ValidateSyntaxError("select * from openxml(99, '/r/a') with (id int)", "99");

    [TestMethod]
    public void ExpressionArgument_RaisesMsg102()
        => new Simulation().ValidateSyntaxError("""
            declare @h int;
            select * from openxml(@h, '/r/' + 'a') with (id int)
            """, "+");

    /// <summary>OPENXML is a rowset function, so a scalar position is a syntax error.</summary>
    [TestMethod]
    public void OpenXmlInSelectList_RaisesSyntaxError()
        => _ = Throws<SimulatedSqlException>(() => new Simulation().ExecuteScalar("declare @h int; select openxml(@h, '/a')"));

    // ---- composition ----

    [TestMethod]
    public void OpenXml_JoinsAndAliasesLikeAnyRowset()
        => AreEqual("x", new Simulation().ExecuteScalar($"""
            create table oxm_lookup (k int, label varchar(10));
            insert oxm_lookup values (1, 'x'), (2, 'y');
            {PrepareTwoRows}
            select l.label from openxml(@h, '/root/a') with (id int) o
            join oxm_lookup l on l.k = o.id
            where o.id = 1
            """));

    [TestMethod]
    public void OpenXml_FeedsSelectInto()
        => AreEqual(2, new Simulation().ExecuteScalar($"""
            {PrepareTwoRows}
            select id, nm into oxm_copy from openxml(@h, '/root/a') with (id int, nm varchar(10));
            select count(*) from oxm_copy
            """));

    /// <summary>Two OPENXML sources over the same handle compose in one query.</summary>
    [TestMethod]
    public void OpenXml_TwiceOverOneHandle()
        => AreEqual(4, new Simulation().ExecuteScalar($"""
            {PrepareTwoRows}
            select count(*)
            from openxml(@h, '/root/a') with (id int) o1
            cross join openxml(@h, '/root/a') with (id int) o2
            """));

    // ---- probed 2026-10-02 against SQL Server 2025 ----

    [TestMethod]
    public void EdgeTable_ListsANodeOnceHoweverManyMatchedSubtreesHoldIt()
        => AreEqual(20, new Simulation().ExecuteScalar("""
            declare @h int;
            exec sp_xml_preparedocument @h output, N'<root><c id="1" nm="a"><o n="10">x</o><o n="11"/></c><c id="2" nm="b &amp; c"><nm>inner</nm></c></root>';
            select count(*) from openxml(@h, '//*')
            """));

    [TestMethod]
    public void WithClause_XmlColumn_IsTheElementsMarkup()
        => AreEqual("<c id=\"1\"><o>x</o></c>", new Simulation().ExecuteScalar("""
            declare @h int;
            exec sp_xml_preparedocument @h output, N'<root><c id="1"><o>x</o></c></root>';
            select cast(x as nvarchar(max)) from openxml(@h, '/root/c') with (x xml '.')
            """));

    private const string Indented = """
        <Root>
          <Customer id=" 1 ">
            <Name> Ann  Lee </Name>
            <Note>a <b>b</b>
            </Note>
            <Raw><![CDATA[ x ]]></Raw>
          </Customer>
        </Root>
        """;

    private static object? OverIndented(string select) =>
        new Simulation().ExecuteScalar($"declare @h int; exec sp_xml_preparedocument @h output, N'{Indented.ReplaceLineEndings("\n")}'; {select}");

    /// <summary>
    /// Values lose the white space at their ends, but for a CDATA section's,
    /// and an element's text has one space where white space between its
    /// elements was dropped (compared 2026-12-30 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("Name", "[Ann  Lee]")]
    [DataRow("@id", "[1]")]
    [DataRow("Note", "[a b]")]
    [DataRow("Raw", "[ x ]")]
    [DataRow(".", "[Ann  Lee  a b  x ]")]
    public void Values_AreTrimmed(string pattern, string expected) =>
        Assert.AreEqual(expected, OverIndented($"select '[' + v + ']' from openxml(@h, '/Root/Customer', 2) with (v varchar(60) '{pattern}')"));

    /// <summary>An indented document's white space is no node: it has no edge row and takes no id (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void EdgeTable_CountsNoWhitespace() =>
        Assert.AreEqual(
            "0:1:Root 2:1:Customer 3:2:id 4:1:Name 5:1:Note 6:1:b 7:3:#text=a 8:1:Raw 9:4:#cdata-section= x  10:3:#text=1 11:3:#text=Ann  Lee 12:3:#text=b",
            OverIndented("select string_agg(concat(id, ':', nodetype, ':', localname, '=' + cast(text as nvarchar(20))), ' ') within group (order by id) from openxml(@h, '/Root')"));

    /// <summary><c>@mp:xmltext</c> puts dropped white space back as its own indentation (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void XmlText_IndentsAnew() =>
        Assert.AreEqual(
            "<Note>a <b>b</b>\r\n</Note>",
            OverIndented("select v from openxml(@h, '/Root/Customer/Note', 2) with (v nvarchar(60) '@mp:xmltext')"));

    /// <summary>An xml column needs a node of its own, or an element-centric mapping (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("'/Root') with (Customer xml)", 6630)]
    [DataRow("'/none', 1) with (x xml '@mp:xmltext')", 6630)]
    [DataRow("'/Root/Customer', 2) with (x xml '@id')", 6629)]
    public void XmlColumn_WithoutANode_IsRefused(string call, int error) =>
        _ = new Simulation().AssertSqlError($"declare @h int; exec sp_xml_preparedocument @h output, N'{Indented}'; select * from openxml(@h, {call}", error);

    /// <summary>Text and the CDATA beside it are nodes of their own, and an empty attribute has none under it (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("<r>a<![CDATA[c]]></r>", "'/r/text()')", "2:4:c 3:3:a")]
    [DataRow("<r a=\"\" b=\"1\"/>", "'/r')", "0:1: 2:2: 3:2: 4:3:1")]
    public void EdgeTable_TextNodes(string document, string call, string expected) =>
        Assert.AreEqual(expected, new Simulation().ExecuteScalar($"declare @h int; exec sp_xml_preparedocument @h output, N'{document}'; select string_agg(concat(id, ':', nodetype, ':', text), ' ') within group (order by id) from openxml(@h, {call}"));

    /// <summary>An xml column takes text and an element's markup, but no CDATA section (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void XmlColumn_TakesTextButNoCdata()
    {
        const string Read = "declare @h int; exec sp_xml_preparedocument @h output, N'<r>x<a>y</a></r>'; select concat(cast(t as nvarchar(9)), '|', cast(a as nvarchar(99))) from openxml(@h, '/r', 2) with (t xml 'text()', a xml 'a')";
        var sim = new Simulation();
        Assert.AreEqual("x|<a>y</a>", sim.ExecuteScalar(Read));
        _ = sim.AssertSqlError(Read.Replace(">x<", "><![CDATA[x]]><", StringComparison.Ordinal), 6629);
    }

    /// <summary>The overflow of flag 8 isn't indented anew (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow(8, "<r><b>2</b></r>")]
    [DataRow(0, "<r>\r\n\t<a>1</a>\r\n\t<b>2</b>\r\n</r>")]
    public void XmlText_OfFlag8(int flags, string expected) =>
        Assert.AreEqual(expected, new Simulation().ExecuteScalar($"declare @h int; exec sp_xml_preparedocument @h output, N'<r>\n  <a>1</a>\n  <b>2</b>\n</r>'; select x from openxml(@h, '/r', {flags}) with (a int 'a', x nvarchar(99) '@mp:xmltext')"));

    /// <summary>White space ahead of the declaration is passed over, where an xml value's is refused (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void WhiteSpaceAheadOfTheDeclaration()
    {
        AreEqual(1, new Simulation().ExecuteScalar("declare @h int; exec sp_xml_preparedocument @h output, '\r\n <?xml version=\"1.0\" encoding=\"UTF-8\" ?><r a=\"1\"/>'; select * from openxml(@h, '/r') with (a int)"));
        _ = new Simulation().AssertSqlError("select cast(' <?xml version=\"1.0\"?><r/>' as xml)", 9438);
    }

    /// <summary>The document itself reads as each of its nodes on a line, its declaration without an encoding (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("1", "<?xml version=\"1.0\"?>\r\n<!-- c -->\r\n<r a=\"1\"><b>t</b></r>\r\n")]
    [DataRow("8", "<overflow><!-- c --><r a=\"1\"><b>t</b></r></overflow>")]
    public void DocumentRowsXmlText(string flags, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"declare @h int; exec sp_xml_preparedocument @h output, '<?xml version=\"1.0\" encoding=\"utf-8\"?><!-- c --><r a=\"1\"><b>t</b></r>'; select * from openxml(@h, '/', {flags}) with (x ntext '@mp:xmltext')"));

    /// <summary>An entity of the document's own DTD reads as what it stands for and is written as the reference, and a defaulted attribute is read and not written (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"v\">]><r k=\"p&e;q\">a&e;b</r>", "avb|pvq|<r k=\"p&e;q\">a&e;b</r>")]
    [DataRow("<!DOCTYPE r [<!ENTITY e \"v\"><!ENTITY f \"1&e;2\">]><r>&f;</r>", "1v2||<r>&f;</r>")]
    [DataRow("<!DOCTYPE r [<!ATTLIST r k CDATA \"d\">]><r/>", "|d|<r/>")]
    public void DocumentTypeEntities(string document, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"declare @h int; exec sp_xml_preparedocument @h output, '{document}'; select concat(y, '|', k, '|', x) from openxml(@h, '/r', 0) with (x nvarchar(max) '@mp:xmltext', y nvarchar(20) '.', k nvarchar(20) '@k')"));

    /// <summary>A document's row keeps its declaration's standalone and the encoding of the text it is, and its DTD.</summary>
    [TestMethod]
    [DataRow("N'<?xml version=\"1.0\" encoding=\"UTF-16\" standalone=\"no\"?><r/>'", "<?xml version=\"1.0\" encoding=\"UTF-16\" standalone=\"no\"?>\r\n<r/>\r\n")]
    [DataRow("'<?xml version=\"1.0\" encoding=\"iso-8859-1\"?><!DOCTYPE r [<!ENTITY e \"v\">]><r/>'", "<?xml version=\"1.0\"?>\r\n<!DOCTYPE r [<!ENTITY e \"v\">]>\r\n<r/>\r\n")]
    public void DocumentRowsDeclaration(string document, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"declare @h int; exec sp_xml_preparedocument @h output, {document}; select x from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')"));
}
