namespace SqlServerSimulator;

// Database snapshots: making one, what a database with one refuses, and what
// one refuses itself (probed 2027-01-01 against SQL Server 2025 but for the
// way back to one, whose wordings are real's message catalog's).
partial class SimulatedSqlException
{
    /// <summary>Msg 1816: a snapshot of a system database.</summary>
    internal static SimulatedSqlException SnapshotOfSystemDatabase(string database) =>
        new($"Database snapshot on the system database {database} is not allowed.", 1816, 16, 1);

    /// <summary>Msg 1817: a snapshot by a login that neither owns the source nor administers the server.</summary>
    internal static SimulatedSqlException SnapshotByNonOwner(string database) =>
        new($"Only the owner of database \"{database}\" or the system administrator can create a database snapshot on it.", 1817, 16, 1);

    /// <summary>Msg 1821: a snapshot of a snapshot.</summary>
    internal static SimulatedSqlException SnapshotOfSnapshot() =>
        new("Cannot create a database snapshot on another database snapshot.", 1821, 16, 1);

    /// <summary>Msg 1822: a snapshot of a database that isn't online.</summary>
    internal static SimulatedSqlException SnapshotOfDatabaseNotOnline() =>
        new("The database must be online to have a database snapshot.", 1822, 16, 1);

    /// <summary>Msg 1825: a filegroup or a collation written for a snapshot.</summary>
    internal static SimulatedSqlException SnapshotWithFilegroup() =>
        new("Filegroups and collations cannot be specified for database snapshots.", 1825, 14, 1);

    /// <summary>Msg 1815: a file property, or a log file, written for a snapshot.</summary>
    internal static SimulatedSqlException SnapshotFileProperty(string property, byte state) =>
        new($"The {property} property cannot be used with database snapshot files.", 1815, 16, state);

    /// <summary>Msg 5104: a source's file named twice.</summary>
    internal static SimulatedSqlException SnapshotFileRepeated(string file) =>
        new($"File '{file}' already used.", 5104, 16, 1);

    /// <summary>Msg 5114: a source's log file named among those to copy.</summary>
    internal static SimulatedSqlException SnapshotOfLogFile(string file) =>
        new($"Log files, offline files, restoring files, and defunct files for database snapshots should not be specified. \"{file}\" is not an eligible file for a database snapshot.", 5114, 16, 1);

    /// <summary>Msg 5127: a data file of the source the list leaves out.</summary>
    internal static SimulatedSqlException SnapshotFileMissing(string file) =>
        new($"All files must be specified for database snapshot creation. Missing the file \"{file}\".", 5127, 16, 1);

    /// <summary>Msg 1823 and then Msg 5170: a snapshot's file on a taken path.</summary>
    internal static SimulatedSqlException SnapshotFileExists(string path) =>
        Aggregate([new("A database snapshot cannot be created because it failed to start.", 1823, 16, 2), PhysicalFileExists(path, 1)]);

    /// <summary>Msg 3709: what a database can't have done to it while a snapshot refers to it.</summary>
    internal static SimulatedSqlException DatabaseHasSnapshots(string verb, string snapshot, byte state) =>
        new($"Cannot {verb} the database while the database snapshot \"{snapshot}\" refers to it. Drop that database first.", 3709, 16, state);

    /// <summary>Msg 3706: detaching a snapshot.</summary>
    internal static SimulatedSqlException DetachOfSnapshot() =>
        new("Cannot DETACH a database snapshot.", 3706, 16, 1);

    /// <summary>Msg 5093: an <c>ALTER DATABASE</c> of a snapshot.</summary>
    internal static SimulatedSqlException AlterDatabaseOfSnapshot() =>
        new("The operation cannot be performed on a database snapshot.", 5093, 16, 1);

    /// <summary>Msg 902: renaming a snapshot.</summary>
    internal static SimulatedSqlException RenameOfSnapshot() =>
        new("To change the NAME, the database must be in state in which a checkpoint can be executed.", 902, 16, 1);

    /// <summary>Msg 3002: backing a snapshot up, or restoring onto one.</summary>
    internal static SimulatedSqlException BackupOfSnapshot(string verb) =>
        FollowedByBackupTerminating(new("Cannot BACKUP or RESTORE a database snapshot.", 3002, 16, 1), verb);

    /// <summary>Msg 3137: a way back naming no snapshot of the database, or one of several.</summary>
    internal static SimulatedSqlException RevertNotPossible() =>
        new("Database cannot be reverted. Either the primary or the snapshot names are improperly specified, all other snapshots have not been dropped, or there are missing files.", 3137, 16, 1);

    /// <summary>Msg 4355: anything more written in the statement that goes back to a snapshot.</summary>
    internal static SimulatedSqlException RevertMalformed(string verb) =>
        FollowedByBackupTerminating(new("The revert command is incorrectly specified. The RESTORE statement must be of the form: RESTORE DATABASE <x> FROM DATABASE_SNAPSHOT = <y>.", 4355, 16, 1), verb);
}
