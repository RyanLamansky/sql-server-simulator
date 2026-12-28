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

    public void BeginWalk()
    {
        this.FoundAnother = false;
        this.derived.Clear();
    }

    // The columns of the derived sources the walk has passed, by the source's
    // alias, each with the expressions it projects: `MERGE … USING (VALUES
    // (@i, @s)) AS q (id, ssn)` compares q.ssn, not @s.
    private readonly List<(string? Alias, string[] Names, Func<int, IEnumerable<Expression>> Projections)> derived = [];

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

    /// <summary>Remembers what the columns of a derived source, a CTE or a <c>MERGE</c>'s <c>USING</c> list are read from.</summary>
    internal static void NoteDerivedSource(string? alias, string[] names, Func<int, IEnumerable<Expression>> projections) =>
        Current?.derived.Add((alias, names, projections));

    /// <summary>Records the variables behind <paramref name="source"/>, if any.</summary>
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
            case Reference { ReferencedName: var name } when depth < 8:
                var recorded = false;
                foreach (var (alias, names, projections) in this.derived.ToArray())
                {
                    if (name.ImmediateQualifier is not null && !name.QualifierIs(alias))
                        continue;
                    for (var i = 0; i < names.Length; i++)
                    {
                        if (!name.LeafIs(names[i]))
                            continue;
                        foreach (var projected in projections(i))
                            recorded |= this.Record(projected, encrypted, depth + 1);
                    }
                }
                return recorded;
            default:
                return false;
        }
    }

    public void Record(string variable, EncryptedSqlType encrypted) => this.FoundAnother |= this.Found.TryAdd(variable, encrypted);
}
