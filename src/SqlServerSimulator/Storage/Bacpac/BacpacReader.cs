using System.Collections.Concurrent;
using System.IO.Compression;
using System.Runtime.ExceptionServices;

namespace SqlServerSimulator.Storage.Bacpac;

/// <summary>
/// Top-level loader for a <c>.bacpac</c> archive. Opens the OPC zip,
/// dispatches <c>model.xml</c> to <see cref="ModelXmlReader"/>, then loads
/// the <c>Data/&lt;schema&gt;.&lt;table&gt;/TableData-NNN-NNNNN.BCP</c>
/// entries in parallel — one worker per CPU, longest-processing-table-first.
/// </summary>
/// <remarks>
/// A bacpac is a SQL Server data-tier package wrapped in OPC packaging
/// (Open Packaging Conventions — the same zip-plus-relationships format as
/// .docx / .pptx). Top-level entries observed in AdventureWorks2025:
/// <c>[Content_Types].xml</c> (OPC manifest), <c>_rels/.rels</c> (OPC
/// relationships), <c>DacMetadata.xml</c> (DACFx version stamp),
/// <c>Origin.xml</c> (per-table BCP-file inventory),
/// <c>model.xml</c> (schema definition), and per-table data folders under
/// <c>Data/</c>.
/// </remarks>
internal static class BacpacReader
{
    /// <summary>
    /// Loads a bacpac into <paramref name="simulation"/>.
    /// <paramref name="openArchive"/> opens the package's bytes afresh, with a
    /// cursor of its own, each time it is called, so the data-load phase can
    /// hand each parallel worker its own <see cref="ZipArchive"/> view —
    /// <see cref="ZipArchive"/> isn't thread-safe across entries (its produced
    /// sub-streams share the archive's underlying-stream cursor).
    /// </summary>
    public static void Load(Func<Stream> openArchive, Simulation simulation, Database database, BacpacImportOptions options, BacpacImportResult result)
    {
        // DDL phase: serial. Uses one transient archive.
        using (var ddlStream = openArchive())
        using (var ddlArchive = new ZipArchive(ddlStream, ZipArchiveMode.Read))
        {
            var modelEntry = ddlArchive.GetEntry("model.xml")
                ?? throw new InvalidDataException("bacpac: model.xml entry not found.");
            using var modelStream = modelEntry.Open();
            ModelXmlReader.Apply(modelStream, simulation, database, result);
        }

        // Build per-table work items by enumerating the archive once on the
        // main thread. This pass also owns all serial result mutations:
        // _DataFile counter increments and missing-destination Skipped
        // entries.
        var filteredTables = new List<HeapTable>();
        var workItems = BuildTableWorkItems(openArchive, database, options.TableDataFilter, filteredTables, result);
        if (workItems.Count == 0)
        {
            ApplyDeferredDatabaseOptions(database, result);
            return;
        }

        // Parallel data load. Worker count is bounded by both the caller's
        // requested cap (-1 → Environment.ProcessorCount, matching
        // ParallelOptions.MaxDegreeOfParallelism conventions) and the
        // number of work items so we don't spin up workers that would
        // never dequeue anything. Workers pull from a concurrent queue, so
        // the LPT-sorted (longest-first) work-item list naturally produces
        // optimal scheduling: the heaviest table starts at t=0 and runs
        // alongside everything else.
        var queue = new ConcurrentQueue<TableWorkItem>(workItems);
        var cap = options.MaxDegreeOfParallelism > 0 ? options.MaxDegreeOfParallelism : Environment.ProcessorCount;
        var workerCount = Math.Min(cap, workItems.Count);
        var resultLock = new object();
        var tasks = new Task[workerCount];
        for (var w = 0; w < workerCount; w++)
        {
            tasks[w] = Task.Run(() =>
            {
                using var workerStream = openArchive();
                using var workerArchive = new ZipArchive(workerStream, ZipArchiveMode.Read);
                while (queue.TryDequeue(out var work))
                    ProcessTable(workerArchive, work, simulation, database, result, resultLock);
            });
        }
        Task.WaitAll(tasks);

        DistrustForeignKeysTo(filteredTables);
        ApplyDeferredDatabaseOptions(database, result);
    }

