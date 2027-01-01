using SqlServerSimulator.Parser;

namespace SqlServerSimulator;

// The DBCC family's errors and the informational messages its commands send,
// each probed 2026-09-28 against SQL Server 2025. The factories shared with
// SHOW_STATISTICS / CHECKIDENT / INPUTBUFFER (2501, 2520, 2560, 2571, 2583,
// 2532) live in SimulatedSqlException.SchemaErrors.cs.
partial class SimulatedSqlException
{
    /// <summary>Msg 2526: a <c>DBCC</c> subcommand real doesn't know, or an unknown keyword argument (state 12 / 15 for <c>SQLPERF</c>'s).</summary>
    internal static SimulatedSqlException DbccStatementIncorrect(byte state = 3) =>
        new("Incorrect DBCC statement. Check the documentation for the correct DBCC syntax and options.", 2526, 16, state);

    /// <summary>
    /// Msg 916 state 2: <c>DBCC CHECKTABLE</c> under a database-scoped identity
    /// (<c>EXECUTE AS USER</c>, <c>dbo</c> included), which reads an internal
    /// snapshot of the database — another database to that identity — unless
    /// <c>WITH TABLOCK</c> takes locks instead. Names the server principal as
    /// the <c>USE</c> refusal does, and ends the batch unless caught.
    /// </summary>
    internal static SimulatedSqlException DbccSnapshotInaccessible(string principalName, string databaseName) =>
        new($"The server principal \"{principalName}\" is not able to access the database \"{databaseName}\" under the current security context.", 916, 14, 2) { TerminatesBatch = true };

    /// <summary>
    /// Msg 195 state 4: a <c>DBCC … WITH</c> or <c>RAISERROR … WITH</c> list
    /// naming a word that is no option of the statement at all.
    /// </summary>
    internal static SimulatedSqlException WithOptionNotRecognized(string option) =>
        new($"'{option}' is not a recognized option.", 195, 15, 4);

    /// <summary>Msg 7983: a database-scope <c>DBCC</c> check run by a principal that isn't <c>db_owner</c>.</summary>
    internal static SimulatedSqlException DbccDatabasePermissionDenied(string userName, string command, string databaseName, byte state = 36) =>
        new($"User '{userName}' does not have permission to run DBCC {command} for database '{databaseName}'.", 7983, 14, state);

    /// <summary>Msg 2557: an object-scope <c>DBCC</c> (<c>CHECKTABLE</c> state 3, <c>DBREINDEX</c> state 1) run by a principal that doesn't own the table.</summary>
    internal static SimulatedSqlException DbccObjectPermissionDenied(string userName, string command, string objectName, byte state) =>
        new($"User '{userName}' does not have permission to run DBCC {command} for object '{objectName}'.", 2557, 14, state);

    /// <summary>
    /// Msg 8968: a <c>DBCC PAGE</c> address past the end of its file, or in a
    /// file the database doesn't have. It doesn't stop the statement, whose
    /// Msg 2528 still follows (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DbccPageOutOfRange(int fileId, long pageId) =>
        new($"Table error: DBCC PAGE page ({fileId}:{pageId}) (object ID 0, index ID 0, partition ID 0, alloc unit ID 0 (type Unknown)) is out of the range of this database.", 8968, 16, 1);

    /// <summary>Msg 2514 state 9: a <c>DBCC PAGE</c> of a log file's page other than its header, page 0.</summary>
    internal static SimulatedSqlException DbccPageLogHeaderOnly() =>
        new("A DBCC PAGE error has occurred: only supported for log file header page.", 2514, 16, 9);

    /// <summary>Msg 229 state 1: <c>DBCC CLEANTABLE</c> / <c>INDEXDEFRAG</c> / <c>SHOWCONTIG</c> without <c>ALTER</c> on the table.</summary>
    internal static SimulatedSqlException DbccPermissionDeniedOnObject(string objectName, string databaseName, string schemaName) =>
        new($"The DBCC permission was denied on the object '{objectName}', database '{databaseName}', schema '{schemaName}'.", 229, 14, 1);

