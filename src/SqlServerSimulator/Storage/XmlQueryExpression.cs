using System.Globalization;
using System.Xml;
using System.Xml.XPath;

namespace SqlServerSimulator.Storage;

/// <summary>
/// Static cardinality of an XQuery subexpression. SQL Server types a path off
/// its shape alone and refuses a value comparison — or a <c>.value()</c> — whose
/// operand isn't statically at most one item, so the cardinality has to be
/// carried through the compiled tree rather than measured per instance.
/// </summary>
internal enum XmlOccurrence
{
    /// <summary>Exactly one item — a literal, the context item, <c>string(…)</c>.</summary>
    ExactlyOne,

    /// <summary>At most one item — an attribute step, a positionally filtered step.</summary>
    ZeroOrOne,

    /// <summary>Any number of items — an element / <c>text()</c> step.</summary>
    Many,

    /// <summary>
    /// At least one item — a comma sequence of single items (<c>(1, 2)</c>),
    /// which real writes <c>+</c>. Plural like <see cref="Many"/> everywhere
    /// but the notation.
    /// </summary>
    OneOrMore,
}

/// <summary>
/// Static item kind of an XQuery subexpression. It decides what a predicate
/// written over it <em>means</em> (numeric = positional, boolean = filter,
/// node = existence, anything else = Msg 2203) and whether a comparison's two
/// operands are type-compatible at all (Msg 2234).
/// </summary>
internal enum XmlStaticKind
{
    /// <summary>Nodes, which atomize to <c>xdt:untypedAtomic</c>.</summary>
    Node,

    /// <summary>Already-atomized untyped values (<c>data(…)</c>).</summary>
    Untyped,

    /// <summary><c>xs:string</c>.</summary>
    String,

    /// <summary><c>xs:integer</c> / <c>xs:decimal</c> / <c>xs:double</c>.</summary>
    Number,

    /// <summary><c>xs:boolean</c>.</summary>
    Boolean,
}

/// <summary>
/// An atomized node value. Untyped XML atomizes to <c>xdt:untypedAtomic</c>,
/// which takes its comparison type from the <em>other</em> operand — the rule
/// that makes <c>[@x=1]</c> a numeric comparison (so <c>"01"</c> matches) while
/// <c>[@x="1"]</c> is a string one (so it doesn't).
/// </summary>
internal sealed class XmlUntypedAtomic(string text)
{
    /// <summary>The node's string value.</summary>
    public readonly string Text = text;

    public override string ToString() => this.Text;
}

/// <summary>
/// The <c>$</c>-variable bindings live for one evaluation of one compiled
/// expression. A compiled tree is shared across rows and sessions, so a
/// binding can't live on the tree; it lives here, reached through the
/// evaluation frame, and each <c>for</c> / <c>let</c> / quantified binding owns
/// a slot the parser assigned it.
/// </summary>
internal sealed class XmlVariableScope
{
    private List<object>?[] slots = [];

    /// <summary>The sequence bound to <paramref name="slot"/>.</summary>
    public List<object> Read(int slot) => this.slots[slot]!;

    /// <summary>Binds <paramref name="value"/> to <paramref name="slot"/>.</summary>
    public void Write(int slot, List<object> value)
    {
        if (slot >= this.slots.Length)
            Array.Resize(ref this.slots, slot + 4);
        this.slots[slot] = value;
    }
}

/// <summary>
/// One evaluation frame: the context item plus its position within the
/// sequence the enclosing step produced, which <c>position()</c> / <c>last()</c>
/// and a positional predicate read, and the variable bindings in scope.
/// </summary>
internal readonly struct XmlQueryFrame(XPathNavigator context, int position, int size, XmlVariableScope? variables = null)
{
    /// <summary>The context item.</summary>
    public readonly XPathNavigator Context = context;

    /// <summary>1-based position of <see cref="Context"/> in its sequence.</summary>
    public readonly int Position = position;

    /// <summary>Length of the sequence <see cref="Context"/> came from.</summary>
    public readonly int Size = size;

    /// <summary>
    /// The bindings in scope, allocated by the outermost binding construct and
    /// shared by every frame below it; null while no variable is bound.
    /// </summary>
    public readonly XmlVariableScope? Variables = variables;
}

/// <summary>
/// A compiled XQuery subexpression. Every node carries the static kind and
/// cardinality SQL Server's own compiler derives, so the diagnostics that are
/// static on real (Msg 2203 / 2234 / 2389) fire while the statement parses
/// rather than per row.
/// </summary>
internal abstract class XmlQueryExpr(XmlStaticKind kind, XmlOccurrence occurrence, string typeName, bool constructed = false)
{
    /// <summary>Static item kind.</summary>
    public readonly XmlStaticKind Kind = kind;

    /// <summary>Static cardinality.</summary>
    public readonly XmlOccurrence Occurrence = occurrence;

    /// <summary>Atomized type name, without an occurrence indicator.</summary>
    public readonly string TypeName = typeName;

    /// <summary>
    /// Whether the expression's result may hold a node a constructor built.
    /// Real treats constructed XML as opaque: it can be returned, nested in
    /// another constructor, tested for existence or read as a condition, and
    /// every other operation over it — a path step, a predicate, a function,
    /// atomization, a binding — is Msg 2373 naming that operation.
    /// </summary>
    public readonly bool Constructed = constructed;

    /// <summary>
    /// The namespace bindings the query's prolog declared, set on the root of
    /// a compiled read-method expression; <c>.query()</c> serializes its result
    /// under them.
    /// </summary>
    public XmlProlog? Prolog;

    /// <summary>
    /// Whether real types the expression as attribute nodes alone, which a
    /// <c>.query()</c> can't return (Msg 2396).
    /// </summary>
    public bool IsAttributeOnly => this.Kind == XmlStaticKind.Node && this.NodeTypeBase().StartsWith("attribute(", StringComparison.Ordinal);

    /// <summary>
    /// The kind the expression's items have once atomized: a node sequence's
    /// is its schema type's — a path to an <c>xs:decimal</c> element compares
    /// as a number — or untyped for untyped XML.
    /// </summary>
    public XmlStaticKind AtomizedKind() =>
        this.Kind != XmlStaticKind.Node ? this.Kind
        : this.TypeName.StartsWith("xs:", StringComparison.Ordinal) && XmlAtomicTypes.Resolve(this.TypeName[3..]) is { } type ? XmlAtomicTypes.KindOf(type)
        : XmlStaticKind.Untyped;

    /// <summary>
    /// Appends this expression's result sequence to <paramref name="results"/>.
    /// Every nested expression evaluates through here, so a tree deeper than
    /// the thread's stack allows is real's Msg 8631 rather than the process's
    /// end — evaluating takes more stack per level than parsing did.
    /// </summary>
    public void Evaluate(in XmlQueryFrame frame, List<object> results)
    {
        Parser.Expression.EnsureParseStack();
        this.EvaluateCore(frame, results);
    }

    /// <summary>Appends this expression's result sequence to <paramref name="results"/>.</summary>
    protected abstract void EvaluateCore(in XmlQueryFrame frame, List<object> results);

    /// <summary>Evaluates into a fresh list.</summary>
    public List<object> Evaluate(in XmlQueryFrame frame)
    {
        var results = new List<object>();
        this.Evaluate(frame, results);
        return results;
    }

    /// <summary>
    /// Real's static-type notation for the <em>atomized</em> form — what the
    /// value-comparison and atomic-argument diagnostics quote
    /// (<c>xdt:untypedAtomic *</c>).
    /// </summary>
    public string AtomizedTypeName() => this.TypeName == "empty" ? this.TypeName : (this.AtomizedDisplay() ?? this.TypeName) + OccurrenceSuffix(this.AtomizesToList() ? XmlOccurrence.Many : this.Occurrence);

    /// <summary>Whether the nodes are of a list type, so atomizing them yields a sequence however few they are.</summary>
    public virtual bool AtomizesToList() => false;

    /// <summary>The atomized type's name where the diagnostics write one other than <see cref="TypeName"/>, a user-derived simple type's.</summary>
    public virtual string? AtomizedDisplay() => null;

    /// <summary>
    /// Real's static-type notation without atomization — what a diagnostic over
    /// an <c>item()</c>-typed parameter quotes (<c>element(b,xdt:untyped) *</c>).
    /// </summary>
    public string NodeTypeName() => this.TypeName == "empty" ? this.TypeName : this.NodeTypeBase() + OccurrenceSuffix(this.Occurrence);

    /// <summary>The un-suffixed node-form type name; only paths have one of their own.</summary>
    public virtual string NodeTypeBase() => this.TypeName;

    /// <summary>What the receiver's schema collection types the expression's nodes as, or null where it doesn't.</summary>
    public virtual XmlSchemaPathType? SchemaPathType() => null;

    /// <summary>The occurrence indicator real appends to a static type name.</summary>
    internal static string OccurrenceSuffix(XmlOccurrence occurrence) => occurrence switch
    {
        XmlOccurrence.ExactlyOne => string.Empty,
        XmlOccurrence.ZeroOrOne => " ?",
        XmlOccurrence.OneOrMore => " +",
        _ => " *",
    };

    /// <summary>Whether <paramref name="occurrence"/> admits more than one item.</summary>
    internal static bool IsPlural(XmlOccurrence occurrence) => occurrence >= XmlOccurrence.Many;

    /// <summary>Cardinality of a path whose two halves have the given cardinalities.</summary>
    internal static XmlOccurrence Combine(XmlOccurrence left, XmlOccurrence right) =>
        IsPlural(left) || IsPlural(right)
            ? left is XmlOccurrence.ExactlyOne or XmlOccurrence.OneOrMore && right is XmlOccurrence.ExactlyOne or XmlOccurrence.OneOrMore
                ? XmlOccurrence.OneOrMore
                : XmlOccurrence.Many
            : left == XmlOccurrence.ZeroOrOne || right == XmlOccurrence.ZeroOrOne
                ? XmlOccurrence.ZeroOrOne
                : XmlOccurrence.ExactlyOne;
}

