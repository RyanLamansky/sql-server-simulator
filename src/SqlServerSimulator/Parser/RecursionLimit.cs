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
    public int Levels = 100;
}
