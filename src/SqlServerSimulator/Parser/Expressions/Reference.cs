using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

internal sealed class Reference : Expression
{
    /// <summary>
    /// The referenced name. Mutated by <see cref="AddMultiPartComponent"/>
    /// as the parser walks dotted qualifiers. Internal so SELECT INTO
    /// schema inference can resolve the source column for identity
    /// propagation — direct column refs (a top-level <see cref="Reference"/>,
    /// possibly wrapped in <see cref="NamedExpression"/>) propagate identity
    /// from the source when the FROM clause is a single non-joined heap.
    /// </summary>
    internal MultiPartName ReferencedName;

    /// <summary>
    /// The column this reference binds to was declared (or derived as)
    /// <c>numeric</c>, which names whatever reads it numeric the way a
    /// numeric literal does. Set by <see cref="MarkNumericSpelled"/> once the
    /// sources are known.
    /// </summary>
    private bool readsNumericColumn;

    internal override bool ResultReportsNumeric => this.readsNumericColumn;

    /// <summary>
    /// Whether the column this reference binds to has been looked at for how it
    /// is spelled. A clause typed by a resolver of types alone never does, so a
    /// refusal of <c>decimal</c> that <c>numeric</c> is spared asks this first.
    /// </summary>
    private bool spellingKnown;

    /// <summary>Whether some reference in <paramref name="root"/> may read a numeric column without <see cref="ResultReportsNumeric"/> saying so.</summary>
    internal static bool MayReadNumeric(Expression root)
    {
        var unknown = false;
        root.Walk(ref unknown, static (node, _, ref unknown) =>
        {
            unknown |= node is Reference { spellingKnown: false };
            return !unknown;
        });
        return unknown;
    }

    /// <summary>
    /// Whether the column this reference binds to is a derived source's that
    /// holds only bare NULLs, which reads as the untyped NULL keyword despite
    /// its <see cref="SqlType.Int32"/> placeholder; set by <see cref="MarkBoundColumns"/>.
    /// </summary>
    internal bool ReadsUntypedNull;

    /// <summary>The alias type of the column this reference binds to; set by <see cref="MarkBoundColumns"/>.</summary>
    private Schemas.AliasType? aliasType;

    internal override Schemas.AliasType? ResultAliasType => this.aliasType;

    /// <summary>The typed xml of the column this reference binds to; set by <see cref="MarkBoundColumns"/>.</summary>
    private XmlTyping xmlTyping;

    internal override XmlTyping ResultXmlTyping => this.xmlTyping;

    /// <summary>
    /// Records on every reference in <paramref name="root"/> what the column of
    /// <paramref name="sources"/> it binds to — or, failing that, of the
    /// innermost enclosing scope of <paramref name="batch"/> that has it — says about
    /// how it reads: the column's alias type, whether it holds only untyped
    /// NULLs, and whether it is numeric-spelled (as
    /// <see cref="MarkNumericSpelled"/>). A reference binding to no column
    /// keeps no alias type. A subquery binds in its own scope and isn't
    /// entered. A function given an encrypted column is refused here.
    /// </summary>
    internal static void MarkBoundColumns(ExpressionNode root, FromSource[] sources, BatchContext batch)
    {
        var scopes = (sources, batch.Parser.EnclosingScopes);
        root.Walk(ref scopes, static (node, _, ref scopes) =>
        {
            if (node is Reference reference)
            {
                // An unbindable name marks nothing; typing reports it.
                var column = BoundColumn(scopes, reference.ReferencedName);
                reference.spellingKnown |= column is not null;
                if (column is { SpelledNumeric: true })
                    reference.readsNumericColumn = true;
                reference.aliasType = column?.AliasType;
                reference.ReadsUntypedNull = column?.IsUntypedNull == true;
                reference.xmlTyping = column is null ? default : new XmlTyping(column.XmlSchemaCollection, column.XmlDocument);
            }
            return true;
        });
        if (EncryptionDeduction.Current is not null)
            EncryptionDeduction.NoteBound(root, [.. scopes.EnclosingScopes, sources]);
        if (batch.Connection.Simulation.DeclaresColumnEncryption)
            RejectEncryptedArguments(root, name => BoundColumn(scopes, name)?.Type, batch);

        static HeapColumn? BoundColumn((FromSource[] Sources, List<FromSource[]> EnclosingScopes) scopes, MultiPartName name)
        {
            var column = ColumnOf(scopes.Sources, name);
            for (var level = scopes.EnclosingScopes.Count - 1; column is null && level >= 0; level--)
                column = ColumnOf(scopes.EnclosingScopes[level], name);
            return column;
        }

        static HeapColumn? ColumnOf(FromSource[] sources, MultiPartName name) =>
            Selection.TryResolveSourceColumn(sources, name) is { } id ? sources[id.Source].Columns[id.Column] : null;
    }