/// <summary>
/// Marks a namespace declaration a constructor took from the prolog rather
/// than writing it, as an annotation on the declaring attribute.
/// </summary>
internal sealed class XmlPrologDeclaration
{
    /// <summary>The one instance.</summary>
    public static readonly XmlPrologDeclaration Instance = new();

    private XmlPrologDeclaration()
    {
    }
}

/// <summary>The namespace bindings an XQuery prolog declared, and whether the expression is typed.</summary>
internal sealed class XmlProlog(string? defaultElementNamespace, Dictionary<string, string> prefixes, bool typed)
{
    /// <summary>
    /// Whether the expression compiled against a schema collection, under
    /// which an element marked <c>xsi:nil</c> has no value at all.
    /// </summary>
    public readonly bool Typed = typed;

    /// <summary>The <c>declare default element namespace</c> URI, or null.</summary>
    public readonly string? DefaultElementNamespace = defaultElementNamespace;

    /// <summary>Each <c>declare namespace</c> prefix and the URI it binds.</summary>
    public readonly Dictionary<string, string> Prefixes = prefixes;
}

/// <summary>A literal or otherwise constant single item.</summary>
internal sealed class XmlLiteralExpr(object value, XmlStaticKind kind, string typeName, bool signed = false)
    : XmlQueryExpr(kind, XmlOccurrence.ExactlyOne, typeName)
{
    /// <summary>
    /// Whether a unary <c>+</c> was written ahead of the literal, which makes
    /// it a computed value to the static types — a positional predicate of
    /// <c>+1</c> doesn't narrow (probed 2026-10-20 against SQL Server 2025).
    /// </summary>
    public readonly bool Signed = signed;

    /// <summary>
    /// The literal item. Public so the compiler can read a written string back
    /// out — the argument of a <c>sql:</c> accessor is a name, not a value.
    /// </summary>
    public readonly object Value = value;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results) => results.Add(this.Value);
}

/// <summary>
/// The context item, <c>.</c> — atomizing as <paramref name="typeName"/> inside
/// a predicate on a simply typed step, else untyped — and carrying
/// <paramref name="schemaType"/>, what a typed receiver's collection types it
/// as, and written as <paramref name="display"/> where a user-derived type
/// names it.
/// </summary>
internal sealed class XmlContextItemExpr(string? typeName = null, XmlSchemaPathType? schemaType = null, string? display = null) : XmlQueryExpr(XmlStaticKind.Node, XmlOccurrence.ExactlyOne, typeName ?? "xdt:untypedAtomic")
{
    private readonly XmlSchemaPathType? schemaType = schemaType;

    private readonly string? display = display;

    public override string? AtomizedDisplay() => this.display;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results) => results.Add(frame.Context.Clone());

    public override XmlSchemaPathType? SchemaPathType() => this.schemaType;

    public override string NodeTypeBase() =>
        "document { (element(*,xdt:untyped) ? & text ? & comment ? & processing-instruction ?) * }";
}

/// <summary>
/// A parenthesized sequence, <c>(a, b)</c> — <c>()</c> included, which real
/// types as <c>empty</c>.
/// </summary>
internal sealed class XmlSequenceExpr(XmlQueryExpr[] items)
    : XmlQueryExpr(
        KindOf(NonEmpty(items)),
        NonEmpty(items) switch
        {
            [] => XmlOccurrence.ZeroOrOne,
            [var only] => only.Occurrence,
            var typed => Array.TrueForAll(typed, item => item.Occurrence is XmlOccurrence.ExactlyOne or XmlOccurrence.OneOrMore) ? XmlOccurrence.OneOrMore : XmlOccurrence.Many,
        },
        NonEmpty(items) switch { [] => "empty", [var only] => only.TypeName, var typed when typed[0].Kind != XmlStaticKind.Node => SharedTypeName(typed), _ => "xdt:untypedAtomic" },
        Array.Exists(items, item => item.Constructed))
{
    /// <summary>The items a sequence's static type reads: the written ones but the empty sequences, which add nothing.</summary>
    private static XmlQueryExpr[] NonEmpty(XmlQueryExpr[] items) =>
        Array.Exists(items, static item => item is XmlSequenceExpr { IsEmpty: true }) ? Array.FindAll(items, static item => item is not XmlSequenceExpr { IsEmpty: true }) : items;

    private static XmlStaticKind KindOf(XmlQueryExpr[] typed) =>
        typed.Length == 1 ? typed[0].Kind : typed.Length > 1 && typed[0].Kind != XmlStaticKind.Node ? typed[0].Kind : XmlStaticKind.Node;

    /// <summary>
    /// The atomic type a sequence of atomics reports: the one they share, or
    /// real's <c>xdt:anyAtomicType</c> when they differ.
    /// </summary>
    private static string SharedTypeName(XmlQueryExpr[] items) =>
        Array.TrueForAll(items, item => item.TypeName == items[0].TypeName) ? items[0].TypeName : "xdt:anyAtomicType";

    /// <summary>Whether this is the empty sequence <c>()</c> as written.</summary>
    public bool IsEmpty => this.Items.Length == 0;

    /// <summary>The items as written.</summary>
    public readonly XmlQueryExpr[] Items = items;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        foreach (var item in this.Items)
            item.Evaluate(frame, results);
    }

    public override string NodeTypeBase() => this.Items.Length switch
    {
        1 => this.Items[0].NodeTypeBase(),
        > 1 when Array.TrueForAll(this.Items, item => item.IsAttributeOnly) => "attribute(*,xdt:untypedAtomic)",
        _ => base.NodeTypeBase(),
    };
}

/// <summary>
/// A source expression narrowed by one or more predicates —
/// <c>(…)[1]</c>, <c>string(.)[1]</c>. A step's own predicates live on
/// <see cref="XmlStep"/> instead, since they need the step's per-context
/// sequence for <c>position()</c>.
/// </summary>
internal sealed class XmlFilterExpr(XmlQueryExpr source, XmlQueryExpr[] predicates)
    : XmlQueryExpr(source.Kind, XmlStep.Narrow(source.Occurrence, predicates), source.TypeName)
{
    private readonly XmlQueryExpr source = source;
    private readonly XmlQueryExpr[] predicates = predicates;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var items = this.source.Evaluate(frame);
        XmlStep.ApplyPredicates(items, this.predicates, results, frame.Variables);
    }

    public override string NodeTypeBase() => this.source.NodeTypeBase();

    public override XmlSchemaPathType? SchemaPathType() => this.source.SchemaPathType();

    public override string? AtomizedDisplay() => this.source.AtomizedDisplay();

    public override bool AtomizesToList() => this.source.AtomizesToList();
}

/// <summary>The document root of the instance being queried — an absolute path's start.</summary>
internal sealed class XmlRootExpr() : XmlQueryExpr(XmlStaticKind.Node, XmlOccurrence.ExactlyOne, "xdt:untypedAtomic")
{
    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var root = frame.Context.Clone();
        root.MoveToRoot();
        results.Add(root);
    }
}

/// <summary>A path expression: an optional start expression followed by location steps.</summary>
internal sealed class XmlPathExpr(XmlQueryExpr start, XmlStep[] steps)
    : XmlQueryExpr(XmlStaticKind.Node, PathOccurrence(start, steps), steps.Length > 0 && steps[^1].TypeName is { } typed ? typed : "xdt:untypedAtomic")
{
    private readonly XmlQueryExpr start = start;
    private readonly XmlStep[] steps = steps;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var current = this.start.Evaluate(frame);
        foreach (var step in this.steps)
        {
            var next = new List<object>();
            step.Evaluate(current, next, frame.Variables);
            current = next;
        }
        results.AddRange(current);
    }

    public override string NodeTypeBase() =>
        this.steps.Length == 0 ? this.start.NodeTypeBase() : this.steps[^1].NodeTypeBase();

    public override XmlSchemaPathType? SchemaPathType() =>
        this.steps.Length == 0 ? this.start.SchemaPathType() : this.steps[^1].SchemaType;

    public override string? AtomizedDisplay() =>
        this.steps.Length == 0 ? this.start.AtomizedDisplay() : this.steps[^1].AtomizedDisplay;

    public override bool AtomizesToList() => this.steps.Length == 0 ? this.start.AtomizesToList() : this.steps[^1].AtomizesToList;

    private static XmlOccurrence PathOccurrence(XmlQueryExpr start, XmlStep[] steps)
    {
        var occurrence = start.Occurrence;
        foreach (var step in steps)
            occurrence = Combine(occurrence, step.Occurrence);
        return occurrence;
    }
}

/// <summary>Which nodes a step's axis reaches from its context node.</summary>
internal enum XmlAxis
{
    /// <summary><c>child::</c> — the default axis.</summary>
    Child,

    /// <summary><c>attribute::</c>, written <c>@</c>.</summary>
    Attribute,

    /// <summary><c>self::</c>.</summary>
    Self,

    /// <summary><c>parent::</c>, written <c>..</c>.</summary>
    Parent,

    /// <summary><c>descendant::</c>.</summary>
    Descendant,

    /// <summary><c>descendant-or-self::</c>, the expansion of <c>//</c>.</summary>
    DescendantOrSelf,
}

/// <summary>What a step's node test matches.</summary>
internal enum XmlNodeTestKind
{
    /// <summary>A (possibly namespace-qualified) name.</summary>
    Name,

    /// <summary><c>*</c> — any node of the axis's principal kind.</summary>
    Wildcard,

    /// <summary><c>*:local</c> — the local name in any namespace.</summary>
    AnyNamespace,

    /// <summary><c>prefix:*</c> — any local name in the prefix's namespace.</summary>
    AnyLocalName,

    /// <summary><c>text()</c>.</summary>
    Text,

    /// <summary><c>node()</c>.</summary>
    Node,

    /// <summary><c>comment()</c>.</summary>
    Comment,

