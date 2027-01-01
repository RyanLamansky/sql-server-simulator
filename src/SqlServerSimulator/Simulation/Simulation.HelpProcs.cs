using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// The sp_help family — the formatted-metadata procs SSMS, sqlcmd sessions and
// ad-hoc T-SQL reach for: sp_helptext (module source), sp_helpindex and
// sp_helpconstraint (per-table detail), and sp_help itself (in the sibling
// Simulation.HelpProcs.SpHelp.cs partial, which delegates to the other two).
// Result-set shapes, column types, wording and ordering are probe-confirmed
// against SQL Server 2025 (2026-07-31); the per-proc algorithms mirror the
// shipped system procedures' own bodies (read back through OBJECT_DEFINITION on
// the reference instance) rather than being re-derived.
partial class Simulation
{
    // Real's help procs build their display strings in temp tables whose
    // column widths become the result-set types: nvarchar(255) for a
    // sp_helptext line, varchar(210) for an index description, nvarchar(2126)
    // for a key list ((16 * 128) + (15 * 2) + (16 * 3)), and so on.
    private static readonly NVarcharSqlType HelpTextLine =
        NVarcharSqlType.Get(255, Collation.Baseline, Coercibility.Implicit);

    private static readonly VarcharSqlType HelpIndexDescriptionType =
        VarcharSqlType.Get(210, Collation.Baseline, Coercibility.Implicit);

    private static readonly NVarcharSqlType HelpKeyListType =
        NVarcharSqlType.Get(2126, Collation.Baseline, Coercibility.Implicit);

    private static readonly NVarcharSqlType HelpConstraintTypeType =
        NVarcharSqlType.Get(256, Collation.Baseline, Coercibility.Implicit);

    private static readonly VarcharSqlType HelpActionType =
        VarcharSqlType.Get(11, Collation.Baseline, Coercibility.Implicit);

    private static readonly VarcharSqlType HelpEnabledType =
        VarcharSqlType.Get(8, Collation.Baseline, Coercibility.Implicit);

    private static readonly VarcharSqlType HelpReplicationType =
        VarcharSqlType.Get(19, Collation.Baseline, Coercibility.Implicit);

    // The @objname parameter's own declared width, which sp_helpconstraint's
    // "Object Name" echo column inherits.
    private static readonly NVarcharSqlType HelpObjectNameType =
        NVarcharSqlType.Get(776, Collation.Baseline, Coercibility.Implicit);

    // db_name() + '.' + schema + '.' + table + ': ' + constraint — real types
    // the concatenation as nvarchar(516).
    private static readonly NVarcharSqlType HelpReferencingFkType =
        NVarcharSqlType.Get(516, Collation.Baseline, Coercibility.Implicit);

    // A filegroup placement isn't recorded, so a table or index that isn't on
    // a partition scheme reports the one filegroup a default database has.
    private const string HelpFilegroupName = "PRIMARY";

    private static readonly SqlType[] SpHelpTextSchema = [HelpTextLine];

    private static readonly string[] SpHelpTextColumnNames = ["Text"];

    private static readonly SqlType[] SpHelpIndexSchema =
        [SqlType.SystemName, HelpIndexDescriptionType, HelpKeyListType];

    private static readonly string[] SpHelpIndexColumnNames =
        ["index_name", "index_description", "index_keys"];

    // Real describes index_name, and every constraint column but
    // constraint_keys, as NOT NULL (probed 2026-10-02 against SQL Server 2025).
    private static readonly bool[] SpHelpIndexNullability = [false, true, true];

    private static readonly bool[] SpHelpConstraintNullability = [false, false, false, false, false, false, true];

    private static readonly SqlType[] SpHelpConstraintNameSchema = [HelpObjectNameType];

    private static readonly string[] SpHelpConstraintNameColumnNames = ["Object Name"];

    private static readonly SqlType[] SpHelpConstraintSchema =
    [
        HelpConstraintTypeType, SqlType.SystemName, HelpActionType, HelpActionType,
        HelpEnabledType, HelpReplicationType, HelpKeyListType,
    ];

    private static readonly string[] SpHelpConstraintColumnNames =
    [
        "constraint_type", "constraint_name", "delete_action", "update_action",
        "status_enabled", "status_for_replication", "constraint_keys",
    ];

    // sp_helpstats' #spstattab declares stats_keys nvarchar(2078) — the
    // 16-column key budget ((16 * 128) + (15 * 2)) without sp_helpindex's
    // bracket allowance.
    private static readonly NVarcharSqlType HelpStatsKeysType =
        NVarcharSqlType.Get(2078, Collation.Baseline, Coercibility.Implicit);

    private static readonly SqlType[] SpHelpStatsSchema = [SqlType.SystemName, HelpStatsKeysType];

    private static readonly string[] SpHelpStatsColumnNames = ["statistics_name", "statistics_keys"];

    private static readonly SqlType[] SpHelpReferencingFkSchema = [HelpReferencingFkType];

    private static readonly string[] SpHelpReferencingFkColumnNames = ["Table is referenced by foreign key"];

    private static readonly string[] SpHelpReferencingEdgeColumnNames = ["Node table is referenced by edge constraints"];

    /// <summary>
    /// Handles <c>EXEC sp_helptext @objname [, @columnname]</c> — the source
    /// text of a programmable module (procedure / view / function / trigger),
    /// a CHECK / DEFAULT constraint, or (with <c>@columnname</c>) a computed
    /// column. One <c>Text nvarchar(255)</c> column; the definition is split
    /// at each CR+LF pair (the pair stays on the end of its line) and any
    /// resulting line longer than 255 characters is further cut into 255-char
    /// pieces — so a definition written with LF-only newlines comes back as a
    /// single row with the newlines embedded (probe-confirmed).
    /// </summary>
    /// <remarks>
    /// Error paths mirror real: a three-part name whose database component
    /// isn't the current database → Msg 15250; an unresolvable name → Msg
    /// 15009; an object that stores no text (table / sequence / synonym / key
    /// constraint) → Msg 15197; <c>@columnname</c> against a non-table → Msg
    /// 15218, against an unknown column → Msg 15645, against a non-computed
    /// column → Msg 15646. A <c>WITH ENCRYPTION</c> module raises no error:
    /// real emits the severity-10 Msg 15471 and returns <em>no</em> result set.
    /// </remarks>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpHelpText(BatchContext batch)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (objectName, columnName) = ParseHelpArgs(arguments, "sp_helptext", "columnname");
        var target = ResolveHelpTarget(batch, objectName);

        if (columnName is not null)
        {
            // Real gates the column form on the object being a table or a
            // table-valued function, then on the column existing, then on it
            // being computed — three distinct messages, in that order.
            if (target.Object is not (HeapTable or MultiStatementTableValuedFunction))
                throw SimulatedSqlException.HelpObjectIsNotATable(objectName!);
            var collation = batch.CurrentDatabase.Collation;
            var column = Array.Find(target.Columns!, c => collation.Equals(c.Name, columnName))
                ?? throw SimulatedSqlException.HelpColumnDoesNotExist(columnName);
            yield return HelpTextResultSet(column.Computed is null
                ? throw SimulatedSqlException.HelpColumnIsNotComputed(columnName)
                : column.ComputedDefinition ?? "");
            yield break;
        }

