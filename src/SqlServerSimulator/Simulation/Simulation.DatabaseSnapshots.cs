using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;
using SqlServerSimulator.Storage.Backup;

namespace SqlServerSimulator;

// Database snapshots: CREATE DATABASE … AS SNAPSHOT OF, and the RESTORE that
// takes a database back to one. Real's shares the source's pages and copies
// each as it changes; here a snapshot is a second, read-only database built
// from the image a backup would hold, which the way back restores. Making and
// reading one was probed 2027-01-01 against SQL Server 2025.
partial class Simulation
{
    /// <summary>The snapshots of <paramref name="database"/> that exist.</summary>
    private List<Database> SnapshotsOf(Database database)
    {
        var snapshots = new List<Database>();
        foreach (var (_, candidate) in this.Databases)
        {
            if (ReferenceEquals(candidate.SnapshotOf, database))
                snapshots.Add(candidate);
        }
        snapshots.Sort(static (x, y) => x.Id.CompareTo(y.Id));
        return snapshots;
    }

    /// <summary>Refuses what a database with snapshots can't have done to it, <paramref name="verb"/> naming it.</summary>
    private void RejectWhileSnapshotsExist(Database database, string verb, byte state)
    {
        if (this.SnapshotsOf(database) is [var first, ..])
            throw SimulatedSqlException.DatabaseHasSnapshots(verb, first.Name, state);
    }

    /// <summary>
    /// Runs <c>CREATE DATABASE <paramref name="name"/> ON … AS SNAPSHOT OF
    /// <paramref name="sourceName"/></c>: the file list names every data file
    /// of the source and where its copy goes.
    /// </summary>
    private Database CreateDatabaseSnapshot(BatchContext batch, string name, string sourceName, List<DeclaredFilegroup>? groups, List<FileSpecification>? logFiles, bool collates)
    {
        if (this.Databases.ContainsKey(name))
            throw SimulatedSqlException.DatabaseAlreadyExists(name);
        if (!this.Databases.TryGetValue(sourceName, out var source))
            throw SimulatedSqlException.DatabaseDoesNotExist(sourceName);
        if (SystemDatabaseNames.Contains(source.Name))
            throw SimulatedSqlException.SnapshotOfSystemDatabase(source.Name);
        if (source.SnapshotOf is not null)
            throw SimulatedSqlException.SnapshotOfSnapshot();
        if (source.State != DatabaseState.Online)
            throw SimulatedSqlException.SnapshotOfDatabaseNotOnline();
        if (!PermissionEnforcement.IsOwner(batch, source))
            throw SimulatedSqlException.SnapshotByNonOwner(source.Name);
        if (collates || groups?.Exists(static group => group.Name is not null) == true)
            throw SimulatedSqlException.SnapshotWithFilegroup();
        if (logFiles is not null)
            throw SimulatedSqlException.SnapshotFileProperty("LOG", 5);

        var files = new List<DatabaseFile>();
        foreach (var spec in groups?.SelectMany(static group => group.Files) ?? [])
        {
            if ((spec.SizePages is not null ? "SIZE" : spec.MaxSizePages is not null ? "MAXSIZE" : spec.Growth is not null ? "FILEGROWTH" : null) is { } property)
                throw SimulatedSqlException.SnapshotFileProperty(property, 1);
            if (files.Exists(file => source.Collation.Equals(file.Name, spec.Name)))
                throw SimulatedSqlException.SnapshotFileRepeated(spec.Name!);
            if (Array.Find(source.FilesInOrder(), file => source.Collation.Equals(file.Name, spec.Name)) is not { } copied)
                continue;
            if (copied.IsLog)
                throw SimulatedSqlException.SnapshotOfLogFile(spec.Name!);
            files.Add(new(copied.FileId, isLog: false, copied.Name, spec.FileName!, copied.DataSpaceId, copied.SizePages, copied.MaxSizePages, copied.Growth, copied.IsPercentGrowth, copied.IsContainer));
        }
        foreach (var file in source.FilesInOrder())
        {
            if (!file.IsLog && !file.IsContainer && !files.Exists(copy => copy.FileId == file.FileId))
                throw SimulatedSqlException.SnapshotFileMissing(file.Name);
        }
        foreach (var file in files)
        {
            if (CanonicalServerPath(file.PhysicalName) is null)
                throw SimulatedSqlException.FileActivationError(file.PhysicalName);
            if (PhysicalPathInUse(this, file.PhysicalName))
                throw SimulatedSqlException.SnapshotFileExists(file.PhysicalName);
        }

        DatabaseImage image;
        var held = this.LockTablesForBackup(batch, UserTables(source));
        try
        {
            image = DatabaseImage.Capture(source, this.BrokerIfUsed);
        }
        finally
        {
            foreach (var resource in held)
                this.LockManager.Release(resource, LockMode.Shared, batch.Connection.LockOwner);
        }
        this.RestoreAsNewDatabase(image, existing: null, name, FilePathsOf(source), DatabaseState.Online, batch.CurrentStatement.UtcNow);
        var snapshot = this.Databases[name];
        snapshot.SnapshotFiles = [.. files.OrderBy(static file => file.FileId)];
        snapshot.SnapshotImage = image;
        snapshot.SnapshotLogBlock = source.BackupChain.Draw(this.LastAllocatedTransactionId, gap: 0);
        snapshot.AllowSnapshotIsolation = true;
        snapshot.BrokerEnabled = false;
        snapshot.IsReadOnly = true;
        snapshot.SnapshotOf = source;
        this.CatalogRows.Invalidate();
        return snapshot;
    }

