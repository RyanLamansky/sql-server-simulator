using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What an <c>xml(…)</c> type binds to and how the binding is checked: the
/// <c>DOCUMENT</c> facet on columns, variables and procedure parameters, the
/// collection resolving while the batch compiles, the argument shapes the XML
/// methods take, and the compile errors a schema collection's text raises.
/// Every expected value was probed against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class XmlCollectionBindingTests
{
    private const string Collection = """
        create xml schema collection c as N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="a" type="xs:int"/></xs:schema>'
        """;

    private static Simulation Typed()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Collection);
        return simulation;
    }

    // ---- DOCUMENT ------------------------------------------------------------

    [TestMethod]
    [DataRow("create table t (x xml(document c)); insert t values ('<a>1</a><a>2</a>')", (byte)1)]
    [DataRow("create table t (x xml(document dbo.c)); insert t values (null), ('<a>3</a>'); update t set x = '<a>1</a><a>2</a>'", (byte)1)]
    [DataRow("declare @x xml(document c) = '<a>1</a><a>2</a>'", (byte)1)]
    [DataRow("declare @x xml(document c) = '<a>1</a>'; set @x = ''", (byte)2)]
    [DataRow("declare @t table (x xml(document c)); insert @t values ('<a>1</a><a>1</a>')", (byte)1)]
    [DataRow("select cast('<!--c-->' as xml(document c))", (byte)2)]
    public void Document_RefusesAFragment(string batch, byte state) =>
        AreEqual(state, Typed().AssertSqlError(batch, 6901).State);

    [TestMethod]
    public void Document_AdmitsOneRootBesideCommentsAndPis() =>
        AreEqual("<a>1</a><!--c-->", Typed().ExecuteScalar("declare @x xml(document c) = '<a>1</a><!--c-->'; select convert(nvarchar(max), @x)"));

    [TestMethod]
    public void Document_IsReportedInTheCatalog()
    {
        var simulation = Typed();
        _ = simulation.ExecuteNonQuery("create table t (d xml(document c), k xml(content c), u xml)");
        using var reader = simulation.ExecuteReader("select name, is_xml_document from sys.columns where object_id = object_id('t') order by column_id");
        foreach (var (name, document) in new[] { ("d", true), ("k", false), ("u", false) })
        {
            IsTrue(reader.Read());
            AreEqual(name, reader.GetString(0));
            AreEqual(document, reader.GetBoolean(1));
        }
    }

    [TestMethod]
    public void ProcedureParameter_TakesTheTypedForm()
    {
        var simulation = Typed();
        _ = simulation.ExecuteNonQuery("create procedure p @x xml(document c) as select convert(nvarchar(max), @x)");
        AreEqual("<a>1</a>", simulation.ExecuteScalar("exec p '<a>01</a>'"));
        var refused = simulation.AssertSqlError("exec p '<a>1</a><a>2</a>'", 6901);
        AreEqual(0, refused.LineNumber);
        AreEqual("p", refused.Procedure);
        _ = simulation.AssertSqlError("exec p '<b/>'", 6913);
        using var reader = simulation.ExecuteReader("select is_xml_document, xml_collection_id - (select xml_collection_id from sys.xml_schema_collections where name = 'c') from sys.parameters where object_id = object_id('p')");
        IsTrue(reader.Read());
        IsTrue(reader.GetBoolean(0));
        AreEqual(0, reader.GetInt32(1));
    }

    // ---- the collection resolves while the batch compiles --------------------

    [TestMethod]
    [DataRow("declare @x xml(nosuch) = '<a/>'", "nosuch")]
    [DataRow("declare @x xml(dbo.nosuch)", "dbo.nosuch")]
    [DataRow("declare @x xml(content nosch.nosuch)", "nosch.nosuch")]
    [DataRow("declare @t table (x xml(nosuch))", "nosuch")]
    [DataRow("create table t (x xml(nosuch))", "nosuch")]
    [DataRow("create table t (a int); alter table t add x xml(nosuch)", "nosuch")]
    [DataRow("create procedure p @x xml(nosuch) as select 1", "nosuch")]
    public void AMissingCollection_IsMsg6314(string batch, string written) =>
        new Simulation().AssertSqlError(batch, 6314, $"Collection specified does not exist in metadata : '{written}'");

    [TestMethod]
    [DataRow("select cast('<a>1</a>' as xml(c2))")]
    [DataRow("declare @x xml(c2) = '<a>1</a>'")]
    [DataRow("create table t (x xml(c2))")]
    public void ACollectionTheBatchCreates_IsNotThereWhenItCompiles(string reference)
    {
        var simulation = new Simulation();
        var ex = simulation.AssertSqlError(
            "select 1 as ran into #ran; create xml schema collection c2 as N'<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"a\" type=\"xs:int\"/></xs:schema>'; " + reference,
            6314);
        AreEqual("Collection specified does not exist in metadata : 'c2'", ex.Errors[0].Message);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.xml_schema_collections where name = 'c2'"));
    }

    // ---- method arguments are string literals --------------------------------

    [TestMethod]
    [DataRow("declare @x xml = '<a>1</a>', @p nvarchar(9) = N'/a'; select @x.value(@p, 'int')", "value", 1)]
    [DataRow("declare @x xml = '<a>1</a>', @t varchar(9) = 'int'; select @x.value('/a', @t)", "value", 2)]
    [DataRow("declare @x xml = '<a>1</a>'; select @x.query(N'/a' + N'')", "query", 1)]
    [DataRow("declare @x xml = '<a>1</a>'; select @x.exist(concat('/a', ''))", "exist", 1)]
    [DataRow("declare @x xml = '<a>1</a>'; select @x.value(null, 'int')", "value", 1)]
    [DataRow("declare @x xml = '<a>1</a>'; select @x.value('(/a)[1]', 1)", "value", 2)]
    [DataRow("declare @x xml = '<a>1</a>', @p nvarchar(9) = '/a'; select 1 from @x.nodes(@p) t(c)", "nodes", 1)]
    [DataRow("declare @x xml = '<a>1</a>', @p nvarchar(20) = N'delete /a'; set @x.modify(@p)", "modify", 1)]
    public void ANonLiteralArgument_IsMsg8172(string batch, string method, int position) =>
        new Simulation().AssertSqlError(batch, 8172, $"The argument {position} of the XML data type method \"{method}\" must be a string literal.");

    [TestMethod]
    public void ANonLiteralArgument_StopsTheBatchWhileItCompiles()
    {
        var simulation = new Simulation();
        _ = simulation.AssertSqlError("create table ran (a int); declare @x xml = '<a>1</a>'; begin try select @x.exist(N'/a' + N''); end try begin catch end catch", 8172);
        _ = IsInstanceOfType<DBNull>(simulation.ExecuteScalar("select object_id('ran')"));
    }

    [TestMethod]
    public void AParenthesizedLiteral_Passes() =>
        AreEqual(1, new Simulation().ExecuteScalar("declare @x xml = '<a>1</a>'; select @x.value(('(/a)[1]'), ('int'))"));

    // ---- a schema collection's compile errors ---------------------------------

    [TestMethod]
    [DataRow("""<xs:element name="a" type="nosuch"/>""", 2307, "Reference to an undefined name 'nosuch'")]
    [DataRow("""<xs:element name="a" type="xs:nosuch"/>""", 2308, "Reference to an undefined name 'nosuch' within namespace 'http://www.w3.org/2001/XMLSchema'")]
    [DataRow("""<xs:element name="a"><xs:complexType><xs:sequence><xs:element ref="b"/></xs:sequence></xs:complexType></xs:element>""", 2307, "Reference to an undefined name 'b'")]
    [DataRow("""<xs:element name="a"><xs:complexType><xs:attribute ref="xml:lang"/></xs:complexType></xs:element>""", 2308, "Reference to an undefined name 'lang' within namespace 'http://www.w3.org/XML/1998/namespace'")]
    [DataRow("""<xs:element name="a"><xs:complexType><xs:sequence><xs:group ref="g"/></xs:sequence><xs:attributeGroup ref="ag"/></xs:complexType></xs:element>""", 2307, "Reference to an undefined name 'g'")]
    [DataRow("""<xs:simpleType name="l"><xs:list itemType="zz"/></xs:simpleType>""", 2307, "Reference to an undefined name 'zz'")]
    [DataRow("""<xs:element name="a" type="t"/><xs:element name="a" type="xs:int"/>""", 2302, "The name \"a\" has already been defined in this scope.")]
    [DataRow("""<xs:attribute name="q" type="xs:int"/><xs:attribute name="q" type="xs:int"/>""", 2302, "The name \"q\" has already been defined in this scope.")]
    [DataRow("""<xs:simpleType name="s"><xs:restriction base="xs:string"><xs:maxLength value="abc"/></xs:restriction></xs:simpleType>""", 2309, "The value of \"value\" is not a valid number.")]
    [DataRow("""<xs:simpleType name="s"><xs:restriction base="xs:string"><xs:minInclusive value="1"/></xs:restriction></xs:simpleType>""", 2319, "This type may not have a 'minInclusive' facet. Location: '/*:schema[1]/*:simpleType[1]/*:restriction[1]/*:minInclusive[1]'.")]
    public void AnUncompilableSchema_IsRefused(string body, int number, string message) =>
        new Simulation().AssertSqlError($"create xml schema collection x as N'<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">{body}</xs:schema>'", number, message);

    [TestMethod]
    public void AFacetInASecondDocument_IsLocatedThere() =>
        new Simulation().AssertSqlError(
            """create xml schema collection x as N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="a" type="xs:int"/></xs:schema><xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" targetNamespace="urn:b"><xs:simpleType name="s"><xs:restriction base="xs:int"><xs:maxLength value="3"/></xs:restriction></xs:simpleType></xs:schema>'""",
            2319,
            "This type may not have a 'maxLength' facet. Location: '/*:schema[2]/*:simpleType[1]/*:restriction[1]/*:maxLength[1]'.");

    [TestMethod]
    public void TheSchemaCompileErrors_ActAsUnderXactAbort()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            """begin tran; create xml schema collection x as N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="a" type="t"/></xs:schema>'; select 1""").ExecuteNonQuery());
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }

    [TestMethod]
    public void AddedComponents_ResolveAgainstTheCollection()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""create xml schema collection x as N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:group name="g"><xs:sequence><xs:element name="z"/></xs:sequence></xs:group><xs:complexType name="t"><xs:sequence><xs:element name="y"/></xs:sequence></xs:complexType></xs:schema>'""");
        _ = simulation.ExecuteNonQuery("""alter xml schema collection x add N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="a"><xs:complexType><xs:group ref="g"/></xs:complexType></xs:element><xs:element name="b" type="t"/></xs:schema>'""");
        _ = simulation.AssertSqlError("""alter xml schema collection x add N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="q" type="zz"/></xs:schema>'""", 2307);
    }

    [TestMethod]
    public void TheSqlTypesNamespace_Resolves() =>
        _ = new Simulation().ExecuteNonQuery("""create xml schema collection x as N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:s="http://schemas.microsoft.com/sqlserver/2004/sqltypes"><xs:import namespace="http://schemas.microsoft.com/sqlserver/2004/sqltypes"/><xs:element name="a" type="s:varchar"/></xs:schema>'""");

    /// <summary>
    /// The refusals real's reading of a schema raises once its names resolve,
    /// in document order, and the type definitions after them (probed
    /// 2026-10-07 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("""<xs:element name="r"><xs:complexType><xs:sequence><xs:element name="a" minOccurs="3" maxOccurs="2"/></xs:sequence></xs:complexType></xs:element>""", 2382, "Invalid combination of minOccurs and maxOccurs values, minOccurs has to be less than or equal to maxOccurs. Location: '/*:schema[1]/*:element[1]/*:complexType[1]/*:sequence[1]/*:element[1]'.")]
    [DataRow("""<xs:element name="r"><xs:complexType><xs:sequence><xs:element name="a" maxOccurs="many"/></xs:sequence></xs:complexType></xs:element>""", 2309, "The value of \"maxOccurs\" is not a valid number.")]
    [DataRow("""<xs:element name="r" type="xs:string"><xs:complexType/></xs:element>""", 2305, "Element or attribute type specified more than once. Location: '/*:schema[1]/*:element[1]/*:complexType[1]'.")]
    [DataRow("""<xs:element name="r" foo="1" type="xs:string"/>""", 2298, "Attribute 'foo' is not valid at location '/*:schema[1]/*:element[1]'.")]
    [DataRow("""<xs:element name="r" type="xs:int" default="1" fixed="2"/>""", 2298, "Attribute 'fixed' is not valid at location '/*:schema[1]/*:element[1]'.")]
    [DataRow("""<xs:complexType name="b"/><xs:complexType name="c"><xs:complexContent bogus="1"><xs:extension base="b"/></xs:complexContent></xs:complexType>""", 2298, "Attribute 'bogus' is not valid at location '/*:schema[1]/*:complexType[2]'.")]
    [DataRow("""<xs:element name="r"><xs:complexType><xs:attribute name="a" use="sometimes"/></xs:complexType></xs:element>""", 2313, "The attribute \"use\" cannot have a value of \"sometimes\".")]
    [DataRow("""<xs:complexType name="c" block="1"/>""", 2313, "The attribute \"block\" cannot have a value of \"1\".")]
    [DataRow("""<xs:element name="r" abstract="maybe" type="xs:string"/>""", 2312, "The value of attribute 'abstract' does not conform to the type definition 'http://www.w3.org/2001/XMLSchema#boolean': 'maybe'.")]
    [DataRow("""<xs:element type="xs:string"/>""", 2299, "Required attribute \"name\" of XSD element \"element\" is missing.")]
    [DataRow("""<xs:foo/>""", 2297, "Element <foo> is not valid at location '/*:schema[1]/*:foo[1]'.")]
    [DataRow("""<xs:element name="q" type="xs:string"/><xs:element name="r"><xs:complexType><xs:sequence><xs:element ref="q" name="z"/></xs:sequence></xs:complexType></xs:element>""", 2360, "Cannot have both a 'name' and 'ref' attribute. Location: '/*:schema[1]/*:element[2]/*:complexType[1]/*:sequence[1]/*:element[1]'.")]
    [DataRow("""<xs:element name="r"><xs:complexType><xs:attribute name="a"/><xs:attribute name="a"/></xs:complexType></xs:element>""", 2310, "The attribute \"a\" is declared more than once.")]
    [DataRow("""<xs:complexType name="c"><xs:choice/></xs:complexType>""", 2293, "Choice cannot be empty unless minOccurs is 0. Location: '/*:schema[1]/*:complexType[1]/*:choice[1]'.")]
    [DataRow("""<xs:element name="r" type="1"/>""", 2379, "The name specified is not a valid XML name :'1'")]
    [DataRow("""<xs:simpleType name="t"><xs:restriction base="xs:decimal"><xs:totalDigits value="0"/></xs:restriction></xs:simpleType>""", 2386, "The value of 'totalDigits' facet is outside of the allowed range")]
    [DataRow("""<xs:simpleType name="t1"><xs:restriction base="t2"/></xs:simpleType><xs:simpleType name="t2"><xs:restriction base="t1"/></xs:simpleType>""", 2366, "\"t1\" has a circular definition.")]
    [DataRow("""<xs:simpleType name="t"><xs:restriction base="xs:decimal"><xs:totalDigits value="2"/><xs:fractionDigits value="5"/></xs:restriction></xs:simpleType>""", 6950, "Invalid type definition for type 't', 'fractionDigits' can not be greater than 'totalDigits'")]
    [DataRow("""<xs:simpleType name="t"><xs:restriction base="xs:int"><xs:minInclusive value="10"/><xs:maxInclusive value="5"/></xs:restriction></xs:simpleType>""", 6951, "Invalid type definition for type 't', 'minInclusive' must be less than or equal to 'maxInclusive' and less than 'maxExclusive'")]
    [DataRow("""<xs:simpleType name="t"><xs:restriction base="xs:int"><xs:minExclusive value="10"/><xs:maxExclusive value="5"/></xs:restriction></xs:simpleType>""", 6952, "Invalid type definition for type 't', 'minExclusive' must be less than or equal to 'maxExclusive' and less than 'maxInclusive'")]
    [DataRow("""<xs:simpleType name="t"><xs:restriction base="xs:string"><xs:minLength value="10"/><xs:maxLength value="5"/></xs:restriction></xs:simpleType>""", 6946, "Invalid type definition for type 't', 'minLength' can not be greater than 'maxLength'")]
    [DataRow("""<xs:notation name="n" public="p"/>""", 9336, "The XML Schema syntax '<xsd:notation>' is not supported.")]
    [DataRow("""<xs:include schemaLocation="x"/>""", 9336, "The XML Schema syntax '<xsd:include>' is not supported.")]
    [DataRow("""<xs:redefine schemaLocation="x"/>""", 2391, "Redefining XSD schemas is not supported")]
    [DataRow("""<xs:element name="r" bogus="1" type="nosuch"/>""", 2307, "Reference to an undefined name 'nosuch'")]
    public void AStructurallyInvalidSchema_IsRefused(string body, int number, string message) =>
        new Simulation().AssertSqlError($"create xml schema collection x as N'<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">{body}</xs:schema>'", number, message);

    [TestMethod]
    [DataRow("""<xs:element name="r"><xs:complexType><xs:sequence><xs:element name="a" minOccurs="0" maxOccurs="unbounded"/><xs:element name="b" minOccurs="0" maxOccurs="0"/></xs:sequence></xs:complexType></xs:element>""")]
    [DataRow("""<xs:element name="r" type="xs:int" fixed="2" nillable="1" block="#all" final="extension restriction" form="qualified" id="e1"/>""")]
    [DataRow("""<xs:element xmlns:z="urn:z" z:foo="1" name="r" type="xs:int"/>""")]
    [DataRow("""<xs:simpleType name="s" abstract="true" mixed="false"><xs:restriction base="xs:string"><xs:maxLength value="5" fixed="true"/></xs:restriction></xs:simpleType>""")]
    [DataRow("""<xs:annotation><xs:documentation xml:lang="en-GB" source="x">d</xs:documentation><xs:appinfo source="y"/></xs:annotation><xs:element name="r" xml:lang="1"/>""")]
    [DataRow("""<xs:element name="r"><xs:complexType mixed="true"><xs:sequence><xs:any namespace="##other" processContents="lax" minOccurs="0"/></xs:sequence><xs:attribute name="a" type="xs:int" default="1"/><xs:attribute name="b" use="required"/><xs:anyAttribute processContents="skip"/></xs:complexType></xs:element>""")]
    [DataRow("""<xs:group name="g" abstract="false"><xs:sequence><xs:element name="a"/></xs:sequence></xs:group><xs:element name="r"><xs:complexType><xs:sequence><xs:choice minOccurs="0"/><xs:group ref="g" minOccurs="0"/></xs:sequence></xs:complexType></xs:element>""")]
    [DataRow("""<xs:simpleType name="t"><xs:restriction base="xs:decimal"><xs:totalDigits value="5"/><xs:fractionDigits value="5"/><xs:minInclusive value="5"/><xs:maxInclusive value="5"/></xs:restriction></xs:simpleType>""")]
    public void ASchemaRealReads_IsAccepted(string body) =>
        _ = new Simulation().ExecuteNonQuery($"create xml schema collection x as N'<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">{body}</xs:schema>'");

    [TestMethod]
    public void ASchemaThatIsNotWellFormedXml_IsAParseError() =>
        new Simulation().AssertSqlError(
            """create xml schema collection x as N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="r"/></xs:schema'""",
            9412,
            "XML parsing: line 1, character 88, '>' expected");

    [TestMethod]
    public void AnAddedDocument_IsReadAsACreatedOneIs()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Collection);
        simulation.AssertSqlError(
            """alter xml schema collection c add N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="q" bogus="1"/></xs:schema>'""",
            2298,
            "Attribute 'bogus' is not valid at location '/*:schema[1]/*:element[1]'.");
    }

    // ---- Function parameters and return values -----------------------------

    /// <summary>
    /// A function's parameter and return value take a typed <c>xml</c> as a
    /// procedure's parameter does: a scalar call validates its argument at the
    /// calling statement, where an inline function ignoring the argument
    /// doesn't, and <c>sys.parameters</c> names the collection (probed
    /// 2026-10-15 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void FunctionParameters_TakeATypedXml()
    {
        var simulation = Typed();
        simulation.ExecuteBatches(
            "create function f (@x xml(c)) returns int as begin return 1 end",
            "create function g (@x xml(document c)) returns xml(c) as begin return @x end",
            "create function h (@x xml(c)) returns table as return select 1 as one");
        AreEqual(1, simulation.ExecuteScalar("select dbo.f('<a>1</a>')"));
        var invalid = simulation.AssertSqlError("select 1;\nselect dbo.f('<b/>')", 6913);
        AreEqual((2, ""), (invalid.Errors[0].LineNumber, invalid.Errors[0].Procedure));
        _ = simulation.AssertSqlError("select dbo.g('<a>1</a><a>2</a>')", 6901);
        AreEqual(1, simulation.ExecuteScalar("select one from dbo.h('<b/>')"));
        AreEqual(
            "f|1|65536|0 g|0|65536|0 g|1|65536|1 h|1|65536|0",
            simulation.ExecuteScalar("""
                select string_agg(concat_ws('|', object_name(object_id), parameter_id, xml_collection_id, cast(is_xml_document as int)), ' ')
                    within group (order by object_name(object_id), parameter_id)
                from sys.parameters where xml_collection_id > 0
                """));
    }

    // ---- Typing carried through expressions ---------------------------------

    /// <summary>
    /// A typed xml keeps its collection and DOCUMENT facet through a view, a
    /// derived table, a CTE, parentheses, a value-selecting form, a UNION ALL,
    /// an inline function and SELECT INTO, a typed CAST gives one, and ISNULL
    /// takes its first argument's (probed 2026-10-15 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Typing_FlowsThroughViewsAndExpressions()
    {
        var simulation = Typed();
        simulation.ExecuteBatches(
            "create table t (d xml(document c), e xml)",
            "create view v1 as select x.d from (select d from t) x",
            "create view v2 as with w as (select (d) as d from t) select d from w",
            "create view v3 as select case when 1 = 1 then d end as d, coalesce(d, d) as d2, iif(1 = 1, d, null) as d3 from t",
            "create view v4 as select d from t union all select d from t union all select null",
            "create view v5 as select cast(e as xml(c)) as d, isnull(d, null) as d2, isnull(e, d) as e from t",
            "create function f (@x xml(c)) returns table as return select @x as x, d from t",
            "select d into t2 from t");
        AreEqual(
            "f|d|1|1 f|x|1|0 t2|d|1|1 v1|d|1|1 v2|d|1|1 v3|d|1|1 v3|d2|1|1 v3|d3|1|1 v4|d|1|1 v5|d|1|0 v5|d2|1|1 v5|e|0|0",
            simulation.ExecuteScalar("""
                select string_agg(concat_ws('|', object_name(object_id), name, sign(xml_collection_id), cast(is_xml_document as int)), ' ')
                    within group (order by object_name(object_id), name)
                from sys.columns where object_id in (object_id('v1'), object_id('v2'), object_id('v3'), object_id('v4'), object_id('v5'), object_id('f'), object_id('t2'))
                """));
    }

    /// <summary>
    /// A CASE or UNION ALL whose xml arms differ in collection or facet, an
    /// untyped arm included, is Msg 526 as the batch compiles; a typed column
    /// copied INTO a #temp table is Msg 458 (probed 2026-10-15 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select case when 1 = 1 then d else e end from t", "CASE")]
    [DataRow("select coalesce(e, d) from t", "CASE")]
    [DataRow("select iif(1 = 1, d, h) from t", "CASE")]
    [DataRow("select d from t union all select e from t", "UNION ALL")]
    [DataRow("select d from t union all select h from t", "UNION ALL")]
    public void MixedTypings_RaiseMsg526(string query, string construct)
    {
        var simulation = Typed();
        _ = simulation.ExecuteNonQuery("create table t (d xml(document c), e xml, h xml(content c))");
        simulation.AssertSqlError(
            "create table other (a int); " + query, 526,
            $"{construct} of XML types constrained by different XML schema collections and/or DOCUMENT/CONTENT option is not allowed. Use the CONVERT function to run this query.");
        AreEqual(DBNull.Value, simulation.ExecuteScalar("select object_id('other')"));
    }

    [TestMethod]
    public void SelectIntoTemp_OfATypedColumn_RaisesMsg458()
    {
        var simulation = Typed();
        _ = simulation.ExecuteNonQuery("create table t (d xml(c))");
        simulation.AssertSqlError(
            "select d into #t from t", 458,
            "Cannot create the SELECT INTO target table \"#t\" because the xml column \"d\" is typed with a schema collection \"c\" from database \"simulated\". Xml columns cannot refer to schemata across databases.");
    }

    /// <summary>
    /// <c>ALTER COLUMN</c> types an xml column by a collection, each row
    /// meeting it, and back (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void AlterColumn_TypesByACollection()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create schema s",
            "create xml schema collection s.d as '<xsd:schema xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><xsd:element name=\"r\" type=\"xsd:int\"/></xsd:schema>'",
            "create table t (a int constraint pk primary key, x xml, y nvarchar(50)); insert t values (1, '<r>1</r>', '<r> 2 </r>'), (2, null, null)",
            "alter table t alter column x xml (s.d) null; alter table t alter column y xml (document s.d)");
        AreEqual("xd0,yd1", simulation.ExecuteScalar("select string_agg(concat(c.name, x.name, c.is_xml_document), ',') within group (order by c.name) from sys.columns c join sys.xml_schema_collections x on x.xml_collection_id = c.xml_collection_id where c.object_id = object_id('t') and c.system_type_id = 241"));
        AreEqual("<r>2</r>", simulation.ExecuteScalar("select y from t where a = 1"));
        _ = simulation.AssertSqlError("update t set x = '<q/>'", 6913);
        _ = simulation.AssertSqlError("update t set y = '<r>1</r><r>2</r>'", 6901);
        _ = simulation.ExecuteNonQuery("update t set x = '<r>1</r><r>2</r>'");
        _ = simulation.AssertSqlError("alter table t alter column x xml (document s.d)", 6901);
        _ = simulation.AssertSqlError("drop xml schema collection s.d", 6328);
        _ = simulation.ExecuteNonQuery("begin tran; alter table t alter column x xml; rollback");
        _ = simulation.AssertSqlError("update t set x = '<q/>'", 6913);
        _ = simulation.ExecuteNonQuery("alter table t alter column x xml; update t set x = '<q/>'");
        _ = simulation.AssertSqlError("alter table t alter column x xml (s.d)", 6913);
        _ = simulation.AssertSqlError("alter table t alter column x xml (s.nosuch)", 6314);
    }

    /// <summary>A change of collection is a change of type, which an XML index, a CHECK or a DEFAULT refuses; restating the column isn't one.</summary>
    [TestMethod]
    [DataRow("create primary xml index px on t (x)")]
    [DataRow("alter table t add constraint ck check (a > 0 or x is null)")]
    [DataRow("alter table t add constraint df default '<r>1</r>' for x")]
    public void AlterColumn_AChangeOfCollectionIsBlocked(string blocker)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create xml schema collection d as '<xsd:schema xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><xsd:element name=\"r\" type=\"xsd:int\"/></xsd:schema>'",
            "create table t (a int constraint pk primary key, x xml (d))",
            blocker,
            "alter table t alter column x xml (d)");
        _ = simulation.AssertSqlError("alter table t alter column x xml", 5074);
        _ = simulation.AssertSqlError("alter table t alter column x xml (document d)", 5074);
    }
}