    /// <summary><c>processing-instruction()</c>.</summary>
    ProcessingInstruction,
}

/// <summary>
/// One location step: axis, node test and predicates. Predicates run against
/// the sequence the axis produced <em>per context node</em>, which is what makes
/// <c>a[1]</c> the first <c>a</c> under each parent rather than the first
/// overall.
/// </summary>
internal sealed class XmlStep(
    XmlAxis axis,
    XmlNodeTestKind testKind,
    string localName,
    string namespaceUri,
    XmlQueryExpr[] predicates,
    bool schemaSingleton = false,
    string? typeName = null)
{
    /// <summary>
    /// The <c>xs:</c> type the receiver's schema collection declares the named
    /// element or attribute with, or null when it is untyped.
    /// </summary>
    public readonly string? TypeName = typeName;

    /// <summary>The element declarations the step's nodes may carry, or null where the collection doesn't type them.</summary>
    public XmlSchemaPathType? SchemaType;

    /// <summary>
    /// The atomized type's name where it isn't <see cref="TypeName"/> — a
    /// user-derived simple type's own, or <c>&lt;anonymous&gt;</c> — which the
    /// diagnostics quote while the primitive decides the semantics.
    /// </summary>
    public string? AtomizedDisplay;

    /// <summary>The type the step's node notation writes, where the collection settles one (<c>t{urn:t}:MyInt</c>, <c>#anonymous</c>).</summary>
    public string? NodeTypeNotation;

    /// <summary>Whether the step's elements are of a list type, each atomizing into a sequence of <see cref="TypeName"/> items.</summary>
    public bool AtomizesToList;

    /// <summary>
    /// A name test's name as real's static types write it — under the prefix
    /// the query binds its namespace to (<c>t{urn:t}:a</c>) — or null for the
    /// bare local name.
    /// </summary>
    public string? NotationName;

    /// <summary>The step's axis.</summary>
    public readonly XmlAxis Axis = axis;
    /// <summary>What the node test matches.</summary>
    public readonly XmlNodeTestKind TestKind = testKind;
    /// <summary>The name test's local name; empty for the other tests.</summary>
    public readonly string LocalName = localName;
    /// <summary>The name test's namespace URI; empty for no namespace and for the other tests.</summary>
    public readonly string NamespaceUri = namespaceUri;
    private readonly XmlQueryExpr[] predicates = predicates;

    /// <summary>
    /// Static cardinality this step contributes per context node. The
    /// constructor's <c>schemaSingleton</c> flag is set when the receiver is
    /// bound to an XML schema collection that declares this element name at
    /// most once, which is how real narrows a named child step it would
    /// otherwise type plural — see
    /// <c>XmlSchemaCollection.SingletonElementNames</c>.
    /// </summary>
    public readonly XmlOccurrence Occurrence = Narrow(
        axis switch
        {
            XmlAxis.Attribute => testKind == XmlNodeTestKind.Name ? XmlOccurrence.ZeroOrOne : XmlOccurrence.Many,
            XmlAxis.Parent => XmlOccurrence.ZeroOrOne,
            XmlAxis.Self => XmlOccurrence.ZeroOrOne,
            XmlAxis.Child when testKind == XmlNodeTestKind.Name && schemaSingleton => XmlOccurrence.ZeroOrOne,
            _ => XmlOccurrence.Many,
        },
        predicates);

    /// <summary>
    /// A literal position or <c>last()</c> narrows a sequence to at most one
    /// item; a filtering predicate doesn't, which is why <c>/r/a[@x="1"]</c>
    /// is still <c>*</c> on real while <c>(/r/a)[1]</c> is <c>?</c>, and
    /// neither does a computed position — <c>last() - 1</c>, <c>+1</c>, a
    /// cast or a function's (probed 2026-10-20 against SQL Server 2025).
    /// </summary>
    public static XmlOccurrence Narrow(XmlOccurrence occurrence, XmlQueryExpr[] predicates)
    {
        foreach (var predicate in predicates)
        {
            if (predicate is XmlLiteralExpr { Kind: XmlStaticKind.Number, Signed: false } or XmlFunctionCallExpr { IsLast: true })
                return XmlOccurrence.ZeroOrOne;
        }
        return occurrence;
    }

    /// <summary>Real's static-type notation for what this step selects.</summary>
    public string NodeTypeBase() => this.TestKind switch
    {
        XmlNodeTestKind.Comment => "comment",
        XmlNodeTestKind.Node => "node()",
        XmlNodeTestKind.ProcessingInstruction => "processing-instruction",
        XmlNodeTestKind.Text => "text",
        XmlNodeTestKind.Wildcard or XmlNodeTestKind.AnyNamespace or XmlNodeTestKind.AnyLocalName => this.Axis == XmlAxis.Attribute
            ? "attribute(*,xdt:untypedAtomic)"
            : "element(*,xdt:untyped)",
        _ => this.Axis == XmlAxis.Attribute
            ? $"attribute({this.NotationName ?? this.LocalName},{this.NodeTypeNotation ?? this.TypeName ?? "xdt:untypedAtomic"})"
            : $"element({this.NotationName ?? this.LocalName},{this.NodeTypeNotation ?? this.TypeName ?? "xdt:untyped"})",
    };

    /// <summary>Runs the step over every item in <paramref name="context"/>.</summary>
    public void Evaluate(List<object> context, List<object> results, XmlVariableScope? variables)
    {
        var start = results.Count;
        var matched = new List<object>();
        foreach (var item in context)
        {
            if (item is not XPathNavigator node)
                continue;
            matched.Clear();
            this.Select(node, matched);
            if (this.predicates.Length == 0)
                results.AddRange(matched);
            else
                ApplyPredicates(matched, this.predicates, results, variables);
        }

        if (context.Count > 1)
            SortIntoDocumentOrder(results, start);
    }

    /// <summary>
    /// Puts a step's output in document order and drops repeats, which is what
    /// <c>/</c> does to the union of the per-context-node sequences. A single
    /// context node's axis output is already ordered and distinct, so only the
    /// multi-node case needs it, and two axes actually disturb it: the
    /// <c>descendant-or-self::node()</c> that <c>//</c> expands to puts a node
    /// and its own descendants in the same context, so the following step
    /// interleaves (<c>//b</c> would otherwise report a <c>b</c> child of the
    /// root ahead of one nested under an earlier sibling), and <c>..</c> reaches
    /// one parent once per child (<c>/r/a/..</c> is one <c>r</c>, not one per
    /// <c>a</c>).
    /// </summary>
    private static void SortIntoDocumentOrder(List<object> results, int start)
    {
        var count = results.Count - start;
        if (count < 2)
            return;

        // The common shape — a child or attribute step over an already-ordered
        // context — comes out ordered and distinct, so check before paying for
        // a sort whose comparisons each walk to a common ancestor.
        var ordered = true;
        for (var i = start + 1; i < results.Count; i++)
        {
            if (((XPathNavigator)results[i - 1]).ComparePosition((XPathNavigator)results[i]) != XmlNodeOrder.Before)
            {
                ordered = false;
                break;
            }
        }
        if (ordered)
            return;

        results.Sort(start, count, DocumentOrderComparer.Instance);
        var write = start + 1;
        for (var read = start + 1; read < results.Count; read++)
        {
            if (!((XPathNavigator)results[write - 1]).IsSamePosition((XPathNavigator)results[read]))
                results[write++] = results[read];
        }
        results.RemoveRange(write, results.Count - write);
    }

    private sealed class DocumentOrderComparer : IComparer<object>
    {
        public static readonly DocumentOrderComparer Instance = new();

        public int Compare(object? x, object? y) =>
            ((XPathNavigator)x!).ComparePosition((XPathNavigator)y!) switch
            {
                XmlNodeOrder.Before => -1,
                XmlNodeOrder.After => 1,
                _ => 0,
            };
    }

    /// <summary>
    /// Filters <paramref name="items"/> through <paramref name="predicates"/>
    /// in order, each seeing the sequence the previous one left — so
    /// <c>[@x="1"][2]</c> takes the second match while <c>[2][@x="1"]</c> tests
    /// the second item.
    /// </summary>
    public static void ApplyPredicates(List<object> items, XmlQueryExpr[] predicates, List<object> results, XmlVariableScope? variables)
    {
        var current = items;
        foreach (var predicate in predicates)
        {
            var kept = new List<object>();
            for (var i = 0; i < current.Count; i++)
            {
                var frame = new XmlQueryFrame(current[i] as XPathNavigator ?? EmptyNavigator, i + 1, current.Count, variables);
                if (XmlQueryValues.PredicateHolds(predicate, frame))
                    kept.Add(current[i]);
            }
            current = kept;
        }
        results.AddRange(current);
    }

    /// <summary>
    /// Stand-in context for a predicate over a non-node item: only
    /// <c>position()</c> / <c>last()</c> can be meaningful there, and both read
    /// the frame rather than the node.
    /// </summary>
    private static readonly XPathNavigator EmptyNavigator = new System.Xml.XmlDocument().CreateNavigator()!;

    private void Select(XPathNavigator node, List<object> matched)
    {
        switch (this.Axis)
        {
            case XmlAxis.Attribute:
                var attribute = node.Clone();
                if (!attribute.MoveToFirstAttribute())
                    return;
                do
                {
                    if (this.Matches(attribute))
                        matched.Add(attribute.Clone());
                }
                while (attribute.MoveToNextAttribute());
                return;
            case XmlAxis.Parent:
                var parent = node.Clone();
                if (parent.MoveToParent() && this.Matches(parent))
                    matched.Add(parent);
                return;
            case XmlAxis.Self:
                if (this.Matches(node))
                    matched.Add(node.Clone());
                return;
            case XmlAxis.Descendant:
            case XmlAxis.DescendantOrSelf:
                if (this.Axis == XmlAxis.DescendantOrSelf && this.Matches(node))
                    matched.Add(node.Clone());
                this.SelectDescendants(node, matched);
                return;
            default:
                var child = node.Clone();
                if (!child.MoveToFirstChild())
                    return;
                do
                {
                    if (this.Matches(child))
                        matched.Add(child.Clone());
                }
                while (child.MoveToNext());
                return;
        }
    }

    private void SelectDescendants(XPathNavigator node, List<object> matched)
    {
        var child = node.Clone();
        if (!child.MoveToFirstChild())
            return;
        do
        {
            if (this.Matches(child))
                matched.Add(child.Clone());
            this.SelectDescendants(child, matched);
        }
        while (child.MoveToNext());
    }

    private bool Matches(XPathNavigator node) => this.TestKind switch
    {
        XmlNodeTestKind.Comment => node.NodeType == XPathNodeType.Comment,
        XmlNodeTestKind.Node => true,
        XmlNodeTestKind.ProcessingInstruction => node.NodeType == XPathNodeType.ProcessingInstruction,
        XmlNodeTestKind.Text => node.NodeType is XPathNodeType.Text or XPathNodeType.SignificantWhitespace or XPathNodeType.Whitespace,
        XmlNodeTestKind.Wildcard => node.NodeType is XPathNodeType.Element or XPathNodeType.Attribute,
        XmlNodeTestKind.AnyNamespace => node.NodeType is XPathNodeType.Element or XPathNodeType.Attribute
            && string.Equals(node.LocalName, this.LocalName, StringComparison.Ordinal),
        XmlNodeTestKind.AnyLocalName => node.NodeType is XPathNodeType.Element or XPathNodeType.Attribute
            && string.Equals(node.NamespaceURI, this.NamespaceUri, StringComparison.Ordinal),
        _ => node.NodeType is XPathNodeType.Element or XPathNodeType.Attribute
            && string.Equals(node.LocalName, this.LocalName, StringComparison.Ordinal)
            && string.Equals(node.NamespaceURI, this.NamespaceUri, StringComparison.Ordinal),
    };
}