    /// <summary>Parses the rest of <c>RESTORE DATABASE x FROM DATABASE_SNAPSHOT = y</c>, which takes nothing more, and runs it.</summary>
    private void ParseRevert(ParserContext context, BatchContext batch, string databaseName, string verb)
    {
        if (context.GetNextRequired() is not Operator { Character: '=' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        var snapshotName = context.Token is Literal ? ParseBackupStringValue(context, batch) : ParseBackupOperand(context, batch);
        context.MoveNextOptional();
        var malformed = context.Token is ReservedKeyword { Keyword: Keyword.With } || verb != "RESTORE DATABASE";
        if (malformed)
            _ = ParseBackupOptions(context, batch, "RESTORE", verb);
        else if (!IsStatementBoundary(context.Token))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (batch.IsSkipping)
            return;
        if (malformed)
            throw SimulatedSqlException.RevertMalformed(verb);
        if (batch.Connection.CurrentTransaction is not null)
            throw SimulatedSqlException.BackupInTransaction(verb);
        this.RevertToSnapshot(batch, databaseName, snapshotName);
    }

    /// <summary>
    /// Runs <c>RESTORE DATABASE <paramref name="databaseName"/> FROM
    /// DATABASE_SNAPSHOT = <paramref name="snapshotName"/></c>, by the
    /// documentation, this form being unprobed: the database goes back to what
    /// it was when its one snapshot was made, which stays to go back to again,
    /// and its log chain is broken.
    /// </summary>
    private void RevertToSnapshot(BatchContext batch, string databaseName, string snapshotName)
    {
        const string Verb = "RESTORE DATABASE";
        if (!this.Databases.TryGetValue(databaseName, out var database) || !this.Databases.TryGetValue(snapshotName, out var snapshot)
            || !ReferenceEquals(snapshot.SnapshotOf, database) || this.SnapshotsOf(database).Count != 1)
        {
            throw SimulatedSqlException.FollowedByBackupTerminating(SimulatedSqlException.RevertNotPossible(), Verb);
        }
        this.RejectRestoreWithoutPermission(batch, database, Verb);
        this.TakeExclusiveAccess(batch, database, Verb);

        var image = snapshot.SnapshotImage!;
        var split = $"{snapshot.SnapshotLogBlock:x8}";
        LogSessionLine(batch, $"Reverting database '{database.Name}' to the point in time of database snapshot '{snapshot.Name}' with split point LSN {ActiveLogSequence:x8}:{split}:0001 (0x{ActiveLogSequence:X8}{split.ToUpperInvariant()}0001). This is an informational message only. No user action is required.");
        var paths = FilePathsOf(database);
        if (!this.TryRestoreInPlace(image, database, paths, DatabaseState.Online))
        {
            var created = database.CreateDate;
            this.RestoreAsNewDatabase(image, database, database.Name, paths, DatabaseState.Online, created);
            database = this.Databases[databaseName];
            snapshot.SnapshotOf = database;
        }
        database.BackupChain.BreakLogChain();
        this.NoteDatabaseAdmissionChanged();
        LogDatabaseStartup(batch, database);
        _ = this.InsertMsdbRow(batch, "restorehistory", row =>
        {
            row["restore_date"] = SqlValue.FromDateTime(batch.CurrentStatement.UtcNow);
            row["destination_database_name"] = SqlValue.FromNVarchar(database.Name);
            row["user_name"] = SqlValue.FromNVarchar(batch.Connection.Security.Effective.LoginName);
            row["restore_type"] = SqlValue.FromString(CharSqlType.Get(1, Collation.Baseline, Coercibility.Implicit), "R");
            row["replace"] = SqlValue.FromBoolean(false);
            row["recovery"] = SqlValue.FromBoolean(true);
            row["restart"] = SqlValue.FromBoolean(false);
        });
    }
}