        // A module the principal sees without VIEW DEFINITION reads as one
        // with no text (probed 2026-10-04 against SQL Server 2025), and so
        // does a temporary procedure, whose text sys.sql_modules shows
        // (probed 2026-10-16), at a line of its own.
        if (target.Object is Procedure { TemporaryBindingDatabase: not null })
        {
            var noText = SimulatedSqlException.HelpNoTextForObject(objectName!);
            noText.Errors[0].LineNumber = 91;
            throw noText;
        }
        if (target.DefinitionText is not null && target.Object is { } module && !PermissionEnforcement.CanSeeDefinition(batch, batch.CurrentDatabase, module))
            throw SimulatedSqlException.HelpNoTextForObject(objectName!);
        if (target.DefinitionText is { } definition)
        {
            // A procedure group's text runs on through its numbered procedures.
            if (target.Object is Procedure { Numbered: { } numbered })
                definition += string.Concat(numbered.Values.Select(member => member.DefinitionText));
            yield return HelpTextResultSet(definition);
        }
        else if (SchemaObject.IsSqlModule(target.Object))
        {
            // A module whose text is absent is one created WITH ENCRYPTION:
            // a message from the procedure, no result set, no error.
            // Everything else (table / sequence / synonym / key constraint /
            // CLR routine) stores no text at all.
            yield return Printed(SimulatedSqlException.TextIsEncryptedMessage(batch, "sp_helptext", 113, objectName!));
        }
        else
        {
            throw SimulatedSqlException.HelpNoTextForObject(objectName!);
        }
    }

    private static SimulatedSqlResultSet HelpTextResultSet(string definition)
    {
        var rows = new List<SqlValue[]>();
        foreach (var line in SplitHelpTextLines(definition))
            rows.Add([SqlValue.FromString(HelpTextLine, line)]);
        return new SimulatedSqlResultSet(SpHelpTextSchema, SpHelpTextColumnNames, rows);
    }

    /// <summary>
    /// Reproduces sp_helptext's line splitter: scan for CR+LF pairs, emit each
    /// segment through and including its pair, and cut any segment longer than
    /// the proc's 255-character line width into 255-char pieces first. A lone
    /// CR or a lone LF is <em>not</em> a break (probe-confirmed — only the pair
    /// counts), and a definition ending in CR+LF yields no trailing empty row.
    /// </summary>
    private static IEnumerable<string> SplitHelpTextLines(string definition)
    {
        const int lineWidth = 255;
        var position = 0;
        while (position < definition.Length)
        {
            var breakAt = definition.IndexOf("\r\n", position, StringComparison.Ordinal);
            var end = breakAt < 0 ? definition.Length : breakAt + 2;
            while (end - position > lineWidth)
            {
                yield return definition.Substring(position, lineWidth);
                position += lineWidth;
            }

            yield return definition[position..end];
            position = end;
        }
    }

    /// <summary>
    /// Binds a help proc's arguments — one leading name parameter plus at most
    /// one more. Positional and named forms both bind; anything the proc
    /// doesn't declare — an extra positional or an unknown name — is Msg 8144,
    /// matching real. <paramref name="secondName"/> is null for the
    /// single-parameter procs, which then reject a second positional, and
    /// <paramref name="firstName"/> is the leading parameter's declared name
    /// (<c>@objname</c> for most of the family, <c>@dbname</c> for
    /// <c>sp_helpdb</c>, <c>@filename</c> for <c>sp_helpfile</c>).
    /// </summary>
    private static (string? First, string? Second) ParseHelpArgs(
        List<ProcArgument> arguments, string procedureName, string? secondName = null,
        string firstName = "objname")
    {
        RequireSystemProcedureShape(procedureName, arguments, secondName is null ? [firstName] : [firstName, secondName],
            required: procedureName is "sp_depends" or "sp_helpconstraint" or "sp_helpindex" or "sp_helpstats" or "sp_helptext" or "sp_helptrigger" or "sp_recompile" or "sp_refresh_parameter_encryption" or "sp_refreshsqlmodule" or "sp_refreshview" ? 1 : 0);
        string? first = null, second = null;
        var positional = 0;
        foreach (var arg in arguments)
        {
            if (arg.Name is null)
            {
                if (positional++ == 0)
                    first = CatalogStringArg(arg);
                else
                    second = CatalogStringArg(arg);
            }
            else if (BuiltInToken.Equals(arg.Name, firstName))
            {
                first = CatalogStringArg(arg);
            }
            else
            {
                second = CatalogStringArg(arg);
            }
        }

        return (first, second);
    }

    /// <summary>
    /// Handles <c>EXEC sp_helpindex @objname</c> — one row per index on a table
    /// or indexed view: <c>index_name sysname</c>, <c>index_description
    /// varchar(210)</c> (the comma-separated attribute phrase real builds,
    /// ending in <c>" located on PRIMARY"</c>) and <c>index_keys
    /// nvarchar(2126)</c> (key columns only — INCLUDE columns never appear —
    /// with <c>(-)</c> marking a descending key). Rows sort by index name. An
    /// object with no indexes emits the severity-10 Msg 15472 and no result
    /// set.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpHelpIndex(BatchContext batch, string procedureName)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (objectName, _) = ParseHelpArgs(arguments, "sp_helpindex");
        // A catalog view has no indexes to list, which real says rather than
        // failing to find it (probed 2026-09-26 against SQL Server 2025).
        if (objectName is not null && batch.TryResolveCatalogView(ParseHelpObjectName(batch.CurrentDatabase, objectName), out _, out _))
        {
            yield return Printed(SimulatedSqlException.NoIndexesMessage(batch, procedureName, objectName));
            yield break;
        }
        var target = ResolveHelpTarget(batch, objectName);
        foreach (var outcome in HelpIndexResultSets(batch, target, objectName!, procedureName))
            yield return outcome;
    }

    private static IEnumerable<SimulatedStatementOutcome> HelpIndexResultSets(
        BatchContext batch, HelpTarget target, string objectName, string procedureName)
    {
        var rows = new List<SqlValue[]>();
        foreach (var identity in target.IndexIdentities())
        {
            if (identity.IsHeap)
                continue;
            rows.Add([
                SqlValue.FromSystemName(identity.Name!),
                SqlValue.FromString(HelpIndexDescriptionType, HelpIndexDescription(identity, target.Object is HeapTable table ? PlacementLocation(batch, table, identity) : HelpFilegroupName, target.Object is HeapTable { IsMemoryOptimized: true })),
                // A columnstore index has no key to list (probed 2026-09-26
                // against SQL Server 2025).
                identity.Index is { IsColumnstore: true }
                    ? SqlValue.Null(HelpKeyListType)
                    : SqlValue.FromString(HelpKeyListType, HelpIndexKeys(target, identity)),
            ]);
        }

        if (rows.Count == 0)
        {
            yield return Printed(SimulatedSqlException.NoIndexesMessage(batch, procedureName, objectName));
            yield break;
        }

        SortByFirstCell(rows, batch);
        yield return new SimulatedSqlResultSet(SpHelpIndexSchema, SpHelpIndexColumnNames, rows) { ColumnNullability = SpHelpIndexNullability, OrderColumns = [1] };
    }

    // The attribute phrase, in real's fixed clause order: clustered-ness,
    // columnstore, ignore-duplicate-keys, uniqueness, the constraint role, then
    // the filegroup. A hypothetical index ends at its uniqueness with
    // ", hypothetical" and no location (probed 2026-10-02 against SQL Server
    // 2025). STATISTICS_NORECOMPUTE adds ", stats no recompute" ahead of the
    // location (probed 2026-10-04). An index on a
    // partition scheme is located on the scheme (probed 2026-09-27 against SQL
    // Server 2025). A memory-optimized table's index is located in MEMORY, a
    // trailing space after it, and a hash index reads "nonclustered hash"
    // (probed 2026-10-02).
    private static string HelpIndexDescription(IndexIdentity identity, string location, bool memoryOptimized)
    {
        var ignoreDupKey = identity.Constraint?.IgnoreDupKey ?? identity.Index!.IgnoreDupKey;
        var isUnique = identity.Constraint is not null || identity.Index!.IsUnique;
        var kind = identity.Constraint?.Kind;
        return (identity.IndexId == 1 ? "clustered" : "nonclustered")
            + (identity.Type == 7 ? " hash" : "")
            + (identity.Index is { IsColumnstore: true } ? ", columnstore" : "")
            + (ignoreDupKey ? ", ignore duplicate keys" : "")
            + (isUnique ? ", unique" : "")
            + (identity.Index is { IsHypothetical: true } ? ", hypothetical" : "")
            + (kind == KeyConstraintKind.PrimaryKey ? ", primary key" : "")
            + (kind == KeyConstraintKind.Unique ? ", unique key" : "")
            + (identity.Constraint?.StatisticsNoRecompute ?? identity.Index!.StatisticsNoRecompute ? ", stats no recompute" : "")
            + (identity.Index is { IsHypothetical: true } ? "" : memoryOptimized ? " located in MEMORY " : " located on " + location);
    }

    /// <summary>
    /// Where the sp_help family says an index of <paramref name="table"/> is
    /// located: its partition scheme, else its filegroup (probed 2026-09-28
    /// against SQL Server 2025).
    /// </summary>
    private static string PlacementLocation(BatchContext batch, HeapTable table, IndexIdentity identity) =>
        PlacementOf(table, identity)?.Scheme.Name ?? FilegroupName(DatabaseOf(batch, table), FilegroupOf(table, identity));

    // Key columns in key order, comma-separated, with real's "(-)" suffix on a
    // descending key. Constraint-backed indexes read their storage ordinals;
    // CREATE INDEX-backed ones read their declared key columns.
    // markDescending is false for sp_helpstats, which builds its key list from
    // index_col() — a lookup that reports the column name alone.
    private static string HelpIndexKeys(HelpTarget target, IndexIdentity identity, bool markDescending = true)
    {
        if (identity.Constraint is { } constraint)
            return HelpKeyList(target.Table!, constraint, markDescending);

        var columns = target.Columns!;
        var names = new List<string>(identity.Index!.KeyColumns.Length);
        foreach (var key in identity.Index.KeyColumns)
            names.Add(columns[key.ColumnOrdinal].Name + (markDescending && key.IsDescending ? "(-)" : ""));
        return string.Join(", ", names);
    }

    // A PRIMARY KEY / UNIQUE constraint's key columns in the same rendering
    // sp_helpindex and sp_helpconstraint both use.
    private static string HelpKeyList(HeapTable table, KeyConstraint constraint, bool markDescending = true)
    {
        var names = new List<string>(constraint.FullOrdinals.Length);
        for (var i = 0; i < constraint.FullOrdinals.Length; i++)
        {
            names.Add(table.Columns[constraint.FullOrdinals[i]].Name
                + (markDescending && constraint.IsDescending(i) ? "(-)" : ""));
        }

        return string.Join(", ", names);
    }

    /// <summary>
    /// Handles <c>EXEC sp_helpstats @objname [, @results]</c> — the statistics
    /// on a table or indexed view as <c>statistics_name sysname</c> /
    /// <c>statistics_keys nvarchar(2078)</c>, sorted by name. <c>@results</c>
    /// defaults to <c>STATS</c> (statistics that aren't backed by an index) and
    /// accepts <c>ALL</c> (those plus the index-backed ones); the key list is
    /// real's <c>index_col</c> walk, so it names key columns only and marks no
    /// direction.
    /// </summary>
    /// <remarks>
    /// Name resolution shares the sp_help preamble (Msg 15250 / Msg 15009), and
    /// real validates <c>@results</c> only after it — an unknown value emits
    /// the severity-1 Msg 50000 <c>Invalid option: …</c> and no result set.
    /// <c>@results</c> is declared <c>nvarchar(5)</c>, so a longer argument is
    /// truncated before validation (probe-confirmed: <c>'statsZZZ'</c> is
    /// accepted, <c>'ALLXX'</c> is not). An empty report emits the severity-10
    /// Msg 15574 (<c>STATS</c>) or Msg 15575 (<c>ALL</c>) and no result set.
    /// A table's <c>CREATE STATISTICS</c> objects list under both forms.
    /// </remarks>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpHelpStats(BatchContext batch, string procedureName)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (objectName, results) = ParseHelpArgs(arguments, "sp_helpstats", "results");
        var target = ResolveHelpTarget(batch, objectName);

        // The @results parameter's own nvarchar(5) width applies before the
        // value check, so anything longer is compared by its first 5 chars.
        var option = results ?? "STATS";
        if (option.Length > 5)
            option = option[..5];
        var includeIndexes = BuiltInToken.Equals(option, "ALL");
        if (!includeIndexes && !BuiltInToken.Equals(option, "STATS"))
        {
            yield return Printed(SimulatedSqlException.SystemProcedureMessage(batch, procedureName, 36, 50000, "Invalid option: " + option, @class: 1));
            yield break;
        }

        var rows = new List<SqlValue[]>();
        if (includeIndexes)
        {
            foreach (var identity in target.IndexIdentities())
            {
                if (identity.IsHeap)
                    continue;
                rows.Add([
                    SqlValue.FromSystemName(identity.Name!),
                    SqlValue.FromString(HelpStatsKeysType, HelpIndexKeys(target, identity, markDescending: false)),
                ]);
            }
        }

        // CREATE STATISTICS objects are the statistics no index backs.
        if (target.Object is HeapTable statisticsTable)
        {
            foreach (var statistic in statisticsTable.UserStatistics)
            {
                rows.Add([
                    SqlValue.FromSystemName(statistic.Name),
                    SqlValue.FromString(HelpStatsKeysType, string.Join(", ", statistic.ColumnFullOrdinals.Select(ordinal => statisticsTable.Columns[ordinal].Name))),
                ]);
            }
        }

        if (rows.Count == 0)
        {
            // Real sends the two from different lines (probed 2026-10-05 against
            // SQL Server 2025).
            yield return Printed(SimulatedSqlException.SystemProcedureMessage(batch, procedureName, includeIndexes ? 67 : 63, includeIndexes ? 15575 : 15574,
                includeIndexes
                    ? "This object does not have any statistics or indexes."
                    : "This object does not have any statistics."));
            yield break;
        }

        SortByFirstCell(rows, batch);
        yield return new SimulatedSqlResultSet(SpHelpStatsSchema, SpHelpStatsColumnNames, rows);
    }

    /// <summary>
    /// Handles <c>EXEC sp_helpconstraint @objname [, @nomsg]</c> — the
    /// object-name echo (suppressed by <c>@nomsg = 'nomsg'</c>, which is how
    /// <c>sp_help</c> calls it), then one seven-column row per CHECK / DEFAULT
    /// / PRIMARY KEY / UNIQUE / FOREIGN KEY constraint on the table (a foreign
    /// key contributes a second, blank-named <c>REFERENCES …</c> row), then a
    /// row per foreign key that references the table. Real emits the
    /// severity-10 Msg 15469 in place of an empty constraint set and Msg 15470
    /// in place of an empty referencing set.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpHelpConstraint(BatchContext batch, string procedureName)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (objectName, nomsgArg) = ParseHelpArgs(arguments, "sp_helpconstraint", "nomsg");
        var nomsg = nomsgArg is not null && BuiltInToken.Equals(nomsgArg, "nomsg");
        // A constraint or a catalog view is an object with no constraints of
        // its own (probed 2026-10-04 against SQL Server 2025).
        HeapTable? table = null;
        if (objectName is not null && TryResolveHelpTargetForHelp(batch, objectName, out var target))
            table = target.Object as HeapTable;
        else if (objectName is null || !batch.TryResolveCatalogView(ParseHelpObjectName(batch.CurrentDatabase, objectName), out _, out _))
            _ = ResolveHelpTarget(batch, objectName);
        if (!nomsg)
        {
            List<SqlValue[]> echo = [[SqlValue.FromString(HelpObjectNameType, objectName!)]];
            yield return new SimulatedSqlResultSet(
                SpHelpConstraintNameSchema, SpHelpConstraintNameColumnNames, echo);
            yield return HelpBlankLine(batch, procedureName, 287);
        }

        foreach (var outcome in HelpConstraintResultSets(batch, table, objectName!, procedureName))
            yield return outcome;
    }

    private static IEnumerable<SimulatedStatementOutcome> HelpConstraintResultSets(
        BatchContext batch, HeapTable? table, string objectName, string procedureName)
    {
        var database = batch.CurrentDatabase;
        var rows = table is not null ? BuildHelpConstraintRows(database, table) : [];
        yield return rows.Count == 0
            ? HelpNoConstraints(batch, procedureName, 340, objectName)
            : new SimulatedSqlResultSet(SpHelpConstraintSchema, SpHelpConstraintColumnNames, rows) { ColumnNullability = SpHelpConstraintNullability, OrderColumns = [0, 2] };
        yield return HelpBlankLine(batch, procedureName, 342);

        var referencing = new List<SqlValue[]>();
        if (table is not null)
        {
            foreach (var fk in table.IncomingForeignKeys)
            {
                referencing.Add([SqlValue.FromString(HelpReferencingFkType,
                    $"{HelpTableReference(database, fk.ChildTable)}: {fk.Name}")]);
            }
        }

        if (referencing.Count == 0)
        {
            yield return HelpNoReferencingForeignKeys(batch, procedureName, 353, objectName);
        }
        else
        {
            SortByFirstCell(referencing, batch);
            yield return new SimulatedSqlResultSet(
                SpHelpReferencingFkSchema, SpHelpReferencingFkColumnNames, referencing);
        }

        // A node table closes with the edge constraints naming it (probed
        // 2026-09-27 against SQL Server 2025).
        if (table is { GraphKind: GraphTableKind.Node } node
            && EdgeConstraintsReferencing(database, node) is { Count: > 0 } edges)
        {
            var edgeRows = edges.ConvertAll(pair => new[] { SqlValue.FromString(HelpReferencingFkType, $"{HelpTableReference(database, pair.Edge)}: {pair.Constraint.Name}") });
            SortByFirstCell(edgeRows, batch);
            yield return HelpBlankLine(batch, procedureName, 357);
            yield return new SimulatedSqlResultSet(SpHelpReferencingFkSchema, SpHelpReferencingEdgeColumnNames, edgeRows);
        }
    }

    // A message a system procedure prints, in its place among its result sets;
    // the texts and lines live with the other message factories.
    private static SimulatedInfoOutcome Printed(SimulatedError message) => new(message);

    /// <summary>The procedures that write their own return code, so an error never sets the generic 1.</summary>
    private static bool OwnsReturnCode(string systemProcName) =>
        systemProcName is "sp_executesql" or "sp_get_query_template" or "sp_server_diagnostics" or "sp_getapplock" or "sp_getbindtoken" or "sp_releaseapplock" or "sp_validname" or "sp_xml_preparedocument" or "sp_xml_removedocument" or "xp_qv"
            or "sp_enumerrorlogs" or "sp_readerrorlog" or "xp_logevent" or "xp_loginconfig" or "sp_sqlexec" or "sp_flush_log" or "sp_resetstatus" or "sp_detach_db"
            or "sp_trace_create" or "sp_trace_generateevent" or "sp_trace_setevent" or "sp_trace_setfilter" or "sp_trace_setstatus"
        || IsAgentProcedure(systemProcName);

    /// <summary>
    /// Passes a system procedure's outcomes through, attributing an error it
    /// raises from its own body as real does: to the procedure by the name it
    /// was called by, at the line of real's source that raises it
    /// (<see cref="SystemProcedureErrorSite"/>). An error that isn't the
    /// procedure's own — one in evaluating an argument — keeps the batch's
    /// attribution.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> AttributedToSystemProcedure(
        BatchContext batch, IEnumerable<SimulatedStatementOutcome> outcomes, string systemProcName, string calledName, VariableSlot? returnCode, SystemProcedureResult result)
    {
        using var enumerator = outcomes.GetEnumerator();
        while (true)
        {
            SimulatedSqlException? refused = null;
            (string Before, string After, int Status)? refusalSteps = null;
            try
            {
                if (!enumerator.MoveNext())
                    yield break;
            }
            catch (SimulatedSqlException exception) when (SystemProcedureErrorSite(systemProcName, exception) is { } site)
            {
                AttributeToSystemProcedure(exception, site, systemProcName, calledName);
                if (exception.RaisedBySystemProcedure && RefusalSteps(systemProcName, exception) is { } steps)
                {
                    refused = exception;
                    refusalSteps = steps;
                }
                else
                {
                    if (returnCode is not null && exception.RaisedBySystemProcedure && !exception.CaughtBeforeReturn)
                        returnCode.Value = SqlValue.FromInt32(exception.SystemProcedureReturnCode).CoerceTo(returnCode.DeclaredType);
                    throw;
                }
            }
            catch (SimulatedSqlException exception) when (!exception.SystemProcedureBindingError && RefusalSteps(systemProcName, exception) is { } steps)
            {
                refused = exception;
                refusalSteps = steps;
            }
            catch (SimulatedSqlException exception) when (returnCode is not null && !exception.SystemProcedureBindingError && !OwnsReturnCode(systemProcName))
            {
                // An error the procedure raised from its own body ends it with
                // return code 1 (probed 2026-09-30: sp_addmessage, sp_dropmessage).
                returnCode.Value = SqlValue.FromInt32(exception.SystemProcedureReturnCode).CoerceTo(returnCode.DeclaredType);
                throw;
            }
            if (refused is not null && refusalSteps is { } around)
            {
                // A refusal real raises with a RAISERROR it goes on past.
                refused.SystemProcedureReturnCode = around.Status;
                foreach (var step in ProcedureSteps(batch, around.Before))
                    yield return step;
                foreach (var outcome in GoneOnPast(batch, refused, around.After))
                {
                    if (outcome is SimulatedErrorOutcome)
                        Failed(refused);
                    yield return outcome;
                }
                yield break;
            }
            // A statement a procedure ran through dynamic SQL that failed ends the
            // procedure with return code 1, though the batch went on — or the
            // code the procedure's own error names.
            if (enumerator.Current is SimulatedErrorOutcome failed && !OwnsReturnCode(systemProcName))
                Failed(failed.Exception);
            yield return enumerator.Current;
        }

        void Failed(SimulatedSqlException error)
        {
            result.Failed = true;
            result.FailedStatus = error.SystemProcedureReturnCode;
            if (returnCode is { } slot)
                slot.Value = SqlValue.FromInt32(error.SystemProcedureReturnCode).CoerceTo(slot.DeclaredType);
        }
    }

    /// <summary>
    /// The statements a system procedure runs around a refusal it raises with
    /// a <c>RAISERROR</c> and goes on past, for the ones that check their
    /// arguments before any of their statements' DONEINPROCs went out: the
    /// statements ahead of the check (<c>B</c> / <c>C</c> a transaction it
    /// opens and commits on the way), those after the <c>RAISERROR</c>, and
    /// the status it returns (captured 2026-10-17 against SQL Server 2025,
    /// for each argument shape the probes named); null for any other error.
    /// </summary>
    private static (string Before, string After, int Status)? RefusalSteps(string systemProcName, SimulatedSqlException exception) => (systemProcName, exception.Number) switch
    {
        ("sp_addmessage", 15040) => ("III", "S", 1),
        ("sp_addmessage", 15043) => ("IIIIISSSSSIIISIBIIIIIC", "S", 1),
        ("sp_addumpdevice", 15044) => ("SOIISI", "S", 1),
        ("sp_altermessage", 15179) => ("SSIISIBIC", "S", 1),
        ("sp_autostats", 15390) => ("SISSISI", "S", 15390),
        ("sp_depends", 15009) => ("SISIS", "S", 1),
        ("sp_dropdevice", 15012) => ("SIOIII", "S", 1),
        ("sp_dropmessage", 15179) => ("IIIISIISBIC", "S", 1),
        ("sp_droptype", 15036) => ("SI", "S", 1),
        ("sp_refresh_parameter_encryption" or "sp_refreshsqlmodule" or "sp_refreshview", 15165) => ("SIISII", "SXS", 15165),
        ("sp_spaceused", 15009) => ("IIISIISI", "", 1),
        ("sp_unbindefault", 15148) => ("OSSIIIISSIIBISIIC", "S", 1),
        ("sp_unbindefault", 15236) => ("OSSIIIISSII", "S", 1),
        ("sp_unbindrule", 15148) => ("OSSIIIISSIIBISIIC", "S", 1),
        ("sp_unbindrule", 15238) => ("OSSIIIISSII", "S", 1),
        ("sp_who", 15007) => ("SIIISI", "S", 1),
        _ => null,
    };

    /// <summary>
    /// Attributes <paramref name="exception"/>, raised by
    /// <paramref name="systemProcName"/> from its own body, to the procedure
    /// by the name it was called by, at <paramref name="site"/>'s line of
    /// real's source.
    /// </summary>
    private static void AttributeToSystemProcedure(SimulatedSqlException exception, (int Line, string? Procedure) site, string systemProcName, string calledName)
    {
        exception.PreserveDiagnostics(site.Line, site.Procedure ?? calledName);
        // An inner procedure named by the site raises it, whatever module the
        // error first named — a refreshed view's binding error comes from
        // sys.sp_refreshsqlmodule_internal (probed 2026-10-04 against SQL
        // Server 2025).
        if (site.Procedure is { Length: > 0 } inner)
        {
            foreach (var entry in exception.Errors)
                entry.Procedure = inner;
        }
        // sp_cursorunprepare's missing handle returns its number (probed
        // 2026-10-16 against SQL Server 2025).
        exception.RaisedBySystemProcedure = (exception.Number != 201 || systemProcName == "sp_cursorunprepare") && !exception.SystemProcedureBindingError;
    }

    /// <summary>
    /// Passes an extended procedure's outcomes through, marking an error it
    /// raises itself — one attributed to it by the name it was called by —
    /// as ending it (<see cref="SimulatedSqlException.EndsExtendedProcedure"/>),
    /// with the status real returns: the error's number for
    /// <c>sp_execute</c> and <c>sp_unprepare</c>, 1 for the rest (probed
    /// 2026-10-17 against SQL Server 2025). Any other procedure's pass
    /// through untouched.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> AsExtendedProcedure(IEnumerable<SimulatedStatementOutcome> outcomes, string systemProcName, string calledName)
    {
        if (systemProcName is not ("sp_cursorclose" or "sp_execute" or "sp_getbindtoken" or "sp_set_session_context" or "sp_testlinkedserver" or "sp_unprepare" or "sp_xml_preparedocument" or "sp_xml_removedocument"))
            return outcomes;
        return Marked(outcomes, systemProcName, calledName);

        static IEnumerable<SimulatedStatementOutcome> Marked(IEnumerable<SimulatedStatementOutcome> outcomes, string systemProcName, string calledName)
        {
            using var enumerator = outcomes.GetEnumerator();
            while (true)
            {
                try
                {
                    if (!enumerator.MoveNext())
                        yield break;
                }
                catch (SimulatedSqlException exception) when (string.Equals(exception.Errors[0].Procedure, calledName, StringComparison.OrdinalIgnoreCase))
                {
                    exception.EndsExtendedProcedure = true;
                    exception.SystemProcedureReturnCode = systemProcName is "sp_execute" or "sp_unprepare" ? exception.Number : 1;
                    throw;
                }
                yield return enumerator.Current;
            }
        }
    }

    /// <summary>
    /// Where real raises <paramref name="exception"/> in
    /// <paramref name="systemProcName"/>: the line of its own source, and the
    /// procedure the error names when that isn't the one called — an inner
    /// procedure, or the empty name of a dynamic batch it runs (probed
    /// 2026-09-26 against SQL Server 2025). A missing parameter's Msg 201 is
    /// line 0 in any of them; null for an error the procedure doesn't raise
    /// itself. The extended-property trio raises Msg 15600 at two lines: the
    /// severity-15 argument check, and the severity-16 target resolution
    /// that also raises everything else they raise.
    /// </summary>
    private static (int Line, string? Procedure)? SystemProcedureErrorSite(string systemProcName, SimulatedSqlException exception) => (systemProcName, exception.Number) switch
    {
        // An Agent procedure's error carries its site, often an inner
        // verification procedure (probed 2026-10-16 against SQL Server 2025).
        // The called one is named as the call wrote it, `msdb..sp_delete_alert`
        // included (probed 2026-10-18 against SQL Server 2025).
        _ when exception.AgentSite is { } agentSite => (agentSite.Line, exception.Number == 229 ? null : agentSite.Procedure),
        // The Query Store procedures report every error at line 1, a missing
        // parameter's included (probed 2026-09-29).
        (var name, _) when name.StartsWith("sp_query_store_", StringComparison.Ordinal) => (1, null),
        // sp_executesql's own missing statement is at line 1 (probed
        // 2026-10-02 against SQL Server 2025).
        ("sp_executesql", 201) => (1, null),
        ("sp_describe_first_result_set" or "sp_describe_parameter_encryption" or "sp_describe_undeclared_parameters", 201 or 214 or 11552) => (1, null),
        ("sp_execute" or "sp_prepare" or "sp_prepexec" or "sp_unprepare" or "sp_cursorunprepare", 201) => (1, null),
        // The extended procedures report every error at line 1 (probed
        // 2026-10-04 against SQL Server 2025).
        ("sp_bindsession" or "sp_getbindtoken" or "sp_testlinkedserver", _) => (1, null),
        ("sp_get_query_template", 201) => (1, null),
        (_, 201) => (0, null),
        ("sp_datatype_info" or "sp_datatype_info_100" or "sp_server_info", 8114) => (0, null),
        (_, 8144 or 8145 or 8146) when exception.SystemProcedureBindingError => (0, null),
        ("sp_addextendedproperty" or "sp_updateextendedproperty", 15600) when exception.Class == 15 => (22, null),
        ("sp_dropextendedproperty", 15600) when exception.Class == 15 => (14, null),
        ("sp_addextendedproperty", 15096 or 15135 or 15233 or 15600) => (37, null),
        (_, 8114) when exception.SystemProcedureBindingError => (0, null),
        ("sp_addlinkedserver", 15002) => (54, null),
        ("sp_addlinkedserver", 15004) => (17, "sys.sp_validname"),
        ("sp_addlinkedserver", 15028) => (102, null),
        ("sp_addlinkedserver", 15247) => (34, "sys.sp_MSaddserver_internal"),
        ("sp_addlinkedserver", 15426) => (24, null),
        ("sp_addlinkedserver", 15427) => (31, null),
        ("sp_addlinkedserver", 15428) => (41, null),
        ("sp_addlinkedserver", 15429) => (46, null),
        ("sp_addlinkedserver", 7222 or 15663) => (60, "sys.sp_MSaddserver_internal"),
        ("sp_addlinkedsrvlogin", 15002) => (17, null),
        ("sp_addlinkedsrvlogin", 15007) => (80, null),
        ("sp_addlinkedsrvlogin", 15015) => (49, null),
        ("sp_addlinkedsrvlogin", 15247) => (25, null),
        ("sp_addlinkedsrvlogin", 15600) => (36, null),
        ("sp_dropextendedproperty", 15096 or 15135 or 15217 or 15600) => (28, null),
        ("sp_droplinkedsrvlogin", 15002) => (11, null),
        ("sp_droplinkedsrvlogin", 15007) => (51, null),
        ("sp_droplinkedsrvlogin", 15015) => (32, null),
        ("sp_droplinkedsrvlogin", 15247) => (19, null),
        ("sp_dropserver", 15002) => (12, null),
        ("sp_dropserver", 15015) => (42, null),
        ("sp_dropserver", 15190) => (56, null),
        ("sp_dropserver", 15247) => (20, null),
        ("sp_dropserver", 15600) => (31, null),
        ("sp_updateextendedproperty", 15096 or 15135 or 15217 or 15600) => (36, null),
        ("sp_addrolemember", 15410) => (35, null),
        ("sp_bindefault", 4185) => (223, null),
        ("sp_bindefault", 15016) => (102, null),
        ("sp_bindefault", 15100) => (80, null),
        ("sp_bindefault", 15101) => (165, null),
        ("sp_bindefault", 15102) => (173, null),
        ("sp_bindefault", 15103) => (185, null),
        ("sp_bindefault", 15148) => (230, null),
        ("sp_bindefault", 15076) => (70, null),
        ("sp_bindefault", 15253) => (62, null),
        ("sp_bindrule", 4185) => (218, null),
        ("sp_bindrule", 15017) => (104, null),
        ("sp_bindrule", 15106) => (81, null),
        ("sp_bindrule", 15107) => (162, null),
        ("sp_bindrule", 15148) => (225, null),
        ("sp_bindrule", 15077) => (70, null),
        ("sp_bindrule", 15253) => (62, null),
        ("sp_catalogs", 7202) => (7, null),
        ("sp_configure", 15123) => (62, null),
        ("sp_cycle_errorlog", 15247) => (5, null),
        ("sp_enumerrorlogs", 27219) => (8, null),
        ("sp_readerrorlog", 27219) => (11, null),
        ("sp_configure", 15247) => (105, null),
        ("sp_describe_first_result_set", 11515) => (1, null),
        ("sp_depends", 15009) => (25, null),
        ("sp_depends", 15250) => (16, null),
        ("sp_fkeys", 15252) => (20, null),
        ("sp_help", 15009) => (79, null),
        ("sp_help", 15250) => (61, null),
        ("sp_helpconstraint", 15009) => (47, null),
        ("sp_helpconstraint", 15250) => (39, null),
        ("sp_helpdb", 15010) => (45, null),
        ("sp_helpdevice", 15012) => (34, null),
        ("sp_helpextendedproc", 15019) => (15, null),
        ("sp_helpfile", 15325) => (28, null),
        ("sp_helpfilegroup", 15325) => (19, null),
        ("sp_helpindex", 15009) => (41, null),
        ("sp_helplinkedsrvlogin", 15015) => (14, null),
        ("sp_helpindex", 15250) => (33, null),
        ("sp_helpntgroup", 15420) => (9, null),
        ("sp_helprole", 15409) => (9, null),
        ("sp_helprotect", 15300) => (80, null),
        ("sp_helprotect", 15302) => (89, null),
        ("sp_helprotect", 15330) => (291, null),
        ("sp_dbfixedrolepermission" or "sp_helpdbfixedrole" or "sp_helpsrvrole" or "sp_helpsrvrolemember" or "sp_srvrolepermission", 15412) => (10, null),
        ("sp_helpstats", 15009) => (31, null),
        ("sp_helpstats", 15250) => (23, null),
        ("sp_helptext", 15009) => (54, null),
        // A temporary procedure's comes from a line of its own, which the
        // raise stamps (probed 2026-10-16 against SQL Server 2025).
        ("sp_helptext", 15197) => (exception.Errors[0].LineNumber is > 0 and var stamped ? stamped : 107, null),
        ("sp_helptext", 15250) => (44, null),
        ("sp_helptext", 15645) => (70, null),
        ("sp_helptext", 15646) => (75, null),
        ("sp_helptrigger", 15009) => (23, null),
        ("sp_table_type_columns_100", 15250) => (22, null),
        ("sp_table_type_pkeys", 15250) => (13, null),
        ("sp_table_types", 15250) => (26, null),
        ("sp_helptrigger", 15250) => (16, null),
        ("sp_helptrigger", 15305) => (30, null),
        ("sp_helpuser", 15198) => (142, null),
        ("sp_recompile", 15165) => (18, null),
        ("sp_refresh_parameter_encryption" or "sp_refreshsqlmodule" or "sp_refreshview", 15165) => (62, "sys.sp_refreshsqlmodule_internal"),
        ("sp_refresh_parameter_encryption" or "sp_refreshsqlmodule" or "sp_refreshview", 208) => (85, "sys.sp_refreshsqlmodule_internal"),
        ("sp_rename", _) when exception.SystemProcedureLine is { } renameLine => (renameLine, null),
        ("sp_rename", 297) => (502, null),
        ("sp_rename", 15225) => (637, null),
        ("sp_rename", 15248) => (269, null),
        ("sp_rename", 15335) => (738, null),
        ("sp_rename", 15336) => (exception.Errors[0].LineNumber, null),
        ("sp_rename", 4928) => (905, null),
        ("sp_serveroption", 15015) => (112, null),
        ("sp_serveroption", 15247) => (28, null),
        ("sp_serveroption", 15600) => (225, null),
        ("sp_set_session_context", _) => (1, null),
        ("sp_setapprole", 2762 or 15161) => (46, null),
        ("sp_setapprole", 15002) => (15, null),
        ("sp_setapprole", 15422) => (38, null),
        ("sp_setapprole", 15431) => (22, null),
        ("sp_setapprole", 15600) => (31, null),
        ("sp_spaceused", 14821) => (exception.State == 1 ? 307 : 433, null),
        ("sp_spaceused", 15009) => (153, null),
        ("sp_spaceused", 15143) => (105, null),
        ("sp_spaceused", 15234) => (160, null),
        ("sp_spaceused", 15250) => (132, null),
        ("sp_unbindefault", 15084) => (48, null),
        ("sp_unbindefault", 15148) => (149, null),
        ("sp_unbindefault", 15236) => (73, null),
        ("sp_unbindefault", 15237) => (156, null),
        ("sp_unbindefault", 15253) => (41, null),
        ("sp_unbindrule", 15084) => (54, null),
        ("sp_unbindrule", 15148) => (137, null),
        ("sp_unbindrule", 15238) => (79, null),
        ("sp_unbindrule", 15239) => (144, null),
        ("sp_unbindrule", 15253) => (47, null),
        ("sp_unsetapprole", 15592) => (22, null),
        ("sp_who", 15007) => (59, null),
        ("sp_who2", 15007) => (77, null),
        _ => null,
    };

    // The name a system procedure's own messages carry: as it was called,
    // schema and all (probed 2026-09-26: sp_helpindex vs sys.sp_helpindex).
    // A name with a database part reads as written (probed 2026-10-04:
    // master..sp_help, master.dbo.sp_rename).
    private static string CalledName(MultiPartName name) =>
        name.Count >= 3 ? name.WithoutOmittedLeading().Written
        : name.Count > 1 && name.ImmediateQualifier is { Length: > 0 } schema ? $"{schema}.{name.Leaf}" : name.Leaf;

    // Most system procedures run under SET NOCOUNT ON, so their result sets
    // report no row count; the dispatch wraps each that does (probed
    // 2026-09-26 against SQL Server 2025, procedure by procedure).
    private static IEnumerable<SimulatedStatementOutcome> Uncounted(IEnumerable<SimulatedStatementOutcome> outcomes)
    {
        foreach (var outcome in outcomes)
        {
            outcome.CountSuppressed = true;
            yield return outcome;
        }
    }

    /// <summary>
    /// <paramref name="outcomes"/> with every result set's count suppressed,
    /// as a procedure that sets <c>NOCOUNT ON</c> ahead of its results sends
    /// them, the statements it ran before that keeping their own.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> UncountedResults(IEnumerable<SimulatedStatementOutcome> outcomes)
    {
        foreach (var outcome in outcomes)
        {
            if (outcome is SimulatedQueryResult)
                outcome.CountSuppressed = true;
            yield return outcome;
        }
    }

    // The PRINT '' real puts between its sections, which arrives as one space.
    private static SimulatedInfoOutcome HelpBlankLine(BatchContext batch, string procedureName, int line) =>
        Printed(SimulatedSqlException.HelpBlankLineMessage(batch, procedureName, line));

    // The "nothing to report" messages real prints in place of an empty
    // result set; sp_help prints the constraint and foreign-key pair itself
    // for a view, at lines of its own.
    private static SimulatedInfoOutcome HelpNoConstraints(BatchContext batch, string procedureName, int line, string objectName) =>
        Printed(SimulatedSqlException.NoConstraintsMessage(batch, procedureName, line, objectName));

    private static SimulatedInfoOutcome HelpNoReferencingForeignKeys(BatchContext batch, string procedureName, int line, string objectName) =>
        Printed(SimulatedSqlException.NoReferencingForeignKeysMessage(batch, procedureName, line, objectName));

    // Row order for the single-column help sets: the one cell, under the
    // database's collation, which puts `ix-` and `ix_` ahead of `ix2` and
    // `c:` ahead of `c2:` (probed 2026-10-07 against SQL Server 2025).
    private static void SortByFirstCell(List<SqlValue[]> rows, BatchContext batch)
    {
        var collation = batch.CurrentDatabase.Collation;
        rows.Sort((a, b) => collation.Compare(a[0].AsString, b[0].AsString));
    }

    // One row per constraint (two for a foreign key: the declaration row plus a
    // blank-named REFERENCES continuation). Real sorts by the constraint's own
    // name with the continuation second, which the (name, continuation-last)
    // comparison reproduces.
    private static List<SqlValue[]> BuildHelpConstraintRows(Database database, HeapTable table)
    {
        var rows = new List<(string SortName, bool IsContinuation, SqlValue[] Cells)>();

        static SqlValue[] Cells(string type, string name, string deleteAction, string updateAction,
            string enabled, string forReplication, string keys) =>
        [
            SqlValue.FromString(HelpConstraintTypeType, type),
            SqlValue.FromSystemName(name),
            SqlValue.FromString(HelpActionType, deleteAction),
            SqlValue.FromString(HelpActionType, updateAction),
            SqlValue.FromString(HelpEnabledType, enabled),
            SqlValue.FromString(HelpReplicationType, forReplication),
            SqlValue.FromString(HelpKeyListType, keys),
        ];

        foreach (var check in table.CheckConstraints)
        {
            rows.Add((check.Name, false, Cells(
                check.InlineColumn is { } column ? "CHECK on column " + column : "CHECK Table Level ",
                check.Name, "(n/a)", "(n/a)",
                check.IsDisabled ? "Disabled" : "Enabled", check.NotForReplication ? "Not_For_Replication" : "Is_For_Replication",
                check.Definition ?? "")));
        }

        foreach (var column in table.Columns)
        {
            if (column.DefaultConstraint is { } def)
            {
                rows.Add((def.Name, false, Cells(
                    "DEFAULT on column " + column.Name, def.Name,
                    "(n/a)", "(n/a)", "(n/a)", "(n/a)", def.Definition ?? "")));
            }
            // A bound CREATE DEFAULT / CREATE RULE object lists with its whole
            // definition as its keys (probed 2026-09-26 against SQL Server 2025).
            if (column.BoundDefault is { } boundDefault)
            {
                rows.Add((boundDefault.Name, false, Cells(
                    $"DEFAULT on column {column.Name} (bound with sp_bindefault)", boundDefault.Name,
                    "(n/a)", "(n/a)", "(n/a)", "(n/a)", boundDefault.DefinitionText ?? "")));
            }
            if (column.BoundRule is { } boundRule)
            {
                rows.Add((boundRule.Name, false, Cells(
                    $"RULE on column {column.Name} (bound with sp_bindrule)", boundRule.Name,
                    "(n/a)", "(n/a)", "(n/a)", "(n/a)", boundRule.DefinitionText ?? "")));
            }
        }

        foreach (var key in table.KeyConstraints)
        {
            rows.Add((key.Name, false, Cells(
                (key.Kind == KeyConstraintKind.PrimaryKey ? "PRIMARY KEY" : "UNIQUE")
                    + (key.IsClustered ? " (clustered)" : " (non-clustered)"),
                key.Name, "(n/a)", "(n/a)", "(n/a)", "(n/a)", HelpKeyList(table, key))));
        }

        foreach (var fk in table.OutgoingForeignKeys)
        {
            var childColumns = fk.ChildColumnOrdinals.Select(o => table.Columns[o].Name);
            var parentColumns = fk.ReferencedColumnOrdinals.Select(o => fk.ReferencedTable.Columns[o].Name);
            rows.Add((fk.Name, false, Cells(
                "FOREIGN KEY", fk.Name,
                HelpReferentialAction(fk.DeleteAction), HelpReferentialAction(fk.UpdateAction),
                fk.IsDisabled ? "Disabled" : "Enabled", fk.NotForReplication ? "Not_For_Replication" : "Is_For_Replication",
                string.Join(", ", childColumns))));
            rows.Add((fk.Name, true, Cells(" ", " ", " ", " ", " ", " ",
                $"REFERENCES {HelpTableReference(database, fk.ReferencedTable)} ({string.Join(", ", parentColumns)})")));
        }

        // An edge constraint lists its clauses as written; its delete action
        // reads No Action even under ON DELETE CASCADE (probed 2026-09-27
        // against SQL Server 2025).
        foreach (var edge in table.EdgeConstraints)
        {
            var clauses = string.Join(", ", edge.Clauses.Select(clause => $"{HelpTableReference(database, clause.From)} TO {HelpTableReference(database, clause.To)}"));
            rows.Add((edge.Name, false, Cells(
                "EDGE CONSTRAINT", edge.Name, "No Action", "(n/a)", edge.IsDisabled ? "Disabled" : "Enabled", "(n/a)", $"CONNECTION ({clauses})")));
        }

        rows.Sort(static (a, b) =>
        {
            var cmp = string.Compare(a.SortName, b.SortName, StringComparison.OrdinalIgnoreCase);
            return cmp != 0 ? cmp : a.IsContinuation.CompareTo(b.IsContinuation);
        });
        return rows.ConvertAll(static r => r.Cells);
    }

    private static string HelpReferentialAction(ReferentialAction action) => action switch
    {
        ReferentialAction.Cascade => "Cascade",
        ReferentialAction.SetDefault => "Set Default",
        ReferentialAction.SetNull => "Set Null",
        _ => "No Action",
    };

    // The db.schema.table form real builds from db_name() + schema_name() +
    // object_name() for its REFERENCES and referenced-by strings.
    private static string HelpTableReference(Database database, HeapTable table) =>
        $"{database.Name}.{ResolveSchemaName(database, table.SchemaId)}.{table.Name}";

    /// <summary>
    /// Resolves a help proc's <c>@objname</c> argument to a
    /// <see cref="HelpTarget"/>, applying real's shared preamble: a missing
    /// argument is Msg 201, a three-part name naming another database is Msg
    /// 15250, and an unresolvable name is Msg 15009.
    /// </summary>
    private static HelpTarget ResolveHelpTarget(BatchContext batch, string? objectName)
    {
        var database = batch.CurrentDatabase;
        // A NULL the call passed is a name like any other, which no object has.
        if (objectName is null)
            throw SimulatedSqlException.HelpObjectDoesNotExist("(null)", database.Name);

        var parsed = ParseHelpObjectName(database, objectName);
        return parsed.Count is >= 1 and <= 3 && TryResolveHelpTarget(batch, parsed, out var target) && HelpTargetVisible(batch, target)
            ? target
            : throw SimulatedSqlException.HelpObjectDoesNotExist(objectName, database.Name);
    }

    // An object the principal can't see is one the help procs can't find
    // (probed 2026-10-04 against SQL Server 2025: Msg 15009 for a view a
    // restricted principal holds nothing on).
    private static bool HelpTargetVisible(BatchContext batch, HelpTarget target)
    {
        if (batch.Connection.Security.EffectiveIsDbo
            || !PermissionEnforcement.TryMetadataVisibilityPrincipal(batch, batch.CurrentDatabase, out var principalId)
            || principalId is not int filter)
        {
            return true;
        }
        var governing = target.Object is Trigger trigger ? trigger.Parent : target.Object ?? target.Table!;
        return PermissionEnforcement.SeesObject(batch, batch.CurrentDatabase, filter, governing.ObjectId, governing.SchemaId);
    }

    // Splits a help proc's @objname into its parts and enforces real's
    // "must be the current database" rule on a three-part name. An
    // unparseable name comes back with Count 0, which every caller treats as
    // an unresolvable object.
    private static MultiPartName ParseHelpObjectName(Database database, string objectName)
    {
        var parsed = ObjectId.TryParseObjectName(objectName, out var name) ? name : default;
        return parsed.Count == 3 && !database.Collation.Equals(parsed[0], database.Name)
            ? throw SimulatedSqlException.HelpObjectNotInCurrentDatabase()
            : parsed;
    }

    // Name resolution across the schema's whole object namespace plus the
    // table-attached constraints (real exposes CHECK / DEFAULT / key / foreign
    // key constraints as objects with their own ids, so `sp_helptext 'CK_x'`
    // and `sp_help 'CK_x'` both resolve). Database-scoped DDL triggers are
    // absent by design: probe-confirmed that OBJECT_ID can't see one, so real's
    // sp_helptext answers Msg 15009 for it.
    private static bool TryResolveHelpTarget(BatchContext batch, MultiPartName name, out HelpTarget target)
    {
        target = null!;
        // From tempdb a #temp name finds the session's table, which reads
        // under its padded internal name (probed 2026-10-04 against SQL
        // Server 2025: tempdb..sp_help '#t').
        var database = batch.CurrentDatabase;
        if ((BatchContext.IsLocalTempName(name.Leaf) || BatchContext.IsGlobalTempName(name.Leaf)) && database.Collation.Equals(database.Name, TempdbDatabaseName)
            && batch.TryResolveTable(name, out var temp) && database.Schemas.TryGetValue(Database.DefaultSchemaName, out var tempSchema))
        {
            target = new HelpTarget(tempSchema, temp, temp.InternalName ?? temp.Name);
            return true;
        }
        // A temporary procedure the session sees, likewise (probed 2026-10-16).
        if ((BatchContext.IsLocalTempName(name.Leaf) || BatchContext.IsGlobalTempName(name.Leaf)) && database.Collation.Equals(database.Name, TempdbDatabaseName)
            && batch.TryResolveProcedure(name, out var temporaryProcedure))
        {
            target = new HelpTarget(temporaryProcedure.Schema, temporaryProcedure);
            return true;
        }
        if (!batch.TryResolveSchema(name, out var schema))
            return false;

        if (schema.TryFindInSharedNamespace(name.Leaf, out var found))
        {
            target = new HelpTarget(schema, found);
            return true;
        }

        var collation = batch.CurrentDatabase.Collation;
        foreach (var constraint in HelpConstraintObjects(schema))
        {
            if (collation.Equals(constraint.Name, name.Leaf))
            {
                target = new HelpTarget(
                    schema, constraint.Table, constraint.Name, constraint.TypeCode, constraint.Definition);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Every constraint in <paramref name="schema"/> that real exposes as an
    /// object in its own right — a CHECK, a column DEFAULT, a PRIMARY KEY /
    /// UNIQUE key, or a FOREIGN KEY — with the <c>sys.objects.type</c> code it
    /// reports and the definition text <c>sp_helptext</c> serves for the two
    /// kinds that have one. Shared by the name resolver and <c>sp_help</c>'s
    /// no-argument object listing so the kind set and its type codes are
    /// stated once.
    /// </summary>
    private static IEnumerable<(string Name, string TypeCode, HeapTable Table, string? Definition)> HelpConstraintObjects(
        Schema schema)
    {
        foreach (var (_, table) in schema.HeapTables)
        {
            foreach (var check in table.CheckConstraints)
                yield return (check.Name, "C ", table, check.Definition);
            foreach (var column in table.Columns)
            {
                if (column.DefaultConstraint is { } def)
                    yield return (def.Name, "D ", table, def.Definition);
            }

            foreach (var key in table.KeyConstraints)
                yield return (key.Name, key.Kind == KeyConstraintKind.PrimaryKey ? "PK" : "UQ", table, null);
            foreach (var fk in table.OutgoingForeignKeys)
                yield return (fk.Name, "F ", table, null);
            foreach (var edge in table.EdgeConstraints)
                yield return (edge.Name, "EC", table, null);
        }
    }
}

/// <summary>
/// One resolved <c>@objname</c>: either a schema object (table, view, module,
/// sequence, synonym) or a constraint attached to a table — real exposes both
/// as objects with an id, a type code and a create date, and the help procs
/// treat them uniformly.
/// </summary>
internal sealed class HelpTarget
{
    /// <summary>Schema the name resolved through.</summary>
    public readonly Schema Schema;

    /// <summary>
    /// The resolved schema object — null when the name matched a constraint,
    /// which is the discriminator between this type's two shapes.
    /// </summary>
    public readonly SchemaObject? Object;

    /// <summary>Display name — the object's or the constraint's.</summary>
    public readonly string Name;

    /// <summary><c>sys.objects.type</c> code, for the display cell only.</summary>
    public readonly string TypeCode;

    /// <summary>Creation timestamp; a constraint reports its parent table's.</summary>
    public readonly DateTime CreateDate;

    /// <summary>
    /// Definition text for a module or a CHECK / DEFAULT constraint; null when
    /// the module is <c>WITH ENCRYPTION</c> or the object has no text at all.
    /// <see cref="SchemaObject.IsSqlModule"/> distinguishes those two cases.
    /// </summary>
    public readonly string? DefinitionText;

    /// <summary>
    /// The backing table: the constraint's parent, or the object itself when
    /// it is a table. Null for every other object kind.
    /// </summary>
    public readonly HeapTable? Table;

    /// <summary>
    /// The column set <c>sp_help</c> describes and <c>sp_helptext</c>'s column
    /// form searches — a table's columns, a view's or table-valued function's
    /// output columns. Null for objects with no columns.
    /// </summary>
    public readonly HeapColumn[]? Columns;

    public HelpTarget(Schema schema, SchemaObject schemaObject, string? displayName = null)
    {
        this.Schema = schema;
        this.Object = schemaObject;
        this.Name = displayName ?? schemaObject.Name;
        this.TypeCode = schemaObject.ObjectTypeCode;
        this.CreateDate = schemaObject.CreateDate;
        this.Table = schemaObject as HeapTable;
        this.DefinitionText = schemaObject.DefinitionText;
        this.Columns = schemaObject switch
        {
            HeapTable t => t.Columns,
            View v => v.CatalogColumns(),
            InlineTableValuedFunction f => f.OutputColumns,
            MultiStatementTableValuedFunction f => f.OutputColumns,
            ClrTableValuedFunction f => f.OutputColumns,
            _ => null,
        };
    }

    public HelpTarget(Schema schema, HeapTable table, string constraintName, string typeCode, string? definition)
    {
        this.Schema = schema;
        this.Name = constraintName;
        this.TypeCode = typeCode;
        this.CreateDate = table.CreateDate;
        this.Table = table;
        this.DefinitionText = definition;
    }

    /// <summary>Index rows for the object; empty when it can't carry indexes.</summary>
    public List<IndexIdentity> IndexIdentities() => this.Object switch
    {
        HeapTable t => t.IndexIdentities(),
        View v => v.IndexIdentities(),
        _ => [],
    };
}