/// <summary>A general (<c>=</c> …) or value (<c>eq</c> …) comparison.</summary>
internal sealed class XmlComparisonExpr(XmlQueryExpr left, XmlQueryExpr right, string op, bool isValueComparison)
    : XmlQueryExpr(XmlStaticKind.Boolean, XmlOccurrence.ExactlyOne, "xs:boolean")
{
    private readonly XmlQueryExpr left = left;
    private readonly XmlQueryExpr right = right;
    private readonly string op = op;
    private readonly bool isValueComparison = isValueComparison;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var leftItems = this.left.Evaluate(frame);
        var rightItems = this.right.Evaluate(frame);

        // A value comparison over an empty operand answers the empty sequence,
        // which a predicate reads as no-match; a general comparison over one
        // answers false. Both surface as "not selected".
        if (this.isValueComparison && (leftItems.Count == 0 || rightItems.Count == 0))
            return;

        foreach (var leftItem in leftItems)
        {
            foreach (var rightItem in rightItems)
            {
                if (XmlQueryValues.CompareAtomic(XmlQueryValues.Atomize(leftItem), this.op, XmlQueryValues.Atomize(rightItem)))
                {
                    results.Add(true);
                    return;
                }
            }
        }
        results.Add(false);
    }
}

/// <summary><c>and</c> / <c>or</c> over effective boolean values.</summary>
internal sealed class XmlLogicalExpr(XmlQueryExpr left, XmlQueryExpr right, bool isAnd)
    : XmlQueryExpr(XmlStaticKind.Boolean, XmlOccurrence.ExactlyOne, "xs:boolean")
{
    private readonly XmlQueryExpr left = left;
    private readonly XmlQueryExpr right = right;
    private readonly bool isAnd = isAnd;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var leftValue = XmlQueryValues.EffectiveBoolean(this.left.Evaluate(frame));
        results.Add(this.isAnd
            ? leftValue && XmlQueryValues.EffectiveBoolean(this.right.Evaluate(frame))
            : leftValue || XmlQueryValues.EffectiveBoolean(this.right.Evaluate(frame)));
    }
}

/// <summary>
/// <c>+</c> / <c>-</c> / <c>*</c> / <c>div</c> / <c>mod</c>, and unary minus.
/// The static result type is XQuery's promotion of the operand types — an
/// untyped operand computes as <c>xs:double</c>, and <c>div</c> over two
/// integers is <c>xs:decimal</c> — which is what decides how the result
/// renders: <c>data(/r/z)[1] + 1</c> over <c>1234567</c> is <c>1.234568E6</c>
/// where <c>1234567 + 1</c> is <c>1234568</c> (probe-confirmed).
/// </summary>
internal sealed class XmlArithmeticExpr(XmlQueryExpr left, XmlQueryExpr? right, char op, string typeName)
    : XmlQueryExpr(XmlStaticKind.Number, Combine(left.Occurrence, right?.Occurrence ?? XmlOccurrence.ExactlyOne) is var o && IsPlural(o) ? XmlOccurrence.ZeroOrOne : o, typeName)
{
    private readonly XmlQueryExpr left = left;
    private readonly XmlQueryExpr? right = right;
    private readonly char op = op;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var leftItems = this.left.Evaluate(frame);
        if (leftItems.Count == 0)
            return;
        var exact = XmlExactDecimal.IsExactType(this.TypeName);
        if (this.right is null)
        {
            if (exact && XmlExactDecimal.TryOf(XmlQueryValues.Atomize(leftItems[0]), out var negated))
            {
                if (XmlExactDecimal.Item(-negated, this.TypeName) is { } item)
                    results.Add(item);
                return;
            }
            if (XmlQueryValues.SingleNumberOrNone(leftItems) is { } operand)
                results.Add(XmlAtomicTypes.Number(-operand, this.TypeName));
            return;
        }
        var rightItems = this.right.Evaluate(frame);
        if (rightItems.Count == 0)
            return;

        // An exact pair computes exactly, empty past the type's range.
        if (exact && XmlExactDecimal.TryOf(XmlQueryValues.Atomize(leftItems[0]), out var leftExact)
            && XmlExactDecimal.TryOf(XmlQueryValues.Atomize(rightItems[0]), out var rightExact))
        {
            if (XmlExactDecimal.Compute(leftExact, this.op, rightExact, this.TypeName == "xs:decimal") is { } computed
                && XmlExactDecimal.Item(computed, this.TypeName) is { } item)
            {
                results.Add(item);
            }
            return;
        }
        // An operand that won't convert to a number is the empty sequence
        // (probed 2026-10-20 against SQL Server 2025).
        if (XmlQueryValues.SingleNumberOrNone(leftItems) is not { } leftValue || XmlQueryValues.SingleNumberOrNone(rightItems) is not { } rightValue)
            return;
        var value = this.op switch
        {
            '*' => leftValue * rightValue,
            '+' => leftValue + rightValue,
            '-' => leftValue - rightValue,
            'm' => leftValue % rightValue,
            _ => leftValue / rightValue,
        };

        // Real computes xs:decimal in SQL Server's own numeric(38, s), whose
        // scale reduction leaves a quotient or a product six fractional
        // digits: `2 div 3` is 0.666666 (cut) and `1.23456789 * 1.1` is
        // 1.358025 (rounded), and a zero divisor is a dynamic error, which is
        // the empty sequence (all probe-confirmed).
        if (this.TypeName == "xs:decimal")
        {
            if (this.op == '/')
            {
                if (rightValue == 0)
                    return;
                value = XmlAtomicTypes.TruncateDigits(value, 6);
            }
            else if (this.op == '*')
            {
                value = DoubleDigitRounding.Round(value, 6, MidpointRounding.AwayFromZero);
            }
        }
        results.Add(XmlAtomicTypes.Number(value, this.TypeName));
    }
}

/// <summary>
/// One <c>for</c> / <c>let</c> / quantified binding: the slot the binding
/// construct writes per iteration and the static type its <c>$</c>-references
/// carry. A <c>for</c> binds one item at a time, so its variable is exactly one
/// item whatever the binding sequence's cardinality; a <c>let</c> binds the
/// whole sequence once and its variable carries that sequence's type as-is
/// (probe-confirmed: <c>let $i := /r/a return string($i)</c> is Msg 2389).
/// </summary>
internal sealed class XmlVariableBinding(string name, int slot, XmlQueryExpr source, bool perItem)
{
    /// <summary>The name as written, without the <c>$</c>.</summary>
    public readonly string Name = name;

    /// <summary>Index into the evaluation's <see cref="XmlVariableScope"/>.</summary>
    public readonly int Slot = slot;

    /// <summary>The binding sequence.</summary>
    public readonly XmlQueryExpr Source = source;

    /// <summary>Whether the binding iterates (<c>for</c>) rather than binding the whole sequence (<c>let</c>).</summary>
    public readonly bool PerItem = perItem;

    /// <summary>Static item kind a reference to this variable carries.</summary>
    public readonly XmlStaticKind Kind = source.Kind;

    /// <summary>Static cardinality a reference to this variable carries.</summary>
    public readonly XmlOccurrence Occurrence = perItem ? XmlOccurrence.ExactlyOne : source.Occurrence;

    /// <summary>Atomized type name a reference to this variable carries.</summary>
    public readonly string TypeName = source.TypeName;

    /// <summary>Un-suffixed node-form type name a reference to this variable carries.</summary>
    public readonly string NodeType = source.NodeTypeBase();

    /// <summary>What the receiver's schema collection types a reference's nodes as, or null where it doesn't.</summary>
    public readonly XmlSchemaPathType? SchemaType = source.SchemaPathType();

    /// <summary>The atomized type name a reference's diagnostics write, where it isn't <see cref="TypeName"/>.</summary>
    public readonly string? AtomizedDisplay = source.AtomizedDisplay();

    /// <summary>Whether a reference's nodes are of a list type.</summary>
    public readonly bool AtomizesToList = source.AtomizesToList();
}

