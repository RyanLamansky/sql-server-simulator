using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// One named binding from a <c>WITH</c> prefix. Lifetime is exactly one
/// following statement: <see cref="Simulation.CreateResultSetsForCommand"/>
/// populates <see cref="ParserContext.CteBindings"/> via <c>ParseCteBindings</c>
/// before dispatching to SELECT / INSERT / UPDATE / DELETE / MERGE, and
/// clears the slot at the start of the next iteration.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Plan"/> is null while the body is mid-parse — a sentinel so
/// <c>ParseSingleFromSource</c> can detect self-references. For non-recursive
/// CTEs the sentinel is replaced by the body's plan after parse. For
/// recursive CTEs the sentinel transitions into <see cref="IsRecursivePartParse"/>
/// mode after the anchor parses; subsequent self-references resolve into a
/// FromSource backed by <see cref="CurrentIterationRows"/>.
/// </para>
/// <para>
/// The fields beyond <see cref="Name"/> / <see cref="ColumnNames"/> are
/// mutable and used as scratch space during the body parse and during
/// recursive iteration, which one statement's one execution does.
/// </para>
/// </remarks>
internal sealed class CteBinding(string name, string[] columnNames, Database database)
{
    public readonly string Name = name;

    /// <summary>The database whose statement declared the CTE, whose <c>dbo</c> a write through it names.</summary>
    public readonly Database Database = database;

    /// <summary>
    /// The body's projected column names (or the rename list when present).
    /// Mutable so the parser can install the rename-list names after the
    /// body parse without needing to re-create the binding — the recursive
    /// Selection's closure captures this binding by reference and the
    /// runtime <see cref="CurrentIterationRows"/> / <see cref="MaxRecursion"/>
    /// slots must stay reachable through the same instance.
    /// </summary>
    public string[] ColumnNames = columnNames;

    /// <summary>The first token of the body, and the names its columns were given, for a reference that has it parsed again (<c>Simulation.CteUnderLockHints</c>).</summary>
    public (ParserContext.Checkpoint Start, string[]? RenameList) Body;

    /// <summary>The lock hints the body was parsed under (<see cref="BatchContext.InheritedLockHints"/>).</summary>
    public Selection.TableHintInfo LockHints;

    /// <summary>A binding error the body's parse held (<see cref="ParserContext.PendingBindError"/>), raised once the statement has parsed.</summary>
    public SimulatedSqlException? HeldBindError;

    /// <summary>Whether a branch of the body reads the CTE itself.</summary>
    public bool IsRecursive;

    /// <summary>The binding this one is the body of parsed again for one reference; null for a CTE's own.</summary>
    public CteBinding? Original;

    /// <summary>The CTEs the body reads, each with the lock hints of the reference.</summary>
    public readonly List<(CteBinding Cte, Selection.TableHintInfo LockHints)> Reads = [];

    /// <summary>The bodies parsed again under each set of lock hints a reference has asked for, which its other references asking the same share.</summary>
    public readonly List<CteBinding> UnderLockHints = [];

    /// <summary>
    /// The body's parsed plan, or <see langword="null"/> while parsing is
    /// in flight. Set once when the body's <c>Selection</c> resolves.
    /// </summary>
    public Selection? Plan;

    /// <summary>
    /// The CTE analyzed as an unstored view, built the first time a DML
    /// statement names it as its target.
    /// </summary>
    public Schemas.View? DmlTarget;

    /// <summary>
    /// Every FROM reference to the CTE, whose <see cref="FromSource.ReadColumns"/>
    /// together are what its body computes (see <see cref="TakesReaderDemand"/>).
    /// </summary>
    public readonly List<FromSource> Readers = [];

    /// <summary>
    /// Whether the statement the CTE prefixes is a <c>SELECT</c> or an
    /// <c>INSERT</c>, so nothing but its <see cref="Readers"/> reads the body's
    /// rows and the columns none of them reads may go uncomputed; a write
    /// through the CTE, or a <c>MERGE</c> reading it, reads every column.
    /// </summary>
    public bool TakesReaderDemand;

    /// <summary>
    /// Per-column types of the body, captured from the anchor branch in a
    /// recursive CTE so subsequent recursive branches can self-reference
    /// with a known schema. Null until the anchor parse completes.
    /// </summary>
    public SqlType[]? Schema;

    /// <summary>The masks of the body's columns over the branches parsed so far, which a self-reference reads them through.</summary>
    public DataMask?[]? Masks;

    /// <summary>
    /// True while a recursive CTE is parsing its recursive branches —
    /// signals <c>ParseSingleFromSource</c> to resolve self-references via
    /// <see cref="CurrentIterationRows"/> instead of raising. Set by the
    /// recursive-CTE body parser after the anchor branch completes.
    /// </summary>
    public bool IsRecursivePartParse;

    /// <summary>
    /// Set by <c>ParseSingleFromSource</c> when the recursive branch parses
    /// hit a self-reference. The recursive-CTE body parser reads this to
    /// classify each branch as anchor or recursive, and to enforce
    /// "exactly one self-reference per recursive branch" (Msg 253).
    /// </summary>
    public int SelfReferenceCountInCurrentBranch;

    /// <summary>
    /// Runtime slot read by the recursive branch's self-reference
    /// FromSource. The recursive-CTE Selection rebinds this between
    /// iterations: anchor rows for the first iteration, then the previous
    /// iteration's output rows for each subsequent iteration. Empty
    /// terminates iteration.
    /// </summary>
    public List<byte[]>? CurrentIterationRows;

    /// <summary>
    /// MAXRECURSION cap for the recursive iteration. Default 100 matches
    /// SQL Server; <c>OPTION (MAXRECURSION N)</c> on the surrounding
    /// statement overrides; <c>0</c> disables the check. The recursive
    /// Selection reads this value at execute time so the OPTION clause
    /// (parsed after the CTE binding) takes effect.
    /// </summary>
    public int MaxRecursion = 100;
}
