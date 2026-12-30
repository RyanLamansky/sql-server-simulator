using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// <c>xmlexpr.nodes('xquery')</c> rowset-returning method support. Like
/// <c>OPENJSON</c> / <c>STRING_SPLIT</c>, it's implemented as a
/// <see cref="Selection"/> factory so the FROM-source machinery (alias /
/// qualifier / lateral re-execution per outer row, CROSS / OUTER APPLY
/// composition) reuses the existing derived-table codepath. Each yielded row
/// carries one <c>xml</c> column whose value is a reference to a matched node
/// (see <see cref="XmlInstance"/>), which a downstream method reads in place.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// Builds a single-column (<c>xml</c>) <see cref="Selection"/> for
    /// <c>xmlexpr.nodes(...)</c>. <paramref name="columnName"/> is the column
    /// alias from the mandatory <c>AS table(column)</c> clause.
    /// </summary>
    private static Selection FromXmlNodes(XmlMethodCall nodesCall, string columnName)
    {
        SqlType[] schema = [SqlType.Xml];
        string[] columnNames = [columnName];
        return new Selection(schema, columnNames,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            (batch, outerResolver) => EnumerateXmlNodesRows(nodesCall, schema, batch, outerResolver));
    }

    /// <summary>
    /// Whether the token under the cursor opens <c>&lt;target&gt;.nodes(</c>,
    /// read ahead without consuming.
    /// </summary>
    private static bool IsXmlNodesCallAhead(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        var isNodes = false;
        if (context.GetNextOptional() is Operator { Character: '.' })
        {
            if (context.GetNextOptional() is Name { Value: "nodes" })
                isNodes = context.GetNextOptional() is Operator { Character: '(' };
        }
        context.RestoreCheckpoint(checkpoint);
        return isNodes;
    }

    /// <summary>
    /// Parses an <c>xmlexpr.nodes('xquery') [AS] alias(column)</c> FROM / APPLY
    /// source. On entry the cursor is on the first token of the xml target
    /// expression; on return it sits just past the closing <c>)</c> of the
    /// column-alias list. <paramref name="enclosing"/> resolves the columns
    /// the target and its XQuery read; null for a variable's.
    /// </summary>
    private static FromSource ParseXmlNodesSource(ParserContext context, FromSource[] leftSources, Func<MultiPartName, SqlType>? enclosing = null)
    {
        // The xml target names a column of the APPLY's left side, so install
        // that scope for the target's parse — which is what lets the method
        // call find the column's xml(<collection>) binding and stay typed.
        XmlMethodCall nodesCall;
        using (ParserScope.Enter(ref context.ScopeSources, leftSources))
        {
            if (Expression.Parse(context) is not XmlMethodCall { IsNodes: true } parsed)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            nodesCall = parsed;
        }
        NoteArgumentReads(nodesCall, enclosing);

        var (alias, columnName) = ConsumeNodesAlias(context, nodesCall);
        BindNodesTarget(context, nodesCall.Target, enclosing);
        var plan = FromXmlNodes(nodesCall, columnName);
        // Each row's value is a node of the target instance, so it carries the
        // target's schema binding — real types a `.value()` against it the
        // same way it types one against the column itself.
        HeapColumn[] columns =
        [
            new(columnName, SqlType.Xml, maxLength: null, nullable: true)
            {
                XmlSchemaCollection = nodesCall.TargetSchemaCollection,
                XmlNodeStaticType = nodesCall.XQuery.IsAttributeOnly ? nodesCall.XQuery.NodeTypeBase() : null,
                XmlNodesRow = true,
                XmlNodesSchemaType = nodesCall.XQuery.SchemaPathType(),
                DerivedMask = ArgumentMask(context, nodesCall),
            },
        ];
        return new FromSource(
            qualifier: alias,
            columnNames: [columnName],
            columns: columns,
            storedSchema: columns,
            storageOrdinals: null,
            lobStore: null,
            rows: [],
            lateralPlan: plan,
            xmlReceiverName: nodesCall.ReceiverName);
    }

    private static void BindNodesTarget(ParserContext context, Expression target, Func<MultiPartName, SqlType>? enclosing)
    {
        if (target is not Reference { ReferencedName: var name })
            return;
        SqlType type;
        try
        {
            type = target.GetSqlType(context.Batch, enclosing ?? (static name => throw SimulatedSqlException.UnboundColumnReference(name)));
        }
        catch (SimulatedSqlException missed) when (missed.Number is 207 or 4104)
        {
            throw SimulatedSqlException.NodesNeedsXmlColumn(missed.Number == 4104 ? SimulatedSqlException.ColumnPrefixDoesNotMatch(name.ImmediateQualifier ?? name.Leaf) : missed);
        }
        if (type is not XmlSqlType)
            throw SimulatedSqlException.NodesNeedsXmlColumn();
    }

    /// <summary>
    /// Consumes the mandatory <c>[AS] table_alias(column_alias)</c> clause that
    /// follows a <c>.nodes(...)</c> source. On entry the cursor is on the
    /// optional <c>AS</c> / the alias name; on return it sits on the first
    /// token past the closing <c>)</c>. A column's rowset may open its column
    /// list with no alias, which names the table <c>''</c>.
    /// </summary>
    private static (string Alias, string ColumnName) ConsumeNodesAlias(ParserContext context, XmlMethodCall nodesCall)
    {
        // Without its column list a variable's rowset is Msg 318, while a
        // column's reads as a function named after it, Msg 208, and with more
        // than one column either is Msg 8159 (probed 2026-10-02 against SQL
        // Server 2025). A bare column list after a column's nodes() names the
        // table '', so two of them in one FROM are Msg 1011, while AS before it
        // is Msg 102, and a name after the alias is the syntax error at it
        // ahead of either refusal (probed 2026-10-21).
        var columnTarget = nodesCall.Target is not VariableReference;
        string? alias = null;
        if (columnTarget && context.Token is Operator { Character: '(' })
        {
            alias = "";
        }
        else
        {
            var hasAs = context.Token is ReservedKeyword { Keyword: Keyword.As };
            if (hasAs)
                context.MoveNextRequired();
            if (context.Token is Name aliasName)
            {
                alias = aliasName.Value;
                context.MoveNextOptional();
            }
            else if (hasAs)
            {
                throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            if (context.Token is not Operator { Character: '(' })
            {
                if (alias is not null && context.Token is Name)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                throw columnTarget && nodesCall.Target is Reference { ReferencedName: var targetName }
                    ? SimulatedSqlException.InvalidObjectName(targetName.WithAddedPart("nodes"))
                    : SimulatedSqlException.TableValuedMethodNeedsAlias();
            }
            if (alias is null)
                throw SimulatedSqlException.TableValuedMethodNeedsAlias();
        }
        context.MoveNextRequired();
        if (context.Token is not Name columnName)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        if (context.Token is Operator { Character: ',' })
            throw SimulatedSqlException.HasFewerColumnsThanColumnList(alias);
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
        return (alias, columnName.Value);
    }

    private static IEnumerable<byte[]> EnumerateXmlNodesRows(
        XmlMethodCall nodesCall,
        SqlType[] schema,
        BatchContext batch,
        Func<MultiPartName, SqlValue>? outerResolver)
    {
        var resolver = outerResolver ?? (n => throw SimulatedSqlException.InvalidColumnName(n));
        var runtime = new RuntimeContext(resolver, batch);
        var input = nodesCall.Target.Run(runtime);
        if (input.IsNull)
            yield break;
        foreach (var reference in XmlQueryEngine.EvaluateNodes(input.AsString, nodesCall.XQuery, nodesCall.BuildAccessorScope(runtime), batch.XmlNodeDocuments ??= new()))
            yield return RowEncoder.EncodeRow(schema, [SqlValue.FromXml(reference)]);
    }
}