    /// <summary>Msg 5239: a <c>DBCC</c> table check pointed at a view or another non-table object.</summary>
    internal static SimulatedSqlException DbccObjectTypeNotSupported(int objectId, string objectName) =>
        new($"Unable to process object ID {objectId} (object '{objectName}') because this DBCC command does not support objects of this type.", 5239, 16, 1);

    /// <summary>Msg 3505: <c>CHECKPOINT</c> run by a principal outside <c>db_owner</c> and <c>db_backupoperator</c>.</summary>
    internal static SimulatedSqlException CheckpointPermissionDenied(string databaseName) =>
        new($"Only the owner of database \"{databaseName}\" or someone with relevant permissions can run the CHECKPOINT statement.", 3505, 14, 4);

    /// <summary>
    /// Msg 297: <c>DBCC SQLPERF</c> without the server permission its form
    /// takes. Uncaught it ends the batch and rolls the transaction back, and a
    /// <c>TRY</c> catches it (probed 2026-09-29 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException UserLacksPermissionForAction() =>
        new("The user does not have permission to perform this action.", 297, 16, 10) { AbortsAsUnderXactAbort = true };

    /// <summary>Msg 8987: <c>DBCC HELP</c> naming a command with no help text — state 1 for an undocumented command real knows, 2 for a word it doesn't.</summary>
    internal static SimulatedSqlException DbccNoHelpAvailable(string statement, byte state) =>
        new($"No help available for DBCC statement '{statement}'.", 8987, 16, state);

    /// <summary>Msg 7999: <c>DBCC DBREINDEX</c> (state 4), <c>INDEXDEFRAG</c> or <c>UPDATEUSAGE</c> (state 8) naming an index the table doesn't have, or <c>CHECKTABLE</c> (state 7) an index id.</summary>
    internal static SimulatedSqlException DbccIndexNotFound(string indexName, string tableName, byte state) =>
        new($"Could not find any index named '{indexName}' for table '{tableName}'.", 7999, 16, state);

    /// <summary>Msg 8920: <c>DBCC INDEXDEFRAG</c> or <c>CLEANTABLE</c> inside a user transaction, which <c>CLEANTABLE</c>'s ends (probed 2026-12-27 against SQL Server 2025).</summary>
    internal static SimulatedSqlException DbccInsideTransaction(string operation, bool endsTransaction) =>
        new($"Cannot perform a {operation} operation inside a user transaction. Terminate the transaction and reissue the statement.", 8920, 16, 2) { AbortsAsUnderXactAbort = endsTransaction };

    /// <summary>Msg 2521: a DBCC database argument naming an id no database has.</summary>
    internal static SimulatedSqlException CouldNotFindDatabaseId(long databaseId, byte state = 10) =>
        new($"Could not find database ID {databaseId}. The database ID either does not exist, or the database was dropped before a statement tried to use it. Verify if the database ID exists by querying the sys.databases catalog view.", 2521, 16, state);

    /// <summary>
    /// Msg 2591: <c>sys.dm_db_index_physical_stats</c> naming an index id the
    /// table lacks, the table named bare in double quotes (probed 2026-10-05).
    /// </summary>
    internal static SimulatedSqlException IndexIdNotInCatalog(int indexId, string tableName) =>
        new($"Cannot find a row in the system catalog with the index ID {indexId} for table \"{tableName}\".", 2591, 16, 40);

    /// <summary>Msg 2561: a system function's numbered argument it can't take (probed 2026-10-05).</summary>
    internal static SimulatedSqlException ParameterIncorrectForStatement(int parameterNumber, byte state = 1) =>
        new($"Parameter {parameterNumber} is incorrect for this statement.", 2561, 16, state);

    /// <summary>Msg 2573: a DBCC table argument naming an object id no table has.</summary>
    internal static SimulatedSqlException CouldNotFindObjectId(int objectId) =>
        new($"Could not find table or object ID {objectId}. Check system catalog.", 2573, 16, 1);

    /// <summary>Msg 3027: <c>DBCC CHECKFILEGROUP</c> naming a filegroup the database doesn't have.</summary>
    internal static SimulatedSqlException FilegroupNotInDatabase(string filegroupName, string databaseName) =>
        new($"The filegroup \"{filegroupName}\" is not part of database \"{databaseName}\".", 3027, 16, 3);

