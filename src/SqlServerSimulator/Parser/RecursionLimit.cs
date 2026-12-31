namespace SqlServerSimulator.Parser;

/// <summary>
/// How many levels a statement's recursive CTEs may go down, 100 unless its
/// <c>OPTION (MAXRECURSION n)</c> says otherwise and without end for 0. One
/// for the statement, held by the CTEs it declares and by its references to
/// views and inline functions, whose own CTEs it governs too (probed
/// 2026-12-31 against SQL Server 2025); the clause is read after them all.
/// </summary>
internal sealed class RecursionLimit
{
    /// <summary>What a view's body parsed for writes through it holds, being kept from one statement to the next: the limit of whichever write runs (<see cref="StatementContext.WriteRecursion"/>).</summary>
    public static readonly RecursionLimit OfTheWrite = new();

    public int Levels = 100;

    /// <summary>The limit of what holds <paramref name="held"/>, a CTE or a body read, as <paramref name="batch"/> runs it.</summary>
    public static RecursionLimit? For(BatchContext batch, RecursionLimit? held)
    {
        var limit = batch.InheritedRecursion ?? held;
        return ReferenceEquals(limit, OfTheWrite) ? batch.CurrentStatement.WriteRecursion ?? limit : limit;
    }
}
