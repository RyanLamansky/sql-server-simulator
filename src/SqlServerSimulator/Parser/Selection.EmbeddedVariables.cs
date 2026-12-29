using SqlServerSimulator.Parser.Expressions;

namespace SqlServerSimulator.Parser;

partial class Selection
{
    /// <summary>
    /// The WHERE real plans a statement carrying <c>OPTION (RECOMPILE)</c> by,
    /// each variable's value standing for it: <c>(@id IS NULL OR id = @id)</c>
    /// is <c>id = 5</c> or nothing at all, <c>id = ISNULL(@id, id)</c> the same
    /// comparison once <c>@id</c> has a value, so that a search of many
    /// optional parameters seeks by those it is given (probed 2026-12-29
    /// against SQL Server 2025). <paramref name="excluders"/> themselves for
    /// any other statement, whose plan holds for whatever values come and
    /// reads the whole table, as real's does.
    /// </summary>
    private static List<BooleanExpression> EmbedVariables(List<BooleanExpression> excluders, BatchContext batch)
    {
        if (!batch.CurrentStatement.Recompiles || excluders.Count == 0)
            return excluders;
        var runtime = new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch);
        List<BooleanExpression> embedded = [];
        foreach (var excluder in excluders)
        {
            var (settled, rest) = Embed(excluder, runtime);
            if (settled == false)
                return [BooleanExpression.Never];
            rest?.CollectConjuncts(embedded);
        }
        return embedded;
    }

    // A predicate with its variables' values in it: what it comes to where no
    // column has a say, UNKNOWN being as good as false to a filter, else what
    // is left of it.
    private static (bool? Settled, BooleanExpression? Left) Embed(BooleanExpression predicate, RuntimeContext runtime)
    {
        List<BooleanExpression> terms = [];
        predicate.CollectConjuncts(terms);
        if (terms.Count > 1)
            return EmbedTerms(predicate, terms, absorbing: false, runtime);
        terms.Clear();
        predicate.CollectDisjuncts(terms);
        if (terms.Count > 1)
            return EmbedTerms(predicate, terms, absorbing: true, runtime);

        var state = (Columns: false, Repeats: true);
        predicate.Walk(ref state, static (node, shape, ref state) =>
        {
            state.Columns |= node is Reference;
            state.Repeats &= Repeats(node, shape);
            return state.Repeats;
        });
        if (!state.Repeats)
            return (null, predicate);
        if (state.Columns)
            return (null, WithSettledOperands(predicate, runtime));
        try
        {
            return (predicate.Run(runtime) == true, null);
        }
        catch (Exception error) when (error is SimulatedSqlException { MayBeAskedAgain: true } or NotSupportedException)
        {
            return (null, predicate);
        }
    }

    private static (bool? Settled, BooleanExpression? Left) EmbedTerms(BooleanExpression predicate, List<BooleanExpression> terms, bool absorbing, RuntimeContext runtime)
    {
        List<BooleanExpression> rest = [];
        var changed = false;
        foreach (var term in terms)
        {
            var (settled, left) = Embed(term, runtime);
            if (settled == absorbing)
                return (absorbing, null);
            changed |= settled is not null || !ReferenceEquals(left, term);
            if (settled is null)
                rest.Add(left!);
        }
        return rest.Count == 0 ? (!absorbing, null)
            : (null, !changed ? predicate : absorbing ? BooleanExpression.OrAll([.. rest]) : BooleanExpression.AndAll([.. rest]));
    }

    // A comparison whose side names a column it comes to nothing of, as
    // `ISNULL(@id, id)` does once `@id` has a value, with that value for it.
    private static BooleanExpression WithSettledOperands(BooleanExpression predicate, RuntimeContext runtime)
    {
        if (!predicate.TryGetEqualityOperands(out var left, out var right) && !predicate.TryGetRangeOperands(out left, out _, out right))
            return predicate;
        var settled = false;
        var rebuilt = BooleanExpression.TryRebindOperands(predicate, operand =>
        {
            if (operand is Reference || !operand.ReadsAnyColumn())
                return operand;
            try
            {
                var value = operand.Run(runtime);
                settled = true;
                return Value.NonLiteral(value);
            }
            catch (Exception error) when (error is SimulatedSqlException or NotSupportedException)
            {
                return operand;
            }
        });
        return settled && rebuilt is not null ? rebuilt : predicate;
    }
}
