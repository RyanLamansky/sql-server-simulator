using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Which of a batch's or a module body's variables hold ciphertext, found by
/// walking its text unrun: one a statement compares with an Always Encrypted
/// column, writes to one or fills from one takes that column's encryption,
/// and so does one that meets it. Real settles it while compiling, and it is
/// what <c>sp_describe_parameter_encryption</c> answers a client with and
/// what a procedure's parameters are to its callers (probed 2026-12-28
/// against SQL Server 2025).
/// </summary>
/// <remarks>
/// The walk repeats until it finds nothing further, a variable found
/// encrypted being declared so the next time, which is what carries an
/// encryption on from one variable to another. While it goes, a plain
/// variable beside an encrypted value is recorded rather than refused; what
/// else is wrong with the text the ordinary compile reports.
/// </remarks>
internal sealed class EncryptionDeduction(Schemas.SchemaObject? module, EncryptionDeduction? enclosing)
{
    /// <summary>The deduction the walk on this thread feeds, if any.</summary>
    [ThreadStatic]
    internal static EncryptionDeduction? Current;

    /// <summary>What the walk under way of <paramref name="module"/>'s body has found, the module having called itself; null where none is.</summary>
    internal static EncryptionDeduction? Of(Schemas.SchemaObject module)
    {
        var walk = Current;
        while (walk is not null && !ReferenceEquals(walk.module, module))
            walk = walk.enclosing;
        return walk;
    }

    private readonly Schemas.SchemaObject? module = module;

    private readonly EncryptionDeduction? enclosing = enclosing;

    /// <summary>Each encrypted variable, with a type that carries its encryption.</summary>
    public readonly Dictionary<string, EncryptedSqlType> Found = new(BatchContext.VariableNameComparer);

    /// <summary>Whether the walk found one more.</summary>
    public bool FoundAnother;

    /// <summary>Whether a variable is encrypted for being a called procedure's argument.</summary>
    public bool FoundByCall;

    public void BeginWalk()
    {
        this.FoundAnother = false;
        this.derived.Clear();
        this.bound.Clear();
        this.constructed.Clear();
    }

    // What the references of the queries walked read of a derived source, by
    // the reference: its query, and the column's place in it.
    private readonly Dictionary<Reference, (Selection Query, int Column)> bound = new(ReferenceEqualityComparer.Instance);

    // The rows of the VALUES lists walked, by the query that stands for one.
    private readonly Dictionary<Selection, List<Expression[]>> constructed = [];

    /// <summary>Remembers what each reference of <paramref name="root"/> reads of a derived source, looked for in <paramref name="scopes"/> from the last.</summary>
    internal static void NoteBound(ExpressionNode root, IReadOnlyList<FromSource[]> scopes)
    {
        if (Current is not { } deduction)
            return;
        root.Walk((node, _) =>
        {
            for (var level = scopes.Count - 1; node is Reference reference && level >= 0; level--)
            {
                if (Selection.TryResolveSourceColumn(scopes[level], reference.ReferencedName) is not { } at)
                    continue;
                if (scopes[level][at.Source].LateralPlan is { } query)
                    deduction.bound[reference] = (query, at.Column);
                break;
            }
            return true;
        });
    }

    /// <summary>Remembers the rows <paramref name="query"/>, a <c>VALUES</c> list as a source, is made of.</summary>
    internal static void NoteConstructor(Selection query, List<Expression[]> rows)
    {
        if (Current is { } deduction)
            deduction.constructed[query] = rows;
    }

    // Where the statement whose sources `derived` holds starts.
    private int derivedStatement;

    // The columns of the statement's own derived sources so far, for the
    // clauses of an UPDATE or a MERGE that read them, by the source's
    // alias, each with the expressions it projects: `MERGE … USING (VALUES
    // (@i, @s)) AS q (id, ssn)` compares q.ssn, not @s.
    private readonly List<(string? Alias, string[] Names, Func<int, EncryptedSqlType, int, bool> RecordColumn)> derived = [];

    /// <summary>
    /// Answers for <see cref="SqlType.OperandPairError"/> where one operand is
    /// encrypted and the other a plain variable: records it, and reports the
    /// pair handled.
    /// </summary>
    internal static bool Intercept(TypePairOperand left, TypePairOperand right) =>
        Current is { } deduction
        && (left.Type, right.Type) switch
        {
            (EncryptedSqlType encrypted, not EncryptedSqlType) => deduction.Record(right.Source, encrypted),
            (not EncryptedSqlType, EncryptedSqlType encrypted) => deduction.Record(left.Source, encrypted),
            _ => false,
        };

    /// <summary>Records <paramref name="variable"/>, which a value of <paramref name="source"/> is assigned to, as encrypted where that is.</summary>
    internal static void NoteAssigned(string variable, VariableSlot? slot, SqlType declaredType, Expression source, SqlType sourceType)
    {
        if (Current is not { } deduction)
            return;
        if (sourceType is EncryptedSqlType encrypted && (slot?.DeclaredType ?? declaredType) is not EncryptedSqlType)
            deduction.Record(variable, encrypted);
        else if (declaredType is EncryptedSqlType target && sourceType is not EncryptedSqlType)
            _ = deduction.Record(source, target);
    }

