namespace SqlServerSimulator;

/// <summary>
/// The code paths of a batch <c>sp_describe_first_result_set</c> describes,
/// followed as <c>SET FMTONLY ON</c>'s walk meets each statement once in the
/// text's order: which of them reach the statement at the cursor with no
/// result set behind them, and the first set each has met. No condition is
/// evaluated, so both ways out of every branch are paths (probed 2026-12-28
/// against SQL Server 2025).
/// </summary>
internal sealed class FirstResultSetPaths
{
    /// <summary>Whether a path reaches the statement at the cursor with no result set behind it.</summary>
    public bool Open = true;

    /// <summary>How many statements the walk has met, a <c>BEGIN … END</c> apart.</summary>
    public int Statements;

    /// <summary>How many <c>ELSE</c> branches the walk is inside.</summary>
    public int ElseBranches;

    /// <summary>The error of the first path a missing object ended.</summary>
    public SimulatedSqlException? Missed;

    /// <summary>The first result set of each path that has met one, with the statement sending it and that statement's procedure.</summary>
    public readonly List<(SimulatedQueryResult Set, string Statement, string Procedure)> Sets = [];

    // What the body being walked has seen: whether a path left it for its
    // caller, and the labels paths jumped to ahead of the cursor.
    private bool left;
    private HashSet<string>? jumpedTo;
    private int depth;

    // Each procedure walked and whether a path reached its end, false while
    // the walk is inside it, and the ones it is inside, innermost last.
    private readonly Dictionary<Schemas.Procedure, bool> walked = [];
    private readonly List<Schemas.Procedure> inside = [];

    /// <summary>Whether any path reaches the end of what has been walked.</summary>
    public bool ReachesEnd => this.Open || this.left;

    /// <summary>Records the result set the open paths meet, closing them.</summary>
    public void Meet(SimulatedQueryResult set, string statement, string procedure)
    {
        if (this.Open)
            this.Sets.Add((set, statement, procedure));
        this.Open = false;
    }

    /// <summary>Closes the open paths over an object that isn't there.</summary>
    public void Miss(SimulatedSqlException missing)
    {
        if (this.Open)
            this.Missed ??= missing;
        this.Open = false;
    }

    /// <summary>A <c>RETURN</c>: the open paths leave the body.</summary>
    public void Return()
    {
        this.left |= this.Open;
        this.Open = false;
    }

    /// <summary>A <c>THROW</c>, or a <c>RAISERROR</c> of an error, which ends the batch's paths but returns a called body's to its caller.</summary>
    public void Fail()
    {
        this.left |= this.Open && this.depth != 0;
        this.Open = false;
    }

    /// <summary>A <c>GOTO</c>: the open paths carry on at <paramref name="label"/>.</summary>
    public void JumpTo(string label)
    {
        if (this.Open)
            _ = (this.jumpedTo ??= new(BuiltInToken.Comparer)).Add(label);
        this.Open = false;
    }

    /// <summary>A label, where the paths that jumped to it join the open ones.</summary>
    public void Arrive(string label) => this.Open |= this.jumpedTo?.Contains(label) == true;

    /// <summary>
    /// Whether the call of <paramref name="procedure"/> is walked: the first
    /// is, and another meets what that one did, leaving the paths open where
    /// it left them — closed from inside the procedure's own body.
    /// </summary>
    public bool Walks(Schemas.Procedure procedure)
    {
        if (this.walked.TryGetValue(procedure, out var reachesEnd))
        {
            this.Open = reachesEnd;
            return false;
        }
        this.walked[procedure] = false;
        this.inside.Add(procedure);
        return true;
    }

    /// <summary>Starts a called body, handing back what <see cref="LeaveBody"/> restores as it ends.</summary>
    public (bool Left, HashSet<string>? JumpedTo, int Procedures) EnterBody()
    {
        var outer = (this.left, this.jumpedTo, this.inside.Count);
        (this.left, this.jumpedTo) = (false, null);
        this.depth++;
        return outer;
    }

    public void LeaveBody((bool Left, HashSet<string>? JumpedTo, int Procedures) outer)
    {
        this.Open |= this.left;
        (this.left, this.jumpedTo) = (outer.Left, outer.JumpedTo);
        for (; this.inside.Count > outer.Procedures; this.inside.RemoveAt(this.inside.Count - 1))
            this.walked[this.inside[^1]] = this.Open;
        this.depth--;
    }
}
