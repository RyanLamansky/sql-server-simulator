using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// One statement's results of a call to a scalar function real inlines, by the
/// values it was given: a lookup function called for every row of a table runs
/// once per key it looks up, as the join real's plan makes of it does.
/// </summary>
/// <remarks>
/// A body real inlines has no effect and reads no clock
/// (<see cref="Schemas.ModuleInlining"/>), so within a statement, over which
/// the data is fixed, the same arguments come to the same value. One whose run
/// drew a value at random all the same, through a function it calls, isn't
/// kept (<see cref="SimulatedDbConnection.VolatileEvaluations"/>). A
/// constraint's, computed column's or default's call never keeps any: real
/// inlines none of them, and a <c>CHECK</c> counting its own table's rows sees
/// those written ahead of the one it judges.
/// </remarks>
internal sealed class InlinedCallResults
{
    /// <summary>The most results a call keeps.</summary>
    private const int Capacity = 4096;

    /// <summary>How many results a call keeps while none is asked for again, past which looking for one is only a cost.</summary>
    private const int CapacityUnread = 512;

    private readonly Dictionary<SqlValue[], SqlValue> results = new(UncorrelatedSubqueryCache.IdenticalValues.Instance);

    private bool anyReadAgain;

    /// <summary>Stands in the statement's memo for a call whose arguments can't key a result.</summary>
    private static readonly object Unkeyed = new();

    /// <summary>
    /// What <paramref name="call"/> keeps in the executing statement, or null
    /// when it keeps nothing.
    /// </summary>
    public static InlinedCallResults? Of(BatchContext batch, UserFunctionCall call)
    {
        var memo = batch.CurrentStatement.SubqueryResults ??= new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        if (!memo.TryGetValue(call, out var entry))
        {
            memo[call] = entry = !call.RunsUninlined && Array.TrueForAll(call.Function.Parameters, static parameter =>
                    parameter.TableType is null && !SqlType.IsMaxLength(parameter.Type) && UncorrelatedSubqueryCache.Keys(parameter.Type))
                ? new InlinedCallResults()
                : Unkeyed;
        }
        return entry is InlinedCallResults results && !results.IsExhausted() ? results : null;
    }

    private bool IsExhausted() => !this.anyReadAgain && this.results.Count >= CapacityUnread;

    public bool TryGet(SqlValue[] arguments, out SqlValue result)
    {
        if (!this.results.TryGetValue(arguments, out result))
            return false;
        this.anyReadAgain = true;
        return true;
    }

    public void Keep(SqlValue[] arguments, SqlValue result)
    {
        if (this.results.Count < Capacity)
            this.results[arguments] = result;
    }
}