/// <summary>
/// One <c>sql:variable("@v")</c> / <c>sql:column("c")</c> accessor an XML-DML
/// expression names: which of the two forms it is, the name it reads, and the
/// <see cref="XmlVariableScope"/> slot the value lands in before evaluation.
/// The SQL side owns the reading — the XQuery evaluator only sees the slot.
/// </summary>
internal sealed class XmlSqlAccessorRef(bool isColumn, string name, int slot)
{
    /// <summary>True for <c>sql:column</c>, false for <c>sql:variable</c>.</summary>
    public readonly bool IsColumn = isColumn;

    /// <summary>The column name, or the variable name with its <c>@</c> as written.</summary>
    public readonly string Name = name;

    /// <summary>Index into the evaluation's <see cref="XmlVariableScope"/>.</summary>
    public readonly int Slot = slot;
}

/// <summary>
/// Collects the <c>sql:</c> accessors one compiled expression names, handing
/// each a slot out of the compiling parser's own numbering. Passing one to the
/// compiler is what admits the accessors at all — a read method compiles
/// without one and keeps refusing them.
/// </summary>
internal sealed class XmlSqlAccessorScope(Func<bool, string, string?>? resolver = null)
{
    /// <summary>
    /// Validates one accessor while the expression compiles — true for a
    /// column — and answers the XQuery type its value will carry, or null to
    /// type it untyped. Supplied by the read methods, whose accessors real
    /// types by the SQL type; the <c>.modify()</c> value expression has none.
    /// </summary>
    public readonly Func<bool, string, string?>? Resolver = resolver;

    /// <summary>The accessors seen, in compile order.</summary>
    public readonly List<XmlSqlAccessorRef> Accessors = [];

    /// <summary>Records one accessor at <paramref name="slot"/>.</summary>
    public void Add(bool isColumn, string name, int slot) => this.Accessors.Add(new XmlSqlAccessorRef(isColumn, name, slot));
}

/// <summary>
/// A compiled <c>sql:</c> accessor: reads the sequence the SQL side bound to
/// its slot. Typed <c>xdt:untypedAtomic ?</c> — the value's own SQL type is
/// what real reports, and untyped is the reading that takes its meaning from
/// the other operand rather than refusing a comparison outright.
/// </summary>
internal sealed class XmlSqlAccessorExpr(int slot, XmlStaticKind kind = XmlStaticKind.Untyped, string? typeName = null)
    : XmlQueryExpr(kind, XmlOccurrence.ZeroOrOne, typeName ?? "xdt:untypedAtomic")
{
    private readonly int slot = slot;

    /// <summary>
    /// Whether the compile had no SQL type for the accessor, which then reads
    /// as untyped but takes no part in deciding an arithmetic result's type.
    /// </summary>
    public readonly bool TypeUnknown = typeName is null;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results) =>
        results.AddRange(frame.Variables!.Read(this.slot));
}

/// <summary>A <c>$</c>-variable reference, resolved to its binding at compile time.</summary>
internal sealed class XmlVariableRefExpr(XmlVariableBinding binding)
    : XmlQueryExpr(binding.Kind, binding.Occurrence, binding.TypeName)
{
    private readonly XmlVariableBinding binding = binding;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results) =>
        results.AddRange(frame.Variables!.Read(this.binding.Slot));

    public override string NodeTypeBase() => this.binding.NodeType;

    public override XmlSchemaPathType? SchemaPathType() => this.binding.SchemaType;

    public override string? AtomizedDisplay() => this.binding.AtomizedDisplay;

    public override bool AtomizesToList() => this.binding.AtomizesToList;
}

/// <summary>One <c>order by</c> item: its key expression and its direction.</summary>
internal sealed class XmlOrderSpec(XmlQueryExpr key, bool descending)
{
    /// <summary>The sort key, evaluated once per tuple.</summary>
    public readonly XmlQueryExpr Key = key;

    /// <summary>Whether the item carried <c>descending</c>.</summary>
    public readonly bool Descending = descending;

    /// <summary>
    /// Whether the key compares numerically. Real compares an untyped key by
    /// code point — <c>"10"</c> sorts before <c>"2"</c> — and only a key it
    /// types as a number numerically (probe-confirmed).
    /// </summary>
    public readonly bool Numeric = key.AtomizedKind() == XmlStaticKind.Number;
}

/// <summary>
/// One tuple the <c>for</c> / <c>let</c> clauses produced, held back until the
/// whole stream is known because an <c>order by</c> has to sort it.
/// </summary>
internal sealed class XmlFlworTuple(object?[] keys, List<object>[] bindings, int ordinal)
{
    /// <summary>The evaluated sort keys, one per <c>order by</c> item; null where the key was empty.</summary>
    public readonly object?[] Keys = keys;

    /// <summary>The bound sequences, one per binding, restored before the return clause runs.</summary>
    public readonly List<object>[] Bindings = bindings;

    /// <summary>Position in the unsorted stream, which keeps the sort stable.</summary>
    public readonly int Ordinal = ordinal;
}

/// <summary>
/// A FLWOR expression. The result keeps iteration order and every duplicate —
/// it is not folded into document order the way a path step's output is
/// (probe-confirmed: <c>for $i in /r/a return /r/b</c> answers the same
/// <c>b</c> once per <c>a</c>).
/// </summary>
internal sealed class XmlFlworExpr(
    XmlVariableBinding[] bindings,
    XmlQueryExpr? where,
    XmlOrderSpec[] orderBy,
    XmlQueryExpr body)
    : XmlQueryExpr(body.Kind, FlworOccurrence(bindings, body), body.TypeName, body.Constructed)
{
    private readonly XmlVariableBinding[] bindings = bindings;
    private readonly XmlQueryExpr? where = where;
    private readonly XmlOrderSpec[] orderBy = orderBy;
    private readonly XmlQueryExpr body = body;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var scope = frame.Variables ?? new XmlVariableScope();
        var inner = new XmlQueryFrame(frame.Context, frame.Position, frame.Size, scope);
        if (this.orderBy.Length == 0)
        {
            this.Bind(0, inner, scope, results, null);
            return;
        }

        var tuples = new List<XmlFlworTuple>();
        this.Bind(0, inner, scope, results, tuples);
        tuples.Sort(this.Compare);
        foreach (var tuple in tuples)
        {
            for (var i = 0; i < this.bindings.Length; i++)
                scope.Write(this.bindings[i].Slot, tuple.Bindings[i]);
            this.body.Evaluate(inner, results);
        }
    }

    public override string NodeTypeBase() => this.body.NodeTypeBase();

    /// <summary>
    /// Cardinality multiplies along the <c>for</c> bindings — each iterates —
    /// while a <c>let</c> binds once and a <c>where</c> doesn't narrow the
    /// static type (probe-confirmed).
    /// </summary>
    private static XmlOccurrence FlworOccurrence(XmlVariableBinding[] bindings, XmlQueryExpr body)
    {
        var occurrence = body.Occurrence;
        foreach (var binding in bindings)
        {
            if (binding.PerItem)
                occurrence = Combine(occurrence, binding.Source.Occurrence);
        }
        return occurrence;
    }

    /// <summary>
    /// Walks the binding clauses, producing one tuple per combination. With no
    /// <c>order by</c> the return clause runs inline; with one, the tuple is
    /// captured and the return clause waits for the sort.
    /// </summary>
    private void Bind(int index, in XmlQueryFrame frame, XmlVariableScope scope, List<object> results, List<XmlFlworTuple>? tuples)
    {
        if (index == this.bindings.Length)
        {
            if (this.where is not null && !XmlQueryValues.EffectiveBoolean(this.where.Evaluate(frame)))
                return;
            if (tuples is null)
            {
                this.body.Evaluate(frame, results);
                return;
            }

            var keys = new object?[this.orderBy.Length];
            for (var i = 0; i < this.orderBy.Length; i++)
            {
                var key = this.orderBy[i].Key.Evaluate(frame);
                keys[i] = key.Count == 0 ? null : XmlQueryValues.Atomize(key[0]);
            }
            var snapshot = new List<object>[this.bindings.Length];
            for (var i = 0; i < this.bindings.Length; i++)
                snapshot[i] = scope.Read(this.bindings[i].Slot);
            tuples.Add(new XmlFlworTuple(keys, snapshot, tuples.Count));
            return;
        }

        var binding = this.bindings[index];
        var items = binding.Source.Evaluate(frame);
        if (!binding.PerItem)
        {
            scope.Write(binding.Slot, items);
            this.Bind(index + 1, frame, scope, results, tuples);
            return;
        }
        foreach (var item in items)
        {
            scope.Write(binding.Slot, [item]);
            this.Bind(index + 1, frame, scope, results, tuples);
        }
    }

    /// <summary>
    /// Orders two tuples. An empty key sorts first ascending — real's default
    /// is <c>empty least</c>, and <c>descending</c> reverses the comparison so
    /// it lands last (probe-confirmed) — and the stream position breaks ties,
    /// which is what makes the sort stable.
    /// </summary>
    private int Compare(XmlFlworTuple left, XmlFlworTuple right)
    {
        for (var i = 0; i < this.orderBy.Length; i++)
        {
            var spec = this.orderBy[i];
            var comparison = CompareKeys(left.Keys[i], right.Keys[i], spec.Numeric);
            if (comparison != 0)
                return spec.Descending ? -comparison : comparison;
        }
        return left.Ordinal.CompareTo(right.Ordinal);
    }

    private static int CompareKeys(object? left, object? right, bool numeric) =>
        left is null || right is null
            ? left is null ? (right is null ? 0 : -1) : 1
            : numeric
                ? XmlQueryValues.ToNumber(left).CompareTo(XmlQueryValues.ToNumber(right))
                : string.CompareOrdinal(XmlQueryValues.StringValue(left), XmlQueryValues.StringValue(right));
}