    /// <summary>
    /// Refuses every function of <paramref name="root"/> that would read a
    /// column or a variable holding ciphertext (probed 2026-12-28 against SQL
    /// Server 2025): Msg 206 where it would convert the argument, Msg 33277
    /// where it takes any type. What passes a value on, counts it or measures
    /// it doesn't read it, and an operator's two operands judge each other.
    /// </summary>
    internal static void RejectEncryptedArguments(ExpressionNode root, Func<MultiPartName, SqlType?> typeOf, BatchContext batch) =>
        root.Walk((node, shape) =>
        {
            if (node is BooleanExpression or Reference or VariableReference or Parenthesized or NamedExpression or AssignmentExpression
                or CaseExpression or Iif or Choose or Coalesce or IsNullExpression or NullIf or GreatestLeast or DataLength
                or Cast or ConvertExpression or CollateExpression or TwoSidedExpression or Negate or BitwiseNot
                or AggregateExpression or WindowExpression or Grouping or GroupingId or ScalarSubqueryExpression or UserFunctionCall)
            {
                return true;
            }
            foreach (var child in shape.ChildNodes)
            {
                if (child is Expression argument && EncryptionRead(argument) is { } encrypted)
                {
                    throw node is Checksum or HashBytes or Substring
                        ? SimulatedSqlException.EncryptionSchemeMismatch([SqlType.NameRead(argument)!], encrypted.SchemeText, "")
                        : SimulatedSqlException.OperandTypeClash(encrypted, node is SqlVariantProperty ? SqlType.SqlVariant : SqlType.Varchar);
                }
            }
            return true;

            EncryptedSqlType? EncryptionRead(Expression argument) => argument switch
            {
                Parenthesized parenthesized => EncryptionRead(parenthesized.Wrapped),
                NamedExpression named => EncryptionRead(named.Inner),
                Reference reference => typeOf(reference.ReferencedName) as EncryptedSqlType,
                VariableReference variable => batch.Variables.TryGetValue(variable.VariableName, out var slot) ? slot.DeclaredType as EncryptedSqlType : null,
                _ => null,
            };
        });

    /// <summary>
    /// Spells every reference in <paramref name="root"/> as the column of
    /// <paramref name="sources"/> it binds to is spelled, naming the source
    /// where that spelling could be another's column too.
    /// </summary>
    internal static void SpellAsBound(ExpressionNode root, FromSource[] sources) =>
        root.Walk(ref sources, static (node, _, ref sources) =>
        {
            if (node is Reference { ReferencedName: var name } reference
                && Selection.TryResolveSourceColumn(sources, name) is { } id
                && sources[id.Source] is { ColumnNaming: null } source
                && !string.Equals(source.ColumnNames[id.Column], name.Leaf, StringComparison.Ordinal)
                && source.IsColumn(id.Column, name.Leaf))
            {
                var spelled = name.WithLeaf(source.ColumnNames[id.Column]);
                reference.ReferencedName = name.Count == 1 && sources.Length > 1 && source.Qualifier is { } own ? spelled.WithQualifier(own) : spelled;
            }
            return true;
        });

    /// <summary>
    /// Marks every reference in <paramref name="root"/> whose column
    /// <paramref name="isNumericColumn"/> says is numeric-spelled (probed
    /// 2026-09-24: <c>n + d</c>, <c>n * 2</c> and <c>AVG(n)</c> over a numeric
    /// <c>n</c> are numeric). A subquery binds in its own scope and isn't entered.
    /// </summary>
    internal static void MarkNumericSpelled(ExpressionNode root, Func<MultiPartName, bool> isNumericColumn) =>
        root.Walk(ref isNumericColumn, static (node, _, ref isNumericColumn) =>
        {
            if (node is Reference reference)
            {
                reference.spellingKnown = true;
                reference.readsNumericColumn |= isNumericColumn(reference.ReferencedName);
            }
            return true;
        });

    /// <summary>
    /// The name's first token, where a binder error reports from; null for a
    /// reference the parser synthesized.
    /// </summary>
    internal readonly Token? SourceToken;

    public Reference(Name name, Collation? names)
    {
        this.ReferencedName = new MultiPartName(name.Value, name is DelimitedIdentifier, names);
        this.SourceToken = name;
    }

    /// <summary>
    /// Constructs a reference whose first part is a literal string. Used for
    /// reserved-keyword function names (e.g. LEFT, RIGHT) that aren't tokenized
    /// as <see cref="Name"/> but participate in the function-call dispatch.
    /// </summary>
    public Reference(string name)
    {
        this.ReferencedName = new MultiPartName(name);
    }