    /// <summary>
    /// <paramref name="error"/> followed by the class-0 Msg 2528 real still
    /// closes the statement with: <c>SHOW_STATISTICS</c>' missing statistic or
    /// argument (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FollowedByDbccCompleted(SimulatedSqlException error, Language language)
    {
        var completed = language.DbccCompletedMessage;
        return FollowedBy(error, new(completed, new SimulatedError(@class: 0, lineNumber: 0, completed, 2528, procedure: "", server: SimulatedDbConnection.DataSourceName, source: SourceName, state: 1)));
    }

    /// <summary>
    /// <c>DBCC SHOW_STATISTICS</c> without <c>SELECT</c> on its table: Msg 229
    /// then Msg 2557 class 16 state 7 naming the table as written (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ShowStatisticsPermissionDenied(string userName, string tableName, string databaseName, string schemaName, string writtenName) =>
        FollowedBy(PermissionDenied("SELECT", tableName, databaseName, schemaName), ShowStatisticsOfMaskedColumnDenied(userName, writtenName));

    /// <summary>
    /// <c>DBCC SHOW_STATISTICS</c> of a statistic leading on a column the
    /// principal reads masked: Msg 2557 class 16 state 7 alone, naming the
    /// table as written (probed 2026-10-25 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ShowStatisticsOfMaskedColumnDenied(string userName, string writtenName) =>
        new($"User '{userName}' does not have permission to run DBCC SHOW_STATISTICS for object '{writtenName}'.", 2557, 16, 7);

    /// <summary>Msg 129 state 2: a <c>DBCC DBREINDEX</c> fill factor outside 0 .. 100, at run time (probed 2026-10-04 against SQL Server 2025).</summary>
    internal static SimulatedSqlException DbccFillFactorNotValid(long value) =>
        new($"Fillfactor {value} is not a valid percentage; fillfactor must be between 1 and 100.", 129, 16, 2);

    /// <summary>Msg 8985: <c>DBCC SHRINKFILE</c> naming a file the database doesn't have — state 2 for an id, 1 for a name (probed 2026-10-04 against SQL Server 2025).</summary>
    internal static SimulatedSqlException ShrinkFileNotFound(string file, string databaseName, byte state) =>
        new($"Could not locate file '{file}' for database '{databaseName}' in sys.database_files. The file either does not exist, or was dropped.", 8985, 16, state);

    /// <summary>Msg 8932: <c>DBCC CHECKFILEGROUP</c> naming a filegroup id the database doesn't have (probed 2026-10-04 against SQL Server 2025).</summary>
    internal static SimulatedSqlException FilegroupIdNotFound(int filegroupId, string databaseName) =>
        new($"Could not find filegroup ID {filegroupId} in sys.filegroups for database '{databaseName}'.", 8932, 16, 0);

    /// <summary>The text of Msg 5201, <c>DBCC SHRINKDATABASE</c> passing over a file with no free space to give back.</summary>
    internal static string ShrinkSkippedFileText(int fileId, short databaseId) =>
        $"DBCC SHRINKDATABASE: File ID {fileId} of database ID {databaseId} was skipped because the file does not have enough free space to reclaim.";

    /// <summary>Msg 2528, closing every <c>DBCC</c> run that <c>WITH NO_INFOMSGS</c> doesn't silence.</summary>
    internal static SimulatedError DbccExecutionCompletedMessage(BatchContext batch) =>
        batch.InfoMessage(@class: 0, state: 1, number: 2528, batch.Connection.Language.DbccCompletedMessage);

    /// <summary>Msg 7969: <c>DBCC OPENTRAN</c> found no transaction that has written to the database.</summary>
    internal static SimulatedError NoActiveOpenTransactionsMessage(BatchContext batch) =>
        batch.InfoMessage(@class: 0, state: 2, number: 7969, "No active open transactions.");