/// <summary>
/// <c>some $v in … satisfies …</c> / <c>every $v in … satisfies …</c>. An empty
/// binding sequence makes <c>some</c> false and <c>every</c> true
/// (probe-confirmed).
/// </summary>
internal sealed class XmlQuantifiedExpr(XmlVariableBinding[] bindings, XmlQueryExpr satisfies, bool isEvery)
    : XmlQueryExpr(XmlStaticKind.Boolean, XmlOccurrence.ExactlyOne, "xs:boolean")
{
    private readonly XmlVariableBinding[] bindings = bindings;
    private readonly XmlQueryExpr satisfies = satisfies;
    private readonly bool isEvery = isEvery;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var scope = frame.Variables ?? new XmlVariableScope();
        var inner = new XmlQueryFrame(frame.Context, frame.Position, frame.Size, scope);
        results.Add(this.Test(0, inner, scope));
    }

    private bool Test(int index, in XmlQueryFrame frame, XmlVariableScope scope)
    {
        if (index == this.bindings.Length)
            return XmlQueryValues.EffectiveBoolean(this.satisfies.Evaluate(frame));

        var binding = this.bindings[index];
        foreach (var item in binding.Source.Evaluate(frame))
        {
            scope.Write(binding.Slot, [item]);

            // some stops at the first tuple that holds, every at the first that
            // doesn't; either way the decisive answer is the one to report.
            var held = this.Test(index + 1, frame, scope);
            if (held != this.isEvery)
                return held;
        }
        return this.isEvery;
    }
}

/// <summary><c>if (…) then … else …</c>; XQuery's <c>else</c> is mandatory.</summary>
internal sealed class XmlConditionalExpr(XmlQueryExpr condition, XmlQueryExpr thenBranch, XmlQueryExpr elseBranch)
    : XmlQueryExpr(thenBranch.Kind, Combine(thenBranch.Occurrence, elseBranch.Occurrence), thenBranch.TypeName, thenBranch.Constructed || elseBranch.Constructed)
{
    private readonly XmlQueryExpr condition = condition;
    private readonly XmlQueryExpr thenBranch = thenBranch;
    private readonly XmlQueryExpr elseBranch = elseBranch;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var taken = XmlQueryValues.EffectiveBoolean(this.condition.Evaluate(frame)) ? this.thenBranch : this.elseBranch;
        taken.Evaluate(frame, results);
    }

    public override string NodeTypeBase() => this.thenBranch.NodeTypeBase();
}

/// <summary>
/// A direct element constructor — and a computed <c>element name {…}</c>,
/// which compiles to the same template — held as the literal markup segments
/// the <c>{…}</c> enclosed expressions sit between. Each evaluation splices the
/// evaluated sequences in — as markup in element content, as text in an
/// attribute value — and parses the result, so the constructed node serializes
/// like any other. An attribute item in element content is spliced as a marker
/// and hoisted onto its element after the parse (see
/// <see cref="XmlAttributeHoisting"/>).
/// </summary>
internal sealed class XmlConstructedNodeExpr(string[] literals, XmlQueryExpr[] enclosed, bool[] inAttribute, string elementName, string[] prologDeclarations, string? defaultNamespace, Dictionary<string, string> prefixes)
    : XmlQueryExpr(XmlStaticKind.Node, XmlOccurrence.ExactlyOne, "xdt:untypedAtomic", constructed: true)
{
    /// <summary>The prolog's default element namespace, which a copied element in it is written under.</summary>
    private readonly string? defaultNamespace = defaultNamespace;

    /// <summary>
    /// The prolog's prefixes, which name a namespace a node copied into the
    /// constructor needs where its position binds none.
    /// </summary>
    private readonly Dictionary<string, string> prefixes = prefixes;

    /// <summary>
    /// Per enclosed expression, the namespace bindings the literal text binds
    /// at its position — the start tags open there — which a copied node
    /// writes its names under rather than declaring them again (probed
    /// 2026-10-20 against SQL Server 2025); built on first evaluation.
    /// </summary>
    private Dictionary<string, string>[]? enclosedScopes;

    private readonly string[] literals = literals;
    private readonly XmlQueryExpr[] enclosed = enclosed;
    private readonly bool[] inAttribute = inAttribute;
    private readonly string elementName = elementName;

    /// <summary>
    /// The namespace bindings the prolog wrote onto the element (empty for the
    /// default namespace), which an insert drops again wherever its position
    /// already binds them — unlike a declaration the constructor wrote itself.
    /// </summary>
    private readonly string[] prologDeclarations = prologDeclarations;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        var text = new System.Text.StringBuilder(this.literals[0]);
        List<XPathNavigator>? attributes = null;
        var scopes = this.enclosedScopes ??= XmlLiteralScopes.Of(this.literals);
        for (var i = 0; i < this.enclosed.Length; i++)
        {
            XmlQueryEngine.AppendSequence(text, this.enclosed[i].Evaluate(frame), this.inAttribute[i], ref attributes, this.defaultNamespace, this.prefixes, scopes[i]);
            _ = text.Append(this.literals[i + 1]);
        }
        var root = System.Xml.Linq.XDocument.Parse(text.ToString(), System.Xml.Linq.LoadOptions.PreserveWhitespace).Root!;
        if (attributes is not null)
            XmlAttributeHoisting.Hoist(root, attributes, this.prefixes);
        foreach (var prefix in this.prologDeclarations)
            root.Attribute(prefix.Length == 0 ? "xmlns" : System.Xml.Linq.XNamespace.Xmlns + prefix)?.AddAnnotation(XmlPrologDeclaration.Instance);
        results.Add(root.CreateNavigator());
    }

    public override string NodeTypeBase() => $"element({this.elementName},xdt:untyped)";
}

/// <summary>What a function parameter admits, and therefore what it diagnoses.</summary>
internal enum XmlArgumentRule
{
    /// <summary>Any sequence — <c>count()</c>, <c>sum()</c>, <c>empty()</c>.</summary>
    Sequence,

    /// <summary>A condition: a non-boolean, non-node argument is Msg 2204 (<c>not()</c>).</summary>
    Condition,

    /// <summary>An atomic type: a plural argument is Msg 2389 quoting the atomized type.</summary>
    Atomic,

    /// <summary><c>item()?</c>: a plural argument is Msg 2389 quoting the node type.</summary>
    Item,
}

/// <summary>The XQuery functions the evaluator implements.</summary>
internal enum XmlFunctionId
{
    /// <summary><c>fn:avg</c>.</summary>
    Avg,

    /// <summary><c>fn:ceiling</c>.</summary>
    Ceiling,

    /// <summary><c>fn:concat</c>.</summary>
    Concat,

    /// <summary><c>fn:contains</c>.</summary>
    Contains,

    /// <summary><c>fn:count</c>.</summary>
    Count,

    /// <summary><c>fn:data</c>.</summary>
    Data,

    /// <summary><c>fn:distinct-values</c>.</summary>
    DistinctValues,

    /// <summary><c>fn:empty</c>.</summary>
    Empty,

    /// <summary><c>fn:false</c>.</summary>
    False,

    /// <summary><c>fn:floor</c>.</summary>
    Floor,

    /// <summary><c>fn:last</c>.</summary>
    Last,

    /// <summary><c>fn:local-name</c>.</summary>
    LocalName,

    /// <summary><c>fn:lower-case</c>.</summary>
    LowerCase,

    /// <summary><c>fn:max</c>.</summary>
    Max,

    /// <summary><c>fn:min</c>.</summary>
    Min,

    /// <summary><c>fn:namespace-uri</c>.</summary>
    NamespaceUri,

    /// <summary><c>fn:not</c>.</summary>
    Not,

    /// <summary><c>fn:number</c>.</summary>
    Number,

    /// <summary><c>fn:position</c>.</summary>
    Position,

    /// <summary><c>fn:round</c>.</summary>
    Round,

    /// <summary><c>fn:string</c>.</summary>
    String,

    /// <summary><c>fn:string-length</c>.</summary>
    StringLength,

    /// <summary><c>fn:substring</c>.</summary>
    Substring,

    /// <summary><c>fn:sum</c>.</summary>
    Sum,

    /// <summary><c>fn:true</c>.</summary>
    True,

    /// <summary><c>fn:upper-case</c>.</summary>
    UpperCase,
}

/// <summary>
/// The items a list-typed element's value holds — each node's string value
/// split on whitespace — where an operation atomizes it: <c>data()</c>, the
/// aggregates, a general comparison (probed 2026-10-20 against SQL Server
/// 2025: <c>sum(/r/l)</c> over <c>&lt;l&gt;1 2 3&lt;/l&gt;</c> is 6).
/// </summary>
internal sealed class XmlListAtomizeExpr(XmlQueryExpr source)
    : XmlQueryExpr(source.AtomizedKind(), XmlOccurrence.Many, source.TypeName)
{
    private readonly XmlQueryExpr source = source;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        foreach (var item in this.source.Evaluate(frame))
        {
            foreach (var part in XmlQueryValues.StringValue(item).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                results.Add(new XmlUntypedAtomic(part));
        }
    }

    public override string? AtomizedDisplay() => this.source.AtomizedDisplay();
}