    /// <summary>Records the variables <paramref name="query"/>'s column at <paramref name="column"/> reads as encrypted where <paramref name="target"/>, which takes it, is; answers whether that settles the pair.</summary>
    internal static bool NoteAssigned(Selection query, int column, SqlType target) =>
        target is EncryptedSqlType encrypted && query.Schema[column] is not EncryptedSqlType && Current is { } deduction && deduction.Record(query, column, encrypted, 0);

    /// <summary>Remembers what the columns of a derived source, a CTE or a <c>MERGE</c>'s <c>USING</c> query are read from.</summary>
    internal static void NoteDerivedSource(BatchContext batch, string? alias, string[] names, Selection query)
    {
        if (Current is { } deduction)
            deduction.SourcesOf(batch).Add((alias, names, (column, encrypted, depth) => deduction.Record(query, column, encrypted, depth)));
    }

    /// <summary><see cref="NoteDerivedSource(BatchContext, string?, string[], Selection)"/> for a <c>VALUES</c> list, whose column at a place is one expression a row.</summary>
    internal static void NoteDerivedSource(BatchContext batch, string? alias, string[] names, List<Expression[]> rows)
    {
        if (Current is { } deduction)
            deduction.SourcesOf(batch).Add((alias, names, (column, encrypted, depth) => deduction.Record([.. rows.Select(row => row[column])], encrypted, depth)));
    }

    // Another statement's sources, aliased alike perhaps, are none of this one's.
    private List<(string? Alias, string[] Names, Func<int, EncryptedSqlType, int, bool> RecordColumn)> SourcesOf(BatchContext batch)
    {
        if (this.derivedStatement != batch.CurrentStatement.StartIndex)
        {
            this.derived.Clear();
            this.derivedStatement = batch.CurrentStatement.StartIndex;
        }
        return this.derived;
    }

    /// <summary>Records the variables a query's column reads, from every branch of a set operation.</summary>
    public bool Record(Selection query, int column, EncryptedSqlType encrypted, int depth) =>
        this.constructed.TryGetValue(query, out var rows) ? this.Record([.. rows.Select(row => row[column])], encrypted, depth)
        : query.SetOperands is var (left, right, _) ? this.Record(left, column, encrypted, depth) | this.Record(right, column, encrypted, depth)
        : query.ProjectionExpressions is { } projections && column < projections.Length && this.Record(projections[column], encrypted, depth);

    private bool Record(Expression?[] arms, EncryptedSqlType encrypted, int depth)
    {
        var recorded = false;
        foreach (var arm in arms)
            recorded |= this.Record(arm, encrypted, depth);
        return recorded;
    }

    /// <summary>Records the variables whose value <paramref name="source"/> passes on, if any.</summary>
    public bool Record(Expression? source, EncryptedSqlType encrypted, int depth = 0)
    {
        switch (source)
        {
            case Parenthesized parenthesized:
                return this.Record(parenthesized.Wrapped, encrypted, depth);
            case NamedExpression named:
                return this.Record(named.Inner, encrypted, depth);
            case VariableReference variable:
                this.Record(variable.VariableName, encrypted);
                return true;
            case Reference reference when depth < 8 && this.bound.TryGetValue(reference, out var read):
                return this.Record(read.Query, read.Column, encrypted, depth + 1);
            case Reference { ReferencedName: var name } when depth < 8:
                var recorded = false;
                foreach (var (alias, names, recordColumn) in this.derived.ToArray())
                {
                    if (name.ImmediateQualifier is not null && !name.QualifierIs(alias))
                        continue;
                    for (var i = 0; i < names.Length; i++)
                    {
                        if (!name.LeafIs(names[i]))
                            continue;
                        recorded |= recordColumn(i, encrypted, depth + 1);
                    }
                }
                return recorded;
            case CaseExpression caseExpression:
                return this.Record(caseExpression.ValueArms, encrypted, depth);
            case Iif iif:
                return this.Record(iif.ValueArms, encrypted, depth);
            case Coalesce coalesce:
                return this.Record(coalesce.Arguments, encrypted, depth);
            case Choose choose:
                return this.Record(choose.Values, encrypted, depth);
            case IsNullExpression isNull:
                return this.Record(isNull.Check, encrypted, depth) | this.Record(isNull.Replacement, encrypted, depth);
            case NullIf nullIf:
                return this.Record(nullIf.First, encrypted, depth);
            case ScalarSubqueryExpression subquery:
                return this.Record(subquery.Inner, 0, encrypted, depth);
            case { PureConversionOperand: { } converted }:
                return this.Record(converted, encrypted, depth);
            default:
                return false;
        }
    }

    public void Record(string variable, EncryptedSqlType encrypted) => this.FoundAnother |= this.Found.TryAdd(variable, encrypted);
}