    /// <summary>
    /// Applies the database options that can only land once every row has
    /// been inserted — the read-only access mode, which would otherwise
    /// refuse the load's own writes.
    /// </summary>
    private static void ApplyDeferredDatabaseOptions(Database database, BacpacImportResult result)
    {
        if (result.DatabaseIsReadOnly)
            database.IsReadOnly = true;
    }

    /// <summary>
    /// Marks each foreign key untrusted whose referenced table the caller's
    /// filter left empty while its own table holds rows: those rows reference
    /// keys that aren't there, the state real calls unchecked data.
    /// </summary>
    private static void DistrustForeignKeysTo(List<HeapTable> filteredTables)
    {
        foreach (var table in filteredTables)
        {
            foreach (var key in table.IncomingForeignKeys)
            {
                if (key.ChildTable.Heap.RowCount > 0)
                    key.IsNotTrusted = true;
            }
        }
    }

    /// <summary>
    /// One per-table unit of parallel work. Each worker iterates
    /// <see cref="EntryNames"/> in declared order (DACFx names its BCP shards
    /// <c>TableData-NNN-NNNNN.BCP</c>, which sort lexicographically), opens
    /// each entry against the worker's own archive, decodes rows, and inserts
    /// into <see cref="Table"/>'s heap. Per-table ownership means
    /// <see cref="Heap.Insert"/> never needs a lock — only one worker ever
    /// touches a given heap.
    /// </summary>
    private sealed class TableWorkItem(string schemaName, string tableName, HeapTable table)
    {
        public readonly string SchemaName = schemaName;
        public readonly string TableName = tableName;
        public readonly HeapTable Table = table;
        public readonly List<string> EntryNames = [];
        public long TotalCompressedSize;
    }

    /// <summary>
    /// Walks the archive once, groups BCP entries by destination table,
    /// updates the <c>_DataFile</c> counter, and logs Skipped entries for
    /// data targeting tables that didn't materialize in the DDL phase.
    /// A table <paramref name="filter"/> turns down joins
    /// <paramref name="filteredTables"/> instead, its entries counted under
    /// <c>_DataFileFiltered</c> and never opened.
    /// Returns the list sorted descending by total compressed size so a
    /// dynamic-pull worker queue gets longest-processing-time-first
    /// scheduling for free (the heaviest table starts at t=0).
    /// </summary>
    private static List<TableWorkItem> BuildTableWorkItems(Func<Stream> openArchive, Database database, Func<BacpacTableData, bool>? filter, List<HeapTable> filteredTables, BacpacImportResult result)
    {
        using var stream = openArchive();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);

        var folders = new Dictionary<string, List<ZipArchiveEntry>>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            if (!entry.FullName.StartsWith("Data/", StringComparison.Ordinal)
                || !entry.FullName.EndsWith(".BCP", StringComparison.Ordinal))
            {
                continue;
            }

            result.IncrementElementCount("_DataFile");

            var folderEnd = entry.FullName.IndexOf('/', "Data/".Length);
            if (folderEnd < 0 || !entry.FullName.AsSpan("Data/".Length, folderEnd - "Data/".Length).Contains('.'))
            {
                result.AddSkipped(new BacpacSkipped("_DataFile", entry.FullName, "Not in a schema.table folder under Data/."));
                continue;
            }