/// <summary>A call to one of the built-in XQuery functions.</summary>
internal sealed class XmlFunctionCallExpr(XmlFunctionId id, XmlQueryExpr[] arguments, XmlStaticKind kind, XmlOccurrence occurrence, string typeName)
    : XmlQueryExpr(kind, occurrence, typeName)
{
    private readonly XmlFunctionId id = id;
    private readonly XmlQueryExpr[] arguments = arguments;

    /// <summary>Whether this is <c>last()</c>, which narrows a predicated sequence as a literal position does.</summary>
    public readonly bool IsLast = id == XmlFunctionId.Last;

    protected override void EvaluateCore(in XmlQueryFrame frame, List<object> results)
    {
        switch (this.id)
        {
            case XmlFunctionId.Avg:
                // A sum only its digits carry averages exactly, cut to ten
                // fractional digits.
                if (XmlExactDecimal.IsExactType(this.TypeName) && this.ExactSum(frame) is { } exactTotal
                    && this.arguments[0].Evaluate(frame).Count is > 0 and var exactCount
                    && XmlExactDecimal.Item(exactTotal, "xs:decimal") is XmlTypedAtomic)
                {
                    if (XmlExactDecimal.Item(exactTotal / exactCount, this.TypeName) is { } exactAverage)
                        results.Add(exactAverage);
                    return;
                }
                var addends = this.Numbers(frame, 0);
                if (addends.Count > 0)
                {
                    // An exact average carries ten fractional digits, cut
                    // rather than rounded: avg((1, 2, 2)) is 1.6666666666.
                    var average = addends.Sum() / addends.Count;
                    results.Add(XmlAtomicTypes.Number(this.TypeName == "xs:decimal" ? XmlAtomicTypes.TruncateDigits(average, 10) : average, this.TypeName));
                }
                return;
            case XmlFunctionId.Ceiling:
                this.AddNumber(results, frame, Math.Ceiling);
                return;
            case XmlFunctionId.Concat:
                var text = new System.Text.StringBuilder();
                foreach (var argument in this.arguments)
                    _ = text.Append(XmlQueryValues.SingleString(argument.Evaluate(frame)));
                results.Add(text.ToString());
                return;
            case XmlFunctionId.Contains:
                results.Add(XmlQueryValues.SingleString(this.arguments[0].Evaluate(frame))
                    .Contains(XmlQueryValues.SingleString(this.arguments[1].Evaluate(frame)), StringComparison.Ordinal));
                return;
            case XmlFunctionId.Count:
                results.Add((double)this.arguments[0].Evaluate(frame).Count);
                return;
            case XmlFunctionId.Data:
                foreach (var item in this.arguments[0].Evaluate(frame))
                    results.Add(XmlQueryValues.Atomize(item));
                return;
            case XmlFunctionId.DistinctValues:
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in this.arguments[0].Evaluate(frame))
                {
                    var atomized = XmlQueryValues.Atomize(item);
                    if (seen.Add(XmlQueryValues.StringValue(atomized)))
                        results.Add(atomized);
                }
                return;
            case XmlFunctionId.Empty:
                results.Add(this.arguments[0].Evaluate(frame).Count == 0);
                return;
            case XmlFunctionId.False:
                results.Add(false);
                return;
            case XmlFunctionId.Floor:
                this.AddNumber(results, frame, Math.Floor);
                return;
            case XmlFunctionId.Last:
                results.Add((double)frame.Size);
                return;
            case XmlFunctionId.LocalName:
                results.Add(this.ContextOrArgumentNode(frame) is { } named ? named.LocalName : string.Empty);
                return;
            case XmlFunctionId.LowerCase:
#pragma warning disable CA1308 // fn:lower-case() lowercases by definition; the result is the contract.
                results.Add(XmlQueryValues.SingleString(this.arguments[0].Evaluate(frame)).ToLowerInvariant());
#pragma warning restore CA1308
                return;
            case XmlFunctionId.Max when this.Kind == XmlStaticKind.String:
            case XmlFunctionId.Min when this.Kind == XmlStaticKind.String:
                // An ordered non-numeric type compares by its value's text,
                // which for the canonical date-time forms of one zone is the
                // value order.
                object? extreme = null;
                foreach (var item in this.arguments[0].Evaluate(frame))
                {
                    var atom = XmlQueryValues.Atomize(item);
                    var order = extreme is null ? 0 : string.CompareOrdinal(XmlQueryValues.StringValue(atom), XmlQueryValues.StringValue(extreme));
                    if (extreme is null || (this.id == XmlFunctionId.Max ? order > 0 : order < 0))
                        extreme = atom;
                }
                if (extreme is not null)
                    results.Add(extreme);
                return;
            case XmlFunctionId.Max:
                if (this.ExactExtreme(frame, max: true) is { } exactMax)
                {
                    results.Add(exactMax);
                    return;
                }
                var maxima = this.Numbers(frame, 0);
                if (maxima.Count > 0)
                    results.Add(XmlAtomicTypes.Number(maxima.Max(), this.TypeName));
                return;
            case XmlFunctionId.Min:
                if (this.ExactExtreme(frame, max: false) is { } exactMin)
                {
                    results.Add(exactMin);
                    return;
                }
                var minima = this.Numbers(frame, 0);
                if (minima.Count > 0)
                    results.Add(XmlAtomicTypes.Number(minima.Min(), this.TypeName));
                return;
            case XmlFunctionId.NamespaceUri:
                results.Add(this.ContextOrArgumentNode(frame) is { } scoped ? scoped.NamespaceURI : string.Empty);
                return;
            case XmlFunctionId.Not:
                results.Add(!XmlQueryValues.EffectiveBoolean(this.arguments[0].Evaluate(frame)));
                return;
            case XmlFunctionId.Number:
                // A value that won't convert is the empty sequence, not NaN
                // (probed 2026-10-20 against SQL Server 2025).
                if ((this.arguments.Length == 0 ? XmlQueryValues.NumberOrNone(new XmlUntypedAtomic(frame.Context.Value)) : XmlQueryValues.SingleNumberOrNone(this.arguments[0].Evaluate(frame))) is { } converted)
                    results.Add(XmlAtomicTypes.Number(converted, this.TypeName));
                return;
            case XmlFunctionId.Position:
                results.Add((double)frame.Position);
                return;
            case XmlFunctionId.Round:
                // fn:round takes a half toward positive infinity: round(-2.5)
                // is -2 (probe-confirmed).
                this.AddNumber(results, frame, value => Math.Floor(value + 0.5));
                return;
            case XmlFunctionId.String:
                results.Add(this.arguments.Length == 0
                    ? frame.Context.Value
                    : XmlQueryValues.SingleString(this.arguments[0].Evaluate(frame)));
                return;
            case XmlFunctionId.StringLength:
                results.Add((double)(this.arguments.Length == 0
                    ? CodePoints(frame.Context.Value)
                    : CodePoints(XmlQueryValues.SingleString(this.arguments[0].Evaluate(frame)))));
                return;
            case XmlFunctionId.Substring:
                results.Add(Substring(
                    XmlQueryValues.SingleString(this.arguments[0].Evaluate(frame)),
                    this.Number(frame, 1),
                    this.arguments.Length > 2 ? this.Number(frame, 2) : double.PositiveInfinity));
                return;
            case XmlFunctionId.Sum:
                if (XmlExactDecimal.IsExactType(this.TypeName) && this.ExactSum(frame) is { } exactSum)
                {
                    if (XmlExactDecimal.Item(exactSum, this.TypeName) is { } item)
                        results.Add(item);
                    return;
                }
                results.Add(XmlAtomicTypes.Number(this.Numbers(frame, 0).Sum(), this.TypeName));
                return;
            case XmlFunctionId.True:
                results.Add(true);
                return;
            case XmlFunctionId.UpperCase:
                results.Add(XmlQueryValues.SingleString(this.arguments[0].Evaluate(frame)).ToUpperInvariant());
                return;
            default:
                return;
        }
    }

    /// <summary>
    /// XQuery's <c>fn:substring</c> is 1-based and rounds its numeric
    /// arguments, and a start before 1 shortens the taken length rather than
    /// shifting it. It counts code points, whatever the collation.
    /// </summary>
    private static string Substring(string text, double start, double length)
    {
        if (double.IsNaN(start))
            return string.Empty;
        var first = Math.Round(start, MidpointRounding.AwayFromZero);
        var last = double.IsPositiveInfinity(length) ? double.PositiveInfinity : first + Math.Round(length, MidpointRounding.AwayFromZero);
        var past = CodePoints(text) + 1;
        var from = (int)Math.Max(1, Math.Min(first, past));
        var to = (int)Math.Max(from, Math.Min(double.IsPositiveInfinity(last) ? past : last, past));
        return text[UnitOf(text, from - 1)..UnitOf(text, to - 1)];
    }

    private static int CodePoints(string text)
    {
        var count = text.Length;
        for (var i = 1; i < text.Length; i++)
        {
            if (char.IsSurrogatePair(text[i - 1], text[i]))
                count--;
        }
        return count;
    }

    private static int UnitOf(string text, int codePoint)
    {
        var i = 0;
        for (; i < text.Length && codePoint > 0; codePoint--)
            i += char.IsSurrogatePair(text, i) ? 2 : 1;
        return i;
    }

    private XPathNavigator? ContextOrArgumentNode(in XmlQueryFrame frame)
    {
        if (this.arguments.Length == 0)
            return frame.Context;
        foreach (var item in this.arguments[0].Evaluate(frame))
        {
            if (item is XPathNavigator node)
                return node;
        }
        return null;
    }

    /// <summary>
    /// A rounding function over its argument: the empty sequence stays empty,
    /// and the result keeps the argument's numeric type.
    /// </summary>
    private void AddNumber(List<object> results, in XmlQueryFrame frame, Func<double, double> operation)
    {
        var items = this.arguments[0].Evaluate(frame);
        if (items.Count == 0)
            return;
        // A value only its digits carry rounds exactly.
        if (XmlQueryValues.Atomize(items[0]) is XmlTypedAtomic exactItem && XmlExactDecimal.TryOf(exactItem, out var exact))
        {
            if (XmlExactDecimal.Item(XmlExactDecimal.Whole(exact, operation), this.TypeName) is { } whole)
                results.Add(whole);
            return;
        }
        if (XmlQueryValues.SingleNumberOrNone(items) is { } rounded)
            results.Add(XmlAtomicTypes.Number(operation(rounded), this.TypeName));
    }

    /// <summary>
    /// The item <c>fn:max</c> (<paramref name="max"/>) or <c>fn:min</c> picks
    /// by exact value when an item carries digits a double can't, else null.
    /// </summary>
    private object? ExactExtreme(in XmlQueryFrame frame, bool max)
    {
        System.Numerics.BigInteger? best = null;
        var anyDigits = false;
        foreach (var item in this.arguments[0].Evaluate(frame))
        {
            var atom = XmlQueryValues.Atomize(item);
            if (!XmlExactDecimal.TryOf(atom, out var value))
                return null;
            anyDigits |= atom is XmlTypedAtomic;
            if (best is not { } current || (max ? value > current : value < current))
                best = value;
        }
        return anyDigits && best is { } chosen ? XmlExactDecimal.Item(chosen, this.TypeName) : null;
    }

    private double Number(in XmlQueryFrame frame, int index) =>
        XmlQueryValues.SingleNumber(this.arguments[index].Evaluate(frame));

    /// <summary>The exact sum of the first argument's items, or null when one isn't an exact number.</summary>
    private System.Numerics.BigInteger? ExactSum(in XmlQueryFrame frame)
    {
        var sum = System.Numerics.BigInteger.Zero;
        foreach (var item in this.arguments[0].Evaluate(frame))
        {
            if (!XmlExactDecimal.TryOf(XmlQueryValues.Atomize(item), out var value))
                return null;
            sum += value;
        }
        return sum;
    }

    /// <summary>
    /// The numbers of the argument's items, an aggregate passing over one that
    /// won't convert (probed 2026-10-20 against SQL Server 2025: <c>sum</c> of
    /// 10, <c>"20x"</c>, an empty element and 5 is 15, and of the second alone
    /// 0).
    /// </summary>
    private List<double> Numbers(in XmlQueryFrame frame, int index)
    {
        var numbers = new List<double>();
        foreach (var item in this.arguments[index].Evaluate(frame))
        {
            if (XmlQueryValues.NumberOrNone(XmlQueryValues.Atomize(item)) is { } number)
                numbers.Add(number);
        }
        return numbers;
    }
}

