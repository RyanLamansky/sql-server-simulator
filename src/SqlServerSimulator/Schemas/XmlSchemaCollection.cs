using System.Collections.Frozen;
using System.Xml;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// A registered XML schema collection: name + raw XSD source text. Created
/// via <c>CREATE XML SCHEMA COLLECTION schema.name AS '&lt;xsd:schema&gt;…&lt;/xsd:schema&gt;'</c>;
/// stored on <see cref="Schema.XmlSchemaCollections"/>, whose names an alias
/// or table type may share.
/// </summary>
/// <remarks>
/// The source text is stored verbatim — <c>ALTER … ADD</c> appends to it —
/// and everything the simulator reads out of it is derived and cached against
/// that text: the compiled schema set a typed write validates against, and
/// the static typing an XQuery expression over a bound value compiles with.
/// </remarks>
internal sealed class XmlSchemaCollection(
    int id,
    string name,
    int schemaId,
    int? principalId,
    string xsdText,
    DateTime createDate)
{
    public readonly int Id = id;
    public readonly string Name = name;
    public int SchemaId = schemaId;

    /// <summary>
    /// Owning principal id. Probe-confirmed against SQL Server 2025: the
    /// column is nullable and CREATE without AUTHORIZATION leaves it
    /// NULL, which means the owning schema's owner; <c>ALTER AUTHORIZATION</c>
    /// sets it, and <c>TO SCHEMA OWNER</c> puts it back to NULL.
    /// </summary>
    public int? PrincipalId = principalId;

    /// <summary>
    /// Raw XSD source text passed to <c>AS '…'</c>, with each
    /// <c>ALTER … ADD</c>'s documents appended. Every view derived from it is
    /// cached against this reference, so reassigning it re-reads them.
    /// </summary>
    public string XsdText = xsdText;

    public readonly DateTime CreateDate = createDate;

    public DateTime ModifyDate = createDate;

    /// <summary>
    /// <see cref="Simulation.XmlSchemaCollectionAlterations"/> as of this
    /// collection's last <c>ALTER … ADD</c>, 0 before one; see
    /// <see cref="Parser.BatchContext.XmlSchemaAlterationsAtStart"/>.
    /// </summary>
    public long AlteredAt;

    /// <summary>
    /// The schema documents each <c>CREATE</c> and <c>ALTER … ADD</c> gave
    /// the collection, and the first <c>xml_component_id</c> each drew;
    /// reassigned beside <see cref="XsdText"/>.
    /// </summary>
    public XmlSchemaSegment[] Segments = [];

    // Each cache pairs what it was read from with what it read, in one
    // reference, so a reader on another thread never pairs them wrongly: two
    // fields written apart let a second thread meeting a first one mid-read
    // take the new source with the old value — a typed write meeting the
    // schemas still compiling went in untyped.
    private Tuple<XmlSchemaSegment[], XmlSchemaComponentSet>? components;
    private Tuple<string, FrozenSet<string>>? singletonElementNames;
    private Tuple<string, FrozenSet<string>>? simpleContentElementNames;
    private Tuple<string, System.Xml.Schema.XmlSchemaSet?>? compiledSchemas;
    private Tuple<string, Storage.XmlStaticTyping>? staticTyping;

    /// <summary>
    /// What an XQuery expression over a value bound to this collection is
    /// typed by: the singleton element names (see
    /// <see cref="GetSingletonElementNames"/>) plus the declared simple type of
    /// each element and attribute name the compiled schemas type
    /// consistently, which is what makes <c>/r/d</c> over an
    /// <c>xs:decimal</c> element compare, add and report as
    /// <c>xs:decimal</c> rather than <c>xdt:untypedAtomic</c>.
    /// </summary>
    public Storage.XmlStaticTyping GetStaticTyping()
    {
        var text = this.XsdText;
        if (Volatile.Read(ref this.staticTyping) is not { } cached || !ReferenceEquals(cached.Item1, text))
            Volatile.Write(ref this.staticTyping, cached = Tuple.Create(text, Storage.XmlStaticTyping.From(this.GetSingletonElementNames(), this.GetCompiledSchemas())));
        return cached.Item2;
    }

    /// <summary>
    /// The collection's namespaces and components as the
    /// <c>sys.xml_schema_*</c> views list them, numbered under
    /// <see cref="Segments"/>.
    /// </summary>
    public XmlSchemaComponentSet GetComponents()
    {
        var segments = this.Segments;
        var cached = Volatile.Read(ref this.components);
        if (cached is null || !ReferenceEquals(cached.Item1, segments))
        {
            cached = Tuple.Create(segments, XmlSchemaComponentBuilder.Build(this.XsdText, segments));
            Volatile.Write(ref this.components, cached);
        }

        return cached.Item2;
    }

    /// <summary>
    /// The element names this collection declares at most once wherever they
    /// appear in a content model — the slice of the schema an XQuery path's
    /// <em>static cardinality</em> depends on. A step naming one of these is
    /// a singleton to real's type checker, which is what lets
    /// <c>.value()</c> read <c>(act:telephoneNumber)[1]/act:number</c> off a
    /// typed column where the same path over untyped <c>xml</c> is Msg 2389.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only <em>local</em> declarations (an <c>xsd:element</c> inside a
    /// content model) carry an occurrence; a global one — a direct child of
    /// <c>xsd:schema</c> — says nothing, because its cardinality comes from
    /// wherever it is referenced, which for AdventureWorks' contact schema is
    /// an unbounded <c>xsd:any</c> wildcard. So a global-only name stays
    /// plural, matching real: <c>/ci:AdditionalContactInfo/act:telephoneNumber</c>
    /// is a sequence there, and the view that reads it writes the <c>[1]</c>.
    /// </para>
    /// <para>
    /// A name declared plural <em>anywhere</em> in the collection loses its
    /// singleton status everywhere, since the narrowing is keyed on the name
    /// alone rather than on the declaring type — the narrower-than-real
    /// direction, which keeps a path real accepts from being refused without
    /// letting one real refuses through.
    /// </para>
    /// </remarks>
    public FrozenSet<string> GetSingletonElementNames()
    {
        var text = this.XsdText;
        if (Volatile.Read(ref this.singletonElementNames) is not { } cached || !ReferenceEquals(cached.Item1, text))
            Volatile.Write(ref this.singletonElementNames, cached = Tuple.Create(text, ReadSingletonElementNames(text)));
        return cached.Item2;
    }

    /// <summary>
    /// The element names this collection declares with <em>simple typed
    /// content</em> — the slice of the schema <c>replace value of</c> reads.
    /// Real refuses to write an element's value unless the element's type says
    /// the element holds a value, so <c>replace value of (/r/b)[1] with …</c>
    /// is Msg 2356 over untyped <c>xml</c> and legal over an
    /// <c>xml(&lt;collection&gt;)</c> binding that types <c>b</c> as (say)
    /// <c>xsd:decimal</c> — which is what lets AdventureWorks'
    /// <c>Sales.iduSalesOrderDetail</c> trigger write
    /// <c>(/IndividualSurvey/TotalPurchaseYTD)[1]</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An element counts as simply typed when its <c>type</c> attribute names a
    /// built-in XSD type or a named <c>xsd:simpleType</c> the same text
    /// declares, or when its own first child is an inline <c>xsd:simpleType</c>.
    /// A declaration this reader can't place that way — an inline
    /// <c>xsd:complexType</c> wrapping <c>xsd:simpleContent</c>, a type from a
    /// schema the collection doesn't carry, an <c>xsd:annotation</c> sitting
    /// between the element and its inline type — stays complex, which keeps
    /// real's Msg 2356 rather than admitting a write real refuses.
    /// </para>
    /// <para>
    /// Keyed on the element name alone, like
    /// <see cref="GetSingletonElementNames"/>: a name declared complex anywhere
    /// in the collection is complex everywhere.
    /// </para>
    /// </remarks>
    public FrozenSet<string> GetSimpleContentElementNames()
    {
        var text = this.XsdText;
        if (Volatile.Read(ref this.simpleContentElementNames) is not { } cached || !ReferenceEquals(cached.Item1, text))
            Volatile.Write(ref this.simpleContentElementNames, cached = Tuple.Create(text, ReadSimpleContentElementNames(text)));
        return cached.Item2;
    }

    /// <summary>
    /// The schema document the reader stands on, read from its own markup
    /// and leaving the reader past it. A subtree reader would lose an
    /// <c>xmlns=""</c> undeclaration inside the document, giving a reference
    /// into no namespace the enclosing default namespace.
    /// </summary>
    internal static System.Xml.Schema.XmlSchema? ReadSchemaDocument(System.Xml.XmlReader reader)
    {
        using var document = System.Xml.XmlReader.Create(new System.IO.StringReader(reader.ReadOuterXml()));
        return System.Xml.Schema.XmlSchema.Read(document, null);
    }

    /// <summary>
    /// The collection's XSD compiled into a schema set, or null when it won't
    /// compile. Post-compilation the set carries the resolved infoset — every
    /// element's own <c>ElementSchemaType</c>, every complex type's
    /// <c>ContentTypeParticle</c> and <c>AttributeUses</c> — which is what the
    /// typed-write walk reads to validate and canonicalize an instance.
    /// </summary>
    /// <remarks>
    /// A text that doesn't compile answers null and leaves the write untyped
    /// rather than refusing it: the simulator accepted every instance before it
    /// read the XSD at all, so a compiler gap can only cost fidelity, never
    /// reject something real allows. Cached against <see cref="XsdText"/> by
    /// reference like the two name sets, so an <c>ALTER</c> that reassigns the
    /// text recompiles.
    /// </remarks>
    public System.Xml.Schema.XmlSchemaSet? GetCompiledSchemas()
    {
        var text = this.XsdText;
        if (Volatile.Read(ref this.compiledSchemas) is not { } cached || !ReferenceEquals(cached.Item1, text))
            Volatile.Write(ref this.compiledSchemas, cached = Tuple.Create(text, CompileSchemas(text)));
        return cached.Item2;
    }

    private static System.Xml.Schema.XmlSchemaSet? CompileSchemas(string xsdText)
    {
        try
        {
            var set = new System.Xml.Schema.XmlSchemaSet();
            // One CREATE may carry several schema documents back to back, so
            // the text is read as a fragment and each root added in turn.
            var settings = new System.Xml.XmlReaderSettings { ConformanceLevel = System.Xml.ConformanceLevel.Fragment };
            using var reader = System.Xml.XmlReader.Create(new System.IO.StringReader(xsdText), settings);
            _ = reader.Read();
            var unread = false;
            while (!reader.EOF)
            {
                if (reader.NodeType != System.Xml.XmlNodeType.Element)
                {
                    _ = reader.Read();
                    continue;
                }
                if (ReadSchemaDocument(reader) is { } schema)
                    _ = set.Add(schema);
                else
                    unread = true;
            }

            // An empty collection declares nothing, so validates nothing.
            if (set.Count == 0 && unread)
                return null;
            set.Compile();
            return set;
        }
        catch (Exception e) when (e is System.Xml.XmlException or System.Xml.Schema.XmlSchemaException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private const string XsdNamespace = "http://www.w3.org/2001/XMLSchema";

    /// <summary>
    /// The schema documents <paramref name="text"/> holds, for a <c>CREATE</c>
    /// or an <c>ALTER … ADD</c>: text holding an element that is no
    /// <c>xsd:schema</c> document, or characters outside one, is Msg 2378,
    /// where nothing but blanks, comments and processing instructions is an
    /// empty collection (probed 2026-10-21 and 2026-12-27 against SQL Server
    /// 2025 for both statements). Null when the
    /// object model can't read a schema document there, which the compile
    /// checks refuse as real does.
    /// </summary>
    public static List<System.Xml.Schema.XmlSchema>? ReadSchemaDocuments(string text)
    {
        var documents = new List<System.Xml.Schema.XmlSchema>();
        try
        {
            var settings = new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment };
            using var reader = XmlReader.Create(new System.IO.StringReader(text), settings);
            _ = reader.Read();
            while (!reader.EOF)
            {
                if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
                    throw SimulatedSqlException.XmlSchemaDocumentExpected();
                if (reader.NodeType != XmlNodeType.Element)
                {
                    _ = reader.Read();
                    continue;
                }
                if (reader.NamespaceURI != XsdNamespace || reader.LocalName != "schema")
                    throw SimulatedSqlException.XmlSchemaDocumentExpected();
                if (ReadSchemaDocument(reader) is { } schema)
                    documents.Add(schema);
            }
        }
        catch (XmlException)
        {
            throw SimulatedSqlException.XmlSchemaDocumentExpected();
        }
        catch (System.Xml.Schema.XmlSchemaException)
        {
            return null;
        }
        return documents;
    }

    /// <summary>
    /// Checks the schema documents an <c>ALTER … ADD</c> brings
    /// (<see cref="ReadSchemaDocuments"/>): a global element, type or
    /// attribute this collection already declares in the same namespace is
    /// Msg 6310.
    /// </summary>
    public void RejectRedeclaredComponents(string addedText)
    {
        if (ReadSchemaDocuments(addedText) is not { } added)
            return;

        var existing = this.GetCompiledSchemas();
        if (existing is null)
            return;
        foreach (var schema in added)
        {
            var targetNamespace = schema.TargetNamespace ?? string.Empty;
            foreach (var item in schema.Items)
            {
                var (componentName, kind, table) = item switch
                {
                    System.Xml.Schema.XmlSchemaElement element => (element.Name, "ELEMENT", existing.GlobalElements),
                    System.Xml.Schema.XmlSchemaAttribute attribute => (attribute.Name, "ATTRIBUTE", existing.GlobalAttributes),
                    System.Xml.Schema.XmlSchemaType type => (type.Name, "TYPE", existing.GlobalTypes),
                    _ => (null, string.Empty, null),
                };
                if (componentName is not null && table!.Contains(new XmlQualifiedName(componentName, targetNamespace)))
                    throw SimulatedSqlException.XmlSchemaComponentExists(targetNamespace, componentName, kind);
            }
        }
    }

    /// <summary>
    /// Scans the (possibly multi-document) XSD text for element declarations
    /// and returns the names none of them declares more than once. A text the
    /// reader can't get through yields an empty set — the untyped behavior,
    /// which is what the simulator did before it read the XSD at all.
    /// </summary>
    private static FrozenSet<string> ReadSingletonElementNames(string xsdText)
    {
        var singleton = new HashSet<string>(StringComparer.Ordinal);
        var plural = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            using var reader = CreateFragmentReader(xsdText);
            while (reader.Read())
            {
                // Depth 0 is an `xsd:schema`, depth 1 its global declarations;
                // an occurrence constraint only exists from depth 2 down.
                if (reader.NodeType != XmlNodeType.Element || reader.Depth < 2
                    || reader.LocalName != "element" || reader.NamespaceURI != XsdNamespace)
                {
                    continue;
                }

                var name = reader.GetAttribute("name") ?? LocalPart(reader.GetAttribute("ref"));
                if (name is null)
                    continue;
                if (reader.GetAttribute("maxOccurs") is { } maxOccurs && maxOccurs != "1")
                    _ = plural.Add(name);
                else
                    _ = singleton.Add(name);
            }
        }
        catch (XmlException)
        {
            return [];
        }

        singleton.ExceptWith(plural);
        return singleton.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Scans the (possibly multi-document) XSD text and returns the element
    /// names every declaration gives simply-typed content. Two passes over the
    /// same text: the first collects the named <c>xsd:simpleType</c> names a
    /// <c>type</c> attribute can point at, the second classifies each element
    /// declaration. A text the reader can't get through yields an empty set —
    /// the untyped behavior.
    /// </summary>
    private static FrozenSet<string> ReadSimpleContentElementNames(string xsdText)
    {
        var simple = new HashSet<string>(StringComparer.Ordinal);
        var complex = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            var simpleTypeNames = ReadNamedSimpleTypeNames(xsdText);
            using var reader = CreateFragmentReader(xsdText);

            // Set while the reader sits on an element declaration that named no
            // type: its content model is whatever its own first child says, so
            // the classification waits one step.
            string? awaitingInlineType = null;
            var awaitingDepth = -1;
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != XsdNamespace)
                    continue;

                if (awaitingInlineType is { } pending)
                {
                    _ = (reader.Depth == awaitingDepth + 1 && reader.LocalName == "simpleType" ? simple : complex).Add(pending);
                    awaitingInlineType = null;
                }

                if (reader.LocalName != "element")
                    continue;
                var name = reader.GetAttribute("name") ?? LocalPart(reader.GetAttribute("ref"));
                if (name is null)
                    continue;

                if (reader.GetAttribute("type") is { } declaredType)
                {
                    var prefix = declaredType.Contains(':', StringComparison.Ordinal)
                        ? declaredType[..declaredType.IndexOf(':', StringComparison.Ordinal)]
                        : string.Empty;
                    var isSimple = reader.LookupNamespace(prefix) == XsdNamespace
                        || simpleTypeNames.Contains(LocalPart(declaredType)!);
                    _ = (isSimple ? simple : complex).Add(name);
                }
                else if (reader.IsEmptyElement)
                {
                    // No type and no content model is xsd:anyType — complex.
                    _ = complex.Add(name);
                }
                else
                {
                    awaitingInlineType = name;
                    awaitingDepth = reader.Depth;
                }
            }

            if (awaitingInlineType is { } trailing)
                _ = complex.Add(trailing);
        }
        catch (XmlException)
        {
            return [];
        }

        simple.ExceptWith(complex);
        return simple.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The names of the <c>xsd:simpleType</c> declarations in
    /// <paramref name="xsdText"/> — the types an element's <c>type</c>
    /// attribute can name and still hold a value.
    /// </summary>
    private static HashSet<string> ReadNamedSimpleTypeNames(string xsdText)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        using var reader = CreateFragmentReader(xsdText);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element
                && reader.NamespaceURI == XsdNamespace
                && reader.LocalName == "simpleType"
                && reader.GetAttribute("name") is { } name)
            {
                _ = names.Add(name);
            }
        }

        return names;
    }

    /// <summary>
    /// A reader over the collection's stored text, which holds one schema
    /// document per target namespace concatenated — a fragment, not a document.
    /// </summary>
    private static XmlReader CreateFragmentReader(string xsdText) =>
        XmlReader.Create(
            new StringReader(xsdText),
            new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment, DtdProcessing = DtdProcessing.Prohibit });

    private static string? LocalPart(string? qualifiedName) =>
        qualifiedName?[(qualifiedName.IndexOf(':', StringComparison.Ordinal) + 1)..];
}
