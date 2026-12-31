using System.Data;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// The body of a view or inline function as the plan reading it keeps it from
/// one run to the next, so that a reference under an <c>APPLY</c>, in a
/// correlated subquery or in a function called per row parses it once. Each run
/// still takes the parse's locks and makes its permission checks
/// (<see cref="StatementPlanEntry.ReplayParse"/>); a parameter is found by name
/// in the run's own batch.
/// </summary>
/// <remarks>
/// Held by the reference's plan, which several commands may run at once, so
/// what it keeps is replaced whole and never changed.
/// </remarks>
internal sealed class InlinedBodyPlan(RecursionLimit? recursion = null)
{
    /// <summary>The limit of the statement the reference stands in; null for one no statement wrote.</summary>
    public readonly RecursionLimit? Recursion = recursion;

    private Kept? kept;

    /// <summary>The body kept for a reader of <paramref name="demand"/> under the session's settings, or null; the caller judges whether the schema still holds.</summary>
    public StatementPlanEntry? Find(bool[]? demand, SimulatedDbConnection connection) =>
        Volatile.Read(ref this.kept) is { } held && held.Serves(demand, connection) ? held.Entry : null;

    /// <summary>Keeps <paramref name="entry"/>, whose body has taken <paramref name="demand"/>.</summary>
    public void Keep(StatementPlanEntry entry, bool[]? demand, SimulatedDbConnection connection) =>
        Volatile.Write(ref this.kept, new Kept(entry, demand, connection));

    private sealed class Kept(StatementPlanEntry entry, bool[]? demand, SimulatedDbConnection connection)
    {
        public readonly StatementPlanEntry Entry = entry;
        private readonly bool[]? demand = demand;
        private readonly IsolationLevel isolation = connection.SessionIsolationLevel;
        private readonly DateTextSettings dateText = connection.DateTextSettings;
        private readonly bool concatNullYieldsNull = connection.ConcatNullYieldsNull;

        public bool Serves(bool[]? demand, SimulatedDbConnection connection) =>
            (ReferenceEquals(demand, this.demand) || (demand is not null && this.demand is not null && demand.AsSpan().SequenceEqual(this.demand)))
            && connection.SessionIsolationLevel == this.isolation
            && connection.ConcatNullYieldsNull == this.concatNullYieldsNull
            && connection.DateTextSettings.Equals(this.dateText);
    }
}
