using SqlServerSimulator.Storage.Bacpac;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Imports a BACPAC file as a new database in this <see cref="Simulation"/>.
    /// When <paramref name="options"/> is <see langword="null"/> (or its
    /// <see cref="BacpacImportOptions.DatabaseName"/> is unset) the target
    /// name defaults to <c>Path.GetFileNameWithoutExtension(path)</c>.
    /// A <see cref="InvalidOperationException"/> fires when the resolved
    /// database name already exists in this simulation — bacpac import is a
    /// create-only operation, matching DACFx's contract. A package that can't
    /// load at all throws — <see cref="InvalidDataException"/> for an archive
    /// that doesn't read or holds no <c>model.xml</c>,
    /// <see cref="System.Xml.XmlException"/> for a model that doesn't parse —
    /// and leaves no database behind.
    /// </summary>
    /// <remarks>
    /// The file is read as the import goes and stays open until it ends, so a
    /// package of any size imports without being held in memory.
    /// <para>
    /// The "bacpac" name follows the <c>Bitmap</c> / <c>Sitemap</c> compound-word
    /// convention rather than treating "bacpac" as an acronym (DACFx itself
    /// uses <c>BacPackage</c>, expanding the abbreviation rather than coining
    /// <c>BacPac</c>).
    /// </para>
    /// </remarks>
    public void ImportBacpac(string path, out BacpacImportResult result, BacpacImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(path);
        options ??= new BacpacImportOptions();
        var databaseName = options.DatabaseName ?? Path.GetFileNameWithoutExtension(path);
        path = Path.GetFullPath(path);
        using var stream = File.OpenRead(path);
        ThrowIfImportTargetExists(databaseName);
        // Each reader opens the file for itself, while this handle keeps it
        // from being written to. A pipe can't be read twice, so it is buffered.
        if (stream.CanSeek)
            ImportBacpacCore(() => File.OpenRead(path), databaseName, options, out result);
        else
            ImportBacpacCore(Buffered(stream), databaseName, options, out result);
    }

    /// <summary>
    /// Imports a BACPAC stream as a new database in this <see cref="Simulation"/>.
    /// When <paramref name="options"/> is <see langword="null"/> (or its
    /// <see cref="BacpacImportOptions.DatabaseName"/> is unset) the target
    /// name defaults to <c>"simulated"</c> — the streaming overload has no
    /// filename to derive from. A <see cref="InvalidOperationException"/>
    /// fires when the resolved database name already exists in this
    /// simulation, and a package that can't load at all throws as the path
    /// overload's does, leaving no database behind.
    /// </summary>
    /// <remarks>
    /// The stream is read into memory whole, which limits it to about 2 GB;
    /// the path overload has no such limit.
    /// </remarks>
    public void ImportBacpac(Stream stream, out BacpacImportResult result, BacpacImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new BacpacImportOptions();
        var databaseName = options.DatabaseName ?? DefaultDatabaseName;
        // Ahead of the read, so a refused import leaves the stream for another try.
        ThrowIfImportTargetExists(databaseName);
        ImportBacpacCore(Buffered(stream), databaseName, options, out result);
    }

    private void ThrowIfImportTargetExists(string databaseName)
    {
        if (Databases.ContainsKey(databaseName))
            throw new InvalidOperationException($"A database named '{databaseName}' already exists in this Simulation. Import is a create-only operation; choose a different name via BacpacImportOptions.DatabaseName.");
    }

    /// <summary>
    /// Drains <paramref name="stream"/> into a byte buffer and returns a
    /// function opening it, each result with a cursor of its own. When the
    /// stream is seekable, sizes the buffer exactly from
    /// <see cref="Stream.Length"/>; otherwise grows a
    /// <see cref="MemoryStream"/> and snapshots its array.
    /// </summary>
    private static Func<Stream> Buffered(Stream stream)
    {
        byte[] buffer;
        if (stream.CanSeek)
        {
            buffer = new byte[checked((int)(stream.Length - stream.Position))];
            stream.ReadExactly(buffer);
        }
        else
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            buffer = copy.ToArray();
        }
        return () => new MemoryStream(buffer, writable: false);
    }

    private void ImportBacpacCore(Func<Stream> openArchive, string databaseName, BacpacImportOptions options, out BacpacImportResult result)
    {
        using var culture = CultureScope.Engine();
        result = new BacpacImportResult();
        var database = new Database(databaseName, this.ServerCollation) { CreateDate = DateTime.UtcNow };
        // Registers under lock and assigns a stored database_id (smallest free
        // id ≥ 5), the single-source-of-truth id DatabasesWithIds surfaces.
        RegisterUserDatabase(database);
        try
        {
            BacpacReader.Load(openArchive, this, database, options, result);
        }
        catch
        {
            // A package that doesn't load — a zip that doesn't read, a model
            // that doesn't parse — leaves no database behind, so its name is
            // free for another try.
            lock (this.Databases)
                _ = this.Databases.TryRemove(KeyValuePair.Create(databaseName, database));
            this.NoteDatabaseAdmissionChanged();
            this.CatalogRows.Invalidate();
            throw;
        }
        finally
        {
            // The new database adds schema not visible to any plan parsed
            // before this call; bump so a stale cache entry parsed under the
            // prior version misses lookup and re-parses.
            BumpSchemaVersion();
        }
    }
}
