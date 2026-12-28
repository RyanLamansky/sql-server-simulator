namespace SqlServerSimulator;

// The error set the sp_help family raises (sp_help / sp_helptext /
// sp_helpindex / sp_helpconstraint). Real SQL Server's procs surface these
// through `raiserror(<msgid>, -1, -1, …)` against sys.messages, so the
// severity / state / wording below are the catalog rows' own — all
// probe-confirmed against SQL Server 2025 (2026-07-31).
partial class SimulatedSqlException
{
    /// <summary>
    /// Mimics SQL Server's Msg 15009 — the sp_help family's "object not
    /// found" error. Both substitutions are as-written: <paramref name="objectName"/>
    /// is the caller's <c>@objname</c> string verbatim (qualifier included)
    /// and <paramref name="databaseName"/> is the current database.
    /// </summary>
    internal static SimulatedSqlException HelpObjectDoesNotExist(string objectName, string databaseName) =>
        new($"The object '{objectName}' does not exist in database '{databaseName}' or is invalid for this operation.", 15009, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15250 — a three-part <c>@objname</c> whose
    /// database component names some database other than the current one.
    /// The message carries no substitution.
    /// </summary>
    internal static SimulatedSqlException HelpObjectNotInCurrentDatabase() =>
        new("The database name component of the object qualifier must be the name of the current database.", 15250, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15251 — a catalog procedure's option argument
    /// outside its accepted values, naming the option and the values it takes
    /// (<c>sp_special_columns</c>' <c>@col_type</c> must be <c>'R' or 'V'</c>).
    /// </summary>
    internal static SimulatedSqlException InvalidProcedureOption(string option, string accepted) =>
        new($"Invalid '{option}' specified. It must be {accepted}.", 15251, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15252 — <c>sp_fkeys</c> given neither a
    /// primary-key nor a foreign-key table name. The message carries no
    /// substitution.
    /// </summary>
    internal static SimulatedSqlException ForeignKeyTableNameRequired() =>
        new("The primary or foreign key table name must be given.", 15252, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15197 — <c>sp_helptext</c> on an object that
    /// stores no definition text (a table, a sequence, a synonym). Real
    /// reaches it by finding no <c>syscomments</c> rows for the object.
    /// </summary>
    internal static SimulatedSqlException HelpNoTextForObject(string objectName) =>
        new($"There is no text for object '{objectName}'.", 15197, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15218 — <c>sp_helptext @objname, @columnname</c>
    /// where <c>@objname</c> isn't a table (real accepts a table or a
    /// table-valued function; every other object kind lands here).
    /// </summary>
    internal static SimulatedSqlException HelpObjectIsNotATable(string objectName) =>
        new($"Object '{objectName}' is not a table.", 15218, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15645 — the <c>@columnname</c> argument names
    /// a column the object doesn't have.
    /// </summary>
    internal static SimulatedSqlException HelpColumnDoesNotExist(string columnName) =>
        new($"Column '{columnName}' does not exist.", 15645, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15646 — the <c>@columnname</c> argument names
    /// a real column rather than a computed one. <c>sp_helptext</c>'s column
    /// form only reports computed-column definitions.
    /// </summary>
    internal static SimulatedSqlException HelpColumnIsNotComputed(string columnName) =>
        new($"Column '{columnName}' is not a computed column.", 15646, 16, 1);

    /// <summary>Mimics SQL Server's Msg 15657: <c>sp_db_vardecimal_storage_format</c> setting a system database's.</summary>
    internal static SimulatedSqlException VardecimalInSystemDatabase(string databaseName) =>
        new($"Vardecimal storage format is not available in system database '{databaseName}'.", 15657, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15010 — <c>sp_helpdb</c>'s "no such database"
    /// error. A NULL <paramref name="databaseName"/> renders as the empty
    /// string, matching <c>raiserror</c>'s NULL substitution.
    /// </summary>
    internal static SimulatedSqlException HelpDatabaseDoesNotExist(string databaseName) =>
        new($"The database '{databaseName}' does not exist. Supply a valid database name. To see available databases, use sys.databases.", 15010, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15325 — <c>sp_helpfile</c>'s <c>@filename</c>
    /// argument naming no file of the current database. Real raises it as
    /// <c>raiserror(15325, -1, -1, 'file', @filename)</c>, so the first
    /// substitution is the fixed word <c>file</c>.
    /// </summary>
    internal static SimulatedSqlException HelpFileDoesNotExist(string fileName) =>
        new($"The current database does not contain a file named '{fileName}'.", 15325, 16, 1);

    /// <summary>
    /// Msg 15325 as <c>sp_helpfilegroup</c> raises it, the substitution being
    /// the word <c>filegroup</c> (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException HelpFilegroupDoesNotExist(string filegroupName) =>
        new($"The current database does not contain a filegroup named '{filegroupName}'.", 15325, 16, 1);

    /// <summary>Mimics SQL Server's Msg 15012 — <c>sp_helpdevice</c> naming a backup device that doesn't exist.</summary>
    internal static SimulatedSqlException BackupDeviceDoesNotExist(string deviceName) =>
        new($"The device '{deviceName}' does not exist. Use sys.backup_devices to show available devices.", 15012, 16, 1);

    /// <summary>Mimics SQL Server's Msg 15019 — <c>sp_helpextendedproc</c> naming something that is no extended procedure.</summary>
    internal static SimulatedSqlException NotAnExtendedProcedure(string name) =>
        new($"The extended stored procedure '{name}' does not exist.", 15019, 16, 1);

    /// <summary>Mimics SQL Server's Msg 15420 — <c>sp_helpntgroup</c> naming a Windows group the database has no user for.</summary>
    internal static SimulatedSqlException WindowsGroupDoesNotExist(string groupName) =>
        new($"The group '{groupName}' does not exist in this database.", 15420, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 591 state 51 — <c>sp_getbindtoken</c>'s argument
    /// not passed <c>OUTPUT</c>, which ends the batch (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException BindTokenParameterNotOutput() =>
        new("sp_getbindtoken: The formal parameter \"@out_token\" was defined as OUTPUT, but the actual parameter was not declared as OUTPUT.", 591, 16, 51) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server's Msg 3921 — <c>sp_getbindtoken</c> outside a
    /// transaction, which ends the batch (probed 2026-10-04 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException NoTransactionForBindToken() =>
        new("Cannot get a transaction token if there is no transaction active. Reissue the statement after a transaction has been started", 3921, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server's Msg 3909 — an <c>sp_bindsession</c> token that is no
    /// token, which ends the batch: state 1 for one shorter than a token's 32
    /// characters, 3 for one of nothing but its padding character, and 2 for
    /// any other no transaction was given (probed 2026-10-04 and 2026-10-07
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException BindTokenIsInvalid(byte state) =>
        new("Session binding token is invalid.", 3909, 16, state) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server's Msg 3922 — an <c>sp_bindsession</c> token whose
    /// transaction has ended and whose session has gone, or the caller's own
    /// token once binding has made it leave its transaction (probed 2026-10-07
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException BindTransactionDoesNotExist() =>
        new("Cannot enlist in the transaction because the transaction does not exist.", 3922, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server's informational Msg 3924 — <c>sp_bindsession</c>
    /// called by a session already in a transaction, which it leaves before
    /// binding: its own is rolled back (probed 2026-10-07 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedError SessionDefectedFromTransactionMessage(SimulatedDbConnection connection) =>
        new(@class: 0, lineNumber: 1, message: "The session was enlisted in an active user transaction while trying to bind to a new transaction. The session has defected from the previous user transaction.", number: 3924, procedure: "sp_bindsession", server: connection.DataSource, source: "SqlServerSimulator", state: 1);

    /// <summary>
    /// Mimics SQL Server's informational Msg 3926 — the first batch a session
    /// runs after another session it shared a transaction with, through
    /// <c>sp_bindsession</c>, committed or rolled it back (probed 2026-10-07
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedError TransactionEndedByAnotherSessionMessage(SimulatedDbConnection connection) =>
        new(@class: 0, lineNumber: 1, message: "The transaction active in this session has been committed or aborted by another session.", number: 3926, procedure: "", server: connection.DataSource, source: "SqlServerSimulator", state: 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15300 — <c>sp_helprotect</c>'s
    /// <c>@permissionarea</c> argument containing neither <c>O</c> nor
    /// <c>S</c>. Real upper-cases the argument before reporting it and
    /// substitutes a NULL with <c>?</c>; the valid-letter set is the literal
    /// <c>o,s</c> the proc passes.
    /// </summary>
    internal static SimulatedSqlException HelpPermissionAreaIsNotValid(string permissionArea) =>
        new($"No recognized letter is contained in the parameter value for General Permission Type ({permissionArea}). Valid letters are in this set: o,s .", 15300, 11, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15302 — <c>sp_helprotect</c>'s <c>@name</c>
    /// carrying a database qualifier. Distinct from the sp_help family's Msg
    /// 15250: this proc refuses the qualifier outright rather than checking it
    /// against the current database. The message carries no substitution.
    /// </summary>
    internal static SimulatedSqlException HelpProtectNameIsDatabaseQualified() =>
        new("Database_Name should not be used to qualify owner.object for the parameter into this procedure.", 15302, 11, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15253 — <c>sp_helprotect</c>'s <c>@name</c>
    /// failing to parse as a dotted SQL identifier.
    /// </summary>
    internal static SimulatedSqlException HelpNameIsNotAnIdentifier(string name) =>
        new($"Syntax error parsing SQL identifier '{name}'.", 15253, 11, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15330 — <c>sp_helprotect</c> reporting on a
    /// filter that selected no permission rows. The message carries no
    /// substitution.
    /// </summary>
    internal static SimulatedSqlException HelpNoMatchingRowsToReport() =>
        new("There are no matching rows on which to report.", 15330, 11, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15412 — <c>sp_helpsrvrolemember</c> /
    /// <c>sp_helpsrvrole</c> given a name that is no fixed server role (a
    /// custom server role included, for the first).
    /// </summary>
    internal static SimulatedSqlException NotAKnownFixedRole(string name) =>
        new($"'{name}' is not a known fixed role.", 15412, 11, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15198 — <c>sp_helpuser</c>'s <c>@name_in_db</c>
    /// argument matching neither a database user nor a database role.
    /// </summary>
    internal static SimulatedSqlException HelpNameIsNotAUserOrRole(string name) =>
        new($"The name supplied ({name}) is not a user, role, or aliased login.", 15198, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15305 — <c>sp_helptrigger</c>'s
    /// <c>@triggertype</c> argument outside <c>insert</c> / <c>update</c> /
    /// <c>delete</c>. The message carries no substitution.
    /// </summary>
    internal static SimulatedSqlException HelpTriggerTypeIsNotValid() =>
        new("The @TriggerType parameter value must be 'insert', 'update', or 'delete'.", 15305, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15234 — <c>sp_spaceused</c> against an object
    /// kind that occupies no storage (anything but a table, a view or a
    /// queue). The message carries no substitution.
    /// </summary>
    internal static SimulatedSqlException SpaceUsedObjectHasNoSpace() =>
        new("Objects of this type have no space allocated.", 15234, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 15143 — <c>sp_spaceused</c>'s
    /// <c>@updateusage</c> argument outside <c>true</c> / <c>false</c>.
    /// </summary>
    internal static SimulatedSqlException SpaceUsedUpdateUsageIsNotValid(string value) =>
        new($"'{value}' is not a valid option for the @updateusage parameter. Enter either 'true' or 'false'.", 15143, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 14822 — <c>sp_spaceused</c>'s <c>@mode</c>
    /// argument outside <c>ALL</c> / <c>LOCAL_ONLY</c> / <c>REMOTE_ONLY</c>.
    /// The doubled space before <c>'ALL'</c> is the catalog row's own.
    /// </summary>
    internal static SimulatedSqlException SpaceUsedModeIsNotValid(string value) =>
        new($"'{value}' is not a valid option for the @mode parameter. Enter  'ALL', 'LOCAL_ONLY' or 'REMOTE_ONLY'.", 14822, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 14821 — <c>sp_spaceused @mode = 'REMOTE_ONLY'</c>
    /// against a database with no stretch (remote) part. State 1 is the
    /// database form's; the object form raises the same message with state 2.
    /// </summary>
    internal static SimulatedSqlException SpaceUsedRemoteOnlyHasNoRemotePart(byte state) =>
        new("Cannot execute in REMOTE_ONLY mode since remote part does not exist or is invalid for this operation.", 14821, 16, state);
}
