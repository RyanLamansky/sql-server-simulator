using System.Globalization;
using System.Text;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// DBCC's consistency checks and table maintenance: CHECKDB / CHECKFILEGROUP /
// CHECKTABLE / CHECKALLOC / CHECKCATALOG, CHECKCONSTRAINTS, UPDATEUSAGE,
// CLEANTABLE, DBREINDEX and INDEXDEFRAG. A simulated database is always
// consistent, so each check reports a healthy one; what depends on physical
// storage (page counts, extents, tempdb estimates) is read off the simulator's
// own heap pages. Probed 2026-09-28 against SQL Server 2025.
partial class Simulation
{
    private static readonly string[] CheckResultColumnNames =
    [
        "Error", "Level", "State", "MessageText", "RepairLevel", "Status", "DbId", "DbFragId", "ObjectId", "IndexId", "PartitionId",
        "AllocUnitId", "RidDbId", "RidPruId", "File", "Page", "Slot", "RefDbId", "RefPruId", "RefFile", "RefPage", "RefSlot", "Allocation",
    ];

    /// <summary>
    /// The tempdb estimates <c>WITH ESTIMATEONLY</c> reports for a database
    /// with no user tables — what a freshly created database reports on SQL
    /// Server 2025, its system tables' share — to which each user table's pages
    /// are added.
    /// </summary>
    private const long CheckDatabaseEstimateBaseKilobytes = 2435, CheckAllocEstimateBaseKilobytes = 351;

    /// <summary>
    /// <c>DBCC CHECKDB [( database [, NOINDEX] )]</c> and <c>DBCC CHECKFILEGROUP
    /// [( filegroup [, NOINDEX] )]</c> over a healthy database: the database's
    /// heading, the eight Service Broker lines (<c>CHECKDB</c> only), each user
    /// table's row and page count in object-id order, and the zero-error
    /// summary. Real also lists its system base tables, which have no
    /// counterpart here. <c>PHYSICAL_ONLY</c> keeps the heading and summary,
    /// <c>ESTIMATEONLY</c> answers Msg 5281 instead, and <c>TABLERESULTS</c>
    /// returns the count and summary lines as rows.
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccCheckDatabase(BatchContext batch, DbccInvocation dbcc, string command)
    {
        var isDatabase = command == "CHECKDB";
        dbcc.AllowOptions(DbccOptions.NoInfoMessages | DbccOptions.AllErrorMessages | DbccOptions.TabLock | DbccOptions.EstimateOnly
            | DbccOptions.PhysicalOnly | DbccOptions.TableResults | DbccOptions.MaxDop
            | (isDatabase ? DbccOptions.DataPurity | DbccOptions.ExtendedLogicalChecks : DbccOptions.None));
        RejectPhysicalOnlyCombination(dbcc);
        dbcc.RequireArgumentCount(0, 2);
        var repair = RejectRepairArgument(dbcc, 1);

        var database = isDatabase ? ResolveDbccDatabase(batch, dbcc.Arguments.Count > 0 ? dbcc.Arguments[0] : null, 1) : batch.CurrentDatabase;
        RequireDbccDatabaseOwner(batch, database, isDatabase ? "checkdb" : "checkfilegroup");
        RefuseRepair(dbcc, database, repair);
        var filegroupId = isDatabase ? (int?)null : ResolveDbccFilegroup(batch, database, dbcc);
        batch.Connection.LastStatementRowCount = 0;

        var informational = !dbcc.Has(DbccOptions.NoInfoMessages);
        var tables = UserTablesByObjectId(database, filegroupId);
        var logTarget = isDatabase ? database.Name : FilegroupName(database, filegroupId!.Value);
        if (isDatabase && dbcc.Arguments.Count > 1)
            logTarget += ", noindex";
        if (dbcc.Has(DbccOptions.EstimateOnly))
        {
            // The estimate is the answer, so NO_INFOMSGS doesn't silence it.
            if (informational)
                Info(batch, SimulatedSqlException.DbccResultsForMessage(batch, database.Name));
            Info(batch, SimulatedSqlException.EstimatedTempdbSpaceMessage(batch, command, database.Name, CheckDatabaseEstimateBaseKilobytes + TotalPages(tables)));
            LogDbccCheck(batch, dbcc, command, logTarget, database, foundIn: null);
            return DbccCompleted(batch, dbcc, []);
        }
        if (isDatabase)
            database.LastGoodCheckDbUtc = SqlValue.FromDateTime(batch.CurrentStatement.UtcNow).AsDateTime;
        if (!informational)
        {
            LogDbccCheck(batch, dbcc, command, logTarget, database, foundIn: null);
            return [];
        }

        var physicalOnly = dbcc.Has(DbccOptions.PhysicalOnly);
        // CHECKDB WITH TABLOCK skips the catalog and Service Broker checks and
        // says so (probed 2026-10-06 against SQL Server 2025).
        var tabLock = dbcc.Has(DbccOptions.TabLock) && command == "CHECKDB";
        var databaseId = DatabaseIdOf(batch.Connection.Simulation, database);
        if (dbcc.Has(DbccOptions.TableResults))
        {
            var rows = new List<SqlValue[]>();
            if (isDatabase && tabLock)
            {
                rows.Add(CheckResultRow(5232, SimulatedSqlException.CatalogChecksSkippedText, databaseId, objectId: 0, indexId: -1, locatesRow: true));
            }
            else if (isDatabase && !physicalOnly)
            {
                foreach (var text in SimulatedSqlException.ServiceBrokerCheckTexts)
                    rows.Add(CheckResultRow(8997, text, databaseId, objectId: 0, indexId: -1, locatesRow: true));
            }
            if (!physicalOnly)
            {
                foreach (var entry in CheckedObjects(batch, database, filegroupId, tables))
                    rows.Add(CheckResultRow(2593, SimulatedSqlException.RowsInPagesText(entry.Rows, entry.Pages, entry.Display), databaseId, entry.ObjectId, entry.IndexId, locatesRow: true));
            }
            rows.Add(CheckResultRow(8989, SimulatedSqlException.CheckFoundErrorsText(command, database.Name), databaseId, objectId: 0, indexId: 0, locatesRow: false));
            var outcomes = DbccRows(batch, CheckResultSchema(batch), CheckResultColumnNames, rows);
            batch.Connection.LastStatementRowCount = 0;
            LogDbccCheck(batch, dbcc, command, logTarget, database, foundIn: null);
            return DbccCompleted(batch, dbcc, outcomes);
        }

        Info(batch, SimulatedSqlException.DbccResultsForMessage(batch, database.Name));
        if (isDatabase && dbcc.Arguments.Count > 1)
            Info(batch, SimulatedSqlException.NoIndexCheckWarningMessage(batch));
        if (isDatabase && tabLock)
            Info(batch, SimulatedSqlException.CatalogChecksSkippedMessage(batch));
        if (!physicalOnly)
        {
            if (isDatabase && !tabLock)
            {
                foreach (var text in SimulatedSqlException.ServiceBrokerCheckTexts)
                    Info(batch, SimulatedSqlException.ServiceBrokerCheckMessage(batch, text));
            }
            foreach (var entry in CheckedObjects(batch, database, filegroupId, tables))
            {
                Info(batch, SimulatedSqlException.DbccResultsForMessage(batch, entry.Display));
                Info(batch, SimulatedSqlException.RowsInPagesMessage(batch, entry.Rows, entry.Pages, entry.Display));
            }
        }
        Info(batch, SimulatedSqlException.CheckFoundErrorsMessage(batch, command, database.Name));
        LogDbccCheck(batch, dbcc, command, logTarget, database, foundIn: database.Name);
        return DbccCompleted(batch, dbcc, []);
    }