            var folder = entry.FullName["Data/".Length..folderEnd];
            if (!folders.TryGetValue(folder, out var entries))
                folders[folder] = entries = [];
            entries.Add(entry);
        }

        var items = new Dictionary<HeapTable, TableWorkItem>();
        foreach (var (folder, entries) in folders)
        {
            var (schemaName, tableName, table) = ResolveDataFolder(folder, database);

            if (filter is not null)
            {
                var data = new BacpacTableData(schemaName, tableName, entries.Sum(entry => entry.Length), entries.Sum(entry => entry.CompressedLength));
                // The filter is the host's code.
                using var culture = CultureScope.Host();
                if (!filter(data))
                {
                    result.AddToElementCount("_DataFileFiltered", entries.Count);
                    if (table is not null)
                        filteredTables.Add(table);
                    continue;
                }
            }

            if (table is null)
            {
                foreach (var entry in entries)
                {
                    result.AddSkipped(new BacpacSkipped("_DataFile", entry.FullName,
                        $"Destination table {schemaName}.{tableName} not found — likely failed to load during DDL phase."));
                }
                continue;
            }

            if (!items.TryGetValue(table, out var item))
                items[table] = item = new TableWorkItem(schemaName, tableName, table);
            foreach (var entry in entries)
            {
                item.EntryNames.Add(entry.FullName);
                item.TotalCompressedSize += entry.CompressedLength;
            }
        }

        var ordered = items.Values.ToList();
        foreach (var item in ordered)
            item.EntryNames.Sort(StringComparer.Ordinal);
        ordered.Sort((a, b) => b.TotalCompressedSize.CompareTo(a.TotalCompressedSize));
        return ordered;
    }

    /// <summary>
    /// Iterates a single table's BCP shards in declared order, decoding into
    /// <see cref="TableWorkItem.Table"/>. Per-decode-failure entries land on
    /// <see cref="BacpacImportResult.Skipped"/> under <paramref name="resultLock"/>;
    /// the aggregate row count for the table updates the <c>_DataRows</c>
    /// counter once at the end (one lock acquire per table instead of per
    /// entry).
    /// </summary>
    private static void ProcessTable(ZipArchive archive, TableWorkItem work, Simulation simulation, Database database, BacpacImportResult result, object resultLock)
    {
        var tableRowCount = 0;
        foreach (var entryName in work.EntryNames)
        {
            var entry = archive.GetEntry(entryName);
            if (entry is null)
                continue;

            try
            {
                using var rawStream = entry.Open();
                using var bcpStream = new BufferedStream(rawStream, 64 * 1024);
                tableRowCount += LoadRowsFromBcp(bcpStream, work.Table, work.SchemaName, work.TableName, simulation, database, result);
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException
                or EndOfStreamException or ArgumentOutOfRangeException
                or ArgumentException or OverflowException or FormatException
                or IndexOutOfRangeException)
            {
                lock (resultLock)
                {
                    result.AddSkipped(new BacpacSkipped("_DataFile", entryName,
                        $"BCP decode failed ({ex.GetType().Name}): {ex.Message}"));
                }
            }
        }

        if (tableRowCount > 0)
        {
            lock (resultLock)
            {
                result.AddToElementCount("_DataRows", tableRowCount);
            }
        }
    }

    /// <summary>
    /// Walks the per-row BCP stream and pokes each row directly into the
    /// destination heap. Bypasses the simulator's INSERT machinery — no
    /// IDENTITY allocation (bacpac data carries the original identity
    /// values), no FK enforcement, no triggers (data is already consistent
    /// from the source DB). Returns the number of rows successfully
    /// inserted; the caller aggregates per-table to update the
    /// <c>_DataRows</c> counter under the result lock.
    /// </summary>
    private static int LoadRowsFromBcp(BufferedStream bcpStream, HeapTable table, string schemaName, string tableName, Simulation simulation, Database database, BacpacImportResult result)
    {
        var qualifiedKey = $"[{schemaName.Replace("]", "]]", StringComparison.Ordinal)}].[{tableName.Replace("]", "]]", StringComparison.Ordinal)}]";
        var columnIsAlias = result.TableColumnIsAlias.TryGetValue(qualifiedKey, out var flags)
            ? flags
            : new bool[table.Columns.Length];

        // BCP files don't carry data for computed columns — neither real bcp.exe
        // nor DACFx export them. Filter computed columns out of the per-row
        // wire layout (read N wire values); each wire column's full-table
        // ordinal is tracked so a persisted computed column (which IS part of
        // the physical row) can be computed from its sibling values below.
        var wireColumns = new List<HeapColumn>(table.Columns.Length);
        var wireIsAlias = new List<bool>(table.Columns.Length);
        var wireToFullOrdinal = new List<int>(table.Columns.Length);
        var hasPersistedComputed = false;
        for (var i = 0; i < table.Columns.Length; i++)
        {
            var column = table.Columns[i];
            if (column.Computed is not null)
            {
                // A persisted computed column has a storage slot (IsStored) but
                // no BCP wire bytes — it must be recomputed at load time.
                hasPersistedComputed |= column.IsStored;
                continue;
            }
            wireColumns.Add(column);
            wireIsAlias.Add(i < columnIsAlias.Length && columnIsAlias[i]);
            wireToFullOrdinal.Add(i);
        }
        var wireCols = wireColumns.ToArray();
        // The wire shape of a column is fixed for the whole stream, so resolve
        // it once here rather than re-deciding it per row.
        var decoders = BcpRowReader.ResolveDecoders(wireCols, wireIsAlias.ToArray());

        // Fast path: no persisted computed column, so the wire layout IS the
        // stored layout (non-persisted computed columns aren't stored) — encode
        // the N wire values directly, matching any DML-produced row shape.
        if (!hasPersistedComputed)
            return LoadWireRows(bcpStream, table, wireCols, decoders);

        // Compute path: a persisted computed column participates in storage but
        // isn't on the wire. Read the wire values into their full-table
        // ordinals, evaluate every computed column against its siblings (as a
        // normal INSERT would), then project down to the stored layout.
        var wireOrdinals = wireToFullOrdinal.ToArray();
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        connection.CurrentDatabase = database;
        using var command = connection.CreateCommand();
        // BatchContext's ParserContext requires a non-empty CommandText; the
        // batch is used only as an evaluation context for the pre-parsed
        // computed-column expression trees, never re-parsed, so a whitespace
        // batch text suffices.
        command.CommandText = " ";
        var batch = new Parser.BatchContext(command);

        var rowCount = 0;
        var identityOrdinal = IdentityOrdinalOf(wireCols);
        Int128? identityMax = null;
        // The full-row buffer is rewritten in full every iteration — the wire
        // copy covers every non-computed column and EvaluateComputedColumns
        // covers the rest — so one serves the whole stream.
        var full = new SqlValue[table.Columns.Length];
        var rows = new BcpRows(bcpStream, decoders, wireCols);
        byte[]? rowBytes = null;
        while (rows.Next() is { } wireValues)
        {
            if (identityOrdinal >= 0)
                TrackIdentityMax(wireValues[identityOrdinal], ref identityMax);
            for (var w = 0; w < wireValues.Length; w++)
                full[wireOrdinals[w]] = wireValues[w];
            Simulation.EvaluateComputedColumns(table, full, batch);
            var stored = Simulation.ProjectStoredValues(table, full);
            var length = RowEncoder.EncodeRowInto(table.StoredColumns, stored, table.Heap, ref rowBytes);
            _ = table.Heap.Insert(rowBytes.AsSpan(0, length));
            rowCount++;
        }

        if (identityOrdinal >= 0)
            ObserveIdentityMax(wireCols[identityOrdinal], identityMax);
        return rowCount;
    }

    private static int LoadWireRows(BufferedStream bcpStream, HeapTable table, HeapColumn[] wireCols, BcpRowReader.ColumnDecoder[] decoders)
    {
        var rowCount = 0;
        var identityOrdinal = IdentityOrdinalOf(wireCols);
        Int128? identityMax = null;
        // One encoded-bytes buffer for the whole stream, since Insert copies
        // into the page.
        var rows = new BcpRows(bcpStream, decoders, wireCols);
        byte[]? rowBytes = null;
        while (rows.Next() is { } values)
        {
            if (identityOrdinal >= 0)
                TrackIdentityMax(values[identityOrdinal], ref identityMax);
            var length = RowEncoder.EncodeRowInto(wireCols, values, table.Heap, ref rowBytes);
            _ = table.Heap.Insert(rowBytes.AsSpan(0, length));
            rowCount++;
        }

        if (identityOrdinal >= 0)
            ObserveIdentityMax(wireCols[identityOrdinal], identityMax);
        return rowCount;
    }

    /// <summary>The ordinals of <paramref name="columns"/>' <c>xml(collection)</c> columns.</summary>
    private static int[] TypedXmlOrdinals(HeapColumn[] columns)
    {
        var ordinals = new List<int>();
        for (var i = 0; i < columns.Length; i++)
        {
            if (columns[i].XmlSchemaCollection is not null)
                ordinals.Add(i);
        }
        return [.. ordinals];
    }

    /// <summary>
    /// Validates and canonicalizes each typed <c>xml</c> value of one row, as
    /// the write path does for every assignment — so an import is held to the
    /// same schema an <c>INSERT</c> is, and a value stored in a form real
    /// wouldn't have written comes back canonical.
    /// </summary>
    private static void ValidateTypedXml(HeapColumn[] columns, int[] typedXml, SqlValue[] values)
    {
        foreach (var ordinal in typedXml)
            values[ordinal] = Parser.Expressions.Cast.ValidateTypedXml(values[ordinal], columns[ordinal].XmlSchemaCollection, document: false);
    }

    /// <summary>
    /// One BCP stream's rows in stream order, each typed <c>xml</c> value
    /// validated and canonicalized (<see cref="ValidateTypedXml"/>). A row
    /// comes back in a buffer a later row overwrites, which nothing downstream
    /// retains: the encoder copies what it needs into the row bytes.
    /// </summary>
    /// <remarks>
    /// A table with a typed column is read a batch of rows at a time, and the
    /// batch validated across the thread pool: a value's validation costs many
    /// times the rest of its row's load, and one table can carry most of a
    /// bacpac's xml — AdventureWorks' <c>Person.Person</c>, whose load was most
    /// of the import's wall clock while the other workers sat idle. A value
    /// that fails, or a row the stream can't decode, raises as a row-at-a-time
    /// load would, after the rows ahead of it. The batch's threads read the
    /// collection's compiled schemas at once, as two sessions writing to one
    /// typed column do; nothing changes a compiled set.
    /// </remarks>
    private sealed class BcpRows
    {
        private const int BatchRows = 256;

        private readonly BufferedStream stream;
        private readonly BcpRowReader.ColumnDecoder[] decoders;
        private readonly HeapColumn[] columns;
        private readonly int[] typedXml;
        private readonly SqlValue[][] batch;
        private readonly ExceptionDispatchInfo?[] failures;
        private ExceptionDispatchInfo? undecodable;
        private int count, next;

        public BcpRows(BufferedStream stream, BcpRowReader.ColumnDecoder[] decoders, HeapColumn[] columns)
        {
            this.stream = stream;
            this.decoders = decoders;
            this.columns = columns;
            this.typedXml = TypedXmlOrdinals(columns);
            this.batch = new SqlValue[this.typedXml.Length == 0 ? 1 : BatchRows][];
            for (var i = 0; i < this.batch.Length; i++)
                this.batch[i] = new SqlValue[decoders.Length];
            this.failures = new ExceptionDispatchInfo?[this.typedXml.Length == 0 ? 0 : BatchRows];
        }

        /// <summary>The next row, or null past the stream's last.</summary>
        public SqlValue[]? Next()
        {
            if (this.typedXml.Length == 0)
                return BcpRowReader.TryReadRow(this.stream, this.decoders, this.batch[0]) ? this.batch[0] : null;
            if (this.next == this.count)
            {
                this.undecodable?.Throw();
                if (!this.ReadBatch())
                    return null;
            }
            this.failures[this.next]?.Throw();
            return this.batch[this.next++];
        }

        private bool ReadBatch()
        {
            this.next = this.count = 0;
            try
            {
                while (this.count < BatchRows && BcpRowReader.TryReadRow(this.stream, this.decoders, this.batch[this.count]))
                    this.count++;
            }
#pragma warning disable CA1031 // A row the stream can't decode raises once the rows ahead of it are taken.
            catch (Exception failure)
#pragma warning restore CA1031
            {
                this.undecodable = ExceptionDispatchInfo.Capture(failure);
                if (this.count == 0)
                    this.undecodable.Throw();
            }
            Array.Clear(this.failures);
            _ = Parallel.For(0, this.count, row =>
            {
                try
                {
                    ValidateTypedXml(this.columns, this.typedXml, this.batch[row]);
                }
#pragma warning disable CA1031 // Whatever a row's validation raises is rethrown in stream order, as the row is reached.
                catch (Exception failure)
#pragma warning restore CA1031
                {
                    this.failures[row] = ExceptionDispatchInfo.Capture(failure);
                }
            });
            return this.count > 0;
        }
    }

    /// <summary>
    /// The ordinal of <paramref name="columns"/>' IDENTITY column, or -1 when
    /// it has none. A table carries at most one.
    /// </summary>
    private static int IdentityOrdinalOf(HeapColumn[] columns)
    {
        for (var i = 0; i < columns.Length; i++)
        {
            if (columns[i].Identity is not null)
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Folds one loaded row's identity value into the running maximum. Tracked
    /// per stream and applied once rather than observed per row, which keeps
    /// the counter's lock off the load loop.
    /// </summary>
    private static void TrackIdentityMax(SqlValue value, ref Int128? runningMax)
    {
        if (value.IsNull)
            return;
        var current = IdentityState.FromSqlValue(value);
        if (runningMax is not Int128 seen || current > seen)
            runningMax = current;
    }

    /// <summary>
    /// Advances the column's identity counter past every value the load
    /// carried, the way an <c>IDENTITY_INSERT ON</c> insert of the same rows
    /// would. Without it the counter sits at its declared seed and the first
    /// insert into an imported table re-issues a key the data already holds —
    /// real's own import leaves <c>IDENT_CURRENT</c> at the loaded maximum.
    /// </summary>
    private static void ObserveIdentityMax(HeapColumn column, Int128? loadedMax)
    {
        if (loadedMax is Int128 value)
            column.Identity!.ObserveExplicit(value);
    }

    /// <summary>
    /// The schema and table a <c>Data/</c> folder's name stands for, and the
    /// table itself when the DDL phase created it.
    /// </summary>
    /// <remarks>
    /// DacFx joins the two names with a dot and percent-encodes every
    /// character a URI reserves, but not a dot inside either name, so
    /// <c>[Order Details]</c> is <c>dbo.Order%20Details</c> and
    /// <c>[my.sch].[t.u]</c> is <c>my.sch.t.u</c> (probed 2026-12-19 with a
    /// sqlpackage 170.4 export of SQL Server 2025). The separator is
    /// therefore the first dot that splits the name into a table that exists,
    /// or simply the first dot when none does.
    /// </remarks>
    private static (string Schema, string Name, HeapTable? Table) ResolveDataFolder(string folder, Database database)
    {
        var name = Uri.UnescapeDataString(folder);
        var firstDot = name.IndexOf('.', StringComparison.Ordinal);
        for (var dot = firstDot; dot >= 0; dot = name.IndexOf('.', dot + 1))
        {
            if (database.Schemas.TryGetValue(name[..dot], out var schema)
                && schema.HeapTables.TryGetValue(name[(dot + 1)..], out var table))
            {
                return (name[..dot], name[(dot + 1)..], table);
            }
        }
        return (name[..firstDot], name[(firstDot + 1)..], null);
    }
}