    /// <summary>
    /// A reference to a source's own column, as <c>*</c> expands to: under the
    /// source's alias or table name where it has one, so same-named columns
    /// of several sources don't trigger Msg 209, and by exactly that spelling
    /// (<see cref="MultiPartName.Exact"/>).
    /// </summary>
    public Reference(string? qualifier, string column)
    {
        this.ReferencedName = MultiPartName.Exact(qualifier, column);
    }

    /// <summary>
    /// Constructs a reference from an already-assembled name. Used by the
    /// <c>UPDATE … SET</c> parser, whose assignment target carries the same
    /// 1- to 4-segment grammar a read does and desugars a compound operator
    /// (<c>SET t.v += 1</c>) into a read of the same name.
    /// </summary>
    public Reference(MultiPartName name)
    {
        this.ReferencedName = name;
    }

    public override string Name => this.ReferencedName.Leaf;

    public void AddMultiPartComponent(Name next) => this.ReferencedName = this.ReferencedName.WithAddedPart(next.Value, next is DelimitedIdentifier);

    internal override bool IsNullWith(Predicate<Reference> isNull) => isNull(this);

    internal override bool ParallelSafe => true;

    public override SqlValue Run(RuntimeContext runtime) => runtime.ResolveColumn(this.ReferencedName);

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        // A FROM source's own argument keeps throwing: the source's parse
        // turns a miss on a sibling into Msg 4104 from the Msg 207 it sees.
        if (batch.BindErrors is not { } report || batch.Parser.FromSourceColumnSink is not null)
            return this.Resolve(resolveColumnType);
        try
        {
            return this.Resolve(resolveColumnType);
        }
        catch (SimulatedSqlException error) when (report.TryRecordNameError(error, this.SourceToken))
        {
            // The statement is being read for its whole report and never runs,
            // so any type lets the rest of it bind.
            return SqlType.Int32;
        }
    }

    /// <summary>
    /// Resolves the name, reading one that binds no column (Msg 4104) as
    /// members written on the column its leading parts bind, which is how
    /// real reports it: a source's column without members (<c>t.id.m</c>,
    /// <c>t.id.m.n</c>) is Msg 258, a source's missing column
    /// (<c>t.nosuch.m</c>) that column's Msg 207, and anything written on an
    /// <c>xml</c> column Msg 227 — or Msg 8173 for one of its scalar methods
    /// named as a property; an unqualified <c>id.m</c> stays Msg 4104 (probed
    /// 2026-10-26 against SQL Server 2025). Spatial and <c>hierarchyid</c>
    /// columns read their members before a name is built
    /// (<see cref="SpatialMethodCall.BindsAsColumnProperty"/>).
    /// </summary>
    private SqlType Resolve(Func<MultiPartName, SqlType> resolveColumnType)
    {
        try
        {
            return resolveColumnType(this.ReferencedName);
        }
        catch (SimulatedSqlException miss) when (miss.Number == 4104 && this.ReferencedName.Count >= 2)
        {
            if (this.MemberRefusal(resolveColumnType) is { } refusal)
                throw refusal;
            throw;
        }
    }

    private SimulatedSqlException? MemberRefusal(Func<MultiPartName, SqlType> resolveColumnType)
    {
        var name = this.ReferencedName;
        var qualified = name.Count > 2;
        var receiver = qualified ? new MultiPartName(name[0]).WithAddedPart(name[1]) : new MultiPartName(name[0]);
        var member = name[qualified ? 2 : 1];
        SqlType receiverType;
        try
        {
            receiverType = resolveColumnType(receiver);
        }
        catch (SimulatedSqlException receiverMiss)
        {
            return qualified && receiverMiss.Number == 207 ? receiverMiss : null;
        }
        return receiverType switch
        {
            XmlSqlType => XmlMethodCall.IsKnownMethodName(member) && member != "nodes"
                ? SimulatedSqlException.XmlMethodWithoutArguments(member)
                : SimulatedSqlException.NotAValidFunctionPropertyOrField(member),
            SpatialSqlType or HierarchyIdSqlType or ClrUdtSqlType => null,
            _ => qualified ? SimulatedSqlException.CannotCallMethodsOn(SimulatedSqlException.FamilyRootName(receiverType)) : null,
        };
    }

    internal override string DebugDisplay() => this.ReferencedName.ToString();

    internal override bool ResultIsNullable(NullabilityContext context) => context.ColumnIsNullable(this.ReferencedName);

    internal override void Describe(NodeShape shape) => shape.ColumnReference(this.ReferencedName);
}