    /// <summary>
    /// The lines <c>DBCC OPENTRAN</c> prints for the oldest active transaction:
    /// Msg 7968, 7970, 7971, 7972, 7974, 7975, 7977 and 7978, in that order.
    /// </summary>
    internal static SimulatedError[] OldestActiveTransactionMessages(BatchContext batch, string databaseName, int spid, string name, string lsn, string startTime, string sid) =>
    [
        batch.InfoMessage(@class: 0, state: 1, number: 7968, $"Transaction information for database '{databaseName}'."),
        batch.InfoMessage(@class: 0, state: 1, number: 7970, "\nOldest active transaction:"),
        batch.InfoMessage(@class: 0, state: 1, number: 7971, $"    SPID (server process ID): {spid}"),
        batch.InfoMessage(@class: 0, state: 1, number: 7972, "    UID (user ID) : -1"),
        batch.InfoMessage(@class: 0, state: 1, number: 7974, $"    Name          : {name}"),
        batch.InfoMessage(@class: 0, state: 1, number: 7975, $"    LSN           : {lsn}"),
        batch.InfoMessage(@class: 0, state: 1, number: 7977, $"    Start time    : {startTime}"),
        batch.InfoMessage(@class: 0, state: 1, number: 7978, $"    SID           : {sid}"),
    ];

    /// <summary>Msg 2536, heading a database's or an object's section of a consistency check.</summary>
    internal static SimulatedError DbccResultsForMessage(BatchContext batch, string name) =>
        batch.InfoMessage(@class: 0, state: 1, number: 2536, $"DBCC results for '{name}'.");

    /// <summary>Msg 7966, after the heading of a <c>DBCC CHECKDB</c> told <c>NOINDEX</c>.</summary>
    internal static SimulatedError NoIndexCheckWarningMessage(BatchContext batch) =>
        batch.InfoMessage(@class: 0, state: 2, number: 7966, "Warning: NO_INDEX option of checkdb being used. Checks on non-system indexes will be skipped.");

    /// <summary>The text of Msg 2593, which a <c>TABLERESULTS</c> row carries as well.</summary>
    internal static string RowsInPagesText(long rows, long pages, string objectName) =>
        $"There are {rows} rows in {pages} pages for object \"{objectName}\".";

    /// <summary>Msg 2593, one object's row and page count in a consistency check.</summary>
    internal static SimulatedError RowsInPagesMessage(BatchContext batch, long rows, long pages, string objectName) =>
        batch.InfoMessage(@class: 0, state: 1, number: 2593, RowsInPagesText(rows, pages, objectName));

    /// <summary>The text of Msg 8989, the closing count of a consistency check.</summary>
    internal static string CheckFoundErrorsText(string command, string databaseName) =>
        $"{command} found 0 allocation errors and 0 consistency errors in database '{databaseName}'.";

    /// <summary>Msg 8989, closing <c>CHECKDB</c>, <c>CHECKALLOC</c> and <c>CHECKFILEGROUP</c>.</summary>
    internal static SimulatedError CheckFoundErrorsMessage(BatchContext batch, string command, string databaseName) =>
        batch.InfoMessage(@class: 0, state: 1, number: 8989, CheckFoundErrorsText(command, databaseName));

    /// <summary>
    /// The eight Msg 8997 lines <c>DBCC CHECKDB</c> prints for the Service Broker
    /// metadata every database carries: the fourteen message types, six
    /// contracts, three services and three queues it is created with, and none
    /// of the rest.
    /// </summary>
    internal static readonly string[] ServiceBrokerCheckTexts =
    [
        "Service Broker Msg 9675, State 1: Message Types analyzed: 14.",
        "Service Broker Msg 9676, State 1: Service Contracts analyzed: 6.",
        "Service Broker Msg 9667, State 1: Services analyzed: 3.",
        "Service Broker Msg 9668, State 1: Service Queues analyzed: 3.",
        "Service Broker Msg 9669, State 1: Conversation Endpoints analyzed: 0.",
        "Service Broker Msg 9674, State 1: Conversation Groups analyzed: 0.",
        "Service Broker Msg 9670, State 1: Remote Service Bindings analyzed: 0.",
        "Service Broker Msg 9605, State 1: Conversation Priorities analyzed: 0.",
    ];

    /// <summary>Msg 5232's text: <c>DBCC CHECKDB WITH TABLOCK</c> skipping the catalog and Service Broker checks.</summary>
    internal const string CatalogChecksSkippedText = "DBCC CHECKDB will not check SQL Server catalog or Service Broker consistency because a database snapshot could not be created or because WITH TABLOCK was specified.";

