namespace SqlServerSimulator;

/// <summary>
/// Options passed to <see cref="Simulation.ImportBacpac(string, out BacpacImportResult, BacpacImportOptions?)"/>
/// and its <see cref="Stream"/> overload. Defaulted-everything: the
/// parameterless constructor (and a <see langword="null"/>-defaulted
/// <c>options</c> argument) produce the simulator's standard import behavior.
/// </summary>
/// <remarks>
/// A <c>record class</c> for the with-expression update ergonomics
/// (<c>options with { DatabaseName = "audit" }</c>) and for cheap forward
/// compatibility as load knobs accumulate.
/// </remarks>
public sealed record class BacpacImportOptions
{
    /// <summary>
    /// Target database name inside the destination <see cref="Simulation"/>.
    /// <see langword="null"/> defers to the calling overload's default:
    /// <see cref="Path.GetFileNameWithoutExtension(string)"/> of the source
    /// path for the file-based overloads, the simulator's default database
    /// name for the stream-based overloads.
    /// </summary>
    /// <remarks>
    /// The import always creates a fresh database; a name that
    /// already exists in <see cref="Simulation"/> raises
    /// <see cref="InvalidOperationException"/> (matches DACFx's create-only
    /// import contract).
    /// </remarks>
    public string? DatabaseName { get; init; }

    /// <summary>
    /// Worker-thread cap for the per-table parallel data-load phase. <c>-1</c>
    /// (the default) uses <see cref="Environment.ProcessorCount"/>, matching
    /// the convention on <see cref="ParallelOptions"/>.
    /// Positive values cap at that many workers; the loader still won't spin
    /// up more workers than there are work items.
    /// </summary>
    /// <remarks>
    /// Test suites that already run their cases in parallel benefit from
    /// pinning to <c>1</c> here so the import doesn't contend with the
    /// per-test parallelism for CPU.
    /// </remarks>
    public int MaxDegreeOfParallelism { get; init; } = -1;

    /// <summary>
    /// Chooses which tables' rows the import loads: called once for each table
    /// the package holds data for, it returns <see langword="true"/> to load
    /// the rows and <see langword="false"/> to leave the table empty.
    /// <see langword="null"/> (the default) loads every table.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A table turned down costs neither time nor memory, which makes a
    /// package bloated by logs or history tables cheap to analyze. It still
    /// exists, with its columns, constraints and indexes, so the views,
    /// procedures and foreign keys naming it import as usual. A foreign key
    /// from a table holding rows to one left empty is marked untrusted
    /// (<c>sys.foreign_keys.is_not_trusted</c>), since its rows may reference
    /// keys that weren't loaded, and an identity column of an empty table
    /// starts again from its seed.
    /// </para>
    /// <para>
    /// The sizes passed in come from the package's directory, so a filter that
    /// records them and returns <see langword="false"/> lists what takes the
    /// space without loading any rows. A table with no rows has no data in the
    /// package and isn't asked about.
    /// </para>
    /// <para>
    /// The calls come one at a time on the importing thread, before any row
    /// loads. An exception the filter throws ends the import and leaves no
    /// database behind. Tables turned down aren't listed in
    /// <see cref="BacpacImportResult.Skipped"/>; their data files are counted
    /// in <see cref="BacpacImportResult.ElementCounts"/> under
    /// <c>_DataFileFiltered</c>.
    /// </para>
    /// </remarks>
    public Func<BacpacTableData, bool>? TableDataFilter { get; init; }
}

/// <summary>
/// One table's data in a package, as passed to
/// <see cref="BacpacImportOptions.TableDataFilter"/>.
/// </summary>
public sealed class BacpacTableData
{
    internal BacpacTableData(string schema, string name, long dataLength, long compressedLength)
    {
        this.Schema = schema;
        this.Name = name;
        this.DataLength = dataLength;
        this.CompressedLength = compressedLength;
    }

    /// <summary>The table's schema name, without brackets.</summary>
    public string Schema { get; }

    /// <summary>The table's name, without brackets.</summary>
    public string Name { get; }

    /// <summary>The size in bytes of the table's rows as exported, uncompressed.</summary>
    public long DataLength { get; }

    /// <summary>The size in bytes those rows take in the package.</summary>
    public long CompressedLength { get; }
}
