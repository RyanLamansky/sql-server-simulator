namespace SqlServerSimulator;

/// <summary>
/// A database's stored permission rows (<see cref="Database.Permissions"/>),
/// in the order <c>sys.database_permissions</c> lists them, with an index by
/// securable the permission checker reads instead of the whole list.
/// </summary>
/// <remarks>
/// Every database carries a few hundred seeded rows — <c>public</c>'s
/// <c>SELECT</c> on the system objects — so a check that walked the list paid
/// for all of them on each statement a restricted principal ran, several
/// times over when it checked columns. The index is rebuilt on the first read
/// after a change, which it knows by the rows' array
/// (<see cref="CopyOnWriteList{T}.Items"/>) no longer being the one it was
/// built from.
/// <para>
/// The seeded rows are the same immutable instances in every database, so
/// they stay the shared arrays they were seeded from (<see cref="Seed"/>)
/// until something reads or changes the list, which copies them in: a
/// simulation per test, read only by <c>dbo</c>, never does.
/// </para>
/// </remarks>
internal sealed class PermissionRows
{
    private readonly List<DatabasePermission[]> seeds = [];

    private CopyOnWriteList<DatabasePermission>? rows;

    /// <summary>The rows themselves, for a statement that edits them (<see cref="Simulation.EditLogged"/>).</summary>
    public CopyOnWriteList<DatabasePermission> Rows => Volatile.Read(ref this.rows) ?? this.Materialize();

    // Racing first reads settle on one copy, which a change then lands in.
    private CopyOnWriteList<DatabasePermission> Materialize()
    {
        CopyOnWriteList<DatabasePermission> built = new([.. this.seeds.SelectMany(static segment => segment)]);
        return Interlocked.CompareExchange(ref this.rows, built, null) ?? built;
    }

    private Index? index;

    private sealed class Index(DatabasePermission[] rows)
    {
        public readonly DatabasePermission[] Rows = rows;

        public readonly Dictionary<long, DatabasePermission[]> BySecurable =
            rows.GroupBy(static row => Key(row.Class, row.MajorId)).ToDictionary(static on => on.Key, static on => on.ToArray());
    }

    public CopyOnWriteList<DatabasePermission>.Enumerator GetEnumerator() => this.Rows.GetEnumerator();

    /// <summary>
    /// The rows stored on the (<paramref name="securableClass"/>,
    /// <paramref name="majorId"/>) securable, columns included, in stored order.
    /// </summary>
    public DatabasePermission[] On(byte securableClass, int majorId)
    {
        var rows = this.Rows.Items;
        var current = this.index;
        if (current is null || !ReferenceEquals(current.Rows, rows))
            this.index = current = new(rows);
        return current.BySecurable.TryGetValue(Key(securableClass, majorId), out var found) ? found : [];
    }

    private static long Key(byte securableClass, int majorId) => ((long)securableClass << 32) | (uint)majorId;

    /// <summary>
    /// Appends rows a database starts with, held as the shared array itself
    /// while nothing has read the list.
    /// </summary>
    public void Seed(DatabasePermission[] shared)
    {
        if (Volatile.Read(ref this.rows) is { } list)
            list.AddRange(shared);
        else
            this.seeds.Add(shared);
    }

    public void Add(DatabasePermission row) => this.Rows.Add(row);

    public void AddRange(DatabasePermission[] added) => this.Rows.AddRange(added);

    public bool Remove(DatabasePermission row) => this.Rows.Remove(row);

    public int RemoveAll(Predicate<DatabasePermission> match) => this.Rows.RemoveAll(match);

    /// <summary>Holds <paramref name="replacement"/> alone.</summary>
    public void Refill(DatabasePermission[] replacement) => this.Rows.Refill(replacement);

    public bool Contains(DatabasePermission row) => this.Rows.Contains(row);

    public bool Exists(Predicate<DatabasePermission> match) => this.Rows.Exists(match);

    public DatabasePermission? Find(Predicate<DatabasePermission> match) => this.Rows.Find(match);

    public DatabasePermission[] FindAll(Predicate<DatabasePermission> match) => this.Rows.FindAll(match);
}