    /// <summary>
    /// <c>DBCC CHECKTABLE ( table [, NOINDEX | index_id] )</c>: the table's row
    /// and page count, or with <c>TABLERESULTS</c> the same as a row. A
    /// <c>#temp</c> table goes by its internal padded name. A view is Msg 5239,
    /// a missing name Msg 2501, and a principal that doesn't own the table
    /// Msg 2557.
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccCheckTable(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages | DbccOptions.AllErrorMessages | DbccOptions.TabLock | DbccOptions.EstimateOnly
            | DbccOptions.PhysicalOnly | DbccOptions.TableResults | DbccOptions.MaxDop | DbccOptions.DataPurity | DbccOptions.ExtendedLogicalChecks);
        RejectPhysicalOnlyCombination(dbcc);
        dbcc.RequireArgumentCount(1, 2);
        var repair = RejectRepairArgument(dbcc, 1);
        var (table, display, database) = ResolveDbccTable(batch, dbcc, 0, allowTemporary: true);
        RefuseRepair(dbcc, database, repair);
        if (!PermissionEnforcement.HasObjectControl(batch, database, table.ObjectId, table.SchemaId))
            throw SimulatedSqlException.DbccObjectPermissionDenied(batch.Connection.Security.Effective.DatabasePrincipalName, "checktable", table.Name, 3);
        // An index id the table has no index under is Msg 7999 state 7 naming
        // the number (probed 2026-10-04 against SQL Server 2025).
        if (dbcc.Arguments.Count == 2 && dbcc.Arguments[1].Kind != DbccArgumentKind.Name
            && dbcc.Arguments[1].Evaluate(batch) is { IsNull: false } indexValue && SqlType.IsIntegerCategory(indexValue.Type))
        {
            var indexId = indexValue.CoerceTo(SqlType.BigInt).AsInt64;
            if (!table.IndexIdentities().Exists(identity => identity.IndexId == indexId))
                throw SimulatedSqlException.DbccIndexNotFound(indexId.ToString(CultureInfo.InvariantCulture), table.Name, 7);
        }
        batch.Connection.LastStatementRowCount = 0;
        // Real's line names the table in full and an index by its name.
        var logTarget = $"{database.Name}.{SchemaNameOf(database, table)}.{table.Name}";
        if (dbcc.Arguments.Count == 2)
        {
            var second = dbcc.Arguments[1];
            if (second.Kind == DbccArgumentKind.Name)
            {
                logTarget += ", noindex";
            }
            else if (second.Evaluate(batch) is { IsNull: false } secondValue && SqlType.IsIntegerCategory(secondValue.Type))
            {
                var indexId = secondValue.CoerceTo(SqlType.BigInt).AsInt64;
                logTarget += ", " + (table.IndexIdentities().Find(identity => identity.IndexId == indexId).Name ?? indexId.ToString(CultureInfo.InvariantCulture));
            }
        }
        if (dbcc.Has(DbccOptions.EstimateOnly))
        {
            Info(batch, SimulatedSqlException.EstimatedTempdbSpaceMessage(batch, "CHECKTABLE", batch.CurrentDatabase.Name, Math.Max(1, table.Heap.Pages.Count)));
            LogDbccCheck(batch, dbcc, "CHECKTABLE", logTarget, database, foundIn: null);
            return DbccCompleted(batch, dbcc, []);
        }
        if (!dbcc.Has(DbccOptions.TabLock) && batch.Connection.Security.Effective is { IsDatabaseScoped: true } identity)
            throw SimulatedSqlException.DbccSnapshotInaccessible(identity.LoginName, batch.CurrentDatabase.Name);
        LogDbccCheck(batch, dbcc, "CHECKTABLE", logTarget, database, foundIn: null);
        if (dbcc.Has(DbccOptions.NoInfoMessages))
            return [];
        if (dbcc.Has(DbccOptions.PhysicalOnly))
            return DbccCompleted(batch, dbcc, []);
        if (dbcc.Has(DbccOptions.TableResults))
        {
            var databaseId = DatabaseIdOf(batch.Connection.Simulation, database);
            var outcomes = DbccRows(batch, CheckResultSchema(batch), CheckResultColumnNames,
                [CheckResultRow(2593, SimulatedSqlException.RowsInPagesText(table.Heap.CountLiveRows(), BuiltInResources.BaseDataPages(batch, table), display), databaseId, table.ObjectId, table.HasClusteredIndex() ? 1 : 0, locatesRow: true)]);
            batch.Connection.LastStatementRowCount = 0;
            return DbccCompleted(batch, dbcc, outcomes);
        }
        Info(batch, SimulatedSqlException.DbccResultsForMessage(batch, display));
        Info(batch, SimulatedSqlException.RowsInPagesMessage(batch, table.Heap.CountLiveRows(), BuiltInResources.BaseDataPages(batch, table), display));
        return DbccCompleted(batch, dbcc, []);
    }

    /// <summary>
    /// <c>DBCC CHECKALLOC [( database [, NOINDEX] )]</c>: the heading, then
    /// each table's allocation units in object-id order — system tables among
    /// them — with each unit's IAM page, root page and pages in dedicated
    /// extents (Msg 7922 through 7927), then the data file's totals with a
    /// line per unit holding pages (Msg 2538, 8915, 8916, 8917), the
    /// database's (Msg 2539, 8918) and the zero-error summary, every page as
    /// <see cref="BuiltInResources.MapPages"/> lays it out. <c>TABLERESULTS</c>
    /// returns the same lines as rows, but for the rules and with the file's
    /// totals as one Msg 8983 row (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccCheckAlloc(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages | DbccOptions.AllErrorMessages | DbccOptions.TabLock | DbccOptions.EstimateOnly | DbccOptions.TableResults);
        dbcc.RequireArgumentCount(0, 2);
        var repair = RejectRepairArgument(dbcc, 1);
        var database = ResolveDbccDatabase(batch, dbcc.Arguments.Count > 0 ? dbcc.Arguments[0] : null, 1);
        RequireDbccDatabaseOwner(batch, database, "checkalloc");
        RefuseRepair(dbcc, database, repair);
        batch.Connection.LastStatementRowCount = 0;
        var tables = UserTablesByObjectId(database, filegroupId: null);
        long used = 0;
        foreach (var (table, _) in tables)
            used += table.Heap.Pages.Count + table.Heap.LobPages.Count;
        var logTarget = dbcc.Arguments.Count > 1 ? database.Name + ", noindex" : database.Name;
        if (dbcc.Has(DbccOptions.EstimateOnly))
        {
            Info(batch, SimulatedSqlException.EstimatedTempdbSpaceMessage(batch, "CHECKALLOC", database.Name, CheckAllocEstimateBaseKilobytes + used));
            LogDbccCheck(batch, dbcc, "CHECKALLOC", logTarget, database, foundIn: null);
            return DbccCompleted(batch, dbcc, []);
        }
        if (dbcc.Has(DbccOptions.NoInfoMessages))
        {
            LogDbccCheck(batch, dbcc, "CHECKALLOC", logTarget, database, foundIn: null);
            return [];
        }
        var tableResults = dbcc.Has(DbccOptions.TableResults);
        var databaseId = DatabaseIdOf(batch.Connection.Simulation, database);
        var rows = new List<SqlValue[]>();
        void Line(int number, string text, MappedUnit? unit, (short Database, short Pru, short File, int Page, int Slot) rid, (short Database, short File, int Page) reference)
        {
            if (!tableResults)
            {
                Info(batch, batch.InfoMessage(@class: 0, state: 1, number, text));
                return;
            }
            var objectId = number == 8983 ? int.MinValue : unit?.ObjectId ?? 0;
            var indexId = number == 8983 ? int.MinValue : unit?.IndexId ?? 0;
            rows.Add([
                SqlValue.FromInt32(number), SqlValue.FromInt32(10), SqlValue.FromInt32(1), SqlValue.FromNVarchar(text), SqlValue.Null(SqlType.NVarchar),
                SqlValue.FromInt32(0), SqlValue.FromInt32(databaseId), SqlValue.FromInt32(1), SqlValue.FromInt32(objectId), SqlValue.FromInt32(indexId),
                SqlValue.FromInt64(unit?.PartitionId ?? 0), SqlValue.FromInt64(unit?.AllocationUnitId ?? 0),
                SqlValue.FromInt16(rid.Database), SqlValue.FromInt16(rid.Pru), SqlValue.FromInt16(rid.File), SqlValue.FromInt32(rid.Page), SqlValue.FromInt32(rid.Slot),
                SqlValue.FromInt16(reference.Database), SqlValue.FromInt16(0), SqlValue.FromInt16(reference.File), SqlValue.FromInt32(reference.Page), SqlValue.FromInt32(0),
                SqlValue.FromInt16(2),
            ]);
        }

        var units = BuiltInResources.MapPages(batch, database);
        var names = new Dictionary<int, string>();
        foreach (var (table, display) in tables)
            names[table.ObjectId] = table.InternalName ?? display;
        foreach (var systemTable in BuiltInResources.SystemTableObjects(database))
            names[systemTable.ObjectId] = "sys." + systemTable.Name;

        // Each table's units: a system table's in the order real allocated
        // them, a user table's in-row unit ahead of its row-overflow and LOB
        // units. A table's heading waits for its first in-row unit, so a queue
        // table's LOB unit, allocated first, lists under the table before it.
        static int Creation(MappedUnit unit) => unit.Type switch { 1 => 0, 3 => 1, _ => 2 };
        var ordered = units.FindAll(unit => unit.ObjectId != BuiltInResources.AllocationMapsObjectId);
        ordered.Sort((x, y) =>
            x.ObjectId != y.ObjectId ? x.ObjectId.CompareTo(y.ObjectId)
            : x.IndexId != y.IndexId ? x.IndexId.CompareTo(y.IndexId)
            : x.PartitionNumber != y.PartitionNumber ? x.PartitionNumber.CompareTo(y.PartitionNumber)
            : x.SystemTable is not null ? x.AllocationUnitId.CompareTo(y.AllocationUnitId)
            : Creation(x).CompareTo(Creation(y)));
        if (!tableResults)
            Info(batch, SimulatedSqlException.DbccResultsForMessage(batch, database.Name));
        int? current = null;
        MappedUnit? heading = null;
        long tableExtents = 0;
        foreach (var unit in ordered)
        {
            if (unit.ObjectId != current)
            {
                if (heading is not null)
                    Line(7927, SimulatedSqlException.AllocationTableExtentsText(tableExtents), heading, (databaseId, 0, 0, 0, 0), (databaseId, 0, 0));
                (current, heading, tableExtents) = (unit.ObjectId, null, 0);
            }
            if (heading is null && unit.Type == 1)
            {
                heading = unit;
                if (!tableResults)
                    Info(batch, batch.InfoMessage(@class: 0, state: 1, number: 7922, SimulatedSqlException.AllocationTableRuleText));
                Line(7923, SimulatedSqlException.AllocationTableText(names.GetValueOrDefault(unit.ObjectId, unit.ObjectId.ToString(CultureInfo.InvariantCulture)), unit.ObjectId), unit, (databaseId, 0, 0, 0, 0), (databaseId, 0, 0));
            }
            var root = unit.Type == 1 && unit.IndexId == 0 ? 0 : unit.RootPage;
            // Real's count reads 0 for most heaps and clustered indexes.
            var dataPages = unit.Type != 1 ? unit.UsedPages : unit.IndexId > 1 ? unit.DataPages : 0;
            var type = AllocationUnitTypeText(unit.Type);
            var rid = (databaseId, (short)0, (short)(unit.IamPage == 0 ? 0 : 1), unit.IamPage, 0);
            var reference = (databaseId, (short)(root == 0 ? 0 : 1), root);
            Line(7924, SimulatedSqlException.AllocationUnitPagesText(unit.IndexId, unit.PartitionId, unit.AllocationUnitId, type, PageAddress(unit.IamPage), PageAddress(root), dataPages), unit, rid, reference);
            Line(7925, SimulatedSqlException.AllocationUnitExtentsText(unit.IndexId, unit.PartitionId, unit.AllocationUnitId, type, unit.UsedPages, unit.Extents.Count), unit, rid, reference);
            tableExtents += unit.Extents.Count;
        }
        if (heading is not null)
            Line(7927, SimulatedSqlException.AllocationTableExtentsText(tableExtents), heading, (databaseId, 0, 0, 0, 0), (databaseId, 0, 0));

        // The file's totals, then each unit holding pages, a table's units by
        // index and, within one, the last allocated first.
        long dedicated = 0, usedPages = 0, mixedPages = 0;
        var mixedExtents = units.Count == 0 ? 0 : units[0].MixedExtents;
        foreach (var unit in units)
        {
            dedicated += unit.Extents.Count;
            usedPages += unit.UsedPages;
            mixedPages += unit.MixedPageCount;
        }
        var reserved = (8 * dedicated) + mixedPages;
        if (tableResults)
        {
            Line(8983, SimulatedSqlException.FileAllocationRowText(1, dedicated + mixedExtents, usedPages, reserved, mixedExtents, mixedPages), null, (databaseId, 0, 1, 0, 0), (databaseId, 0, 0));
        }
        else
        {
            var (fileExtents, fileMixed) = SimulatedSqlException.FileAllocationTexts(1, dedicated + mixedExtents, usedPages, reserved, mixedExtents, mixedPages);
            Info(batch, batch.InfoMessage(@class: 0, state: 1, number: 2538, fileExtents));
            Info(batch, batch.InfoMessage(@class: 0, state: 1, number: 8915, fileMixed));
        }
        var holding = units.FindAll(unit => unit.UsedPages > 0);
        holding.Sort((x, y) =>
            x.ObjectId != y.ObjectId ? x.ObjectId.CompareTo(y.ObjectId)
            : x.IndexId != y.IndexId ? x.IndexId.CompareTo(y.IndexId)
            : x.PartitionNumber != y.PartitionNumber ? x.PartitionNumber.CompareTo(y.PartitionNumber)
            : x.SystemTable is not null ? y.AllocationUnitId.CompareTo(x.AllocationUnitId)
            : Creation(y).CompareTo(Creation(x)));
        foreach (var unit in holding)
        {
            var data = unit.Type == 1 && unit.IndexId <= 1 && unit.ObjectId != BuiltInResources.AllocationMapsObjectId;
            Line(data ? 8916 : 8917, SimulatedSqlException.AllocationUnitTotalsText(data, unit.ObjectId, unit.IndexId, unit.PartitionId, unit.AllocationUnitId, AllocationUnitTypeText(unit.Type), unit.Extents.Count, unit.UsedPages, unit.MixedPageCount),
                unit, (databaseId, 0, 1, 0, 0), (databaseId, 0, 0));
        }
        var (databaseExtents, databaseMixed) = SimulatedSqlException.DatabaseAllocationTexts(dedicated + mixedExtents, usedPages, reserved, mixedExtents, mixedPages);
        Line(2539, databaseExtents, null, (databaseId, short.MaxValue, short.MaxValue, int.MaxValue, 0), (databaseId, 0, 0));
        Line(8918, databaseMixed, null, (databaseId, short.MaxValue, short.MaxValue, int.MaxValue, 1), (databaseId, 0, 0));
        Line(8989, SimulatedSqlException.CheckFoundErrorsText("CHECKALLOC", database.Name), null, (0, 0, 0, 0, 0), (0, 0, 0));
        LogDbccCheck(batch, dbcc, "CHECKALLOC", logTarget, database, foundIn: tableResults ? null : database.Name);
        if (!tableResults)
            return DbccCompleted(batch, dbcc, []);
        var outcomes = DbccRows(batch, CheckResultSchema(batch), CheckResultColumnNames, rows);
        batch.Connection.LastStatementRowCount = 0;
        return DbccCompleted(batch, dbcc, outcomes);
    }

    /// <summary>The name a <c>CHECKALLOC</c> report gives an allocation unit's type.</summary>
    private static string AllocationUnitTypeText(byte type) => type switch
    {
        0 => "Unknown",
        1 => "In-row data",
        2 => "LOB data",
        _ => "Row-overflow data",
    };

    /// <summary>A page address as DBCC prints one, <c>(file:page)</c>, <c>(0:0)</c> for none.</summary>
    private static string PageAddress(int page) => page == 0 ? "(0:0)" : string.Create(CultureInfo.InvariantCulture, $"(1:{page})");

    /// <summary><c>DBCC CHECKCATALOG [( database )]</c>: a consistent catalog reports nothing but Msg 2528.</summary>
    private static List<SimulatedStatementOutcome> RunDbccCheckCatalog(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages);
        dbcc.RequireArgumentCount(0, 1);
        var database = ResolveDbccDatabase(batch, dbcc.Arguments.Count > 0 ? dbcc.Arguments[0] : null, 1);
        RequireDbccDatabaseOwner(batch, database, "checkcatalog");
        LogDbccCheck(batch, dbcc, "CHECKCATALOG", database.Name, database, foundIn: null);
        return DbccCompleted(batch, dbcc, []);
    }

    /// <summary>
    /// <c>DBCC UPDATEUSAGE ( database | 0 [, table [, index]] ) [WITH
    /// NO_INFOMSGS, COUNT_ROWS]</c>: the simulator's page and row counts are
    /// never stale, so there is nothing to correct and no correction to report.
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccUpdateUsage(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages | DbccOptions.CountRows);
        dbcc.RequireArgumentCount(1, 3);
        var database = ResolveDbccDatabase(batch, dbcc.Arguments[0], 1);
        RequireDbccDatabaseOwner(batch, database, "updateusage");
        if (dbcc.Arguments.Count > 1)
        {
            var (table, _, _) = ResolveDbccTable(batch, dbcc, 1, allowTemporary: false);
            if (dbcc.Arguments.Count > 2 && dbcc.StringArgument(batch, 2) is { } indexName && FindIndex(table, indexName) is null)
                throw SimulatedSqlException.DbccIndexNotFound(indexName, table.Name, 8);
        }
        return DbccCompleted(batch, dbcc, []);
    }

    /// <summary>
    /// <c>DBCC CLEANTABLE ( database | 0, table [, batch_size] )</c>: a dropped
    /// variable-length column's space is reclaimed as it drops here, so there
    /// is nothing left to clean. Takes <c>ALTER</c> on the table (Msg 229).
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccCleanTable(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages);
        dbcc.RequireArgumentCount(2, 3);
        if (batch.Connection.CurrentTransaction is not null)
            throw SimulatedSqlException.DbccInsideTransaction("cleantable", endsTransaction: true);
        _ = ResolveDbccDatabase(batch, dbcc.Arguments[0], 1);
        var (table, _, database) = ResolveDbccTable(batch, dbcc, 1, allowTemporary: false);
        RequireDbccTableAlter(batch, database, table);
        return DbccCompleted(batch, dbcc, []);
    }

    /// <summary>
    /// <c>DBCC DBREINDEX ( table [, index_name [, fillfactor]] )</c>: rebuilds
    /// the index, or every one the table has, as <c>ALTER INDEX … REBUILD</c>
    /// does, a fill factor given becoming the index's, and <c>@@ROWCOUNT</c>
    /// reads the table's rows. A heap itself is left alone. An index the table
    /// lacks is Msg 7999. That, a table that isn't there and a wait for one
    /// that ends undo the transaction as under <c>XACT_ABORT</c> (probed
    /// 2026-12-27 against SQL Server 2025).
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccDbReindex(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages);
        dbcc.RequireArgumentCount(1, 3);
        if (dbcc.Arguments[0] is { Kind: not DbccArgumentKind.Name } id && id.Evaluate(batch) is { IsNull: false } value && SqlType.IsIntegerCategory(value.Type))
            throw SimulatedSqlException.DbccParameterIsIncorrect(1);
        byte? fillFactor = null;
        if (dbcc.Arguments.Count > 2)
        {
            var given = dbcc.IntegerArgument(batch, 2);
            if (given is < 0 or > 100)
                throw SimulatedSqlException.DbccFillFactorNotValid(given);
            fillFactor = given == 0 ? null : (byte)given;
        }
        HeapTable table;
        try
        {
            (table, _, var database) = ResolveDbccTable(batch, dbcc, 0, allowTemporary: false);
            if (!PermissionEnforcement.HasObjectAlter(batch, database, table.ObjectId, table.SchemaId))
                throw SimulatedSqlException.DbccObjectPermissionDenied(batch.Connection.Security.Effective.DatabasePrincipalName, "DBREINDEX", table.Name, 1);
            // The table is the one to rebuild only past this: whoever used it
            // may have dropped it.
            batch.AcquireTableRedefinitionLock(table);
            if (!ReferenceEquals(ResolveDbccTable(batch, dbcc, 0, allowTemporary: false).Table, table))
                throw SimulatedSqlException.CannotFindTableOrObject(table.Name);
            table.SettleIndexIds();
            string? named = null;
            if (dbcc.Arguments.Count > 1 && dbcc.StringArgument(batch, 1) is { Length: > 0 } indexName)
                named = FindIndex(table, indexName) ?? throw SimulatedSqlException.DbccIndexNotFound(indexName, table.Name, 4);
            RecordTableDdlUndo(batch, table);
            var options = new IndexOptions(ignoreDupKey: false, fillFactor, padIndex: null);
            foreach (var constraint in table.KeyConstraints)
            {
                if (named is null || constraint.Name == named)
                    ApplyToConstraint(table, constraint, AlterIndexForm.Rebuild, ignoreDupKey: null, options, batch, table.Name);
            }
            foreach (var index in table.Indexes)
            {
                if (named is null || index.Name == named)
                    ApplyToIndex(batch.Parser, table, index, AlterIndexForm.Rebuild, ignoreDupKey: null, compressionDelay: null, options, table.Name);
            }
        }
        catch (SimulatedSqlException refused) when (refused.Number is 1222 or 2501 or 7999)
        {
            refused.AbortsAsUnderXactAbort = true;
            throw;
        }
        batch.Connection.Simulation.BumpSchemaVersion();
        batch.Connection.LastStatementRowCount = table.Heap.RowCount;
        return DbccCompleted(batch, dbcc, []);
    }

    private static readonly string[] IndexDefragColumnNames = ["Pages Scanned", "Pages Moved", "Pages Removed"];

    private static readonly string[] IndexDefragAllColumnNames = ["Index Name", "Pages Scanned", "Pages Moved", "Pages Removed"];

    /// <summary>
    /// <c>DBCC INDEXDEFRAG ( database | 0, table [, index [, partition]] )</c>:
    /// the pages scanned, none moved or removed — one row for the named index,
    /// or a row per index (the heap's with a NULL name) when none is named.
    /// <c>NO_INFOMSGS</c> silences the rows too. Refused inside a user
    /// transaction (Msg 8920).
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccIndexDefrag(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages);
        dbcc.RequireArgumentCount(2, 4);
        _ = ResolveDbccDatabase(batch, dbcc.Arguments[0], 1);
        var (table, _, database) = ResolveDbccTable(batch, dbcc, 1, allowTemporary: true);
        RequireDbccTableAlter(batch, database, table);
        if (batch.Connection.CurrentTransaction is not null)
            throw SimulatedSqlException.DbccInsideTransaction("indexdefrag", endsTransaction: false);
        var scanned = SqlValue.FromInt64(table.Heap.Pages.Count);
        var zero = SqlValue.FromInt64(0);
        var identities = table.IndexIdentities();
        if (dbcc.Arguments.Count > 2)
        {
            var argument = dbcc.Arguments[2];
            var value = argument.Kind == DbccArgumentKind.Name ? SqlValue.FromNVarchar(argument.Name.Leaf) : argument.Evaluate(batch);
            var found = !value.IsNull && (SqlType.IsIntegerCategory(value.Type)
                ? identities.Exists(identity => identity.IndexId == value.CoerceTo(SqlType.Int32).AsInt32)
                : SqlType.IsStringCategory(value.Type) && FindIndex(table, value.AsString) is not null);
            if (!found)
                throw SimulatedSqlException.DbccIndexNotFound(value.IsNull ? "" : value.CoerceTo(SqlType.NVarchar).AsString, table.Name, 8);
            if (dbcc.Has(DbccOptions.NoInfoMessages))
                return [];
            return DbccCompleted(batch, dbcc, DbccRows(batch, [SqlType.BigInt, SqlType.BigInt, SqlType.BigInt], IndexDefragColumnNames, [[scanned, zero, zero]]));
        }
        if (dbcc.Has(DbccOptions.NoInfoMessages))
            return [];
        var nameType = NVarcharSqlType.Get(128, batch.CurrentDatabase.Collation, Coercibility.Implicit);
        var rows = new List<SqlValue[]>(identities.Count);
        foreach (var identity in identities)
            rows.Add([identity.Name is { } name ? SqlValue.FromNVarchar(name) : SqlValue.Null(nameType), scanned, zero, zero]);
        var outcomes = DbccRows(batch, [nameType, SqlType.BigInt, SqlType.BigInt, SqlType.BigInt], IndexDefragAllColumnNames, rows);
        return DbccCompleted(batch, dbcc, outcomes);
    }

    private static readonly string[] CheckConstraintsColumnNames = ["Table", "Constraint", "Where"];

    /// <summary>The rows a constraint group reports without <c>ALL_ERRORMSGS</c>.</summary>
    private const int CheckConstraintsDefaultRowCap = 200;

    /// <summary>
    /// <c>DBCC CHECKCONSTRAINTS [( table | constraint )] [WITH ALL_CONSTRAINTS |
    /// ALL_ERRORMSGS, NO_INFOMSGS]</c>: the rows that violate the table's
    /// <c>FOREIGN KEY</c> and <c>CHECK</c> constraints, as real reports them.
    /// Without <c>ALL_CONSTRAINTS</c> a disabled constraint is skipped unless
    /// named. Per table, foreign keys and check constraints each form one
    /// group: a row is reported once per group, against the first constraint
    /// (by creation) it violates, as <c>[col] = 'value'</c> over that
    /// constraint's columns — a check constraint's in table order — joined by
    /// <c>AND</c>, NULL when any of them is NULL. A group's rows are distinct
    /// under the database collation, ordered by constraint name then text, and
    /// capped at 200 unless <c>ALL_ERRORMSGS</c>. Tables go in object-id order;
    /// <c>Table</c> and <c>Constraint</c> are as wide as their longest value
    /// plus one, and a check finding nothing sends no result set.
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccCheckConstraints(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages | DbccOptions.AllConstraints | DbccOptions.AllErrorMessages);
        dbcc.RequireArgumentCount(0, 1);
        var database = batch.CurrentDatabase;
        RequireDbccDatabaseOwner(batch, database, "checkconstraints");

        List<(HeapTable Table, string Display)> tables;
        object? namedConstraint = null;
        if (dbcc.Arguments.Count == 0)
        {
            tables = UserTablesByObjectId(database, filegroupId: null);
        }
        else
        {
            var (table, constraint) = ResolveCheckConstraintsTarget(batch, dbcc.Arguments[0]);
            namedConstraint = constraint;
            tables = [(table, table.Name)];
        }

        var allConstraints = dbcc.Has(DbccOptions.AllConstraints) || namedConstraint is not null;
        var cap = dbcc.Has(DbccOptions.AllErrorMessages) ? int.MaxValue : CheckConstraintsDefaultRowCap;
        var collation = database.Collation;
        var found = new List<(string Table, string Constraint, string? Where)>();
        foreach (var (table, _) in tables)
        {
            var tableText = $"{QuoteDbccName(SchemaNameOf(database, table))}.{QuoteDbccName(table.Name)}";
            var foreignKeys = table.OutgoingForeignKeys.FindAll(fk => namedConstraint is null ? allConstraints || !fk.IsDisabled : ReferenceEquals(fk, namedConstraint));
            var checks = table.CheckConstraints.FindAll(ck => namedConstraint is null ? allConstraints || !ck.IsDisabled : ReferenceEquals(ck, namedConstraint));
            if (foreignKeys.Length > 0)
                AddConstraintGroup(found, tableText, CollectForeignKeyViolations(table, foreignKeys), collation, cap);
            if (checks.Length > 0)
                AddConstraintGroup(found, tableText, CollectCheckViolations(batch, table, checks), collation, cap);
        }

        batch.Connection.LastStatementRowCount = 0;
        if (found.Count == 0)
            return DbccCompleted(batch, dbcc, []);
        int tableWidth = 0, constraintWidth = 0;
        foreach (var (table, constraint, _) in found)
        {
            tableWidth = Math.Max(tableWidth, table.Length);
            constraintWidth = Math.Max(constraintWidth, constraint.Length);
        }
        SqlType[] schema =
        [
            NVarcharSqlType.Get(tableWidth + 1, collation, Coercibility.Implicit),
            NVarcharSqlType.Get(constraintWidth + 1, collation, Coercibility.Implicit),
            NVarcharSqlType.Get(SqlType.MaxLengthSentinel, collation, Coercibility.Implicit),
        ];
        var rows = new List<SqlValue[]>(found.Count);
        foreach (var (table, constraint, where) in found)
            rows.Add([SqlValue.FromNVarchar(table), SqlValue.FromNVarchar(constraint), where is null ? SqlValue.Null(schema[2]) : SqlValue.FromNVarchar(where)]);
        // Real closes these rows without a count, Msg 2528 ahead of the DONE.
        var outcomes = DbccRows(batch, schema, CheckConstraintsColumnNames, rows);
        outcomes[0].CountSuppressed = true;
        batch.Connection.LastStatementRowCount = 0;
        if (!dbcc.Has(DbccOptions.NoInfoMessages))
            outcomes.Add(new SimulatedInfoOutcome(SimulatedSqlException.DbccExecutionCompletedMessage(batch), followsRows: true));
        return outcomes;
    }

    /// <summary>
    /// One group's violations: distinct under <paramref name="collation"/>,
    /// ordered by constraint name then text (a NULL text first), capped.
    /// </summary>
    private static void AddConstraintGroup(List<(string Table, string Constraint, string? Where)> found, string tableText, List<(string Constraint, string? Where)> violations, Collation collation, int cap)
    {
        var distinct = new List<(string Constraint, string? Where)>(violations.Count);
        foreach (var violation in violations)
        {
            if (!distinct.Exists(kept => collation.Equals(kept.Constraint, violation.Constraint)
                && (kept.Where is null ? violation.Where is null : violation.Where is not null && collation.Equals(kept.Where, violation.Where))))
            {
                distinct.Add(violation);
            }
        }
        distinct.Sort((a, b) => collation.Compare(a.Constraint, b.Constraint) is var byName and not 0
            ? byName
            : a.Where is null ? (b.Where is null ? 0 : -1) : b.Where is null ? 1 : collation.Compare(a.Where, b.Where));
        for (var i = 0; i < distinct.Count && i < cap; i++)
            found.Add((tableText, distinct[i].Constraint, distinct[i].Where));
    }

    /// <summary>Each row's first violated foreign key among <paramref name="foreignKeys"/>, over its child columns in key order.</summary>
    private static List<(string Constraint, string? Where)> CollectForeignKeyViolations(HeapTable table, ForeignKey[] foreignKeys)
    {
        var violations = new List<(string, string?)>();
        foreach (var rowBytes in table.Heap.EnumerateRows())
        {
            foreach (var fk in foreignKeys)
            {
                var key = new SqlValue[fk.ChildColumnOrdinals.Length];
                var anyNull = false;
                for (var k = 0; k < key.Length; k++)
                {
                    key[k] = ReadFullColumn(table, rowBytes, fk.ChildColumnOrdinals[k]);
                    anyNull |= key[k].IsNull;
                }
                if (anyNull || ParentRowMatches(fk, key))
                    continue;
                violations.Add((QuoteDbccName(fk.Name), WhereText(table, fk.ChildColumnOrdinals, key)));
                break;
            }
        }
        return violations;
    }

    /// <summary>Each row's first violated check constraint among <paramref name="checks"/>, over the columns it names in table order.</summary>
    private static List<(string Constraint, string? Where)> CollectCheckViolations(BatchContext batch, HeapTable table, CheckConstraint[] checks)
    {
        var collation = batch.CurrentDatabase.Collation;
        var referenced = new int[checks.Length][];
        for (var c = 0; c < checks.Length; c++)
        {
            var ordinals = new SortedSet<int>();
            checks[c].Predicate.VisitOperandExpressions(operand => operand.VisitColumnReferences(name =>
            {
                var ordinal = Array.FindIndex(table.Columns, column => table.Names.Equals(column.Name, name.Leaf));
                if (ordinal >= 0)
                    _ = ordinals.Add(ordinal);
            }));
            referenced[c] = [.. ordinals];
        }

        var violations = new List<(string, string?)>();
        var values = new SqlValue[table.Columns.Length];
        var runtime = new RuntimeContext(name =>
        {
            var ordinal = Array.FindIndex(table.Columns, column => table.Names.Equals(column.Name, name.Leaf));
            return ordinal >= 0 ? values[ordinal] : throw SimulatedSqlException.InvalidColumnName(name);
        }, batch);
        foreach (var rowBytes in table.Heap.EnumerateRows())
        {
            for (var c = 0; c < values.Length; c++)
                values[c] = ReadFullColumn(table, rowBytes, c);
            for (var c = 0; c < checks.Length; c++)
            {
                if (checks[c].Predicate.Run(runtime) != false)
                    continue;
                var key = new SqlValue[referenced[c].Length];
                for (var k = 0; k < key.Length; k++)
                    key[k] = values[referenced[c][k]];
                violations.Add((QuoteDbccName(checks[c].Name), WhereText(table, referenced[c], key)));
                break;
            }
        }
        return violations;
    }

    /// <summary>A full-ordinal column's value in a stored row; a computed column's that isn't stored reads NULL.</summary>
    private static SqlValue ReadFullColumn(HeapTable table, byte[] rowBytes, int ordinal)
    {
        var storageOrdinal = table.StorageOrdinals[ordinal];
        return storageOrdinal < 0
            ? SqlValue.Null(table.Columns[ordinal].Type)
            : RowDecoder.DecodeColumn(table.StoredColumns, rowBytes, storageOrdinal, table.Heap);
    }

    /// <summary>
    /// <c>[col] = 'value' AND …</c> — each value as <c>CONVERT(nvarchar(max),
    /// value)</c> renders it, style 121 for a date or time and 1 for binary, a
    /// fixed-length string without its padding — or null when any value is
    /// NULL, as real's string concatenation makes it.
    /// </summary>
    private static string? WhereText(HeapTable table, int[] ordinals, SqlValue[] values)
    {
        var text = new StringBuilder();
        for (var i = 0; i < ordinals.Length; i++)
        {
            var value = values[i];
            if (value.IsNull)
                return null;
            var rendered = value.Type switch
            {
                { Category: SqlTypeCategory.DateTime } => value.CoerceDateTimeToStringWithStyle(SqlType.NVarcharMax, 121).AsString,
                VarbinarySqlType or BinarySqlType => value.CoerceBinaryToStringWithStyle(SqlType.NVarcharMax, 1).AsString,
                CharSqlType or NCharSqlType => value.CoerceTo(SqlType.NVarcharMax).AsString.TrimEnd(' '),
                _ => value.CoerceTo(SqlType.NVarcharMax).AsString,
            };
            if (i > 0)
                _ = text.Append(" AND ");
            _ = text.Append(QuoteDbccName(table.Columns[ordinals[i]].Name)).Append(" = '").Append(rendered.Replace("'", "''", StringComparison.Ordinal)).Append('\'');
        }
        return text.ToString();
    }

    /// <summary>A name in brackets, a closing bracket doubled.</summary>
    private static string QuoteDbccName(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";

    /// <summary>
    /// <c>DBCC CHECKCONSTRAINTS</c>' argument: a table in the current database
    /// (by name or object id), else a check or foreign-key constraint there,
    /// which is then checked alone. A <c>#temp</c> table isn't found (Msg
    /// 2501), and a primary key or unique constraint checks nothing.
    /// </summary>
    private static (HeapTable Table, object? Constraint) ResolveCheckConstraintsTarget(BatchContext batch, DbccArgument argument)
    {
        var database = batch.CurrentDatabase;
        var value = argument.Kind == DbccArgumentKind.Name ? default : argument.Evaluate(batch);
        if (argument.Kind != DbccArgumentKind.Name && !value.IsNull && SqlType.IsIntegerCategory(value.Type))
        {
            var id = value.CoerceTo(SqlType.Int32).AsInt32;
            foreach (var (table, _) in UserTablesByObjectId(database, filegroupId: null))
            {
                if (table.ObjectId == id)
                    return (table, null);
                if (table.CheckConstraints.Find(ck => ck.ObjectId == id) is { } check)
                    return (table, check);
                if (table.OutgoingForeignKeys.Find(fk => fk.ObjectId == id) is { } foreignKey)
                    return (table, foreignKey);
            }
            throw SimulatedSqlException.CouldNotFindObjectId(id);
        }

        var (name, written) = DbccObjectName(batch, argument, 1);
        if (!name.Leaf.StartsWith('#') && TryResolveDbccObject(batch, name, written) is { } resolved)
            return (resolved, null);
        if (name.Count <= 2)
        {
            foreach (var (table, schemaName) in UserTablesByObjectId(database, filegroupId: null))
            {
                if (name.ImmediateQualifier is { } qualifier && !database.Collation.Equals(qualifier, SchemaNameOf(database, table)))
                    continue;
                _ = schemaName;
                if (table.CheckConstraints.Find(ck => database.Collation.Equals(ck.Name, name.Leaf)) is { } check)
                    return (table, check);
                if (table.OutgoingForeignKeys.Find(fk => database.Collation.Equals(fk.Name, name.Leaf)) is { } foreignKey)
                    return (table, foreignKey);
                if (table.KeyConstraints.Exists(key => database.Collation.Equals(key.Name, name.Leaf)))
                    return (table, table);
            }
        }
        throw SimulatedSqlException.CannotFindTableOrObject(written);
    }

    /// <summary>
    /// A DBCC table argument, by name — a string holding one or the name
    /// written bare — in the current database: a view or other non-table object
    /// is Msg 5239, a miss Msg 2501. Returns the table, the name its messages
    /// use (<c>schema.table</c> outside <c>dbo</c>, a <c>#temp</c> table's
    /// internal name) and its database.
    /// </summary>
    private static (HeapTable Table, string Display, Database Database) ResolveDbccTable(BatchContext batch, DbccInvocation dbcc, int index, bool allowTemporary)
    {
        var argument = dbcc.Arguments[index];
        if (argument.Kind != DbccArgumentKind.Name && argument.Evaluate(batch) is { IsNull: false } id && SqlType.IsIntegerCategory(id.Type))
        {
            var objectId = id.CoerceTo(SqlType.Int32).AsInt32;
            foreach (var (table, display) in UserTablesByObjectId(batch.CurrentDatabase, filegroupId: null))
            {
                if (table.ObjectId == objectId)
                    return (table, display, batch.CurrentDatabase);
            }
            throw SimulatedSqlException.CouldNotFindObjectId(objectId);
        }
        var (name, written) = DbccObjectName(batch, argument, index + 1);
        if (!allowTemporary && name.Leaf.StartsWith('#'))
            throw SimulatedSqlException.CannotFindTableOrObject(written);
        var found = TryResolveDbccObject(batch, name, written) ?? throw SimulatedSqlException.CannotFindTableOrObject(written);
        if (found.InternalName is { } internalName)
            return (found, internalName, batch.CurrentDatabase);
        var database = found.OwningDatabase ?? batch.CurrentDatabase;
        var schemaName = SchemaNameOf(database, found);
        return (found, schemaName == Database.DefaultSchemaName ? found.Name : $"{schemaName}.{found.Name}", database);
    }

    /// <summary>The name a DBCC object argument spells, and its text for Msg 2501.</summary>
    private static (MultiPartName Name, string Written) DbccObjectName(BatchContext batch, DbccArgument argument, int position)
    {
        if (argument.Kind == DbccArgumentKind.Name)
            return (argument.Name, argument.Name.ToString());
        var value = argument.Evaluate(batch);
        if (value.IsNull || !SqlType.IsStringCategory(value.Type))
            throw SimulatedSqlException.DbccParameterIsIncorrect(position);
        var text = value.AsString;
        return Parser.Expressions.ObjectId.TryParseObjectName(text, out var parsed)
            ? (parsed, text)
            : throw SimulatedSqlException.CannotFindTableOrObject(text);
    }

    /// <summary>The table <paramref name="name"/> names; Msg 5239 when it names a view, function or procedure instead.</summary>
    private static HeapTable? TryResolveDbccObject(BatchContext batch, MultiPartName name, string written)
    {
        _ = written;
        if (batch.TryResolveTable(name, out var table))
            return table;
        var database = batch.CurrentDatabase;
        var schemaName = name.Count >= 2 ? name.ImmediateQualifier! : Database.DefaultSchemaName;
        if (database.Schemas.TryGetValue(schemaName, out var schema))
        {
            if (schema.Views.TryGetValue(name.Leaf, out var view))
                throw SimulatedSqlException.DbccObjectTypeNotSupported(view.ObjectId, view.Name);
            if (schema.Procedures.TryGetValue(name.Leaf, out var procedure))
                throw SimulatedSqlException.DbccObjectTypeNotSupported(procedure.ObjectId, procedure.Name);
            if (schema.Functions.TryGetValue(name.Leaf, out var function))
                throw SimulatedSqlException.DbccObjectTypeNotSupported(function.ObjectId, function.Name);
        }
        return null;
    }

    /// <summary>
    /// <c>PHYSICAL_ONLY</c> refuses <c>DATA_PURITY</c> with Msg 2532 state 2
    /// and <c>EXTENDED_LOGICAL_CHECKS</c> with state 5 (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    private static void RejectPhysicalOnlyCombination(DbccInvocation dbcc)
    {
        if (!dbcc.Has(DbccOptions.PhysicalOnly))
            return;
        if (dbcc.Has(DbccOptions.DataPurity))
            throw SimulatedSqlException.DbccWithOptionNotValid(2);
        if (dbcc.Has(DbccOptions.ExtendedLogicalChecks))
            throw SimulatedSqlException.DbccWithOptionNotValid(5);
    }

    /// <summary>
    /// <c>CHECKFILEGROUP</c>'s filegroup: named or by id, the primary one when
    /// absent or 0; a name the database lacks is Msg 3027, an id Msg 8932.
    /// </summary>
    private static int ResolveDbccFilegroup(BatchContext batch, Database database, DbccInvocation dbcc)
    {
        if (dbcc.Arguments.Count == 0)
            return Database.PrimaryFilegroupId;
        var argument = dbcc.Arguments[0];
        var value = argument.Kind == DbccArgumentKind.Name ? SqlValue.FromNVarchar(argument.Name.Leaf) : argument.Evaluate(batch);
        if (value.IsNull)
            throw SimulatedSqlException.DbccParameterIsIncorrect(1);
        if (SqlType.IsIntegerCategory(value.Type))
        {
            var id = value.CoerceTo(SqlType.Int32).AsInt32;
            if (id == 0)
                return Database.PrimaryFilegroupId;
            foreach (var entry in database.Filegroups)
            {
                if (entry.Value == id)
                    return id;
            }
            // Probed 2026-10-04 against SQL Server 2025.
            throw SimulatedSqlException.FilegroupIdNotFound(id, database.Name);
        }
        var name = value.CoerceTo(SqlType.NVarchar).AsString;
        return database.Filegroups.TryGetValue(name, out var filegroupId)
            ? filegroupId
            : throw SimulatedSqlException.FilegroupNotInDatabase(name, database.Name);
    }

    /// <summary>
    /// Checks the second argument: <c>NOINDEX</c>, an index id for
    /// <c>CHECKTABLE</c>, or a <c>REPAIR_*</c> word, which it answers as the
    /// repair asked for so the caller refuses it once the target resolves
    /// (<see cref="RefuseRepair"/>); anything else is Msg 2560.
    /// </summary>
    private static string? RejectRepairArgument(DbccInvocation dbcc, int index)
    {
        if (dbcc.Arguments.Count <= index)
            return null;
        var argument = dbcc.Arguments[index];
        if (argument.Kind == DbccArgumentKind.Name)
        {
            var word = argument.Name.Leaf;
            if (BuiltInToken.EqualsAny(word, "REPAIR_ALLOW_DATA_LOSS", "REPAIR_FAST", "REPAIR_REBUILD"))
                return word.ToUpperInvariant();
            if (BuiltInToken.Equals(word, "NOINDEX"))
                return null;
        }
        else if (argument.Kind == DbccArgumentKind.Literal && !argument.Literal.IsNull && SqlType.IsIntegerCategory(argument.Literal.Type)
            && dbcc.Command.Equals("CHECKTABLE", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        throw SimulatedSqlException.DbccParameterIsIncorrect(index + 1);
    }

    /// <summary>
    /// A repair the target resolved for: outside single-user mode real refuses
    /// it with Msg 7919, which no Msg 2528 follows (probed 2026-10-21 against
    /// SQL Server 2025); in it the repair itself isn't built.
    /// </summary>
    private static void RefuseRepair(DbccInvocation dbcc, Database database, string? repair)
    {
        if (repair is null)
            return;
        throw database.UserAccess != 1
            ? SimulatedSqlException.RepairNeedsSingleUserMode()
            : new NotSupportedException($"DBCC {dbcc.Command.ToUpperInvariant()} with {repair} isn't modeled.");
    }

    /// <summary>Msg 7983 unless the principal is a <c>db_owner</c> of <paramref name="database"/>.</summary>
    private static void RequireDbccDatabaseOwner(BatchContext batch, Database database, string command)
    {
        if (!IsSysadminSession(batch) && !PermissionEnforcement.IsOwner(batch, database))
            throw SimulatedSqlException.DbccDatabasePermissionDenied(batch.Connection.Security.Effective.DatabasePrincipalName, command, database.Name);
    }

    /// <summary>Msg 229 unless the principal holds <c>ALTER</c> on the table.</summary>
    private static void RequireDbccTableAlter(BatchContext batch, Database database, HeapTable table)
    {
        if (!PermissionEnforcement.HasObjectAlter(batch, database, table.ObjectId, table.SchemaId))
            throw SimulatedSqlException.DbccPermissionDeniedOnObject(table.Name, database.Name, SchemaNameOf(database, table));
    }

    /// <summary>
    /// The database's user tables in object-id order, each with the name a
    /// check's messages give it — bare in <c>dbo</c>, <c>schema.table</c>
    /// elsewhere — optionally only those on one filegroup.
    /// </summary>
    private static List<(HeapTable Table, string Display)> UserTablesByObjectId(Database database, int? filegroupId)
    {
        var tables = new List<(HeapTable, string)>();
        foreach (var (schemaName, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
            {
                if (filegroupId is { } only && table.FilegroupId != only)
                    continue;
                tables.Add((table, schemaName == Database.DefaultSchemaName ? table.Name : $"{schemaName}.{table.Name}"));
            }
        }
        tables.Sort(static (a, b) => a.Item1.ObjectId.CompareTo(b.Item1.ObjectId));
        return tables;
    }

    /// <summary>One table a database check reports on: its name, rows and data pages, and the index a <c>TABLERESULTS</c> row names.</summary>
    private readonly struct CheckedObject(int objectId, string display, long rows, long pages, int indexId)
    {
        public readonly int ObjectId = objectId;
        public readonly string Display = display;
        public readonly long Rows = rows;
        public readonly long Pages = pages;
        public readonly int IndexId = indexId;
    }

    /// <summary>
    /// The tables a database or filegroup check reports on, in object-id
    /// order: the user tables, and on <c>PRIMARY</c> the system base tables and
    /// internal tables too, each named in its <c>sys</c> schema with the rows
    /// and data pages of its heap or clustered index (probed 2026-10-16 against
    /// SQL Server 2025).
    /// </summary>
    private static List<CheckedObject> CheckedObjects(BatchContext batch, Database database, int? filegroupId, List<(HeapTable Table, string Display)> tables)
    {
        var entries = new List<CheckedObject>(tables.Count);
        foreach (var (table, display) in tables)
            entries.Add(new CheckedObject(table.ObjectId, display, table.Heap.CountLiveRows(), BuiltInResources.BaseDataPages(batch, table), table.HasClusteredIndex() ? 1 : 0));
        if (filegroupId is null or Database.PrimaryFilegroupId)
        {
            foreach (var systemTable in BuiltInResources.SystemTableObjects(database))
            {
                foreach (var rowset in systemTable.Rowsets)
                {
                    if (rowset.IndexId > 1)
                        continue;
                    long pages = 0;
                    foreach (var unit in rowset.Units)
                    {
                        if (unit.Type == 1)
                            pages = unit.DataPages;
                    }
                    entries.Add(new CheckedObject(systemTable.ObjectId, "sys." + systemTable.Name, BuiltInResources.SystemRowsetRows(batch, database, systemTable, rowset), pages, rowset.IndexId));
                    break;
                }
            }
        }
        entries.Sort(static (a, b) => a.ObjectId.CompareTo(b.ObjectId));
        return entries;
    }

    private static long TotalPages(List<(HeapTable Table, string Display)> tables)
    {
        long pages = 0;
        foreach (var (table, _) in tables)
            pages += table.Heap.Pages.Count;
        return pages;
    }

    /// <summary>The index named <paramref name="name"/> on <paramref name="table"/>, key-backed or not.</summary>
    private static string? FindIndex(HeapTable table, string name)
    {
        foreach (var identity in table.IndexIdentities())
        {
            if (identity.Name is { } indexName && BuiltInToken.Equals(indexName, name))
                return indexName;
        }
        return null;
    }

    private static short DatabaseIdOf(Simulation simulation, Database database) => SmallDatabaseId(simulation, database);

    /// <summary>Queues an informational message ahead of the statement's outcomes.</summary>
    private static void Info(BatchContext batch, SimulatedError message) => batch.Connection.PendingMessages.Enqueue(message);

    /// <summary>
    /// The <c>WITH</c> options real's completion line names, in its own order
    /// whatever the order written; <c>EXTENDED_LOGICAL_CHECKS</c> is never
    /// named (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static readonly (DbccOptions Option, string Name)[] LoggedCheckOptions =
    [
        (DbccOptions.AllErrorMessages, "all_errormsgs"),
        (DbccOptions.NoInfoMessages, "no_infomsgs"),
        (DbccOptions.TabLock, "tablock"),
        (DbccOptions.EstimateOnly, "estimateonly"),
        (DbccOptions.PhysicalOnly, "physical_only"),
        (DbccOptions.TableResults, "tableresults"),
        (DbccOptions.DataPurity, "data_purity"),
    ];

    /// <summary>
    /// Writes the lines real writes as a consistency check completes, under
    /// the session (probed 2026-10-16 against SQL Server 2025): when its
    /// zero-error summary went out as a message, <c>CHECKDB found 0 allocation
    /// errors and 0 consistency errors in database 'd'.</c> first
    /// (<paramref name="foundIn"/> names the database), then <c>DBCC CHECKDB
    /// (d[, noindex]) [WITH …] executed by login found 0 errors and repaired
    /// 0 errors. Elapsed time: …</c>, naming the login the session runs as and
    /// closing on the internal snapshot's two LSNs — on two spaces alone under
    /// <c>TABLOCK</c> or in <c>tempdb</c>, which take no snapshot. A
    /// <c>CHECKDB</c> of <c>master</c> also checks the resource database and
    /// logs it the same way, snapshot aside.
    /// </summary>
    /// <remarks>
    /// The LSNs stand in for real's: the virtual log file is the active one
    /// <c>DBCC LOGINFO</c> reports, the block the server's last transaction id,
    /// and the split point sixteen blocks on, as real's always is.
    /// </remarks>
    private static void LogDbccCheck(BatchContext batch, DbccInvocation dbcc, string command, string target, Database database, string? foundIn)
    {
        var options = new StringBuilder();
        foreach (var (option, name) in LoggedCheckOptions)
        {
            if (dbcc.Has(option))
                _ = options.Append(options.Length == 0 ? " WITH " : ", ").Append(name);
        }
        if (dbcc.Has(DbccOptions.MaxDop))
            _ = options.Append(options.Length == 0 ? " WITH " : ", ").Append("maxdop = ").Append(dbcc.MaxDop.ToString(CultureInfo.InvariantCulture));
        var elapsed = DateTime.UtcNow - batch.CurrentStatement.UtcNow;
        var elapsedText = string.Create(CultureInfo.InvariantCulture, $"{(int)elapsed.TotalHours} hours {elapsed.Minutes} minutes {elapsed.Seconds} seconds.");
        var login = batch.Connection.Security.Effective.LoginName;
        var block = batch.Connection.Simulation.LastAllocatedTransactionId;
        var snapshot = dbcc.Has(DbccOptions.TabLock) || BuiltInToken.Equals(database.Name, TempdbDatabaseName)
            ? ""
            : string.Create(CultureInfo.InvariantCulture, $"Internal database snapshot has split point LSN = {ActiveLogSequence:x8}:{block + 16:x8}:0001 and first LSN = {ActiveLogSequence:x8}:{block:x8}:0001.");
        Write(foundIn, target, snapshot);
        if (command == "CHECKDB" && BuiltInToken.Equals(database.Name, MasterDatabaseName))
            Write(foundIn is null ? null : "mssqlsystemresource", "mssqlsystemresource", "");

        void Write(string? found, string named, string tail)
        {
            if (found is not null)
                LogSessionLine(batch, $"{command} found 0 allocation errors and 0 consistency errors in database '{found}'.");
            LogSessionLine(batch, $"DBCC {command} ({named}){options} executed by {login} found 0 errors and repaired 0 errors. Elapsed time: {elapsedText}  {tail}");
        }
    }

    /// <summary>The <c>TABLERESULTS</c> schema of the consistency checks.</summary>
    private static SqlType[] CheckResultSchema(BatchContext batch)
    {
        var collation = batch.CurrentDatabase.Collation;
        return
        [
            SqlType.Int32, SqlType.Int32, SqlType.Int32, NVarcharSqlType.Get(2048, collation, Coercibility.Implicit), NVarcharSqlType.Get(22, collation, Coercibility.Implicit),
            SqlType.Int32, SqlType.Int32, SqlType.Int32, SqlType.Int32, SqlType.Int32, SqlType.BigInt, SqlType.BigInt, SqlType.SmallInt, SqlType.SmallInt,
            SqlType.SmallInt, SqlType.Int32, SqlType.Int32, SqlType.SmallInt, SqlType.SmallInt, SqlType.SmallInt, SqlType.Int32, SqlType.Int32, SqlType.SmallInt,
        ];
    }

    /// <summary>
    /// One <c>TABLERESULTS</c> row: a level-10 message with no repair level,
    /// located in its database — and, for an object's line, in its row
    /// identifier columns too, which the summary line leaves 0.
    /// </summary>
    private static SqlValue[] CheckResultRow(int number, string text, short databaseId, int objectId, int indexId, bool locatesRow)
    {
        var zeroInt = SqlValue.FromInt32(0);
        var zeroBig = SqlValue.FromInt64(0);
        var zeroSmall = SqlValue.FromInt16(0);
        var rowDatabase = locatesRow ? SqlValue.FromInt16(databaseId) : zeroSmall;
        return
        [
            SqlValue.FromInt32(number), SqlValue.FromInt32(10), SqlValue.FromInt32(1), SqlValue.FromNVarchar(text), SqlValue.Null(SqlType.NVarchar),
            zeroInt, SqlValue.FromInt32(databaseId), SqlValue.FromInt32(1), SqlValue.FromInt32(objectId), SqlValue.FromInt32(indexId), zeroBig, zeroBig,
            rowDatabase, zeroSmall, zeroSmall, zeroInt, zeroInt, rowDatabase, zeroSmall, zeroSmall, zeroInt, zeroInt, SqlValue.FromInt16(1),
        ];
    }
}