    /// <summary>Msg 5232, severity 10: <see cref="CatalogChecksSkippedText"/>.</summary>
    internal static SimulatedError CatalogChecksSkippedMessage(BatchContext batch) =>
        batch.InfoMessage(@class: 0, state: 1, number: 5232, CatalogChecksSkippedText);

    /// <summary>Msg 8997, one line of <see cref="ServiceBrokerCheckTexts"/>.</summary>
    internal static SimulatedError ServiceBrokerCheckMessage(BatchContext batch, string text) =>
        batch.InfoMessage(@class: 0, state: 1, number: 8997, text);

    /// <summary>Msg 5281, a check's <c>WITH ESTIMATEONLY</c> answer.</summary>
    internal static SimulatedError EstimatedTempdbSpaceMessage(BatchContext batch, string command, string databaseName, long kilobytes) =>
        batch.InfoMessage(@class: 0, state: 1, number: 5281, $"Estimated TEMPDB space (in KB) needed for {command} on database {databaseName} = {kilobytes}.");

    /// <summary>The texts of Msg 2538 and 8915, a data file's totals in <c>DBCC CHECKALLOC</c>.</summary>
    internal static (string Extents, string Mixed) FileAllocationTexts(int fileId, long extents, long usedPages, long reservedPages, long mixedExtents, long mixedPages) =>
        ($"File {fileId}. The number of extents = {extents}, used pages = {usedPages}, and reserved pages = {reservedPages}.",
            $"           File {fileId} (number of mixed extents = {mixedExtents}, mixed pages = {mixedPages}).");

    /// <summary>The text of Msg 8983, a data file's totals as one <c>CHECKALLOC … WITH TABLERESULTS</c> row.</summary>
    internal static string FileAllocationRowText(int fileId, long extents, long usedPages, long reservedPages, long mixedExtents, long mixedPages) =>
        $"File {fileId}. Extents {extents}, used pages {usedPages}, reserved pages {reservedPages}, mixed extents {mixedExtents}, mixed pages {mixedPages}.";

    /// <summary>The texts of Msg 2539 and 8918, the database's totals in <c>DBCC CHECKALLOC</c>.</summary>
    internal static (string Extents, string Mixed) DatabaseAllocationTexts(long extents, long usedPages, long reservedPages, long mixedExtents, long mixedPages) =>
        ($"The total number of extents = {extents}, used pages = {usedPages}, and reserved pages = {reservedPages} in this database.",
            $"       (number of mixed extents = {mixedExtents}, mixed pages = {mixedPages}) in this database.");

    /// <summary>The asterisk rule of Msg 7922, ahead of each table of a <c>DBCC CHECKALLOC</c> report.</summary>
    internal const string AllocationTableRuleText = "***************************************************************";

    /// <summary>The text of Msg 7923, a table's heading in a <c>DBCC CHECKALLOC</c> report.</summary>
    internal static string AllocationTableText(string tableName, int objectId) => $"Table {tableName}                Object ID {objectId}.";

    /// <summary>The text of Msg 7924, an allocation unit's IAM page, root page and data pages in a <c>DBCC CHECKALLOC</c> report.</summary>
    internal static string AllocationUnitPagesText(int indexId, long partitionId, long allocationUnitId, string unitType, string firstIam, string root, long dataPages) =>
        $"Index ID {indexId}, partition ID {partitionId}, alloc unit ID {allocationUnitId} (type {unitType}). FirstIAM {firstIam}. Root {root}. Dpages {dataPages}.";

    /// <summary>The text of Msg 7925, an allocation unit's pages and dedicated extents in a <c>DBCC CHECKALLOC</c> report.</summary>
    internal static string AllocationUnitExtentsText(int indexId, long partitionId, long allocationUnitId, string unitType, long usedPages, long extents) =>
        $"Index ID {indexId}, partition ID {partitionId}, alloc unit ID {allocationUnitId} (type {unitType}). {usedPages} pages used in {extents} dedicated extents.";

    /// <summary>The text of Msg 7927, a table's dedicated extents in a <c>DBCC CHECKALLOC</c> report.</summary>
    internal static string AllocationTableExtentsText(long extents) => $"Total number of extents is {extents}.";

