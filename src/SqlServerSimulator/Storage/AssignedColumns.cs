using SqlServerSimulator.Parser;

namespace SqlServerSimulator.Storage;

/// <summary>
/// The columns of a table an UPDATE sets, from whichever list its statement
/// keeps them in; the default stands for every column, an INSERT's.
/// </summary>
internal readonly struct AssignedColumns
{
    private readonly IReadOnlyList<int>? ordinals;
    private readonly List<(int Ordinal, Expression Expr)>? assignments;

    public AssignedColumns(IReadOnlyList<int> ordinals) => this.ordinals = ordinals;

    public AssignedColumns(List<(int Ordinal, Expression Expr)> assignments) => this.assignments = assignments;

    /// <summary>Whether this names no list, and so every column.</summary>
    public bool IsAll => this.ordinals is null && this.assignments is null;

    public bool Contains(int ordinal)
    {
        if (this.assignments is not { } assigned)
            return this.ordinals?.Contains(ordinal) != false;
        foreach (var (set, _) in assigned)
        {
            if (set == ordinal)
                return true;
        }
        return false;
    }
}
