using SqlServerSimulator.Parser;
using System.Globalization;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Column schema of the <c>DBCC SHRINKFILE</c> report row, probe-confirmed
    /// against SQL Server 2025: <c>DbId</c> is smallint, the rest int.
    /// </summary>
    private static readonly SqlType[] ShrinkFileSchema =
        [SqlType.SmallInt, SqlType.Int32, SqlType.Int32, SqlType.Int32, SqlType.Int32, SqlType.Int32];

    private static readonly string[] ShrinkFileColumnNames =
        ["DbId", "FileId", "CurrentSize", "MinimumSize", "UsedPages", "EstimatedPages"];

    /// <summary>
    /// Column names of the <c>DBCC SHOW_STATISTICS … WITH HISTOGRAM</c> result
    /// set, probe-confirmed against SQL Server 2025. <c>RANGE_HI_KEY</c> is typed
    /// dynamically as the statistic's leading key column type; the trailing four
    /// are <c>real</c> / <c>real</c> / <c>bigint</c> / <c>real</c>.
    /// </summary>
    private static readonly string[] HistogramColumnNames =
        ["RANGE_HI_KEY", "RANGE_ROWS", "EQ_ROWS", "DISTINCT_RANGE_ROWS", "AVG_RANGE_ROWS"];

    /// <summary>
    /// The SHRINK family: <c>DBCC SHRINKDATABASE (database [, percent] [, mode])</c>
    /// and <c>DBCC SHRINKFILE (file [, size] [, mode])</c>, whose mode is
    /// <c>NOTRUNCATE</c>, <c>TRUNCATEONLY</c> or a file's <c>EMPTYFILE</c>.
    /// </summary>
    /// <remarks>
    /// Both forms reclaim memory by trimming fully-dead pages and freed LOB
    /// pages from the tail of every base table's storage
    /// (<see cref="Heap.TrimTrailingDeadPages"/> /
    /// <see cref="Heap.TrimTrailingFreeLobPages"/>), whatever size or mode is
    /// asked for. Because a <c>(page, slot)</c>
    /// address is depended on by cursors, version Rids, and forward pointers,
    /// only the trailing run can be dropped — this lowers the high-water mark
    /// but doesn't compact to the live-row count, and so leaves interior dead
    /// pages reusable in place. A version-store GC pass runs first to release
    /// any history that no live snapshot still pins. SHRINKDATABASE produces no
    /// result set but Msg 5201 for each file, as real reports a file with no
    /// free space to give back; SHRINKFILE yields the documented per-file row
    /// with sizes synthesized from the heap page totals, since the simulator
    /// models a flat page list rather than physical database files. Msg 2528
    /// closes both, and <c>WITH NO_INFOMSGS</c> silences everything, the row
    /// included (probed 2026-09-28 against SQL Server 2025).
    /// </remarks>
    private static List<SimulatedStatementOutcome> RunDbccShrink(BatchContext batch, DbccInvocation dbcc, bool isFile)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages);
        dbcc.RequireArgumentCount(1, isFile ? 4 : 3);
        // A size or percentage, a mode, or the one and then the other, read
        // from the last; a file's fourth is never one (probed 2027-01-01
        // against SQL Server 2025).
        if (dbcc.Arguments.Count == 4 || (dbcc.Arguments.Count == 3 && !IsMode(2)))
            throw SimulatedSqlException.DbccParameterIsIncorrect(dbcc.Arguments.Count);
        if (dbcc.Arguments.Count > 1 && !IsSize(1) && (dbcc.Arguments.Count == 3 || !IsMode(1)))
            throw SimulatedSqlException.DbccParameterIsIncorrect(2);
        var outcomes = new List<SimulatedStatementOutcome>();
        var informational = !dbcc.Has(DbccOptions.NoInfoMessages);

        var simulation = batch.Connection.Simulation;
        var target = isFile ? batch.CurrentDatabase : ResolveDbccDatabase(batch, dbcc.Arguments[0], 1, shrinks: true);
        // Shrinking takes db_owner (Msg 7983, probed 2026-10-04 against SQL
        // Server 2025), and SHRINKFILE's file must be one of the database's.
        RequireDbccDatabaseOwner(batch, target, isFile ? "shrinkfile" : "shrinkdatabase");
        if (batch.Connection.CurrentTransaction is not null)
            throw SimulatedSqlException.DbccInsideTransaction(isFile ? "shrinkfile" : "shrinkdatabase", endsTransaction: false);
        var fileId = isFile ? ResolveShrinkFile(target, dbcc.Arguments[0].Evaluate(batch)) : 1;

        ShrinkDatabaseStorage(simulation, target);

        if (!informational)
            return outcomes;
        if (!isFile)
        {
            // The files' sizes are fixed, so neither ever has free space to give back.
            var databaseId = SmallDatabaseId(simulation, target);
            batch.AppendInfoError(@class: 0, state: 1, number: 5201, message: SimulatedSqlException.ShrinkSkippedFileText(1, databaseId));
            batch.AppendInfoError(@class: 0, state: 2, number: 5201, message: SimulatedSqlException.ShrinkSkippedFileText(2, databaseId));
            batch.Connection.PendingMessages.Enqueue(SimulatedSqlException.DbccExecutionCompletedMessage(batch));
        }
        else
        {
            var totalPages = TotalHeapPages(target);
            SqlValue[] row =
            [
                SqlValue.FromInt16(SmallDatabaseId(simulation, target)),
                SqlValue.FromInt32(fileId),
                SqlValue.FromInt32(totalPages),
                SqlValue.FromInt32(totalPages),
                SqlValue.FromInt32(totalPages),
                SqlValue.FromInt32(totalPages),
            ];
            outcomes.Add(new SimulatedSqlResultSet(ShrinkFileSchema, ShrinkFileColumnNames, [RowEncoder.EncodeRow(ShrinkFileSchema, row)], recordsAffected: 1));
            AfterDbccRows(batch, outcomes, SimulatedSqlException.DbccExecutionCompletedMessage(batch));
        }

        return outcomes;

        bool IsSize(int index) => dbcc.Arguments[index].Evaluate(batch) is { IsNull: false } size
            && SqlType.IsIntegerCategory(size.Type) && size.CoerceTo(SqlType.BigInt).AsInt64 >= 0;

        bool IsMode(int index) => dbcc.StringArgument(batch, index) is { } mode
            && (BuiltInToken.EqualsAny(mode, "NOTRUNCATE", "TRUNCATEONLY") || (isFile && index == 1 && BuiltInToken.Equals(mode, "EMPTYFILE")));
    }

    /// <summary>
    /// <c>DBCC SHOW_STATISTICS(&lt;table&gt;, &lt;stat&gt;) [WITH option [, …]]</c>,
    /// among others DacFx's bacpac-export chunking probe.
    /// </summary>
    /// <remarks>
    /// The report reads the statistic's snapshot — the rows as they stood when
    /// it was last built (see <see cref="StatisticsSnapshot"/>) — in up to
    /// three result sets, in real's fixed order: the <c>STAT_HEADER</c> row,
    /// the <c>DENSITY_VECTOR</c> and the <c>HISTOGRAM</c>, all three when no
    /// option picks among them. A statistic built over an empty table reports
    /// a header of NULLs and no density or histogram rows. <c>STATS_STREAM</c>
    /// (the serialized statistic) raises <see cref="NotSupportedException"/>.
    /// Errors mirror real: an unresolvable table is Msg 2501, an unknown
    /// statistic Msg 2767, and a NULL or an argument no string Msg 2560
    /// (probed 2026-10-05 against SQL Server 2025).
    /// </remarks>
    private static List<SimulatedStatementOutcome> RunDbccShowStatistics(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages | DbccOptions.StatHeader | DbccOptions.DensityVector | DbccOptions.Histogram | DbccOptions.StatsStream);
        // One argument is Msg 2583 of its own state, Msg 2528 following it
        // (probed 2026-10-04 against SQL Server 2025).
        if (dbcc.Arguments.Count == 1)
            throw SimulatedSqlException.FollowedByDbccCompleted(SimulatedSqlException.DbccWrongParameterCount(state: 5), batch.Connection.Language);
        dbcc.RequireArgumentCount(2, 2);
        var informational = !dbcc.Has(DbccOptions.NoInfoMessages);
        var parts = dbcc.Options & (DbccOptions.StatHeader | DbccOptions.DensityVector | DbccOptions.Histogram);
        if (parts == DbccOptions.None)
            parts = DbccOptions.StatHeader | DbccOptions.DensityVector | DbccOptions.Histogram;

        var (tableName, tableText) = DbccObjectName(batch, dbcc.Arguments[0], 1);
        var statName = dbcc.StringArgument(batch, 1) ?? throw SimulatedSqlException.DbccParameterIsIncorrect(2);
        var outcomes = new List<SimulatedStatementOutcome>();

        // A temporary table is found in tempdb alone, where CHECKIDENT finds
        // it by its bare name too (probed 2027-01-01 against SQL Server 2025).
        var bareTemporary = tableName.Count < 3 && (BatchContext.IsLocalTempName(tableName.Leaf) || BatchContext.IsGlobalTempName(tableName.Leaf))
            && !BuiltInToken.Equals(batch.CurrentDatabase.Name, TempdbDatabaseName);
        if (bareTemporary || !batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindTableOrObject(tableText);
        // Reading statistics takes SELECT on the table: Msg 229 then Msg 2557
        // without it (probed 2026-10-04 against SQL Server 2025), and
        // NO_INFOMSGS drops the completion message after them (probed
        // 2026-10-25).
        var database = batch.DatabaseFor(table);
        if (!table.IsTableVariable && table.Name is not ['#', ..]
            && !PermissionEnforcement.HoldsPermission(batch, database, Permission.Select, PermissionChecker.ClassObject, table.ObjectId, table.SchemaId))
        {
            var denied = SimulatedSqlException.ShowStatisticsPermissionDenied(
                batch.Connection.Security.Effective.DatabasePrincipalName, table.Name, database.Name, SchemaNameOf(database, table), tableText);
            throw informational ? SimulatedSqlException.FollowedByDbccCompleted(denied, batch.Connection.Language) : denied;
        }

        var collation = batch.CurrentDatabase.Collation;
        TableStatistic? found = null;
        foreach (var candidate in StatisticsOn(table))
        {
            if (collation.Equals(candidate.Name, statName))
            {
                found = candidate;
                break;
            }
        }
        if (found is not { } statistic)
        {
            var missing = SimulatedSqlException.CouldNotLocateStatistics(statName);
            // Inside a TRY the error is neither caught nor sent (probed
            // 2027-01-01 against SQL Server 2025).
            if (informational && batch.Connection.OpenTryFrames > 0)
            {
                batch.Connection.PendingMessages.Enqueue(SimulatedSqlException.DbccExecutionCompletedMessage(batch));
                return outcomes;
            }
            throw informational ? SimulatedSqlException.FollowedByDbccCompleted(missing, batch.Connection.Language) : missing;
        }
        // A statistic leading on a column the principal reads masked is
        // refused whatever part of it is asked for, since its histogram's
        // steps are the column's values; a masked column past the first, or
        // in the filter, shows no value and is no bar (probed 2026-10-25
        // against SQL Server 2025).
        if (DataMask.ForTableColumn(table, statistic.LeadingOrdinal) is { } leadingMask && DataMasking.Applies(batch, leadingMask))
        {
            var masked = SimulatedSqlException.ShowStatisticsOfMaskedColumnDenied(batch.Connection.Security.Effective.DatabasePrincipalName, tableText);
            throw informational ? SimulatedSqlException.FollowedByDbccCompleted(masked, batch.Connection.Language) : masked;
        }
        if (dbcc.Has(DbccOptions.StatsStream))
            throw new NotSupportedException("DBCC SHOW_STATISTICS WITH STATS_STREAM (the serialized statistic) isn't modeled.");

        var snapshot = statistic.State.Snapshot;
        if ((parts & DbccOptions.StatHeader) != 0)
            outcomes.Add(StatisticsHeader(statistic, snapshot));
        if ((parts & DbccOptions.DensityVector) != 0)
            outcomes.Add(StatisticsDensityVector(snapshot));
        if ((parts & DbccOptions.Histogram) != 0)
            outcomes.Add(StatisticsHistogram(table.Columns[statistic.LeadingOrdinal].Type, snapshot));
        if (informational)
            AfterDbccRows(batch, outcomes, SimulatedSqlException.DbccExecutionCompletedMessage(batch));
        return outcomes;
    }

    private static readonly SqlType[] StatisticsHeaderSchema =
    [
        SqlType.SystemName,
        NVarcharSqlType.Get(20, Collation.Baseline, Coercibility.CoercibleDefault),
        SqlType.BigInt,
        SqlType.BigInt,
        SqlType.SmallInt,
        SqlType.Real,
        SqlType.Real,
        NCharSqlType.Get(3, Collation.Baseline, Coercibility.CoercibleDefault),
        NVarcharSqlType.Get(-1, Collation.Baseline, Coercibility.CoercibleDefault),
        SqlType.BigInt,
        SqlType.Float,
    ];

    private static readonly string[] StatisticsHeaderColumnNames =
        ["Name", "Updated", "Rows", "Rows Sampled", "Steps", "Density", "Average key length", "String Index", "Filter Expression", "Unfiltered Rows", "Persisted Sample Percent"];

    private static readonly SqlType[] DensityVectorSchema =
        [SqlType.Real, SqlType.Real, NVarcharSqlType.Get(4000, Collation.Baseline, Coercibility.CoercibleDefault)];

    private static readonly string[] DensityVectorColumnNames = ["All density", "Average Length", "Columns"];

    /// <summary>The <c>STAT_HEADER</c> row: every value NULL but the name for a statistic without a snapshot.</summary>
    private static SimulatedSqlResultSet StatisticsHeader(TableStatistic statistic, StatisticsSnapshot? snapshot)
    {
        SqlValue[] row = snapshot is null
            ? [SqlValue.FromSystemName(statistic.Name), .. StatisticsHeaderSchema[1..].Select(static type => SqlValue.Null(type))]
            :
            [
                SqlValue.FromSystemName(statistic.Name),
                SqlValue.FromString(StatisticsHeaderSchema[1], SqlValue.FromDateTime(snapshot.Updated).CoerceTo(SqlType.NVarchar).AsString),
                SqlValue.FromInt64(snapshot.Rows),
                SqlValue.FromInt64(snapshot.Rows),
                SqlValue.FromInt16((short)snapshot.Histogram.Length),
                SqlValue.FromSingle(snapshot.HeaderDensity),
                SqlValue.FromSingle(snapshot.AverageKeyLength),
                SqlValue.FromString(StatisticsHeaderSchema[7], snapshot.StringIndex ? "YES" : "NO "),
                statistic.FilterDefinition is null ? SqlValue.Null(StatisticsHeaderSchema[8]) : SqlValue.FromString(StatisticsHeaderSchema[8], statistic.FilterDefinition),
                SqlValue.FromInt64(snapshot.UnfilteredRows),
                SqlValue.FromDouble(0),
            ];
        return new SimulatedSqlResultSet(StatisticsHeaderSchema, StatisticsHeaderColumnNames, [RowEncoder.EncodeRow(StatisticsHeaderSchema, row)], recordsAffected: 1);
    }

    private static SimulatedSqlResultSet StatisticsDensityVector(StatisticsSnapshot? snapshot)
    {
        var rows = new List<byte[]>();
        foreach (var entry in snapshot?.DensityVector ?? [])
        {
            rows.Add(RowEncoder.EncodeRow(DensityVectorSchema,
                [SqlValue.FromSingle(entry.AllDensity), SqlValue.FromSingle(entry.AverageLength), SqlValue.FromString(DensityVectorSchema[2], entry.Columns)]));
        }
        return new SimulatedSqlResultSet(DensityVectorSchema, DensityVectorColumnNames, [.. rows], rows.Count);
    }

    /// <summary>
    /// The <c>HISTOGRAM</c> rows. <c>RANGE_HI_KEY</c> carries the leading key
    /// column's own type, so it round-trips over the wire through the standard
    /// codecs; the first non-NULL step is always the MIN value and the last the
    /// MAX — load-bearing for DacFx, whose bacpac-export chunker interpolates
    /// between adjacent steps and overflows client-side without the MIN anchor.
    /// </summary>
    private static SimulatedSqlResultSet StatisticsHistogram(SqlType keyType, StatisticsSnapshot? snapshot)
    {
        SqlType[] schema = [keyType, SqlType.Real, SqlType.Real, SqlType.BigInt, SqlType.Real];
        var rows = new List<byte[]>();
        foreach (var step in snapshot?.Histogram ?? [])
        {
            rows.Add(RowEncoder.EncodeRow(schema,
            [
                step.RangeHighKey.IsNull ? SqlValue.Null(keyType) : step.RangeHighKey,
                SqlValue.FromSingle(step.RangeRows),
                SqlValue.FromSingle(step.EqualRows),
                SqlValue.FromInt64(step.DistinctRangeRows),
                SqlValue.FromSingle(step.AverageRangeRows),
            ]));
        }
        return new SimulatedSqlResultSet(schema, HistogramColumnNames, [.. rows], rows.Count);
    }

    /// <summary>
    /// The file a <c>DBCC SHRINKFILE</c> names, by id or by name; one the
    /// database doesn't have is Msg 8985, state 2 for an id and 1 for a name
    /// (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    private static int ResolveShrinkFile(Database database, SqlValue file)
    {
        if (!file.IsNull && SqlType.IsStringCategory(file.Type))
        {
            return database.FindFile(file.AsString.TrimEnd(' '))?.FileId
                ?? throw SimulatedSqlException.ShrinkFileNotFound(file.AsString, database.Name, 1);
        }
        if (file.IsNull || !SqlType.IsIntegerCategory(file.Type))
            throw SimulatedSqlException.DbccParameterIsIncorrect(1);
        var id = file.CoerceTo(SqlType.BigInt).AsInt64;
        return database.Files.Exists(candidate => candidate.FileId == id && !candidate.IsContainer)
            ? (int)id
            : throw SimulatedSqlException.ShrinkFileNotFound(id.ToString(CultureInfo.InvariantCulture), database.Name, 2);
    }

    /// <summary>
    /// Trims every base table in <paramref name="database"/> down to its
    /// trailing-live storage. Runs version-store GC first so unpinned history
    /// stops holding pages, then drops fully-dead trailing data pages (gated by
    /// a no-version-entry / no-held-lock check) and freed trailing LOB pages.
    /// </summary>
    private static void ShrinkDatabaseStorage(Simulation simulation, Database database)
    {
        VersionStore.RunGarbageCollection(simulation, database);
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
            {
                _ = table.Heap.TrimTrailingDeadPages(p => PageIsPinned(table, p));
                _ = table.Heap.TrimTrailingFreeLobPages();
            }
        }
    }

    /// <summary>
    /// True when a historical version or a held row lock is keyed on
    /// <paramref name="pageIndex"/> — either keeps a <c>(page, slot)</c> address
    /// reachable, so the page can't be dropped even when its rows are all dead.
    /// </summary>
    private static bool PageIsPinned(HeapTable table, int pageIndex)
    {
        foreach (var ((versionPage, _), _) in table.Heap.RowVersions)
        {
            if (versionPage == pageIndex)
                return true;
        }
        foreach (var (rid, resource) in table.RowLocks)
        {
            if (rid.PageIndex == pageIndex && resource.Holders.Count > 0)
                return true;
        }
        return false;
    }

    /// <summary>Total data + LOB pages held across every base table in the database.</summary>
    private static int TotalHeapPages(Database database)
    {
        var total = 0;
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
                total += table.Heap.Pages.Count + table.Heap.LobPages.Count;
        }
        return total;
    }

    /// <summary>The database id (matching <see cref="DbId"/>: master = 1, user databases from 5) as a smallint.</summary>
    private static short SmallDatabaseId(Simulation simulation, Database target)
    {
        foreach (var (db, id) in DbId.DatabasesWithIds(simulation))
        {
            if (ReferenceEquals(db, target))
                return id;
        }
        return 1;
    }

    private static readonly string[] InputBufferColumnNames = ["EventType", "Parameters", "EventInfo"];


    /// <summary>
    /// <c>DBCC INPUTBUFFER(spid [, request_id]) [WITH NO_INFOMSGS]</c>:
    /// the row <c>sys.dm_exec_input_buffer</c> reports, under the legacy
    /// column names, then Msg 2528. A session may read its own buffer; any
    /// other takes <c>VIEW SERVER STATE</c> (Msg 2571). A session id no
    /// session holds is Msg 7955, a request id other than 0 Msg 7960, and
    /// a non-integer id Msg 2560 — each probed 2026-09-25 against SQL Server 2025.
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccInputBuffer(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages);
        dbcc.RequireArgumentCount(1, 2);
        var spid = dbcc.IntegerArgument(batch, 0);
        // A session id past smallint is no session id at all (probed
        // 2026-10-04 against SQL Server 2025).
        if (spid > short.MaxValue)
            throw SimulatedSqlException.DbccParameterIsIncorrect(1);
        var requestId = dbcc.Arguments.Count == 2 ? dbcc.IntegerArgument(batch, 1) : 0;

        var connection = batch.Connection;
        var security = connection.Security;
        if (spid != connection.Spid && !security.EffectiveIsDbo
            && !connection.Simulation.HoldsServerPermission(security.Effective.LoginName, Permission.ViewServerState))
        {
            throw SimulatedSqlException.DbccPermissionDenied(security.Effective.DatabasePrincipalName, "inputbuffer");
        }
        if (Selection.InputBufferOf(connection.Simulation, (int)Math.Max(spid, int.MinValue)) is not { } row)
            throw SimulatedSqlException.InvalidSpidSpecified(spid);
        if (requestId != 0)
            throw SimulatedSqlException.InvalidSpidOrBatchId(spid, requestId);

        // Each string column is as wide as its value, as real sizes them.
        var eventType = row[0].AsString;
        var eventInfo = row[2].IsNull ? null : row[2].AsString.Length > 4000 ? row[2].AsString[..4000] : row[2].AsString;
        SqlType[] schema =
        [
            NVarcharSqlType.Get(Math.Max(1, eventType.Length), Collation.Baseline, Coercibility.Implicit),
            SqlType.SmallInt,
            NVarcharSqlType.Get(Math.Max(1, eventInfo?.Length ?? 1), Collation.Baseline, Coercibility.Implicit),
        ];
        return DbccCompleted(batch, dbcc, DbccRows(batch, schema, InputBufferColumnNames,
            [[SqlValue.FromNVarchar(eventType), row[1], eventInfo is null ? SqlValue.Null(schema[2]) : SqlValue.FromNVarchar(eventInfo)]]));
    }
}