    /// <summary>
    /// The text of Msg 8916 — a heap's or clustered index's in-row unit — or
    /// 8917 — any other unit — in a data file's totals.
    /// </summary>
    internal static string AllocationUnitTotalsText(bool data, int objectId, int indexId, long partitionId, long allocationUnitId, string unitType, long extents, long pages, long mixedPages) =>
        $"    Object ID {objectId}, index ID {indexId}, partition ID {partitionId}, alloc unit ID {allocationUnitId} (type {unitType}), {(data ? "data" : "index")} extents {extents}, pages {pages}, mixed extent pages {mixedPages}.";

    /// <summary>Msg 7942, heading a <c>DBCC SHOWCONTIG</c> report.</summary>
    internal static SimulatedError ShowContigScanningMessage(BatchContext batch, string tableName) =>
        batch.InfoMessage(@class: 0, state: 1, number: 7942, $"DBCC SHOWCONTIG scanning '{tableName}' table...");

    /// <summary>Msg 7943, the table, index and database a <c>DBCC SHOWCONTIG</c> report covers.</summary>
    internal static SimulatedError ShowContigTableMessage(BatchContext batch, string tableName, int objectId, int indexId, int databaseId) =>
        batch.InfoMessage(@class: 0, state: 1, number: 7943, $"Table: '{tableName}' ({objectId}); index ID: {indexId}, database ID: {databaseId}");

    /// <summary>Msg 7944: <c>TABLE</c> for a heap or clustered index, <c>LEAF</c> for a nonclustered one.</summary>
    internal static SimulatedError ShowContigLevelMessage(BatchContext batch, string level) =>
        batch.InfoMessage(@class: 0, state: 1, number: 7944, $"{level} level scan performed.");

    /// <summary>One figure line of a <c>DBCC SHOWCONTIG</c> report: Msg 7945 through 7954, each label dotted as real prints it.</summary>
    internal static SimulatedError ShowContigFigureMessage(BatchContext batch, int number, string value)
    {
        var label = number switch
        {
            7945 => "- Pages Scanned................................: ",
            7946 => "- Extents Scanned..............................: ",
            7947 => "- Extent Switches..............................: ",
            7948 => "- Avg. Pages per Extent........................: ",
            7949 => "- Scan Density [Best Count:Actual Count].......: ",
            7950 => "- Logical Scan Fragmentation ..................: ",
            7952 => "- Extent Scan Fragmentation ...................: ",
            7953 => "- Avg. Bytes Free per Page.....................: ",
            _ => "- Avg. Page Density (full).....................: ",
        };
        return batch.InfoMessage(@class: 0, state: 1, number: number, label + value);
    }

    /// <summary>Msg 2587: a <c>DBCC IND</c> partition number below 0 (probed 2026-10-17 against SQL Server 2025).</summary>
    internal static SimulatedSqlException DbccInvalidPartitionNumber(long number) =>
        new($"The invalid partition number {number} was specified.", 2587, 16, 3);

    /// <summary>Msg 2586 state 5: a <c>DBCC IND</c> partition number past the index's partitions (probed 2026-10-17 against SQL Server 2025).</summary>
    internal static SimulatedSqlException DbccPartitionNotFound(long number, string indexName, string tableName) =>
        new($"Cannot find partition number {number} for index \"{indexName}\", table \"{tableName}\".", 2586, 16, 5);

    /// <summary>
    /// Msg 913 state 8: <c>sys.dm_db_database_page_allocations</c> or
    /// <c>DBCC SHRINKDATABASE</c> naming a database id no database has (probed
    /// 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DatabaseIdNotActivated(long databaseId) =>
        new($"Could not find database ID {databaseId}. Database may not be activated yet or may be in transition. Reissue the query once the database is available. If you do not think this error is due to a database that is transitioning its state and this error continues to occur, contact your primary support provider. Please have available for review the Microsoft SQL Server error log and any additional information relevant to the circumstances when the error occurred.", 913, 16, 8);

    /// <summary>Mimics SQL Server error 7919 state 3: a DBCC repair outside single-user mode.</summary>
    internal static SimulatedSqlException RepairNeedsSingleUserMode() =>
        new("Repair statement not processed. Database needs to be in single user mode.", 7919, 16, 3);
}
