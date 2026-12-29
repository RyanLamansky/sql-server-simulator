using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// What a clause of a grouped query may ask of the group it is computed for,
/// published as <see cref="BatchContext.Grouping"/> while it is:
/// <paramref name="current"/>, the grouping set the group is of, among
/// <paramref name="all"/> the query groups by, whose names are columns of
/// <paramref name="sources"/>.
/// </summary>
/// <param name="current">What the group's set groups by.</param>
/// <param name="all">The union of the query's grouping sets.</param>
/// <param name="sources">The query's sources.</param>
/// <param name="keyValue">
/// The current group's value of the grouping expression at a place among the
/// query's <c>FromClause.ReadGroupingKeys</c>.
/// </param>
internal sealed class GroupingScope(Expression[] current, List<Expression> all, FromSource[] sources, Func<int, SqlValue> keyValue)
{
    public readonly Func<int, SqlValue> KeyValue = keyValue;

    // By the argument's node, which a group asks about after a group.
    private readonly Dictionary<Expression, bool?> asked = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Whether the group's set groups by <paramref name="argument"/>, a
    /// <c>GROUPING</c>'s; null when no set of the query does.
    /// </summary>
    public bool? Keeps(Expression argument)
    {
        if (!this.asked.TryGetValue(argument, out var keeps))
            this.asked[argument] = keeps = Holds(all, argument, sources) ? Holds(current, argument, sources) : null;
        return keeps;
    }

    /// <summary>
    /// Whether <paramref name="argument"/> is one of <paramref name="grouping"/>,
    /// as a select item is (<see cref="Selection.GroupingKey"/>): each column
    /// by the source it is of, however it is qualified, so that <c>GROUPING
    /// (p.name)</c> isn't answered for a <c>c.name</c> grouped beside it.
    /// </summary>
    public static bool Holds(IReadOnlyList<Expression> grouping, Expression argument, FromSource[] sources)
    {
        var key = Selection.GroupingKey(sources, argument);
        foreach (var expression in grouping)
        {
            if (key.Equals(Selection.GroupingKey(sources, expression)))
                return true;
        }
        return false;
    }
}