/// <summary>
/// The value rules the compiled tree shares: atomization, XQuery's
/// general-comparison type resolution, the effective boolean value, and the
/// predicate dispatch that makes a numeric predicate positional.
/// </summary>
internal static class XmlQueryValues
{
    /// <summary>A node atomizes to its untyped string value; everything else is itself.</summary>
    public static object Atomize(object item) => item is XPathNavigator node ? new XmlUntypedAtomic(node.Value) : item;

    /// <summary>The item's string form, as <c>.value()</c> and serialization read it.</summary>
    public static string StringValue(object item) => item switch
    {
        XPathNavigator node => node.Value,
        XmlUntypedAtomic untyped => untyped.Text,
        XmlTypedAtomic typed => typed.Text,
        XmlEmptyTextNode => string.Empty,
        bool boolean => boolean ? "true" : "false",
        double number => XmlAtomicTypes.RenderExact(number),
        _ => (string)item,
    };

    /// <summary>
    /// The atomized items' string forms joined by a single space — how a
    /// computed attribute or text constructor, and an enclosed expression in an
    /// attribute value, read their content.
    /// </summary>
    public static string JoinAtomized(List<object> items)
    {
        if (items.Count == 1)
            return StringValue(items[0]);
        var text = new System.Text.StringBuilder();
        foreach (var item in items)
        {
            if (text.Length > 0)
                _ = text.Append(' ');
            _ = text.Append(StringValue(item));
        }
        return text.ToString();
    }

    /// <summary>The first item's string form; empty sequence answers the empty string.</summary>
    public static string SingleString(List<object> items) => items.Count == 0 ? string.Empty : StringValue(items[0]);

    /// <summary>The first item's numeric form; empty sequence answers NaN.</summary>
    public static double SingleNumber(List<object> items) => items.Count == 0 ? double.NaN : ToNumber(Atomize(items[0]));

    /// <summary>
    /// The first item's numeric form, or null for the empty sequence or a value
    /// that won't convert, which arithmetic and the numeric functions answer
    /// with the empty sequence (probed 2026-10-20 against SQL Server 2025).
    /// </summary>
    public static double? SingleNumberOrNone(List<object> items) => items.Count == 0 ? null : NumberOrNone(Atomize(items[0]));

    /// <summary>The item as a number, or null when it is text that won't convert.</summary>
    public static double? NumberOrNone(object item) => item switch
    {
        bool or double or XmlTypedAtomic { Kind: XmlStaticKind.Number } => ToNumber(item),
        _ => double.TryParse(StringValue(item), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null,
    };

    /// <summary>
    /// The item as a number. A value that won't parse answers NaN, which makes
    /// every comparison over it false — real's own answer for
    /// <c>[@x=1]</c> where <c>@x</c> is <c>"abc"</c> (no error, no match).
    /// </summary>
    public static double ToNumber(object item) => item switch
    {
        bool boolean => boolean ? 1 : 0,
        double number => number,
        XmlTypedAtomic { Kind: XmlStaticKind.Number } typed => typed.Number,
        _ => double.TryParse(StringValue(item), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : double.NaN,
    };

    /// <summary>Whether an atomized item compares numerically.</summary>
    private static bool IsNumeric(object item) => item is double or XmlTypedAtomic { Kind: XmlStaticKind.Number };

    /// <summary>XQuery's effective boolean value, as <c>and</c> / <c>or</c> / <c>not()</c> read it.</summary>
    public static bool EffectiveBoolean(List<object> items) => items.Count switch
    {
        0 => false,
        1 => items[0] switch
        {
            XPathNavigator or XmlEmptyTextNode => true,
            bool boolean => boolean,
            double number => number != 0 && !double.IsNaN(number),
            XmlUntypedAtomic untyped => untyped.Text.Length > 0,
            XmlTypedAtomic { Kind: XmlStaticKind.Number } typed => typed.Number != 0 && !double.IsNaN(typed.Number),
            XmlTypedAtomic typed => typed.Text.Length > 0,
            _ => ((string)items[0]).Length > 0,
        },
        _ => true,
    };

    /// <summary>
    /// Whether an item survives <paramref name="predicate"/>. A numeric
    /// predicate is positional (<c>[2]</c> is the second item, not a boolean
    /// test), a boolean one filters, and a node one tests for existence.
    /// </summary>
    public static bool PredicateHolds(XmlQueryExpr predicate, in XmlQueryFrame frame)
    {
        var items = predicate.Evaluate(frame);
        return predicate.Kind == XmlStaticKind.Number
            ? items.Count > 0 && ToNumber(Atomize(items[0])) == frame.Position
            : EffectiveBoolean(items);
    }

    /// <summary>
    /// One general-comparison pair. Untyped operands take their type from the
    /// other side: untyped vs a numeric literal compares numerically (so
    /// <c>"01"</c> equals <c>1</c>), untyped vs a string literal compares by
    /// code point (so <c>"01"</c> doesn't equal <c>"1"</c>, and <c>"abc"</c>
    /// sorts before <c>"b"</c>) — probe-confirmed against SQL Server 2025.
    /// </summary>
    public static bool CompareAtomic(object left, string op, object right)
    {
        if (left is bool || right is bool)
            return Satisfies(EffectiveBoolean([left]).CompareTo(EffectiveBoolean([right])), op);
        if (IsNumeric(left) || IsNumeric(right))
        {
            // A value only its digits carry compares exactly.
            if ((left is XmlTypedAtomic || right is XmlTypedAtomic)
                && XmlExactDecimal.TryOf(left, out var leftExact) && XmlExactDecimal.TryOf(right, out var rightExact))
            {
                return Satisfies(leftExact.CompareTo(rightExact), op);
            }
            var leftNumber = ToNumber(left);
            var rightNumber = ToNumber(right);
            return !double.IsNaN(leftNumber) && !double.IsNaN(rightNumber) && Satisfies(leftNumber.CompareTo(rightNumber), op);
        }
        if ((DateTimeTypeOf(left) ?? DateTimeTypeOf(right)) is { } dateTimeType
            && TryInstant(StringValue(left), dateTimeType, out var leftInstant)
            && TryInstant(StringValue(right), dateTimeType, out var rightInstant))
        {
            return Satisfies(leftInstant.CompareTo(rightInstant), op);
        }
        return Satisfies(string.CompareOrdinal(StringValue(left), StringValue(right)), op);
    }

    private static string? DateTimeTypeOf(object item) =>
        item is XmlTypedAtomic { TypeName: "xs:date" or "xs:dateTime" or "xs:time" } typed ? typed.TypeName : null;

    /// <summary>
    /// The instant a date-time value names, which is what two of them compare
    /// by — <c>10:00:00+01:00</c> equals <c>09:00:00Z</c> — a value without a
    /// zone taken as UTC (probed 2026-10-20 against SQL Server 2025); false for
    /// a value outside what <see cref="DateTimeOffset"/> holds, which compares
    /// by its text instead.
    /// </summary>
    private static bool TryInstant(string text, string type, out DateTimeOffset instant)
    {
        var hasZone = text.EndsWith('Z') || (text.Length > 6 && text[^6] is '+' or '-' && text[^3] == ':');
        var zone = hasZone ? (text.EndsWith('Z') ? "Z" : text[^6..]) : "Z";
        var body = hasZone ? text[..^(zone == "Z" ? 1 : 6)] : text;
        var dateTime = type switch
        {
            "xs:date" => body + "T00:00:00",
            "xs:time" => "1972-12-31T" + body,
            _ => body,
        };
        try
        {
            instant = XmlConvert.ToDateTimeOffset(dateTime + zone);
            return true;
        }
        catch (Exception e) when (e is FormatException or ArgumentException or OverflowException)
        {
            instant = default;
            return false;
        }
    }

    private static bool Satisfies(int comparison, string op) => op switch
    {
        "!=" => comparison != 0,
        "<" => comparison < 0,
        "<=" => comparison <= 0,
        "=" => comparison == 0,
        ">" => comparison > 0,
        ">=" => comparison >= 0,
        "eq" => comparison == 0,
        "ge" => comparison >= 0,
        "gt" => comparison > 0,
        "le" => comparison <= 0,
        "lt" => comparison < 0,
        _ => comparison != 0,
    };
}
