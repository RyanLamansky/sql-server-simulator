using System.Data.Common;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace SqlServerSimulator.Storage.Bacpac;

/// <summary>
/// Walks a DACFx <c>model.xml</c> document and dispatches each top-level
/// <c>&lt;Element&gt;</c> to a CREATE-statement emitter that runs through
/// the simulator's regular parser via <see cref="DbCommand.ExecuteNonQuery"/>.
/// The loader is intentionally a translator (model.xml → T-SQL) rather than
/// a second object-construction pipeline.
/// </summary>
/// <remarks>
/// <para>Every element type without an emitter is recorded as a
/// <see cref="BacpacSkipped"/> entry on <see cref="BacpacImportResult.Skipped"/>
/// so the caller has a feature-gap report.</para>
/// </remarks>
internal static class ModelXmlReader
{
    /// <summary>DACFx serialization namespace observed in AW2025's model.xml.</summary>
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/sqlserver/dac/Serialization/2012/02";

    /// <summary>
    /// Parses a level out of the root DataSchemaModel's <c>DspName</c> (e.g.
    /// <c>…Sql130DatabaseSchemaProvider</c> → 130) and applies it to
    /// <paramref name="database"/>. A missing / unparsable / unrecognized
    /// level leaves the construction-time default untouched.
    /// </summary>
    /// <remarks>
    /// This is the <em>fallback</em>: DspName names the schema provider the
    /// model was written against, which is the exporting tool's target
    /// version, not the database's own compatibility level. The two coincide
    /// often enough to look interchangeable — AdventureWorks exports Sql170 at
    /// level 170 and WideWorldImporters Sql130 at 130 — but a database set
    /// below its server's level carries an explicit <c>CompatibilityMode</c>
    /// property (a Sql170-provider model at level 160), and
    /// <see cref="TranslateDatabaseOption"/> emits that during the phase-1
    /// walk, after this runs, so the declared level wins.
    /// </remarks>
    private static void ApplyCompatibilityLevel(XElement root, Database database)
    {
        var dsp = root.Attribute("DspName")?.Value;
        if (dsp is null)
            return;

        const string suffix = "DatabaseSchemaProvider";
        var end = dsp.IndexOf(suffix, StringComparison.Ordinal);
        if (end <= 0)
            return;

        var start = end;
        while (start > 0 && char.IsAsciiDigit(dsp[start - 1]))
            start--;
        if (start == end
            || !int.TryParse(dsp.AsSpan(start, end - start), out var level)
            || !Enum.IsDefined((CompatibilityLevel)level))
        {
            return;
        }

        database.CompatibilityLevel = (CompatibilityLevel)level;
    }

    public static void Apply(Stream modelStream, Simulation simulation, Database database, BacpacImportResult result)
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            IgnoreWhitespace = true,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = false,
        };
        // XmlReader.Create folds every CRLF inside a CDATA body to LF; DacFx's
        // import keeps a module body's line breaks as the model carries them,
        // so the underlying reader skips end-of-line normalization.
        using var textReader = new XmlTextReader(modelStream) { DtdProcessing = DtdProcessing.Prohibit, Normalization = false };
        using var xmlReader = XmlReader.Create(textReader, settings);
        var doc = XDocument.Load(xmlReader, LoadOptions.None);
        var model = doc.Root?.Element(Ns + "Model")
            ?? throw new InvalidDataException("bacpac: <DataSchemaModel><Model> root not found.");

        // The database's declared compatibility level lives in the root
        // DataSchemaModel's DspName (e.g. "…Sql130DatabaseSchemaProvider" → 130),
        // not in any <Element>. Without applying it, an imported database would
        // report the construction-time default (170) rather than its bacpac's
        // declared level.
        ApplyCompatibilityLevel(doc.Root, database);

        // Materialize once so dependency-ordered passes can iterate the same
        // element list multiple times. The cost is one O(N) walk + per-element
        // XElement reference retention — 1000s of elements at most, negligible
        // memory-wise even for huge bacpacs.
        var elements = model.Elements(Ns + "Element").ToList();
        foreach (var element in elements)
        {
            var type = element.Attribute("Type")?.Value
                ?? throw new InvalidDataException("bacpac: <Element> missing Type attribute.");
            result.IncrementElementCount(type);
        }

        using var connection = simulation.CreateDbConnection();
        connection.Open();
        // Route every DDL the loader synthesizes (CREATE TABLE, CREATE
        // VIEW, ALTER DATABASE, …) to the target database. The connection
        // is private to this load — no other session observes the
        // assignment, and the connection is disposed at the end of the
        // method so the override doesn't leak.
        connection.CurrentDatabase = database;
        // A bacpac can carry a database-scope DDL trigger of its own; letting
        // the loader's synthesized DDL fire it would run an audit body against
        // half-built schema. Real's import path suppresses them the same way.
        connection.SuppressDdlTriggers = true;
        var bracketedDb = BracketName(database.Name);

        // The view qualified-names: a view's indexes land with the views rather
        // than in phase 8, and an extended property's host kind reads them.
        var viewNames = elements
            .Where(e => e.Attribute("Type")?.Value == "SqlView")
            .Select(e => e.Attribute("Name")?.Value)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Ordered passes: phase 1 = schemas + UDDTs + sequences + roles +
        // table types + db options (no deps); phase 2 = tables, with computed
        // columns inline at their model ordinal (depend on phase 1), the scalar
        // functions those call made ahead of them where they can be — a table
        // whose CREATE still throws re-creates with computed
        // columns stripped and they defer to phase 8;
        // phase 3 = PK/UQ/CHECK/DEFAULT constraints (depend on tables);
        // phase 4 = FK constraints (depend on PK/UQ on referenced tables);
        // phase 5 = unused (was indexes; moved to phase 8 so filtered-index
        // predicates referencing computed columns resolve); phase 6 = views
        // (body is deferred-parsed so cross-references inside the same phase
        // work), then the views' indexes; phase 7 = functions + procedures + DML triggers (bodies
        // also deferred-parsed); phase 8 = deferred computed columns for the
        // tables phase 2 fell back on (ALTER TABLE ADD col AS expr — depend on
        // functions landing in phase 7; these append at the end rather than
        // the model ordinal) + table indexes (depend on tables AND computed columns;
        // within phase 8 document order puts SqlTable's deferred-computed-column
        // ALTERs ahead of SqlIndex emissions); phase 9 = extended properties
        // (depend on every covered host type, including the computed
        // columns and indexes just landed in phase 8). Skipped-element
        // recording happens on the last phase so each unhandled type is
        // reported once.
        // Tables whose inline computed-column emission failed in phase 2 and
        // so were re-created with computed columns
        // stripped; phase 8 appends those columns once the functions exist.
        var deferredComputedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The scalar functions a table's computed columns call, each made ahead
        // of the first table to need it where it can be, which phase 7 then
        // passes over.
        var earlyFunctions = new EarlyFunctions(elements);

        // Full-text indexes whose phase-5 attempt failed — their KEY INDEX is a
        // standalone unique index rather than a PK / UNIQUE constraint, so it
        // only exists once phase 8 has run. Retried there.
        var deferredFullTextIndexes = new List<XElement>();

        // A memory-optimized table is created with its primary key, which it
        // can't be without; the key's own element is then passed over.
        var memoryOptimizedKeys = MemoryOptimizedPrimaryKeys(elements);

        const int LastPhase = 9;
        for (var phase = 1; phase <= LastPhase; phase++)
            RunPhase(elements, connection, result, phase, viewNames, bracketedDb, deferredComputedTables, earlyFunctions, deferredFullTextIndexes, memoryOptimizedKeys, isLastPhase: phase == LastPhase);
    }

    /// <summary>
    /// Renders <paramref name="name"/> as a bracketed T-SQL identifier with
    /// embedded <c>]</c> doubled (real SQL Server's quoting rule). Centralized
    /// so the synthesized <c>ALTER DATABASE [name] …</c> statements receive
    /// the same escape treatment a hand-typed CREATE would.
    /// </summary>
    private static string BracketName(string name) => $"[{name.Replace("]", "]]", StringComparison.Ordinal)}]";

    private static void RunPhase(List<XElement> elements, DbConnection connection, BacpacImportResult result, int phase, HashSet<string> viewNames, string bracketedDb, HashSet<string> deferredComputedTables, EarlyFunctions earlyFunctions, List<XElement> deferredFullTextIndexes, Dictionary<string, XElement?> memoryOptimizedKeys, bool isLastPhase)
    {
        // Inline TVFs whose first CREATE attempt failed; drained at the end of
        // the phase, once their siblings exist.
        var deferredInlineTvfs = new List<XElement>();
        var deferredPartitionSchemes = new List<XElement>();
        var viewIndexes = new List<XElement>();
        foreach (var element in elements)
        {
            var type = element.Attribute("Type")?.Value!;
            var name = element.Attribute("Name")?.Value;
            bool handled;
            try
            {
                handled = (type, phase) switch
                {
                    ("SqlDatabaseOptions", 1) => Run(() => EmitDatabaseOptions(element, connection, result, bracketedDb)),
                    // Ahead of the tables, as PREVIEW_FEATURES gates a float16
                    // vector column.
                    ("SqlGenericDatabaseScopedConfigurationOptions", 1) => Run(() => EmitScopedConfiguration(element, name, connection)),
                    ("SqlSchema", 1) => Run(() => EmitSchema(name, connection)),
                    ("SqlUserDefinedDataType", 1) => Run(() => EmitUserDefinedDataType(element, name, connection)),
                    ("SqlSequence", 1) => Run(() => EmitSequence(element, name, connection)),
                    ("SqlRole", 1) => Run(() => EmitRole(element, name, connection)),
                    // Principals: a login is a server object and its user a
                    // database one, so both precede everything that can name
                    // them. Document order puts the login ahead of its user.
                    // Role membership waits for phase 6, where every role and
                    // user exists whatever order the model listed them in, and
                    // still lands before the phase-7 permission statements.
                    ("SqlLogin", 1) => Run(() => EmitLogin(element, name, connection)),
                    ("SqlUser", 1) => Run(() => EmitUser(element, name, connection)),
                    ("SqlRoleMembership", 6) => Run(() => EmitRoleMembership(element, connection)),
                    ("SqlTableType", 1) => Run(() => EmitTableType(element, name, connection, result)),
                    ("SqlXmlSchemaCollection", 1) => Run(() => EmitXmlSchemaCollection(element, name, connection)),
                    // Full-text catalog: no table dependencies (its AUTHORIZATION
                    // owner is a pre-seeded principal), so phase 1 alongside the
                    // other no-dep objects. Its indexes land in phase 8 (they
                    // need the KEY INDEX + catalog).
                    ("SqlFullTextCatalog", 1) => Run(() => EmitFullTextCatalog(element, name, connection)),
                    ("SqlTable", 2) => Run(() => EmitTable(element, name, connection, result, deferredComputedTables, earlyFunctions, memoryOptimizedKeys)),
                    ("SqlPrimaryKeyConstraint", 3) => Run(() =>
                    {
                        if (!memoryOptimizedKeys.ContainsValue(element))
                            EmitKeyConstraint(element, name, connection, isPrimary: true);
                    }),
                    ("SqlUniqueConstraint", 3) => Run(() => EmitKeyConstraint(element, name, connection, isPrimary: false)),
                    ("SqlCheckConstraint", 3) => Run(() => EmitCheckConstraint(element, name, connection)),
                    ("SqlDefaultConstraint", 3) => Run(() => EmitDefaultConstraint(element, name, connection)),
                    ("SqlForeignKeyConstraint", 4) => Run(() => EmitForeignKeyConstraint(element, name, connection)),
                    // Phase 5: temporal-table wire-up. Both base + history
                    // tables exist (phase 2) and constraints are layered
                    // (phase 3/4) by now; the ALTER … SET (SYSTEM_VERSIONING
                    // = ON …) just needs both endpoints. Walks SqlTable
                    // elements a second time, looking for the
                    // `TemporalSystemVersioningHistoryTable` relationship.
                    // Elements without the relationship are ignored.
                    ("SqlTable", 5) => Run(() => EmitDeferredSystemVersioning(element, name, connection)),
                    ("SqlView", 6) => Run(() => EmitProgrammableObject(element, name, connection, result, "SqlView", "QueryScript")),
                    // A view's indexes follow the views, ahead of the phase-7
                    // modules: a body reading one WITH (NOEXPAND) is refused
                    // at CREATE while the view has no index (Msg 8171).
                    ("SqlIndex", 6) when IndexesAView(element, viewNames) => Run(() => viewIndexes.Add(element)),
                    ("SqlIndex", 8) when IndexesAView(element, viewNames) => true,
                    ("SqlScalarFunction", 7) when earlyFunctions.Made.Contains(element) => true,
                    ("SqlScalarFunction", 7) => Run(() => EmitProgrammableObject(element, name, connection, result, "SqlScalarFunction", "BodyScript")),
                    ("SqlMultiStatementTableValuedFunction", 7) => Run(() => EmitProgrammableObject(element, name, connection, result, "SqlMultiStatementTableValuedFunction", "BodyScript")),
                    // An inline TVF carries BodyScript like the other function
                    // kinds — the RETURN and its parenthesized query are part
                    // of the body, not a view-style QueryScript.
                    ("SqlInlineTableValuedFunction", 7) => Run(() => EmitProgrammableObject(element, name, connection, result, "SqlInlineTableValuedFunction", "BodyScript", deferredInlineTvfs)),
                    ("SqlProcedure", 7) => Run(() => EmitProgrammableObject(element, name, connection, result, "SqlProcedure", "BodyScript")),
                    ("SqlDmlTrigger", 7) => Run(() => EmitProgrammableObject(element, name, connection, result, "SqlDmlTrigger", "BodyScript")),
                    ("SqlDatabaseDdlTrigger", 7) => Run(() => EmitProgrammableObject(element, name, connection, result, "SqlDatabaseDdlTrigger", "BodyScript")),
                    ("SqlTable", 8) => Run(() => EmitDeferredComputedColumns(element, connection, result, deferredComputedTables)),
                    // Indexes run AFTER computed columns so filtered-index
                    // predicates / INCLUDE lists referencing those columns
                    // resolve correctly. Element-order within phase 8: all
                    // SqlTable entries (and their deferred-computed-column
                    // ALTERs) come before SqlIndex entries in document order,
                    // so the per-SqlTable computed-column pass completes
                    // before the first SqlIndex emission runs.
                    ("SqlIndex", 8) => Run(() => EmitIndex(element, name, connection, result, memoryOptimizedKeys)),
                    // Statistics follow the indexes so their stats_ids land
                    // past every index id, the numbering real reports.
                    ("SqlStatistic", 9) => Run(() => EmitStatistic(element, name, connection)),
                    // XML indexes + full-text indexes land in phase 8: both need
                    // the table (phase 2) and its clustered PK / unique KEY INDEX
                    // (phase 3). A secondary XML index additionally needs its
                    // primary — DacFx emits SqlXmlIndex elements name-sorted, so
                    // every `PXML_*` primary precedes the `XML{PATH,PROPERTY,
                    // VALUE}_*` secondaries in document order.
                    ("SqlXmlIndex", 8) => Run(() => EmitXmlIndex(element, name, connection)),
                    // Full-text indexes go in ahead of the module bodies: a
                    // body's CONTAINS / FREETEXT binds at CREATE, so a procedure
                    // written against a full-text-indexed table is Msg 7601 when
                    // its index isn't there yet — which is what refused
                    // AdventureWorks' uspSearchCandidateResumes. Phase 5 has the
                    // table and its PK / UNIQUE constraints; the rarer case
                    // where the KEY INDEX is a standalone unique index defers to
                    // its old phase-8 home.
                    ("SqlFullTextIndex", 5) => Run(() => EmitFullTextIndex(element, name, connection, deferredFullTextIndexes)),
                    // A non-PRIMARY filegroup (PRIMARY is built-in, never emitted
                    // as an element) registers on the target database so
                    // sys.filegroups / sys.data_spaces surface it and DacFx
                    // re-emits the standalone SqlFilegroup element on export. No
                    // physical file / placement model — table + index heaps all
                    // live on PRIMARY regardless. Phase 1: no dependencies, and
                    // FILEGROUP-scoped extended properties (phase 9) resolve the
                    // registered data_space_id.
                    ("SqlFilegroup", 1) => Run(() => EmitFilegroup(element, name, connection)),
                    // A partition function has no dependencies; a scheme names
                    // filegroups, which DacFx may list later in the model, so
                    // the schemes wait for the end of phase 1. Both precede the
                    // phase-2 tables placed on them.
                    ("SqlPartitionFunction", 1) => Run(() => EmitPartitionFunction(element, name, connection)),
                    ("SqlPartitionScheme", 1) => Run(() => deferredPartitionSchemes.Add(element)),
                    // A columnstore index lands with the other indexes.
                    ("SqlColumnStoreIndex", 8) => Run(() => EmitColumnstoreIndex(element, name, connection, result)),
                    ("SqlExtendedProperty", 9) => Run(() => EmitExtendedProperty(element, name, connection, viewNames, result)),
                    // Permission statements emit after roles + everything-securable
                    // — phase 7 is "everything is in place except extended
                    // properties + indexes-on-computed-columns". DACFx-emitted
                    // SqlPermissionStatement elements in AW + WWI are exclusively
                    // the database-scope encryption-key VIEW grants; broader
                    // securables (ON OBJECT::… / ON SCHEMA::…) would also land
                    // through this path if a future bacpac emitted them.
                    ("SqlPermissionStatement", 7) => Run(() => EmitPermissionStatement(element, name, connection)),
                    _ => IsHandledByAnotherPhase(type),
                };
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
            {
                // Per-element failures must not abort the whole load — record
                // the failure on Skipped so the caller sees what couldn't be
                // translated, and continue with the rest of the model. Cascade
                // failures (a later element depending on the failed one) land
                // on Skipped with their own messages.
                result.AddSkipped(new BacpacSkipped(type, name, $"Load failed: {ex.GetType().Name}: {ex.Message}"));
                continue;
            }
            if (!handled && isLastPhase)
                result.AddSkipped(new BacpacSkipped(type, name, "Element type not yet handled by the loader."));
        }

        DrainDeferredInlineTvfs(deferredInlineTvfs, connection, result);
        // The clustered index comes first: every other index on a view needs it.
        foreach (var element in viewIndexes.OrderBy(static element => !ReadBoolProperty(element, "IsClustered", defaultValue: false)))
        {
            try
            {
                EmitIndex(element, element.Attribute("Name")?.Value, connection, result, memoryOptimizedKeys);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
            {
                result.AddSkipped(new BacpacSkipped("SqlIndex", element.Attribute("Name")?.Value, $"Load failed: {ex.GetType().Name}: {ex.Message}"));
            }
        }
        foreach (var element in deferredPartitionSchemes)
        {
            try
            {
                EmitPartitionScheme(element, element.Attribute("Name")?.Value, connection);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
            {
                result.AddSkipped(new BacpacSkipped("SqlPartitionScheme", element.Attribute("Name")?.Value, $"Load failed: {ex.GetType().Name}: {ex.Message}"));
            }
        }

        // Phase 8 is where the standalone unique indexes land, so a full-text
        // index whose KEY INDEX is one gets its second — and reporting — try.
        if (phase == 8)
        {
            foreach (var element in deferredFullTextIndexes)
            {
                try
                {
                    EmitFullTextIndex(element, element.Attribute("Name")?.Value, connection, deferred: null);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
                {
                    result.AddSkipped(new BacpacSkipped("SqlFullTextIndex", element.Attribute("Name")?.Value, $"Load failed: {ex.GetType().Name}: {ex.Message}"));
                }
            }
            deferredFullTextIndexes.Clear();
        }
    }

    /// <summary>
    /// Re-attempts the inline TVFs that failed their first CREATE, looping
    /// while each pass lands at least one. What survives a pass that made no
    /// progress is failing for its own reasons rather than for declaration
    /// order, and records the simulator's diagnostic as a skip.
    /// </summary>
    private static void DrainDeferredInlineTvfs(List<XElement> deferred, DbConnection connection, BacpacImportResult result)
    {
        while (deferred.Count > 0)
        {
            var retry = new List<XElement>();
            foreach (var element in deferred)
            {
                EmitProgrammableObject(
                    element, element.Attribute("Name")?.Value, connection, result,
                    "SqlInlineTableValuedFunction", "BodyScript", retry);
            }
            if (retry.Count == deferred.Count)
            {
                // No progress — report each remaining failure for real.
                foreach (var element in retry)
                {
                    EmitProgrammableObject(
                        element, element.Attribute("Name")?.Value, connection, result,
                        "SqlInlineTableValuedFunction", "BodyScript");
                }
                return;
            }
            deferred = retry;
        }
    }

    private static bool Run(Action action)
    {
        action();
        return true;
    }

    /// <summary>
    /// Returns true when <paramref name="type"/> is handled in some other
    /// phase — used by the dispatcher to avoid recording the same element
    /// type on Skipped multiple times (once per pass).
    /// </summary>
    private static bool IsHandledByAnotherPhase(string type) => type
        is "SqlDatabaseOptions" or "SqlGenericDatabaseScopedConfigurationOptions" or "SqlSchema" or "SqlUserDefinedDataType"
        or "SqlSequence" or "SqlRole" or "SqlTableType" or "SqlXmlSchemaCollection"
        or "SqlLogin" or "SqlUser" or "SqlRoleMembership"
        or "SqlFullTextCatalog"
        or "SqlFilegroup"
        or "SqlPartitionFunction" or "SqlPartitionScheme" or "SqlColumnStoreIndex"
        or "SqlTable"
        or "SqlPrimaryKeyConstraint" or "SqlUniqueConstraint"
        or "SqlCheckConstraint" or "SqlDefaultConstraint"
        or "SqlForeignKeyConstraint"
        or "SqlIndex" or "SqlXmlIndex" or "SqlFullTextIndex" or "SqlStatistic"
        or "SqlView"
        or "SqlScalarFunction" or "SqlMultiStatementTableValuedFunction"
        or "SqlInlineTableValuedFunction"
        or "SqlProcedure" or "SqlDmlTrigger" or "SqlDatabaseDdlTrigger"
        or "SqlExtendedProperty"
        or "SqlPermissionStatement";

    /// <summary>
    /// Emits <c>CREATE SCHEMA [name]</c>. The default <c>dbo</c> schema is
    /// pre-seeded on every <see cref="Database"/>; AW's model.xml omits it
    /// from the SqlSchema element list, so no special-casing needed.
    /// </summary>
    private static void EmitSchema(string? bracketedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(bracketedName))
            throw new InvalidDataException("bacpac: SqlSchema element missing Name attribute.");

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE SCHEMA {bracketedName};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>ALTER DATABASE SCOPED CONFIGURATION SET name = value</c> for a
    /// <c>SqlGenericDatabaseScopedConfigurationOptions</c> element, which
    /// DacFx names by the option (<c>[PREVIEW_FEATURES]</c>) and whose
    /// <c>GenericValue</c> it writes as the statement takes it (<c>ON</c>).
    /// </summary>
    private static void EmitScopedConfiguration(XElement element, string? name, DbConnection connection)
    {
        var value = ReadStringProperty(element, "GenericValue");
        if (string.IsNullOrEmpty(name) || value is null)
            throw new InvalidDataException("bacpac: SqlGenericDatabaseScopedConfigurationOptions element missing its Name or GenericValue.");
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"ALTER DATABASE SCOPED CONFIGURATION SET {name.Trim('[', ']')} = {value};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Translates the per-property toggles on <c>&lt;Element Type="SqlDatabaseOptions"&gt;</c>
    /// into a sequence of <c>ALTER DATABASE … SET …</c> statements. Only
    /// <c>IsReadCommittedSnapshot</c> carries semantic effect in the
    /// simulator (it flips RCSI behavior on the MVCC reader path); everything
    /// else parse-and-discards but is emitted anyway so the loader's behavior
    /// stays a thin translator.
    /// </summary>
    private static void EmitDatabaseOptions(XElement element, DbConnection connection, BacpacImportResult result, string bracketedDb)
    {
        using var command = connection.CreateCommand();

        // Collation: emit ALTER DATABASE COLLATE when the name is on the
        // recognized catalog. The statement lands on Database.Collation, so
        // subsequent column declarations without their own COLLATE clause
        // inherit it and route compare / sort / hash through the chosen
        // collation. An unrecognized name lands on Warnings rather than
        // aborting the load (the loader's best-effort contract); the
        // database keeps its construction-time server collation, and any
        // columns the bacpac declares with explicit COLLATE clauses still
        // pin those collations independently.
        var collation = element.Elements(Ns + "Property")
            .FirstOrDefault(p => p.Attribute("Name")?.Value == "Collation")
            ?.Attribute("Value")?.Value;
        if (collation is not null)
        {
            if (Collation.IsRecognized(collation))
            {
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
                command.CommandText = $"ALTER DATABASE {bracketedDb} COLLATE {collation};";
#pragma warning restore CA2100
                _ = command.ExecuteNonQuery();
            }
            else
            {
                result.AddWarning($"Database declares Collation '{collation}' which the simulator's catalog doesn't recognize — the database keeps its server-default collation; columns declared with their own COLLATE clauses still pin those collations.");
            }
        }

        // The QueryStore* family can't emit per property: every sub-option's
        // statement is an `= ON (…)`, which also enables the store, and DacFx
        // writes QueryStoreDesiredState *before* the sub-options — so a model
        // declaring an off store with configured sub-options would re-enable
        // itself. Harvested here and emitted as one block after the loop.
        // Seeded with the two DacFx model defaults that differ from a fresh
        // database's, which is what makes an omitted property land where a real
        // DacFx import lands (probe-confirmed 2026-08-08 against the reference
        // AdventureWorks, whose model omits both and whose sqlpackage import
        // reports ALL / 100 rather than 2025's own AUTO / 1000).
        var queryStore = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["QueryStoreCaptureMode"] = "1",
            ["QueryStoreMaxStorageSize"] = "100",
        };

        // DacFx writes these only when they differ from its model defaults —
        // Service Broker disabled and a target recovery time of 0 — which a
        // fresh database doesn't share, so an omitted one still has to be
        // applied (probed 2026-09-30 against SQL Server 2025: the reference's
        // imports of WideWorldImporters and InsiteCommerce, whose models omit
        // the recovery time, read 0, and of WideWorldImporters and
        // AdventureWorks, which omit the broker option, read it disabled).
        var omittedDefaults = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["ServiceBrokerOption"] = "0",
            ["TargetRecoveryTimePeriod"] = "0",
        };

        foreach (var property in element.Elements(Ns + "Property"))
        {
            var name = property.Attribute("Name")?.Value;
            var value = property.Attribute("Value")?.Value;
            if (name is null || value is null)
                continue;
            _ = omittedDefaults.Remove(name);

            // Recorded rather than emitted — see BacpacImportResult.DatabaseIsReadOnly.
            if (name == "IsReadOnly" && IsTrue(value))
                result.DatabaseIsReadOnly = true;

            if (name.StartsWith("QueryStore", StringComparison.Ordinal))
            {
                queryStore[name] = value;
                continue;
            }

            var sql = TranslateDatabaseOption(name, value, bracketedDb);
            if (sql is null)
                continue;

#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
            command.CommandText = sql;
#pragma warning restore CA2100
            _ = command.ExecuteNonQuery();
        }

        foreach (var (name, value) in omittedDefaults)
        {
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
            command.CommandText = TranslateDatabaseOption(name, value, bracketedDb);
#pragma warning restore CA2100
            _ = command.ExecuteNonQuery();
        }

        EmitQueryStoreOptions(command, bracketedDb, queryStore);
    }

    /// <summary>
    /// Emits the harvested Query Store configuration: the sub-options first
    /// (they need the store on to be settable), then the OFF the model asked
    /// for. Real retains a disabled store's configuration, so the pair leaves
    /// exactly the row the source reported — verified against a sqlpackage
    /// import of a bacpac declaring state 0 with non-default sub-options.
    /// </summary>
    private static void EmitQueryStoreOptions(DbCommand command, string bracketedDb, SortedDictionary<string, string> queryStore)
    {
        var fragments = new List<string>();
        var turnOff = false;
        foreach (var (name, value) in queryStore)
        {
            if (name == "QueryStoreDesiredState")
            {
                turnOff = value == "0";
                // 1 = READ_ONLY; 2 (READ_WRITE) and 3 (ERROR) both land on the
                // READ_WRITE a bare `= ON` selects, which is also the state a
                // model omitting the property declares — DacFx writes it only
                // when it isn't READ_WRITE (probe-confirmed 2026-08-08 by
                // exporting a database at each state).
                if (value == "1")
                    fragments.Add("OPERATION_MODE = READ_ONLY");
            }
            else if (TranslateQueryStoreSubOption(name, value) is { } fragment)
            {
                fragments.Add(fragment);
            }
        }

        if (fragments.Count > 0)
            ExecuteLoaderStatement(command, $"ALTER DATABASE {bracketedDb} SET QUERY_STORE = ON ({string.Join(", ", fragments)});");
        if (turnOff)
            ExecuteLoaderStatement(command, $"ALTER DATABASE {bracketedDb} SET QUERY_STORE = OFF;");
    }

    private static void ExecuteLoaderStatement(DbCommand command, string sql)
    {
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = sql;
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Maps one <c>QueryStore*</c> property to its sub-option fragment inside
    /// an <c>= ON ( … )</c> block, or null when the property has none.
    /// Encodings probe-confirmed 2026-08-08 by configuring a database and
    /// exporting it: the two mode properties carry the catalog's own codes and
    /// the rest their catalog units. <c>QueryStoreSizeBasedCleanupMode</c> and
    /// <c>QueryStoreWaitStatisticsCaptureMode</c> are named by the DacFx schema
    /// but that export wrote neither at any value, so their arms are unreached
    /// insurance rather than observed behavior.
    /// </summary>
    private static string? TranslateQueryStoreSubOption(string name, string value) => name switch
    {
        "QueryStoreCaptureMode" => "QUERY_CAPTURE_MODE = " + value switch
        {
            "1" => "ALL",
            "3" => "NONE",
            "4" => "CUSTOM",
            _ => "AUTO",
        },
        "QueryStoreFlushInterval" => $"DATA_FLUSH_INTERVAL_SECONDS = {value}",
        "QueryStoreIntervalLength" => $"INTERVAL_LENGTH_MINUTES = {value}",
        "QueryStoreMaxPlansPerQuery" => $"MAX_PLANS_PER_QUERY = {value}",
        "QueryStoreMaxStorageSize" => $"MAX_STORAGE_SIZE_MB = {value}",
        "QueryStoreSizeBasedCleanupMode" => $"SIZE_BASED_CLEANUP_MODE = {(value == "0" ? "OFF" : "AUTO")}",
        "QueryStoreStaleQueryThreshold" => $"CLEANUP_POLICY = (STALE_QUERY_THRESHOLD_DAYS = {value})",
        "QueryStoreWaitStatisticsCaptureMode" => $"WAIT_STATS_CAPTURE_MODE = {OnOff(value == "0" ? "False" : "True")}",
        _ => null,
    };

    /// <summary>
    /// Maps a single <c>&lt;Property Name=X Value=Y /&gt;</c> on
    /// SqlDatabaseOptions to an <c>ALTER DATABASE &lt;bracketed-db&gt; SET …</c>
    /// statement. Returns null when the property has no T-SQL shape that
    /// affects load behavior — e.g. <c>IsFullTextEnabled</c> which is a
    /// sproc-level toggle (sp_fulltext_database), or
    /// <c>QueryStoreIntervalLength</c> which is a sub-option of QUERY_STORE
    /// and only emits as part of a block.
    /// </summary>
    // SSS005 disabled: arms are grouped by option family (ANSI toggles, enum-shaped
    // options, QUERY_STORE sub-options) with explanatory comments per group; sorting
    // by name would scatter the groups and orphan the comments.
#pragma warning disable SSS005
    private static string? TranslateDatabaseOption(string name, string value, string bracketedDb) => name switch
    {
        "IsAnsiNullsOn" => $"ALTER DATABASE {bracketedDb} SET ANSI_NULLS {OnOff(value)};",
        "IsAnsiWarningsOn" => $"ALTER DATABASE {bracketedDb} SET ANSI_WARNINGS {OnOff(value)};",
        "IsAnsiPaddingOn" => $"ALTER DATABASE {bracketedDb} SET ANSI_PADDING {OnOff(value)};",
        "IsArithAbortOn" => $"ALTER DATABASE {bracketedDb} SET ARITHABORT {OnOff(value)};",
        "IsConcatNullYieldsNullOn" => $"ALTER DATABASE {bracketedDb} SET CONCAT_NULL_YIELDS_NULL {OnOff(value)};",
        "IsNumericRoundAbortOn" => $"ALTER DATABASE {bracketedDb} SET NUMERIC_ROUNDABORT {OnOff(value)};",
        "IsQuotedIdentifierOn" => $"ALTER DATABASE {bracketedDb} SET QUOTED_IDENTIFIER {OnOff(value)};",
        "IsTornPageProtectionOn" => $"ALTER DATABASE {bracketedDb} SET TORN_PAGE_DETECTION {OnOff(value)};",
        "TemporalHistoryRetentionEnabled" => $"ALTER DATABASE {bracketedDb} SET TEMPORAL_HISTORY_RETENTION {OnOff(value)};",
        "IsAcceleratedDatabaseRecoveryOn" => $"ALTER DATABASE {bracketedDb} SET ACCELERATED_DATABASE_RECOVERY = {OnOff(value)};",
        "IsOptimizedLockingOn" => $"ALTER DATABASE {bracketedDb} SET OPTIMIZED_LOCKING = {OnOff(value)};",
        "IsReadCommittedSnapshot" => $"ALTER DATABASE {bracketedDb} SET READ_COMMITTED_SNAPSHOT {OnOff(value)};",
        "IsAllowSnapshotIsolation" => $"ALTER DATABASE {bracketedDb} SET ALLOW_SNAPSHOT_ISOLATION {OnOff(value)};",
        "IsAutoUpdateStatisticsAsyncOn" => $"ALTER DATABASE {bracketedDb} SET AUTO_UPDATE_STATISTICS_ASYNC {OnOff(value)};",
        "IsMemoryOptimizedElevatedToSnapshot" => $"ALTER DATABASE {bracketedDb} SET MEMORY_OPTIMIZED_ELEVATE_TO_SNAPSHOT {OnOff(value)};",
        // The database's compatibility level gates real behavior — the
        // simulator's own compat-170 surface among it — so a model that
        // declares one has to reach the database, or every import runs at the
        // simulator's default level whatever it was exported from.
        "CompatibilityMode" => $"ALTER DATABASE {bracketedDb} SET COMPATIBILITY_LEVEL = {value};",
        // The access mode can't be applied here: this element is handled in
        // phase 1, before the schema and data load, so a READ_ONLY emitted now
        // would refuse the rest of its own import. It's applied by
        // ApplyDeferredDatabaseOptions once the load finishes.
        "IsReadOnly" => null,
        // Enum-shaped options. RecoveryMode is written only when it isn't the
        // FULL default: 1 = SIMPLE, 2 = BULK_LOGGED (probe-confirmed by
        // exporting a database at each of the three settings).
        "RecoveryMode" => $"ALTER DATABASE {bracketedDb} SET RECOVERY {RecoveryMode(value)};",
        // ServiceBrokerOption: 0 = DISABLE_BROKER (the model default),
        // 1 = ENABLE_BROKER, 2 = NEW_BROKER, 3 = ERROR_BROKER_CONVERSATIONS.
        "ServiceBrokerOption" => $"ALTER DATABASE {bracketedDb} SET {value switch
        {
            "1" => "ENABLE_BROKER",
            "2" => "NEW_BROKER",
            "3" => "ERROR_BROKER_CONVERSATIONS",
            _ => "DISABLE_BROKER",
        }};",
        // IsCursorDefaultScopeGlobal: True → GLOBAL, False → LOCAL.
        "IsCursorDefaultScopeGlobal" => $"ALTER DATABASE {bracketedDb} SET CURSOR_DEFAULT {(IsTrue(value) ? "GLOBAL" : "LOCAL")};",
        // TARGET_RECOVERY_TIME requires a unit; bacpac always stores SECONDS.
        "TargetRecoveryTimePeriod" => $"ALTER DATABASE {bracketedDb} SET TARGET_RECOVERY_TIME = {value} SECONDS;",
        // The whole QueryStore* family is harvested by the caller and emitted
        // as one block — see TranslateQueryStoreSubOption for why it can't go
        // property by property.
        // Collation handled in the caller (Skipped entry on mismatch).
        "Collation" => null,
        // sp_fulltext_database sets the full-text-enabled toggle, no ALTER
        // DATABASE option. Emit nothing — the full-text catalog DDL elements
        // carry the load-bearing wiring.
        "IsFullTextEnabled" => null,
        // Anything else parse-and-discards at the simulator already; we
        // simply don't bother re-emitting it from the loader.
        _ => null,
    };
#pragma warning restore SSS005

    private static string OnOff(string value) => IsTrue(value) ? "ON" : "OFF";

    private static bool IsTrue(string value) => string.Equals(value, "True", StringComparison.OrdinalIgnoreCase);

    private static string RecoveryMode(string value) => value switch
    {
        "1" => "SIMPLE",
        "2" => "BULK_LOGGED",
        _ => "FULL",
    };

    /// <summary>
    /// Emits <c>CREATE TYPE [schema].[name] FROM &lt;builtin&gt;[(args)] [NULL | NOT NULL]</c>
    /// for a <c>SqlUserDefinedDataType</c> element. The element's Type relationship
    /// + Length / Precision / Scale properties match the SqlTypeSpecifier shape exactly,
    /// so <see cref="TranslateTypeSpecifier"/> reuses cleanly. Default nullability when
    /// IsNullable is absent is True (matches SQL Server's CREATE TYPE default).
    /// </summary>
    private static void EmitUserDefinedDataType(XElement element, string? qualifiedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(qualifiedName))
            throw new InvalidDataException("bacpac: SqlUserDefinedDataType element missing Name attribute.");

        var typeDdl = TranslateTypeSpecifier(element);
        var isNullable = ReadBoolProperty(element, "IsNullable", defaultValue: true);
        var nullability = isNullable ? " NULL" : " NOT NULL";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE TYPE {qualifiedName} FROM {typeDdl}{nullability};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE SEQUENCE [schema].[name] AS &lt;type&gt; START WITH N INCREMENT BY M</c>
    /// for a <c>SqlSequence</c> element. Properties carried by the bacpac:
    /// <c>StartValue</c>, <c>Increment</c>, plus a <c>TypeSpecifier</c>
    /// relationship pointing at the underlying integer type (<c>int</c>,
    /// <c>bigint</c>, <c>smallint</c>, <c>tinyint</c>, or
    /// <c>decimal(p, 0)</c>). MinValue / MaxValue / CycleOption / cache size
    /// aren't carried by WWI's bacpac, so the loader emits the bare form;
    /// SQL Server applies the data-type's natural bounds.
    /// </summary>
    private static void EmitSequence(XElement element, string? qualifiedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(qualifiedName))
            throw new InvalidDataException("bacpac: SqlSequence element missing Name attribute.");

        var typeSpec = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "TypeSpecifier")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .FirstOrDefault(e => e.Attribute("Type")?.Value == "SqlTypeSpecifier")
            ?? throw new InvalidDataException($"bacpac: SqlSequence '{qualifiedName}' missing TypeSpecifier.");

        var typeDdl = TranslateTypeSpecifier(typeSpec);
        var startValue = ReadStringProperty(element, "StartValue") ?? "1";
        var increment = ReadStringProperty(element, "Increment") ?? "1";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE SEQUENCE {qualifiedName} AS {typeDdl} START WITH {startValue} INCREMENT BY {increment};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE TYPE [schema].[name] AS TABLE (col_list [, PRIMARY KEY (cols)])</c>
    /// for a <c>SqlTableType</c> element. Columns are <c>SqlTableTypeSimpleColumn</c>
    /// entries with the same TypeSpecifier shape as regular columns — so
    /// <see cref="TranslateSimpleColumn"/> reuses cleanly. The optional
    /// <c>SqlTableTypePrimaryKeyConstraint</c> arrives under a
    /// <c>Constraints</c> relationship; the PK is anonymous (named constraints
    /// are grammar-rejected inside table types, see Msg 156 in
    /// <c>docs/table-valued-parameters.md</c>) and the
    /// <c>IsClustered</c> annotation is dropped (table-variable storage is
    /// linear-scan regardless). UNIQUE / CHECK / FK on table types aren't
    /// exercised by WWI and aren't translated here.
    /// </summary>
    private static void EmitTableType(XElement element, string? qualifiedName, DbConnection connection, BacpacImportResult result)
    {
        if (string.IsNullOrEmpty(qualifiedName))
            throw new InvalidDataException("bacpac: SqlTableType element missing Name attribute.");

        var columnsRel = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Columns")
            ?? throw new InvalidDataException($"bacpac: SqlTableType '{qualifiedName}' has no Columns relationship.");

        var columnDdls = new List<string>();
        foreach (var col in columnsRel.Elements(Ns + "Entry").Elements(Ns + "Element"))
        {
            var colType = col.Attribute("Type")?.Value;
            var colName = col.Attribute("Name")?.Value;
            if (colType == "SqlTableTypeSimpleColumn")
            {
                columnDdls.Add(TranslateSimpleColumn(col, colName, result, nullableByDefault: false));
            }
            else
            {
                result.AddSkipped(new BacpacSkipped(colType ?? "<unknown>", colName, $"Table-type column kind not handled inside '{qualifiedName}'."));
            }
        }

        // A memory-optimized table type's primary key is nonclustered, and its
        // indexes are declared with it.
        var memoryOptimized = ReadBoolProperty(element, "IsMemoryOptimized", defaultValue: false);
        var pkClauses = new List<string>();
        var constraintsRel = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Constraints");
        if (constraintsRel is not null)
        {
            foreach (var constraint in constraintsRel.Elements(Ns + "Entry").Elements(Ns + "Element"))
            {
                if (constraint.Attribute("Type")?.Value != "SqlTableTypePrimaryKeyConstraint")
                    continue;
                var cols = new List<string>();
                var specs = constraint.Elements(Ns + "Relationship")
                    .FirstOrDefault(r => r.Attribute("Name")?.Value == "ColumnSpecifications")
                    ?.Elements(Ns + "Entry").Elements(Ns + "Element");
                foreach (var spec in specs ?? [])
                {
                    var colRef = spec.Elements(Ns + "Relationship")
                        .FirstOrDefault(r => r.Attribute("Name")?.Value == "Column")
                        ?.Elements(Ns + "Entry").Elements(Ns + "References")
                        .FirstOrDefault()?.Attribute("Name")?.Value;
                    if (string.IsNullOrEmpty(colRef))
                        continue;
                    cols.Add(Leaf(colRef));
                }
                if (cols.Count > 0)
                    pkClauses.Add($"PRIMARY KEY{(memoryOptimized ? " NONCLUSTERED" : "")} ({string.Join(", ", cols)})");
            }
        }
        if (memoryOptimized)
        {
            var indexesRel = element.Elements(Ns + "Relationship").FirstOrDefault(r => r.Attribute("Name")?.Value == "Indexes");
            foreach (var index in indexesRel?.Elements(Ns + "Entry").Elements(Ns + "Element") ?? [])
            {
                if (index.Attribute("Type")?.Value != "SqlTableTypeIndex" || index.Attribute("Name")?.Value is not { } indexName)
                    continue;
                var keys = index.Elements(Ns + "Relationship")
                    .FirstOrDefault(r => r.Attribute("Name")?.Value == "ColumnSpecifications")
                    ?.Elements(Ns + "Entry").Elements(Ns + "Element")
                    .Select(ReadIndexedColumn)
                    .OfType<string>()
                    .ToList() ?? [];
                if (keys.Count > 0)
                    pkClauses.Add($"INDEX {Leaf(indexName)} {(ReadBoolProperty(index, "IsUnique", defaultValue: false) ? "UNIQUE " : "")}NONCLUSTERED ({string.Join(", ", keys)})");
            }
        }

        var body = string.Join(", ", columnDdls.Concat(pkClauses));
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE TYPE {qualifiedName} AS TABLE ({body}){(memoryOptimized ? " WITH (MEMORY_OPTIMIZED = ON)" : "")};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE XML SCHEMA COLLECTION [schema].[name] AS &lt;literal&gt;</c>
    /// for a <c>SqlXmlSchemaCollection</c> element. The <c>SchemaExpression</c>
    /// property carries a complete T-SQL string literal in its CDATA body — the
    /// <c>N'…'</c> prefix, the surrounding quotes, and any doubled embedded
    /// quotes are all present — so the loader forwards it verbatim into the
    /// <c>AS</c> clause. Emitted in phase 1 alongside the other type-namespace
    /// objects (alias types / table types) so any table whose column binds
    /// <c>xml([schema].[collection])</c> resolves the reference when the table
    /// is created in phase 2.
    /// </summary>
    private static void EmitXmlSchemaCollection(XElement element, string? qualifiedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(qualifiedName))
            throw new InvalidDataException("bacpac: SqlXmlSchemaCollection element missing Name attribute.");

        var schemaExpression = ReadScriptProperty(element, "SchemaExpression")
            ?? throw new InvalidDataException($"bacpac: SqlXmlSchemaCollection '{qualifiedName}' missing SchemaExpression.");

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE XML SCHEMA COLLECTION {qualifiedName} AS {schemaExpression};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE ROLE [name] [AUTHORIZATION owner]</c> for a
    /// <c>SqlRole</c> element. The <c>Authorizer</c> relationship points at
    /// the role's owner (defaults to <c>dbo</c> when absent).
    /// </summary>
    private static void EmitRole(XElement element, string? bracketedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(bracketedName))
            throw new InvalidDataException("bacpac: SqlRole element missing Name attribute.");

        var authorizer = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Authorizer")
            ?.Elements(Ns + "Entry").Elements(Ns + "References")
            .FirstOrDefault()?.Attribute("Name")?.Value;
        var authClause = string.IsNullOrEmpty(authorizer) ? "" : $" AUTHORIZATION {authorizer}";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE ROLE {bracketedName}{authClause};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE LOGIN [name] WITH PASSWORD = '…'</c> for a
    /// <c>SqlLogin</c> element, skipping one the server already holds.
    /// </summary>
    /// <remarks>
    /// A login is server-scoped rather than database-scoped, so importing a
    /// second bacpac carrying the same login into one
    /// <see cref="Simulation"/> would otherwise collide. The password is the
    /// generated placeholder DacFx exports — the source's real hash never
    /// leaves the server.
    /// </remarks>
    private static void EmitLogin(XElement element, string? bracketedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(bracketedName))
            throw new InvalidDataException("bacpac: SqlLogin element missing Name attribute.");
        if (PrincipalExists(connection, "sys.server_principals", Unbracket(bracketedName)))
            return;

        var password = ReadStringProperty(element, "Password") ?? Guid.NewGuid().ToString();
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE LOGIN {bracketedName} WITH PASSWORD = '{password.Replace("'", "''", StringComparison.Ordinal)}';";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE USER [name] { FOR LOGIN [login] | WITHOUT LOGIN }</c>
    /// for a <c>SqlUser</c> element. The <c>Login</c> relationship names the
    /// server principal the user maps to; a user with none is a loginless one.
    /// </summary>
    private static void EmitUser(XElement element, string? bracketedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(bracketedName))
            throw new InvalidDataException("bacpac: SqlUser element missing Name attribute.");
        if (PrincipalExists(connection, "sys.database_principals", Unbracket(bracketedName)))
            return;

        var login = ReadSingleReference(element, "Login");
        var loginClause = string.IsNullOrEmpty(login) ? " WITHOUT LOGIN" : $" FOR LOGIN {login}";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE USER {bracketedName}{loginClause};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>ALTER ROLE [role] ADD MEMBER [member]</c> for a
    /// <c>SqlRoleMembership</c> element. The element carries no Name of its
    /// own — both principals arrive as relationships.
    /// </summary>
    private static void EmitRoleMembership(XElement element, DbConnection connection)
    {
        var member = ReadSingleReference(element, "Member")
            ?? throw new InvalidDataException("bacpac: SqlRoleMembership missing Member.");
        var role = ReadSingleReference(element, "Role")
            ?? throw new InvalidDataException("bacpac: SqlRoleMembership missing Role.");

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"ALTER ROLE {role} ADD MEMBER {member};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Whether <paramref name="catalogView"/> already lists a principal named
    /// <paramref name="name"/>.
    /// </summary>
    private static bool PrincipalExists(DbConnection connection, string catalogView, string name)
    {
        using var lookup = connection.CreateCommand();
#pragma warning disable CA2100 // catalogView is one of two literals chosen by the caller; the name is parameterized
        lookup.CommandText = $"SELECT COUNT(*) FROM {catalogView} WHERE name = @n";
#pragma warning restore CA2100
        var nameParam = lookup.CreateParameter();
        nameParam.ParameterName = "@n";
        nameParam.Value = name;
        _ = lookup.Parameters.Add(nameParam);
        return Convert.ToInt32(lookup.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>
    /// Emits <c>GRANT|REVOKE|DENY &lt;perm&gt; [ON &lt;securable&gt;] TO &lt;grantee&gt;</c>
    /// for a <c>SqlPermissionStatement</c> element. The element's
    /// <c>Name</c> attribute encodes three dotted parts in its first
    /// bracketed segment: action (Grant/Revoke/Deny), permission name in
    /// camel-case, and securable scope (Database/Schema/Object/...). The
    /// <c>Grantee</c> relationship carries the principal; for AW + WWI's
    /// emit, both bacpacs ship the two database-scope encryption-key VIEW
    /// grants (<c>VIEW ANY COLUMN ENCRYPTION KEY DEFINITION</c> /
    /// <c>VIEW ANY COLUMN MASTER KEY DEFINITION</c>) targeting the
    /// pre-seeded <c>public</c> role. Schema- / object-scope GRANTs would
    /// route through this same path with the SecuredObject relationship
    /// translated to an <c>ON</c> clause (deferred until a bacpac exercises
    /// that surface).
    /// </summary>
    private static void EmitPermissionStatement(XElement element, string? bracketedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(bracketedName))
            throw new InvalidDataException("bacpac: SqlPermissionStatement element missing Name attribute.");

        // Name format: `[Action.PermissionCamelCase.Scope].[grantee].[grantor]`.
        // Extract the first bracketed segment (Action.Permission.Scope).
        var firstSegmentEnd = bracketedName.IndexOf(']', StringComparison.Ordinal);
        if (!bracketedName.StartsWith('[') || firstSegmentEnd < 0)
            throw new InvalidDataException($"bacpac: SqlPermissionStatement '{bracketedName}' has unexpected name shape.");
        var firstSegment = bracketedName[1..firstSegmentEnd];
        var parts = firstSegment.Split('.');
        if (parts.Length != 3)
            throw new InvalidDataException($"bacpac: SqlPermissionStatement '{bracketedName}' first segment must be Action.Permission.Scope (got {parts.Length} parts).");

        var actionKeyword = parts[0].ToUpperInvariant();
        var permissionText = CamelToSpaceSeparatedUpper(parts[1]);
        // Scope (Database/Schema/Object/...) currently only exercises
        // "Database" in AW + WWI; no ON clause is needed for the database-
        // scope form. Object / schema scope would consult the SecuredObject
        // relationship; deferred until a bacpac exercises it.

        var grantee = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Grantee")
            ?.Elements(Ns + "Entry").Elements(Ns + "References")
            .FirstOrDefault()?.Attribute("Name")?.Value
            ?? throw new InvalidDataException($"bacpac: SqlPermissionStatement '{bracketedName}' has no Grantee relationship.");

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"{actionKeyword} {permissionText} TO {grantee};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Splits a camel-case identifier (<c>ViewAnyColumnEncryptionKeyDefinition</c>)
    /// into space-separated uppercase tokens (<c>VIEW ANY COLUMN ENCRYPTION
    /// KEY DEFINITION</c>) so the simulator's GRANT parser can re-match it
    /// as a multi-word permission name. Inserts a space before every
    /// uppercase letter that's preceded by a lowercase letter; uppercases
    /// the rest as-is.
    /// </summary>
    private static string CamelToSpaceSeparatedUpper(string camel)
    {
        var sb = new System.Text.StringBuilder(camel.Length + 8);
        for (var i = 0; i < camel.Length; i++)
        {
            if (i > 0 && char.IsUpper(camel[i]) && char.IsLower(camel[i - 1]))
                _ = sb.Append(' ');
            _ = sb.Append(char.ToUpperInvariant(camel[i]));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Emits <c>CREATE TABLE [schema].[name] (col1 TYPE …, colN AS (expr), …)</c>
    /// for a <c>SqlTable</c> element. Both <c>SqlSimpleColumn</c> and
    /// <c>SqlComputedColumn</c> entries are translated inline at their model
    /// ordinal so <c>sys.columns.column_id</c> matches the source database —
    /// critical for system-versioned pairs, whose base and history tables must
    /// share identical column ordinals (else SQL Server rejects the exported
    /// bacpac with Msg 13524). A computed expression calling a user function,
    /// which otherwise lands in phase 7, has it made first
    /// (<see cref="EarlyFunctions"/>); where it can't be, or the inline attempt
    /// throws for another reason, the
    /// table is re-created with computed columns stripped and those columns are
    /// registered in <paramref name="deferredComputedTables"/> for phase 8 to
    /// append via <c>ALTER TABLE … ADD col AS (expr)</c> (ordinals then land at
    /// the end for that one table). Constraints (PK / UQ / FK / CHECK / DEFAULT)
    /// arrive as separate top-level Elements; they layer onto the table later
    /// via <c>ALTER TABLE … ADD CONSTRAINT</c>.
    /// </summary>
    private static void EmitTable(XElement element, string? qualifiedName, DbConnection connection, BacpacImportResult result, HashSet<string> deferredComputedTables, EarlyFunctions earlyFunctions, Dictionary<string, XElement?> memoryOptimizedKeys)
    {
        if (string.IsNullOrEmpty(qualifiedName))
            throw new InvalidDataException("bacpac: SqlTable element missing Name attribute.");

        var columnsRelationship = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Columns")
            ?? throw new InvalidDataException($"bacpac: SqlTable '{qualifiedName}' has no Columns relationship.");

        // One entry per real column in model order (computed included), so the
        // alias side-map can be built index-aligned to whichever HeapTable
        // column order the table lands in — inline (model order) or, on
        // fallback, simple-columns-then-computed-appended order.
        var columns = new List<(string Ddl, bool Computed, bool Alias)>();
        string? rowStartLeaf = null;
        string? rowEndLeaf = null;
        foreach (var columnElement in columnsRelationship.Elements(Ns + "Entry").Elements(Ns + "Element"))
        {
            var columnType = columnElement.Attribute("Type")?.Value;
            var columnName = columnElement.Attribute("Name")?.Value;
            // SSS005 disabled: cases are ordered by bacpac processing semantics with
            // per-case explanatory comments, not by name.
#pragma warning disable SSS005
            switch (columnType)
            {
                case "SqlSimpleColumn":
                    columns.Add((TranslateSimpleColumn(columnElement, columnName, result), Computed: false, IsAliasTypedColumn(columnElement)));
                    // Capture the row-start / row-end column leaves so the
                    // table-level PERIOD FOR SYSTEM_TIME clause can name them.
                    // GeneratedAlwaysType only appears on the base side of a
                    // system-versioned pair.
                    var leaf = ExtractColumnLeaf(columnName);
                    if (leaf is not null)
                    {
                        switch (ReadStringProperty(columnElement, "GeneratedAlwaysType"))
                        {
                            case "1": rowStartLeaf = leaf; break;
                            case "2": rowEndLeaf = leaf; break;
                        }
                    }
                    break;
                case "SqlComputedColumn":
                    // Emitted inline at model ordinal; a computed column is never
                    // UDDT-aliased (its type is derived, not declared) and carries
                    // no BCP wire bytes, so its alias slot is always false.
                    var computedDdl = TranslateComputedColumn(columnElement, columnName, result);
                    if (computedDdl is not null)
                        columns.Add((computedDdl, Computed: true, Alias: false));
                    break;
                default:
                    result.AddSkipped(new BacpacSkipped(
                        columnType ?? "<unknown>",
                        columnName,
                        $"Unrecognized column element on '{qualifiedName}'."));
                    break;
            }
#pragma warning restore SSS005
        }

        if (columns.Count == 0)
            throw new InvalidDataException($"bacpac: SqlTable '{qualifiedName}' has no recognized columns.");

        // Append the table-level PERIOD clause when both row-start and row-end
        // markers are present on this table's columns. The simulator's CREATE
        // TABLE validates the columns exist + match generated-always kinds and
        // raises matching errors when they don't. Not a real column — excluded
        // from the alias side-map.
        var periodClause = rowStartLeaf is not null && rowEndLeaf is not null
            ? $"PERIOD FOR SYSTEM_TIME ({rowStartLeaf}, {rowEndLeaf})"
            : null;

        var hasComputed = columns.Exists(c => c.Computed);
        var inlineDdls = new List<string>(columns.Select(c => c.Ddl));
        if (periodClause is not null)
            inlineDdls.Add(periodClause);
        // A memory-optimized table carries its primary key and its options
        // from the start (see docs/memory-optimized.md).
        var options = "";
        if (memoryOptimizedKeys.TryGetValue(qualifiedName, out var memoryOptimizedKey))
        {
            if (memoryOptimizedKey is not null)
                inlineDdls.Add(KeyConstraintClause(memoryOptimizedKey, memoryOptimizedKey.Attribute("Name")?.Value, isPrimary: true));
            options = ReadStringProperty(element, "Durability") == "1"
                ? " WITH (MEMORY_OPTIMIZED = ON, DURABILITY = SCHEMA_ONLY)"
                : " WITH (MEMORY_OPTIMIZED = ON)";
        }

        // The model names the LOB filegroup for a table holding a LOB column;
        // the stripped retry below may have dropped the only one, so only
        // these attempts place it.
        void CreateInline() => ExecuteCreateTable(qualifiedName, inlineDdls, connection, options.Length > 0 ? options : PlacementClause(element, partitionedOnly: true) + TextImageClause(element));
        try
        {
            try
            {
                CreateInline();
            }
            catch (SimulatedSqlException) when (hasComputed)
            {
                if (!earlyFunctions.Make(columnsRelationship, connection, result))
                    throw;
                CreateInline();
            }
            // Inline succeeded: HeapTable.Columns is in model order, so the
            // alias side-map keeps a slot per model column (computed slots are
            // false and never read — BCP filters computed columns out before
            // the alias lookup).
            result.TableColumnIsAlias[qualifiedName] = [.. columns.Select(c => c.Alias)];
        }
        catch (Exception ex) when (hasComputed && ex is not OutOfMemoryException and not StackOverflowException)
        {
            // A computed expression reads a function that can't be made ahead
            // of the tables (or otherwise doesn't parse in the column list).
            // Re-create with
            // computed columns stripped and defer them to phase 8, which runs
            // after functions land. A second failure here is a genuine table
            // error and propagates to the resilient-loader "Load failed" path.
            var strippedDdls = new List<string>(columns.Where(c => !c.Computed).Select(c => c.Ddl));
            if (periodClause is not null)
                strippedDdls.Add(periodClause);
            ExecuteCreateTable(qualifiedName, strippedDdls, connection, PlacementClause(element, partitionedOnly: true));
            _ = deferredComputedTables.Add(qualifiedName);
            // Computed columns land at the end of HeapTable.Columns in phase 8,
            // so the alias side-map is simple-columns-only, index-aligned to the
            // simple-column prefix of HeapTable.Columns.
            result.TableColumnIsAlias[qualifiedName] = [.. columns.Where(c => !c.Computed).Select(c => c.Alias)];
        }

        // DacFx writes the LOB placement options as table properties, and the
        // first decides where a short (max) value is stored, so both are set
        // here, ahead of the rows.
        if (ReadBoolProperty(element, "IsLargeValueTypesOutOfRow", defaultValue: false))
            ExecuteTableOption(qualifiedName, "large value types out of row", "1", connection);
        if (ReadStringProperty(element, "TextInRowSize") is { } textInRowSize)
            ExecuteTableOption(qualifiedName, "text in row", textInRowSize, connection);
    }

    /// <summary>
    /// The model's scalar functions by name, and those already made for a
    /// computed column calling them.
    /// </summary>
    private sealed class EarlyFunctions(List<XElement> elements)
    {
        private readonly Dictionary<string, XElement> functions = elements
            .Where(static element => element.Attribute("Type")?.Value == "SqlScalarFunction" && element.Attribute("Name") is not null)
            .ToDictionary(static element => element.Attribute("Name")!.Value, StringComparer.OrdinalIgnoreCase);

        public readonly HashSet<XElement> Made = [];

        /// <summary>
        /// Makes each function the computed columns under <paramref name="columns"/>
        /// depend on, answering whether any was tried. One bound to a table that
        /// doesn't exist yet stays for its own phase.
        /// </summary>
        public bool Make(XElement columns, DbConnection connection, BacpacImportResult result)
        {
            var made = false;
            var refused = new List<XElement>();
            foreach (var reference in columns.Descendants(Ns + "Relationship")
                .Where(static relationship => relationship.Attribute("Name")?.Value == "ExpressionDependencies")
                .Descendants(Ns + "References"))
            {
                if (reference.Attribute("Name")?.Value is not { } name || !this.functions.TryGetValue(name, out var function) || !this.Made.Add(function))
                    continue;
                EmitProgrammableObject(function, name, connection, result, "SqlScalarFunction", "BodyScript", refused);
                made = true;
            }
            this.Made.ExceptWith(refused);
            return made;
        }
    }

    private static void ExecuteTableOption(string qualifiedName, string option, string value, DbConnection connection)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"EXEC sp_tableoption N'{qualifiedName.Replace("'", "''", StringComparison.Ordinal)}', '{option}', '{value.Replace("'", "''", StringComparison.Ordinal)}';";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    private static void ExecuteCreateTable(string qualifiedName, List<string> columnDdls, DbConnection connection, string placement)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE TABLE {qualifiedName} ({string.Join(", ", columnDdls)}){placement};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Extracts the bracketed column leaf from a 3-part qualified column
    /// name (<c>[schema].[table].[column]</c>) — used in CREATE TABLE
    /// column-list positions where the simulator's parser expects a bare
    /// identifier reference.
    /// </summary>
    private static string? ExtractColumnLeaf(string? qualifiedColumnName) =>
        string.IsNullOrEmpty(qualifiedColumnName) ? null : Leaf(qualifiedColumnName);

    /// <summary>
    /// Returns true when the column's type-reference is a UDDT alias (e.g.
    /// <c>[dbo].[Flag]</c>) rather than a built-in (<c>[int]</c> with
    /// <c>ExternalSource="BuiltIns"</c>). UDDT-aliased columns use a
    /// 1-byte-prefix wire format in BCP regardless of nullability — see
    /// <see cref="BacpacImportResult.TableColumnIsAlias"/>.
    /// </summary>
    private static bool IsAliasTypedColumn(XElement columnElement) =>
        TypeReference(columnElement) is { } typeRef && typeRef.Attribute("ExternalSource")?.Value != "BuiltIns";

    private static bool IsSysname(XElement columnElement) =>
        TypeReference(columnElement) is { } typeRef && typeRef.Attribute("ExternalSource")?.Value == "BuiltIns" && typeRef.Attribute("Name")?.Value == "[sys].[sysname]";

    /// <summary>The type a column's specifier names, or null for a column without a plain one.</summary>
    private static XElement? TypeReference(XElement columnElement) =>
        columnElement.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "TypeSpecifier")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .FirstOrDefault(e => e.Attribute("Type")?.Value is "SqlTypeSpecifier")
            ?.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Type")
            ?.Elements(Ns + "Entry").Elements(Ns + "References").FirstOrDefault();

    /// <summary>
    /// Builds the per-column DDL fragment for a single <c>SqlSimpleColumn</c>
    /// element. Output shape:
    /// <c>[col] type[(args)] [COLLATE c] [MASKED WITH (FUNCTION = …)] [IDENTITY(seed, increment) [NOT FOR REPLICATION]] [ROWGUIDCOL] [NULL|NOT NULL]</c>.
    /// IDENTITY defaults to (1,1) and appends NOT FOR REPLICATION when
    /// <c>IdentityIsNotForReplication=True</c>; ROWGUIDCOL only emits when
    /// <c>IsRowGuidColumn=True</c>; the explicit NULL/NOT NULL marker comes
    /// from <c>IsNullable</c>.
    /// </summary>
    /// <remarks>
    /// <paramref name="nullableByDefault"/> says what an absent
    /// <c>IsNullable</c> property means. DacFx writes the
    /// property only when it differs from the element kind's own default, and
    /// the two kinds disagree: a <c>SqlSimpleColumn</c> omits it for a
    /// <em>nullable</em> column and writes <c>IsNullable="False"</c> for
    /// NOT NULL, while a <c>SqlTableTypeSimpleColumn</c> omits it for a
    /// <em>NOT NULL</em> column and writes <c>IsNullable="True"</c> for
    /// nullable (verified by diffing a model's table-type columns against the
    /// same model imported by DacFx). Reading a table type on the column
    /// default silently makes every one of its NOT NULL columns nullable.
    /// </remarks>
    private static string TranslateSimpleColumn(XElement columnElement, string? qualifiedColumnName, BacpacImportResult result, bool nullableByDefault = true)
    {
        if (string.IsNullOrEmpty(qualifiedColumnName))
            throw new InvalidDataException("bacpac: SqlSimpleColumn missing Name attribute.");

        // Name shape: [schema].[table].[column] — take the trailing bracketed
        // segment as the column leaf.
        var columnLeaf = Leaf(qualifiedColumnName);

        // Capture explicit-or-absent for IsNullable: absent means "inherit
        // the column-type's default". For builtins that's NULL (ANSI default);
        // for alias types it's the alias's stored IsNullable. Omitting the
        // marker entirely lets the simulator's resolver pick the right
        // default through both paths. This matters for columns like
        // SalesOrderHeader.OnlineOrderFlag which uses the dbo.Flag alias
        // (NOT NULL default) — emitting "NULL" explicitly would override
        // the alias and cause BCP NULL-marker misalignment downstream.
        // sysname's own default is NOT NULL, which isn't the column's.
        var isNullableExplicit = ReadStringProperty(columnElement, "IsNullable") is not null || IsSysname(columnElement);
        var isNullable = ReadBoolProperty(columnElement, "IsNullable", nullableByDefault);
        var isIdentity = ReadBoolProperty(columnElement, "IsIdentity", defaultValue: false);
        var isRowGuid = ReadBoolProperty(columnElement, "IsRowGuidColumn", defaultValue: false);
        var identityNotForReplication = ReadBoolProperty(columnElement, "IdentityIsNotForReplication", defaultValue: false);
        var identitySeed = ReadStringProperty(columnElement, "IdentitySeed");
        var identityIncrement = ReadStringProperty(columnElement, "IdentityIncrement");

        var typeSpec = columnElement.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "TypeSpecifier")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .FirstOrDefault(e => e.Attribute("Type")?.Value is "SqlTypeSpecifier" or "SqlXmlTypeSpecifier" or "SqlVectorTypeSpecifier")
            ?? throw new InvalidDataException($"bacpac: column '{qualifiedColumnName}' missing TypeSpecifier.");

        var typeDdl = TranslateTypeSpecifier(typeSpec);

        var identityClause = isIdentity
            ? $" IDENTITY({identitySeed ?? "1"}, {identityIncrement ?? "1"}){(identityNotForReplication ? " NOT FOR REPLICATION" : "")}"
            : "";

        // GENERATED ALWAYS AS ROW START / END marker: temporal period columns
        // on the base side of a system-versioned table. History tables carry
        // the same column shape minus this marker (they receive materialized
        // values rather than auto-generated ones).
        // 1 = ROW START, 2 = ROW END (DACFx-emitted constant).
        var generatedAlwaysType = ReadStringProperty(columnElement, "GeneratedAlwaysType");
        var generatedClause = generatedAlwaysType switch
        {
            "1" => " GENERATED ALWAYS AS ROW START",
            "2" => " GENERATED ALWAYS AS ROW END",
            _ => "",
        };
        // ROWGUIDCOL is metadata-only — it flags which uniqueidentifier column
        // the $ROWGUID pseudo-column resolves to. The simulator round-trips it
        // through sys.columns.is_rowguidcol; emit the clause so a re-export
        // re-emits IsRowGuidColumn=True.
        var rowGuidClause = isRowGuid ? " ROWGUIDCOL" : "";
        // Per-column COLLATE override — emitted only when on the whitelist.
        // An unrecognized name lands on Warnings; the simulator's parser
        // would reject it otherwise (the loader's best-effort contract
        // prefers a partial column over an aborted table load).
        var collateClause = "";
        var columnCollation = ReadStringProperty(columnElement, "Collation");
        if (columnCollation is not null)
        {
            if (Collation.IsRecognized(columnCollation))
                collateClause = $" COLLATE {columnCollation}";
            else
                result.AddWarning($"Column '{qualifiedColumnName}' declares COLLATE '{columnCollation}' which isn't recognized — clause dropped, column inherits the database default.");
        }
        // An absent property still needs a marker when the element kind's
        // default is NOT NULL — T-SQL's own default is nullable, so leaving it
        // off would flip the column. Absent-and-nullable stays unmarked, which
        // is what lets a UDDT-aliased column inherit the alias's nullability
        // rather than have an explicit NULL override it.
        var nullability = isNullableExplicit || !isNullable ? (isNullable ? " NULL" : " NOT NULL") : "";
        // A Dynamic Data Masking column carries its mask as MaskingFunction.
        var maskingClause = ReadStringProperty(columnElement, "MaskingFunction") is { } maskingFunction
            ? $" MASKED WITH (FUNCTION = '{maskingFunction.Replace("'", "''", StringComparison.Ordinal)}')"
            : "";
        return $"{columnLeaf} {typeDdl}{collateClause}{maskingClause}{identityClause}{rowGuidClause}{generatedClause}{nullability}";
    }

    /// <summary>
    /// Translates a <c>SqlTypeSpecifier</c> element to its T-SQL surface form.
    /// Handles bracketed built-ins (<c>[int]</c> / <c>[sys].[sysname]</c> /
    /// <c>[sys].[hierarchyid]</c>), user-defined alias types
    /// (<c>[dbo].[Name]</c>), and the four argument shapes: <c>Length</c>,
    /// <c>IsMax</c>, <c>Precision</c> alone, <c>Precision+Scale</c>, and
    /// <c>Scale</c> alone (datetime2 / time / datetimeoffset).
    /// </summary>
    private static string TranslateTypeSpecifier(XElement typeSpec)
    {
        var typeRef = typeSpec.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Type")
            ?.Elements(Ns + "Entry").Elements(Ns + "References").FirstOrDefault()
            ?? throw new InvalidDataException("bacpac: TypeSpecifier missing Type reference.");

        var typeName = typeRef.Attribute("Name")?.Value
            ?? throw new InvalidDataException("bacpac: Type reference missing Name attribute.");
        var isBuiltin = typeRef.Attribute("ExternalSource")?.Value == "BuiltIns";

        // Normalize the name into the form a CREATE TABLE column-type position
        // can use. Built-ins drop their brackets and any [sys]. prefix so
        // hierarchyid / sysname / etc. reach the parser as bare identifiers;
        // user-defined alias types keep their bracketed 2-part shape so the
        // simulator's Schema.AliasTypes lookup runs through the qualified path.
        var renderedTypeName = isBuiltin ? NormalizeBuiltinName(typeName) : typeName;

        // Typed-xml column: a SqlXmlTypeSpecifier carries an XmlSchemaCollection
        // relationship naming the [schema].[collection] the xml value is bound
        // to. Emit xml([schema].[collection]) so the column records the binding
        // (surfaced through sys.columns.xml_collection_id) — the collection was
        // created in phase 1, ahead of this table. Only the default CONTENT
        // facet is handled: AW carries no XmlStyle/DOCUMENT property (probe:
        // zero occurrences), so a DOCUMENT facet would need a separate property
        // read and CONTENT/DOCUMENT emission here.
        var xmlCollectionRef = ReadSingleReference(typeSpec, "XmlSchemaCollection");
        if (xmlCollectionRef is not null)
            return $"{renderedTypeName}({xmlCollectionRef})";

        // A vector column's SqlVectorTypeSpecifier carries its Dimension, and
        // BaseType 1 for float16, absent for the default float32 (verified
        // against a sqlpackage 170.4 export of SQL Server 2025).
        if (typeSpec.Attribute("Type")?.Value == "SqlVectorTypeSpecifier")
        {
            var dimension = ReadStringProperty(typeSpec, "Dimension")
                ?? throw new InvalidDataException("bacpac: SqlVectorTypeSpecifier missing Dimension.");
            return ReadStringProperty(typeSpec, "BaseType") == "1" ? $"{renderedTypeName}({dimension}, float16)" : $"{renderedTypeName}({dimension})";
        }

        var isMax = ReadBoolProperty(typeSpec, "IsMax", defaultValue: false);
        var length = ReadStringProperty(typeSpec, "Length");
        var precision = ReadStringProperty(typeSpec, "Precision");
        var scale = ReadStringProperty(typeSpec, "Scale");

        // Argument-shape cascade: IsMax wins, then Length, then
        // Precision[+Scale], then Scale (datetime2 / time / datetimeoffset),
        // then bare type. The simulator's parser accepts the trailing-paren
        // shape verbatim.
        return (isMax, length, precision, scale) switch
        {
            (true, _, _, _) => $"{renderedTypeName}(MAX)",
            (_, not null, _, _) => $"{renderedTypeName}({length})",
            (_, _, not null, not null) => string.Create(CultureInfo.InvariantCulture, $"{renderedTypeName}({precision}, {scale})"),
            (_, _, not null, _) => $"{renderedTypeName}({precision})",
            (_, _, _, not null) => $"{renderedTypeName}({scale})",
            _ => renderedTypeName,
        };
    }

    /// <summary>
    /// Strips the brackets and any <c>[sys].</c> qualifier from a built-in
    /// type reference. <c>[int]</c> → <c>int</c>, <c>[sys].[hierarchyid]</c>
    /// → <c>hierarchyid</c>, <c>[sys].[sysname]</c> → <c>sysname</c>. The
    /// returned bare name is what the simulator's parser sees in a column /
    /// parameter type position.
    /// </summary>
    private static string NormalizeBuiltinName(string bracketedName)
    {
        var lastDot = bracketedName.LastIndexOf('.');
        var lastSegment = lastDot < 0 ? bracketedName : bracketedName[(lastDot + 1)..];
        return lastSegment.Trim('[', ']');
    }

    private static bool ReadBoolProperty(XElement element, string name, bool defaultValue) =>
        ReadStringProperty(element, name) is { } value ? IsTrue(value) : defaultValue;

    private static string? ReadStringProperty(XElement element, string name) =>
        element.Elements(Ns + "Property")
            .FirstOrDefault(p => p.Attribute("Name")?.Value == name)
            ?.Attribute("Value")?.Value;

    /// <summary>
    /// Reads the body of <c>&lt;Property Name=X&gt;&lt;Value&gt;[CDATA[…]]&lt;/Value&gt;&lt;/Property&gt;</c>
    /// — used for CDATA-wrapped raw T-SQL bodies (CHECK / DEFAULT expression
    /// scripts, view / procedure / function bodies).
    /// </summary>
    private static string? ReadScriptProperty(XElement element, string name) =>
        element.Elements(Ns + "Property")
            .FirstOrDefault(p => p.Attribute("Name")?.Value == name)
            ?.Element(Ns + "Value")?.Value;

    /// <summary>
    /// Resolves a <c>&lt;Relationship Name=X&gt;&lt;Entry&gt;&lt;References Name="…" /&gt;&lt;/Entry&gt;&lt;/Relationship&gt;</c>
    /// chain to the single target Name attribute. Returns null when the
    /// relationship is absent.
    /// </summary>
    private static string? ReadSingleReference(XElement element, string relationshipName) =>
        element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == relationshipName)
            ?.Elements(Ns + "Entry").Elements(Ns + "References").FirstOrDefault()
            ?.Attribute("Name")?.Value;

    /// <summary>
    /// Resolves a relationship containing 1 or more
    /// <c>&lt;Entry&gt;&lt;References Name="…" /&gt;&lt;/Entry&gt;</c> children
    /// to their Name attributes in document order. Empty list when absent.
    /// </summary>
    private static List<string> ReadMultipleReferences(XElement element, string relationshipName) =>
        [.. element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == relationshipName)
            ?.Elements(Ns + "Entry").Elements(Ns + "References")
            .Select(r => r.Attribute("Name")?.Value)
            .OfType<string>()
            ?? []];

    /// <summary>
    /// Extracts the bracketed leaf of a 1/2/3/4-part qualified name.
    /// <c>[s].[t].[c]</c> → <c>[c]</c>, <c>[s].[t]</c> → <c>[t]</c>,
    /// <c>[t]</c> → <c>[t]</c>.
    /// </summary>
    /// <remarks>
    /// The split has to ignore dots <em>inside</em> a bracketed segment: an
    /// identifier may legally contain one, and real schemas do it constantly
    /// (Entity Framework's own migration history table carries
    /// <c>[dbo].[PK_dbo.__MigrationHistory]</c>). Splitting on the last raw
    /// dot returns the fragment <c>__MigrationHistory]</c>, which lands as a
    /// syntax error at the stray bracket rather than as anything diagnosable.
    /// A closing bracket is escaped by doubling, so a <c>]]</c> pair keeps the
    /// segment open.
    /// </remarks>
    private static string Leaf(string qualifiedName)
    {
        var lastSeparator = -1;
        var inBrackets = false;
        for (var i = 0; i < qualifiedName.Length; i++)
        {
            var c = qualifiedName[i];
            if (c == '[')
            {
                inBrackets = true;
            }
            else if (c == ']' && inBrackets)
            {
                // "]]" is an escaped literal bracket, not the segment's end.
                if (i + 1 < qualifiedName.Length && qualifiedName[i + 1] == ']')
                    i++;
                else
                    inBrackets = false;
            }
            else if (c == '.' && !inBrackets)
            {
                lastSeparator = i;
            }
        }
        return lastSeparator < 0 ? qualifiedName : qualifiedName[(lastSeparator + 1)..];
    }

    /// <summary>
    /// Reads one <c>SqlIndexedColumnSpecification</c> to the key-list form the
    /// CREATE parser wants — the column's bracketed leaf plus <c>DESC</c> when
    /// the spec carries <c>IsAscending=False</c>. Null when the spec names no
    /// column.
    /// </summary>
    /// <remarks>
    /// Direction is per key column and defaults to ascending, so the property
    /// only appears on descending keys. Dropping it silently reverses the
    /// order the index delivers, which is invisible until a query relies on
    /// the index for ORDER BY elimination.
    /// </remarks>
    private static string? ReadIndexedColumn(XElement specification)
    {
        var column = ReadSingleReference(specification, "Column");
        if (column is null)
            return null;
        return ReadBoolProperty(specification, "IsAscending", defaultValue: true)
            ? Leaf(column)
            : Leaf(column) + " DESC";
    }

    /// <summary>
    /// Emits <c>ALTER TABLE table ADD CONSTRAINT name PRIMARY KEY | UNIQUE [CLUSTERED|NONCLUSTERED] (cols)</c>.
    /// <c>SqlUniqueConstraint</c> may carry no Name attribute (the
    /// auto-generated name shows up in a <c>SqlInlineConstraintAnnotation</c>
    /// sibling) — in that case the loader drops the <c>CONSTRAINT name</c>
    /// segment and lets the simulator allocate one. PK defaults to CLUSTERED
    /// unless <c>IsClustered=False</c>; UQ defaults to NONCLUSTERED.
    /// </summary>
    private static void EmitKeyConstraint(XElement element, string? constraintName, DbConnection connection, bool isPrimary)
    {
        var definingTable = ReadSingleReference(element, "DefiningTable")
            ?? throw new InvalidDataException($"bacpac: {(isPrimary ? "SqlPrimaryKeyConstraint" : "SqlUniqueConstraint")} missing DefiningTable.");
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"ALTER TABLE {definingTable} ADD {KeyConstraintClause(element, constraintName, isPrimary)};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// The <c>[CONSTRAINT name] PRIMARY KEY | UNIQUE [CLUSTERED | NONCLUSTERED
    /// [HASH]] (cols) [WITH (BUCKET_COUNT = n)] [ON …]</c> clause of a key
    /// constraint element, for <c>ALTER TABLE … ADD</c> or a memory-optimized
    /// table's <c>CREATE TABLE</c>.
    /// </summary>
    private static string KeyConstraintClause(XElement element, string? constraintName, bool isPrimary)
    {
        var definingTable = ReadSingleReference(element, "DefiningTable");
        var columnRefs = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "ColumnSpecifications")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .Select(ReadIndexedColumn)
            .OfType<string>()
            .ToList()
            ?? throw new InvalidDataException($"bacpac: {(isPrimary ? "PK" : "UQ")} on '{definingTable}' missing ColumnSpecifications.");
        var columnLeaves = string.Join(", ", columnRefs);

        // UQ defaults to NONCLUSTERED, PK to CLUSTERED. IsClustered=False
        // flips PK to NONCLUSTERED; True flips UQ to CLUSTERED (rare).
        var isClustered = ReadBoolProperty(element, "IsClustered", defaultValue: isPrimary);
        var clusteringClause = isClustered ? " CLUSTERED" : " NONCLUSTERED";
        var kind = isPrimary ? "PRIMARY KEY" : "UNIQUE";
        // Constraint names arrive 2-part qualified ([schema].[name]); ALTER
        // TABLE ADD CONSTRAINT expects the unqualified leaf — the constraint
        // lives in its DefiningTable's schema by default.
        var constraintPrefix = string.IsNullOrEmpty(constraintName) ? "" : $"CONSTRAINT {Leaf(constraintName)} ";
        var bucketCount = ReadStringProperty(element, "BucketCount");
        var hashClause = bucketCount is null ? "" : " HASH";
        var bucketClause = bucketCount is null ? "" : $" WITH (BUCKET_COUNT = {bucketCount})";
        return $"{constraintPrefix}{kind}{clusteringClause}{hashClause} ({columnLeaves}){bucketClause}{PlacementClause(element, partitionedOnly: false)}";
    }

    /// <summary>
    /// The memory-optimized tables of a model (<c>IsMemoryOptimized</c>), each
    /// with the primary key element it is created with, null when it has none.
    /// </summary>
    private static Dictionary<string, XElement?> MemoryOptimizedPrimaryKeys(List<XElement> elements)
    {
        var keys = new Dictionary<string, XElement?>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in elements)
        {
            if (element.Attribute("Type")?.Value == "SqlTable" && element.Attribute("Name")?.Value is { } name && ReadBoolProperty(element, "IsMemoryOptimized", defaultValue: false))
                keys[name] = null;
        }
        if (keys.Count == 0)
            return keys;
        foreach (var element in elements)
        {
            if (element.Attribute("Type")?.Value == "SqlPrimaryKeyConstraint" && ReadSingleReference(element, "DefiningTable") is { } table && keys.ContainsKey(table))
                keys[table] = element;
        }
        return keys;
    }

    /// <summary>
    /// Emits <c>ALTER TABLE child ADD CONSTRAINT name FOREIGN KEY (cols) REFERENCES parent (cols) [ON DELETE …] [ON UPDATE …]</c>.
    /// OnDeleteAction / OnUpdateAction property values use the DACFx enum:
    /// 0 = NO ACTION (default — clause omitted), 1 = CASCADE, 2 = SET NULL,
    /// 3 = SET DEFAULT. The simulator's CREATE TABLE / ALTER TABLE FK parser
    /// already ships all four referential actions per
    /// <c>docs/foreign-keys.md</c>.
    /// </summary>
    private static void EmitForeignKeyConstraint(XElement element, string? constraintName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(constraintName))
            throw new InvalidDataException("bacpac: SqlForeignKeyConstraint missing Name attribute.");

        var definingTable = ReadSingleReference(element, "DefiningTable")
            ?? throw new InvalidDataException($"bacpac: FK '{constraintName}' missing DefiningTable.");
        var foreignTable = ReadSingleReference(element, "ForeignTable")
            ?? throw new InvalidDataException($"bacpac: FK '{constraintName}' missing ForeignTable.");
        var childCols = ReadMultipleReferences(element, "Columns");
        var parentCols = ReadMultipleReferences(element, "ForeignColumns");
        if (childCols.Count == 0 || parentCols.Count == 0 || childCols.Count != parentCols.Count)
            throw new InvalidDataException($"bacpac: FK '{constraintName}' has mismatched / missing column relationships.");

        var childList = string.Join(", ", childCols.Select(Leaf));
        var parentList = string.Join(", ", parentCols.Select(Leaf));
        var deleteAction = TranslateReferentialAction(ReadStringProperty(element, "OnDeleteAction"));
        var updateAction = TranslateReferentialAction(ReadStringProperty(element, "OnUpdateAction"));
        var deleteClause = deleteAction is null ? "" : $" ON DELETE {deleteAction}";
        var updateClause = updateAction is null ? "" : $" ON UPDATE {updateAction}";
        var withClause = HasAnnotation(element, IsNotTrustedAnnotation) ? "WITH NOCHECK " : "";
        var replicationClause = ReadBoolProperty(element, "IsNotForReplication", defaultValue: false) ? " NOT FOR REPLICATION" : "";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"ALTER TABLE {definingTable} {withClause}ADD CONSTRAINT {Leaf(constraintName)} FOREIGN KEY ({childList}) REFERENCES {foreignTable} ({parentList}){deleteClause}{updateClause}{replicationClause};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Maps DACFx's <c>OnDeleteAction</c> / <c>OnUpdateAction</c> integer enum
    /// to the T-SQL surface form. Returns null for NO ACTION (the default —
    /// no <c>ON DELETE</c> / <c>ON UPDATE</c> clause emitted).
    /// </summary>
    private static string? TranslateReferentialAction(string? value) => value switch
    {
        null or "0" => null,
        "1" => "CASCADE",
        "2" => "SET NULL",
        "3" => "SET DEFAULT",
        _ => null,
    };

    /// <summary>
    /// Emits <c>ALTER TABLE table [WITH NOCHECK] ADD CONSTRAINT name CHECK [NOT FOR REPLICATION] (raw_expression)</c>.
    /// The CheckExpressionScript property body is raw T-SQL — feeds directly
    /// to the simulator's CHECK parser.
    /// </summary>
    private static void EmitCheckConstraint(XElement element, string? constraintName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(constraintName))
            throw new InvalidDataException("bacpac: SqlCheckConstraint missing Name attribute.");
        var definingTable = ReadSingleReference(element, "DefiningTable")
            ?? throw new InvalidDataException($"bacpac: CHECK '{constraintName}' missing DefiningTable.");
        var script = ReadScriptProperty(element, "CheckExpressionScript")
            ?? throw new InvalidDataException($"bacpac: CHECK '{constraintName}' missing CheckExpressionScript.");
        var withClause = HasAnnotation(element, IsNotTrustedAnnotation) ? "WITH NOCHECK " : "";
        var replicationClause = ReadBoolProperty(element, "IsNotForReplication", defaultValue: false) ? "NOT FOR REPLICATION " : "";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"ALTER TABLE {definingTable} {withClause}ADD CONSTRAINT {Leaf(constraintName)} CHECK {replicationClause}({script});";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// The annotation DacFx stamps on a constraint whose <c>is_not_trusted</c>
    /// is set — a bare presence marker carrying no value.
    /// </summary>
    private const string IsNotTrustedAnnotation = "IsNotTrustedPropertyAnnotation";

    /// <summary>
    /// Whether the element carries the named annotation. Trust state rides an
    /// <c>&lt;Annotation&gt;</c> rather than a <c>&lt;Property&gt;</c>, so a
    /// property-only read misses it and every constraint lands trusted.
    /// </summary>
    private static bool HasAnnotation(XElement element, string annotationType) =>
        element.Elements(Ns + "Annotation").Any(a => a.Attribute("Type")?.Value == annotationType);

    /// <summary>
    /// The constraint name carried on a <c>SqlInlineConstraintAnnotation</c>,
    /// which is where a constraint written inline in its table's DDL keeps the
    /// server-generated name it was given. Null when the element has no such
    /// annotation.
    /// </summary>
    private static string? ReadInlineConstraintName(XElement element) =>
        element.Elements(Ns + "Annotation")
            .FirstOrDefault(a => a.Attribute("Type")?.Value == "SqlInlineConstraintAnnotation")
            ?.Attribute("Name")?.Value;

    /// <summary>
    /// Builds the inline computed-column DDL fragment <c>[col] AS (expr)</c>
    /// for a <c>SqlComputedColumn</c> element. The <c>ExpressionScript</c> body
    /// arrives parenthesized already (DACFx emits e.g.
    /// <c>(concat([X],N' ',[Y]))</c>), so it's used verbatim. A
    /// <c>PERSISTED</c> (or <c>PERSISTED NOT NULL</c>) suffix is appended when
    /// the model's <c>IsPersisted</c> property is set — otherwise DacFx's
    /// re-export loses the flag (<c>sys.computed_columns.is_persisted</c> would
    /// read 0 and the re-emitted <c>SqlComputedColumn</c> drops
    /// <c>IsPersisted=True</c>). Returns null (recording a skip) when the
    /// expression is absent.
    /// </summary>
    private static string? TranslateComputedColumn(XElement columnElement, string? columnName, BacpacImportResult result)
    {
        if (string.IsNullOrEmpty(columnName))
            throw new InvalidDataException("bacpac: SqlComputedColumn missing Name attribute.");
        var columnLeaf = columnName[(columnName.LastIndexOf('.') + 1)..];
        var expression = ReadScriptProperty(columnElement, "ExpressionScript");
        if (string.IsNullOrEmpty(expression))
        {
            result.AddSkipped(new BacpacSkipped("SqlComputedColumn", columnName, "Missing ExpressionScript property."));
            return null;
        }
        return $"{columnLeaf} AS {expression}{ComputedPersistedSuffix(columnElement)}";
    }

    /// <summary>
    /// Returns the DDL suffix for a computed column's persistence:
    /// <c>" PERSISTED NOT NULL"</c> when the model marks it persisted and
    /// non-nullable (<c>IsPersisted=True</c>, <c>IsPersistedNullable=False</c>),
    /// <c>" PERSISTED"</c> when persisted and nullable, or empty otherwise. The
    /// simulator's parser defaults a bare <c>PERSISTED</c> computed column to
    /// nullable (it doesn't infer nullability from the expression), so the
    /// explicit <c>NOT NULL</c> is required to make
    /// <c>sys.computed_columns.is_nullable</c> match the source model.
    /// </summary>
    private static string ComputedPersistedSuffix(XElement columnElement) =>
        !ReadBoolProperty(columnElement, "IsPersisted", false) ? string.Empty
        : ReadBoolProperty(columnElement, "IsPersistedNullable", true) ? " PERSISTED"
        : " PERSISTED NOT NULL";

    /// <summary>
    /// Emits <c>ALTER TABLE base SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = name))</c>
    /// for each base SqlTable element that carries the
    /// <c>TemporalSystemVersioningHistoryTable</c> relationship. Element
    /// ordering doesn't matter at this phase — both endpoints are guaranteed
    /// to exist (phase 2) and constraints have layered (phase 3/4). Tables
    /// without the relationship are ignored. The history reference uses
    /// DACFx's bracketed <c>[schema].[name]</c> form, which the simulator's
    /// object-name parser accepts as-is.
    /// </summary>
    private static void EmitDeferredSystemVersioning(XElement tableElement, string? qualifiedName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(qualifiedName))
            return;
        var historyRel = tableElement.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "TemporalSystemVersioningHistoryTable");
        if (historyRel is null)
            return;
        var historyName = historyRel.Elements(Ns + "Entry").Elements(Ns + "References")
            .FirstOrDefault()?.Attribute("Name")?.Value;
        if (string.IsNullOrEmpty(historyName))
            return;

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"ALTER TABLE {qualifiedName} SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = {historyName}));";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Phase 8 walker: re-visits each <c>SqlTable</c> element and emits
    /// <c>ALTER TABLE [schema].[table] ADD [col] AS (expr) [PERSISTED]</c>
    /// for every <c>SqlComputedColumn</c> entry the original table-creation
    /// pass (phase 2) deferred. Running after phase 7 means UDFs referenced
    /// in the computed expression already exist; CREATE TABLE's column-list
    /// parser was the constraint that forced the deferral. The
    /// <c>ExpressionScript</c> body arrives parenthesized already (DACFx
    /// emits e.g. <c>(concat([X],N' ',[Y]))</c>), so the loader emits it
    /// verbatim without re-wrapping. <c>IsPersisted</c> picks the optional
    /// PERSISTED marker.
    /// </summary>
    private static void EmitDeferredComputedColumns(XElement tableElement, DbConnection connection, BacpacImportResult result, HashSet<string> deferredComputedTables)
    {
        var tableName = tableElement.Attribute("Name")?.Value;
        if (string.IsNullOrEmpty(tableName))
            return;
        // Only tables whose inline computed-column emission failed in phase 2
        // (a forward UDF reference) land here — every other table already
        // carries its computed columns at their true model ordinal.
        if (!deferredComputedTables.Contains(tableName))
            return;
        var columnsRel = tableElement.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Columns");
        if (columnsRel is null)
            return;
        foreach (var col in columnsRel.Elements(Ns + "Entry").Elements(Ns + "Element"))
        {
            if (col.Attribute("Type")?.Value != "SqlComputedColumn")
                continue;
            var columnName = col.Attribute("Name")?.Value;
            if (string.IsNullOrEmpty(columnName))
                continue;
            var columnLeaf = columnName[(columnName.LastIndexOf('.') + 1)..];
            var expression = ReadScriptProperty(col, "ExpressionScript");
            if (string.IsNullOrEmpty(expression))
            {
                result.AddSkipped(new BacpacSkipped("SqlComputedColumn", columnName, "Missing ExpressionScript property."));
                continue;
            }
            // PERSISTED survives to the catalog so DacFx re-export carries
            // IsPersisted. This deferred path only fires for tables whose
            // computed column forward-references a UDF (AW's
            // Sales.Customer.AccountNumber — non-persisted); the persisted WWI
            // columns land on the inline path. The BCP loader computes any
            // persisted computed column's value on load (it's not in the BCP
            // wire), so a PERSISTED marker here still yields correct storage.
            try
            {
                using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
                command.CommandText = $"ALTER TABLE {tableName} ADD {columnLeaf} AS {expression}{ComputedPersistedSuffix(col)};";
#pragma warning restore CA2100
                _ = command.ExecuteNonQuery();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
            {
                // Use "Deferred:" prefix rather than "Load failed:" so the
                // resilient-loader AW guard (which fires on "Load failed:")
                // stays meaningful: a failure here is a column the table's
                // own CREATE already had to defer.
                result.AddSkipped(new BacpacSkipped("SqlComputedColumn", columnName, $"Deferred: {ex.GetType().Name}: {ex.Message}"));
            }
        }
    }

    /// <summary>
    /// Emits <c>EXEC sp_addextendedproperty …</c> for a <c>SqlExtendedProperty</c>
    /// element. DACFx encodes the host kind in the element Name's leading
    /// bracketed segment (<c>[SqlColumn]</c> / <c>[SqlTableBase]</c> /
    /// <c>[SqlSchema]</c> / <c>[SqlDatabaseOptions]</c> / <c>[SqlDatabaseDdlTrigger]</c> /
    /// <c>[SqlFilegroup]</c>); the Host relationship carries the dotted
    /// qualified-name path. The property name is the trailing bracketed
    /// segment. SqlTableBase resolves to TABLE or VIEW depending on whether
    /// the host name appears in <paramref name="viewNames"/>.
    /// </summary>
    private static void EmitExtendedProperty(XElement element, string? elementName, DbConnection connection, HashSet<string> viewNames, BacpacImportResult result)
    {
        if (string.IsNullOrEmpty(elementName))
            throw new InvalidDataException("bacpac: SqlExtendedProperty missing Name attribute.");

        // Element name shape: [<HostKind>].[<host_segments...>].[<prop_name>]
        // Tokenize on the unquoted dots; bracketed segments can contain spaces.
        var segments = SplitBracketedSegments(elementName);
        if (segments.Count < 2)
        {
            result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, "Couldn't split Name into host-kind + property-name segments."));
            return;
        }
        var hostKind = segments[0];
        var propertyName = segments[^1];

        var value = ReadScriptProperty(element, "Value");
        if (value is null)
        {
            result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, "Missing Value property."));
            return;
        }

        // Host reference for column/table/schema hosts; SqlDatabaseOptions's
        // Host is the disambiguator-only DB ref so we skip the lookup there.
        var hostRef = ReadSingleReference(element, "Host");

        // Resolve to sp_addextendedproperty's @levelNtype / @levelNname pairs.
        string? l0type = null, l0name = null, l1type = null, l1name = null, l2type = null, l2name = null;
        // SSS005 disabled: cases are ordered by extended-property host level (database →
        // schema → table → column → index → constraint) with per-case comments, not by name.
#pragma warning disable SSS005
        switch (hostKind)
        {
            case "SqlDatabaseOptions":
                // No level args — applies to the current database.
                break;
            case "SqlSchema":
                if (hostRef is null)
                {
                    result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, "SqlSchema host missing reference."));
                    return;
                }
                l0type = "SCHEMA";
                l0name = Unbracket(hostRef);
                break;
            case "SqlTableBase":
                if (hostRef is null || !TrySplit2Part(hostRef, out var tabSchema, out var tabName))
                {
                    result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, $"SqlTableBase host '{hostRef}' isn't 2-part qualified."));
                    return;
                }
                l0type = "SCHEMA";
                l0name = tabSchema;
                l1type = viewNames.Contains(hostRef) ? "VIEW" : "TABLE";
                l1name = tabName;
                break;
            case "SqlColumn":
                if (hostRef is null || !TrySplit3Part(hostRef, out var colSchema, out var colTable, out var colName))
                {
                    result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, $"SqlColumn host '{hostRef}' isn't 3-part qualified."));
                    return;
                }
                l0type = "SCHEMA";
                l0name = colSchema;
                l1type = viewNames.Contains($"[{colSchema}].[{colTable}]") ? "VIEW" : "TABLE";
                l1name = colTable;
                l2type = "COLUMN";
                l2name = colName;
                break;
            case "SqlIndexBase":
                // 3-part host `[schema].[table].[index]`. sp_addextendedproperty
                // INDEX level: @level0=SCHEMA, @level1=TABLE|VIEW, @level2=INDEX.
                if (hostRef is null || !TrySplit3Part(hostRef, out var ixSchema, out var ixTable, out var ixName))
                {
                    result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, $"SqlIndexBase host '{hostRef}' isn't 3-part qualified."));
                    return;
                }
                l0type = "SCHEMA";
                l0name = ixSchema;
                l1type = viewNames.Contains($"[{ixSchema}].[{ixTable}]") ? "VIEW" : "TABLE";
                l1name = ixTable;
                l2type = "INDEX";
                l2name = ixName;
                break;
            case "SqlConstraint":
                // 2-part host `[schema].[constraint_name]` — the bacpac doesn't
                // directly carry the parent table. Resolve it via sys.objects
                // (constraint rows carry parent_object_id pointing at the
                // owning table). The constraint name is unique within a
                // schema in real SQL Server, so one row at most matches.
                if (hostRef is null || !TrySplit2Part(hostRef, out var ckSchema, out var ckConstraintName))
                {
                    result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, $"SqlConstraint host '{hostRef}' isn't 2-part qualified."));
                    return;
                }
                var parentTable = LookupConstraintParentTable(connection, ckSchema, ckConstraintName);
                if (parentTable is null)
                {
                    result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, $"SqlConstraint '{hostRef}' has no resolvable parent table."));
                    return;
                }
                l0type = "SCHEMA";
                l0name = ckSchema;
                l1type = "TABLE";
                l1name = parentTable;
                l2type = "CONSTRAINT";
                l2name = ckConstraintName;
                break;
            case "SqlDatabaseDdlTrigger":
                // Database-scoped DDL trigger. Host is a 1-part [triggerName];
                // sp_addextendedproperty addresses it via @level0type=N'TRIGGER'
                // (no schema container). Engine maps to class 1, major_id =
                // trigger object_id, minor_id = 0.
                if (hostRef is null)
                {
                    result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, "SqlDatabaseDdlTrigger host missing reference."));
                    return;
                }
                l0type = "TRIGGER";
                l0name = Unbracket(hostRef);
                break;
            case "SqlFilegroup":
                // Filegroup host, 1-part [name]. @level0type=N'FILEGROUP' maps
                // to class 20 (DATASPACE), major_id = data_space_id.
                if (hostRef is null)
                {
                    result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, "SqlFilegroup host missing reference."));
                    return;
                }
                l0type = "FILEGROUP";
                l0name = Unbracket(hostRef);
                break;
            default:
                result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName, $"Host kind '{hostKind}' not modeled for sp_addextendedproperty."));
                return;
        }
#pragma warning restore SSS005

        // Assemble the EXEC. Value is already wrapped (N'…' or numeric); other
        // args are bare identifiers quoted as N-strings here.
        var args = new List<string>
        {
            $"@name = N'{propertyName.Replace("'", "''", StringComparison.Ordinal)}'",
            $"@value = {value}",
        };
        if (l0type is not null)
        {
            args.Add($"@level0type = N'{l0type}'");
            args.Add($"@level0name = N'{l0name!.Replace("'", "''", StringComparison.Ordinal)}'");
        }
        if (l1type is not null)
        {
            args.Add($"@level1type = N'{l1type}'");
            args.Add($"@level1name = N'{l1name!.Replace("'", "''", StringComparison.Ordinal)}'");
        }
        if (l2type is not null)
        {
            args.Add($"@level2type = N'{l2type}'");
            args.Add($"@level2name = N'{l2name!.Replace("'", "''", StringComparison.Ordinal)}'");
        }

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"EXEC sp_addextendedproperty {string.Join(", ", args)};";
#pragma warning restore CA2100
        try
        {
            _ = command.ExecuteNonQuery();
        }
        catch (SimulatedSqlException ex)
        {
            result.AddSkipped(new BacpacSkipped("SqlExtendedProperty", elementName,
                $"sp_addextendedproperty failed: {ex.Message}"));
        }
    }

    /// <summary>
    /// Splits a DACFx-bracketed dotted name (e.g. <c>[SqlColumn].[dbo].[t].[c].[MS_Description]</c>)
    /// into its bare segments. Bracketed segments can contain dots and spaces
    /// — the split tokenizes on <c>].[</c> after stripping the leading <c>[</c>
    /// and trailing <c>]</c>.
    /// </summary>
    private static List<string> SplitBracketedSegments(string bracketedName)
    {
        if (bracketedName.Length < 2 || bracketedName[0] != '[' || bracketedName[^1] != ']')
            return [bracketedName];
        var inner = bracketedName[1..^1];
        return [.. inner.Split("].[", StringSplitOptions.None)];
    }

    private static string Unbracket(string s) =>
        s.Length >= 2 && s[0] == '[' && s[^1] == ']' ? s[1..^1] : s;

    /// <summary>
    /// Looks up the owning table name for a named constraint (PK / UQ / FK /
    /// CHECK / DEFAULT) by querying <c>sys.objects</c>. The bacpac's
    /// SqlConstraint host references are 2-part (schema + constraint name)
    /// without the parent table — sp_addextendedproperty's CONSTRAINT level
    /// needs the @level1name table, so the loader resolves it through the
    /// catalog. Returns null when no constraint matches (the caller records
    /// the failure on Skipped).
    /// </summary>
    private static string? LookupConstraintParentTable(DbConnection connection, string schemaName, string constraintName)
    {
        using var lookup = connection.CreateCommand();
#pragma warning disable CA2100 // schema / constraint names come from the bacpac model.xml — caller-trusted, parameterized through ADO.NET in any case
        lookup.CommandText = """
            SELECT OBJECT_NAME(o.parent_object_id)
            FROM sys.objects o
            JOIN sys.schemas s ON o.schema_id = s.schema_id
            WHERE s.name = @s AND o.name = @c AND o.parent_object_id <> 0
            """;
#pragma warning restore CA2100
        var sParam = lookup.CreateParameter();
        sParam.ParameterName = "@s";
        sParam.Value = schemaName;
        _ = lookup.Parameters.Add(sParam);
        var cParam = lookup.CreateParameter();
        cParam.ParameterName = "@c";
        cParam.Value = constraintName;
        _ = lookup.Parameters.Add(cParam);
        return lookup.ExecuteScalar() as string;
    }

    private static bool TrySplit2Part(string qualifiedName, out string schema, out string name)
    {
        var segments = SplitBracketedSegments(qualifiedName);
        if (segments.Count != 2)
        {
            schema = name = "";
            return false;
        }
        schema = segments[0];
        name = segments[1];
        return true;
    }

    private static bool TrySplit3Part(string qualifiedName, out string schema, out string table, out string column)
    {
        var segments = SplitBracketedSegments(qualifiedName);
        if (segments.Count != 3)
        {
            schema = table = column = "";
            return false;
        }
        schema = segments[0];
        table = segments[1];
        column = segments[2];
        return true;
    }

    /// <summary>
    /// Universal emitter for views / scalar functions / multi-statement TVFs
    /// / procedures / DML triggers. DACFx captures the canonical
    /// <c>CREATE …</c> statement header in a <c>SysCommentsObjectAnnotation</c>
    /// alongside the body — for SqlView / SqlProcedure / SqlDmlTrigger the
    /// annotation sits directly on the element; for SqlScalarFunction and
    /// SqlMultiStatementTableValuedFunction it lives one level deeper on the
    /// nested <c>SqlScriptFunctionImplementation</c> reached through the
    /// FunctionBody relationship. The emitter concatenates HeaderContents +
    /// body + FooterContents verbatim and runs the result through the
    /// simulator's parser. The optional FooterContents is the text that
    /// followed the body in the original CREATE batch (a trailing <c>;</c>);
    /// sqlpackage's import keeps it in the stored definition, so it is part
    /// of the executed text rather than dropped.
    /// </summary>
    /// <remarks>
    /// When a <c>retry</c> list is supplied, a CREATE that fails is queued
    /// there instead of being recorded as skipped, for the caller to attempt
    /// again once its siblings have landed. Most module bodies bind lazily, so
    /// document order doesn't matter for them — but an inline TVF derives its
    /// output columns at CREATE, so it binds immediately and a body calling a
    /// scalar function the model declares later fails on the first pass.
    /// </remarks>
    private static void EmitProgrammableObject(XElement element, string? name, DbConnection connection, BacpacImportResult result, string objectType, string bodyPropertyName, List<XElement>? retry = null)
    {
        if (string.IsNullOrEmpty(name))
            throw new InvalidDataException($"bacpac: {objectType} missing Name attribute.");

        // FunctionBody → SqlScriptFunctionImplementation indirection. Other
        // element types' annotation + body live directly on the element.
        var bodyHost = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "FunctionBody")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .FirstOrDefault(e => e.Attribute("Type")?.Value == "SqlScriptFunctionImplementation")
            ?? element;

        var annotationProperties = bodyHost.Elements(Ns + "Annotation")
            .Where(a => a.Attribute("Type")?.Value == "SysCommentsObjectAnnotation")
            .SelectMany(a => a.Elements(Ns + "Property"))
            .ToList();
        var headerContents = ReadAnnotationValue(annotationProperties, "HeaderContents");
        var footerContents = ReadAnnotationValue(annotationProperties, "FooterContents");

        var body = ReadScriptProperty(bodyHost, bodyPropertyName);

        if (string.IsNullOrEmpty(headerContents) || string.IsNullOrEmpty(body))
        {
            result.AddSkipped(new BacpacSkipped(objectType, name,
                $"Missing HeaderContents or {bodyPropertyName} — can't reconstruct CREATE statement."));
            return;
        }

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        // DacFx's body carries its own leading line break, which the stored
        // definition keeps verbatim; a body without one takes a separator.
        command.CommandText = (char.IsWhiteSpace(body[0]) ? headerContents + body : headerContents + "\n" + body) + footerContents;
#pragma warning restore CA2100
        try
        {
            _ = command.ExecuteNonQuery();
        }
        catch (SimulatedSqlException ex)
        {
            if (retry is not null)
            {
                retry.Add(element);
            }
            else
            {
                result.AddSkipped(new BacpacSkipped(objectType, name,
                    $"CREATE {objectType} failed: {ex.Message}"));
            }
        }
        catch (NotSupportedException ex)
        {
            result.AddSkipped(new BacpacSkipped(objectType, name,
                $"CREATE {objectType} hit unsupported feature: {ex.Message}"));
        }
    }

    /// <summary>The <c>Value</c> of the named property among a <c>SysCommentsObjectAnnotation</c>'s properties, or null when absent.</summary>
    private static string? ReadAnnotationValue(List<XElement> annotationProperties, string propertyName)
        => annotationProperties
            .FirstOrDefault(p => p.Attribute("Name")?.Value == propertyName)
            ?.Attribute("Value")?.Value;

    /// <summary>Whether a <c>SqlIndex</c> element indexes a view.</summary>
    private static bool IndexesAView(XElement element, HashSet<string> viewNames)
        => ReadSingleReference(element, "IndexedObject") is { } indexedObject && viewNames.Contains(indexedObject);

    /// <summary>
    /// Emits <c>CREATE [UNIQUE] [CLUSTERED|NONCLUSTERED] INDEX name ON table (cols) [INCLUDE (cols)]</c>.
    /// Index Name attribute is 3-part <c>[schema].[table].[index_name]</c>;
    /// the leaf becomes the index name. IsUnique / IsClustered default False
    /// (= non-unique nonclustered). IncludedColumns relationship carries the
    /// INCLUDE list. An index whose <c>IndexedObject</c> is a view is an
    /// indexed view: the same emission produces <c>CREATE UNIQUE CLUSTERED
    /// INDEX … ON &lt;view&gt;</c>, emitted at the end of phase 6 once the
    /// views exist, which the CREATE INDEX parser routes to the view path
    /// (see <c>docs/indexes.md</c>).
    /// </summary>
    private static void EmitIndex(XElement element, string? indexName, DbConnection connection, BacpacImportResult result, Dictionary<string, XElement?> memoryOptimizedKeys)
    {
        if (string.IsNullOrEmpty(indexName))
            throw new InvalidDataException("bacpac: SqlIndex missing Name attribute.");

        var indexedObject = ReadSingleReference(element, "IndexedObject")
            ?? throw new InvalidDataException($"bacpac: SqlIndex '{indexName}' missing IndexedObject.");

        var columnRefs = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "ColumnSpecifications")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .Select(ReadIndexedColumn)
            .OfType<string>()
            .ToList()
            ?? throw new InvalidDataException($"bacpac: SqlIndex '{indexName}' missing ColumnSpecifications.");

        var includeRefs = ReadMultipleReferences(element, "IncludedColumns");
        var isUnique = ReadBoolProperty(element, "IsUnique", defaultValue: false);
        var isClustered = ReadBoolProperty(element, "IsClustered", defaultValue: false);

        var uniqueClause = isUnique ? "UNIQUE " : "";
        var clusteringClause = isClustered ? "CLUSTERED " : "NONCLUSTERED ";
        var keyList = string.Join(", ", columnRefs);
        var includeClause = includeRefs.Count == 0
            ? ""
            : $" INCLUDE ({string.Join(", ", includeRefs.Select(Leaf))})";
        // A filtered index's predicate is a script property, not a reference;
        // dropping it would turn a filtered UNIQUE index into an unconditional
        // one, which changes what the load rejects as a duplicate.
        var filterPredicate = ReadScriptProperty(element, "FilterPredicate");
        var whereClause = string.IsNullOrWhiteSpace(filterPredicate) ? "" : $" WHERE {filterPredicate}";

        using var command = connection.CreateCommand();
        // A memory-optimized table takes its indexes through ALTER TABLE.
        var bucketCount = ReadStringProperty(element, "BucketCount");
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = memoryOptimizedKeys.ContainsKey(indexedObject)
            ? $"ALTER TABLE {indexedObject} ADD INDEX {Leaf(indexName)} {uniqueClause}{(bucketCount is null ? $"NONCLUSTERED ({keyList})" : $"HASH ({keyList}) WITH (BUCKET_COUNT = {bucketCount})")};"
            : $"CREATE {uniqueClause}{clusteringClause}INDEX {Leaf(indexName)} ON {indexedObject} ({keyList}){includeClause}{whereClause}{PlacementClause(element, partitionedOnly: false)};";
#pragma warning restore CA2100
        try
        {
            _ = command.ExecuteNonQuery();
        }
        catch (SimulatedSqlException ex)
        {
            // Best-effort load: some AW indexes reference computed columns
            // that won't exist until functions land (Phase F deferred). Each
            // failure lands on Skipped with the simulator's diagnostic so the
            // caller has a precise inventory of what didn't make it; future
            // phase work shrinks this set.
            result.AddSkipped(new BacpacSkipped("SqlIndex", indexName,
                $"CREATE INDEX on '{indexedObject}' failed: {ex.Message}"));
        }
    }

    /// <summary>
    /// Emits <c>CREATE [CLUSTERED | NONCLUSTERED] COLUMNSTORE INDEX</c> for a
    /// <c>SqlColumnStoreIndex</c> element. DacFx lists a clustered one's
    /// columns too — every column the table has — but the statement takes no
    /// list for it, so only a nonclustered one's are written.
    /// </summary>
    private static void EmitColumnstoreIndex(XElement element, string? indexName, DbConnection connection, BacpacImportResult result)
    {
        if (string.IsNullOrEmpty(indexName))
            throw new InvalidDataException("bacpac: SqlColumnStoreIndex missing Name attribute.");
        var indexedObject = ReadSingleReference(element, "IndexedObject")
            ?? throw new InvalidDataException($"bacpac: SqlColumnStoreIndex '{indexName}' missing IndexedObject.");
        var isClustered = ReadBoolProperty(element, "IsClustered", defaultValue: false);
        var columns = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "ColumnSpecifications")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .Select(ReadIndexedColumn)
            .OfType<string>()
            .ToList() ?? [];
        var columnList = isClustered ? "" : $" ({string.Join(", ", columns)})";
        var filterPredicate = ReadScriptProperty(element, "FilterPredicate");
        var whereClause = string.IsNullOrWhiteSpace(filterPredicate) ? "" : $" WHERE {filterPredicate}";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE {(isClustered ? "CLUSTERED" : "NONCLUSTERED")} COLUMNSTORE INDEX {Leaf(indexName)} ON {indexedObject}{columnList}{whereClause}{PlacementClause(element, partitionedOnly: true)};";
#pragma warning restore CA2100
        try
        {
            _ = command.ExecuteNonQuery();
        }
        catch (SimulatedSqlException ex)
        {
            result.AddSkipped(new BacpacSkipped("SqlColumnStoreIndex", indexName,
                $"CREATE COLUMNSTORE INDEX on '{indexedObject}' failed: {ex.Message}"));
        }
    }

    /// <summary>
    /// Emits <c>CREATE STATISTICS name ON table (cols)</c> for a
    /// <c>SqlStatistic</c> element. Name is 3-part
    /// (<c>[schema].[table].[statistic]</c>); the <c>Subject</c> relationship
    /// names the table and <c>Columns</c> the ordered column list.
    /// </summary>
    private static void EmitStatistic(XElement element, string? statisticName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(statisticName))
            throw new InvalidDataException("bacpac: SqlStatistic missing Name attribute.");

        var subject = ReadSingleReference(element, "Subject")
            ?? throw new InvalidDataException($"bacpac: SqlStatistic '{statisticName}' missing Subject.");
        var columns = ReadMultipleReferences(element, "Columns");
        if (columns.Count == 0)
            throw new InvalidDataException($"bacpac: SqlStatistic '{statisticName}' has no Columns.");

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE STATISTICS {Leaf(statisticName)} ON {subject} ({string.Join(", ", columns.Select(Leaf))});";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// <c>TEXTIMAGE_ON filegroup</c> for a table whose model names a
    /// <c>FilegroupForTextImage</c> — the filegroup its LOB data lives on,
    /// which a later clustered key moving the rows leaves where it is. Empty
    /// for a table on a partition scheme, which takes no such clause.
    /// </summary>
    private static string TextImageClause(XElement element) =>
        ReadSingleReference(element, "PartitionScheme") is null && ReadSingleReference(element, "FilegroupForTextImage") is { } filegroup
            ? $" TEXTIMAGE_ON {filegroup}"
            : "";

    /// <summary>
    /// The <c>ON</c> clause an element's placement writes: <c>ON scheme(column)</c>
    /// for one on a partition scheme, else — unless
    /// <paramref name="partitionedOnly"/> — <c>ON filegroup</c> for one naming
    /// its filegroup, which is what keeps a unique index a model places off a
    /// partitioned table's scheme from defaulting onto it. Empty when neither.
    /// </summary>
    private static string PlacementClause(XElement element, bool partitionedOnly)
    {
        if (ReadSingleReference(element, "PartitionScheme") is { } scheme
            && ReadSingleReference(element, "PartitionColumn") is { } column)
        {
            return $" ON {scheme}({Leaf(column)})";
        }
        return !partitionedOnly && ReadSingleReference(element, "Filegroup") is { } filegroup ? $" ON {filegroup}" : "";
    }

    /// <summary>
    /// Emits <c>CREATE PARTITION FUNCTION name (type) AS RANGE LEFT | RIGHT FOR
    /// VALUES (…)</c> for a <c>SqlPartitionFunction</c> element: its
    /// <c>Range</c> property is 2 for <c>RIGHT</c>, its <c>ParameterType</c> a
    /// type specifier, and each boundary a <c>SqlPartitionValue</c>'s
    /// expression script.
    /// </summary>
    private static void EmitPartitionFunction(XElement element, string? functionName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(functionName))
            throw new InvalidDataException("bacpac: SqlPartitionFunction missing Name attribute.");
        var typeSpec = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "ParameterType")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element").FirstOrDefault()
            ?? throw new InvalidDataException($"bacpac: SqlPartitionFunction '{functionName}' missing ParameterType.");
        var values = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "BoundaryValues")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .Select(value => ReadScriptProperty(value, "ExpressionScript"))
            .OfType<string>()
            .ToList() ?? [];
        var side = ReadStringProperty(element, "Range") == "2" ? "RIGHT" : "LEFT";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE PARTITION FUNCTION {functionName} ({TranslateTypeSpecifier(typeSpec)}) AS RANGE {side} FOR VALUES ({string.Join(", ", values)});";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE PARTITION SCHEME name AS PARTITION function TO (…)</c>
    /// for a <c>SqlPartitionScheme</c> element, one filegroup per
    /// <c>SqlFilegroupSpecifier</c> in model order — one more than the
    /// function's partitions when the scheme had a <c>NEXT USED</c> filegroup.
    /// </summary>
    private static void EmitPartitionScheme(XElement element, string? schemeName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(schemeName))
            throw new InvalidDataException("bacpac: SqlPartitionScheme missing Name attribute.");
        var function = ReadSingleReference(element, "PartitionFunction")
            ?? throw new InvalidDataException($"bacpac: SqlPartitionScheme '{schemeName}' missing PartitionFunction.");
        var filegroups = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Filegroups")
            ?.Elements(Ns + "Entry").Elements(Ns + "Element")
            .Select(specifier => ReadSingleReference(specifier, "Filegroup"))
            .OfType<string>()
            .ToList() ?? [];

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE PARTITION SCHEME {schemeName} AS PARTITION {function} TO ({string.Join(", ", filegroups)});";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Registers a user filegroup from a <c>SqlFilegroup</c> element so
    /// <c>sys.filegroups</c> / <c>sys.data_spaces</c> surface it and DacFx
    /// re-emits the standalone element on export. The element Name is the
    /// 1-part bracketed filegroup name (e.g. <c>[USERDATA]</c>); <c>PRIMARY</c>
    /// is built-in and never arrives here. A partition scheme can map
    /// partitions to the filegroup.
    /// <para>
    /// DacFx's import gives a rowstore filegroup one data file, named for the
    /// filegroup plus eight hex digits (<c>USERDATA_1FBBEDC1</c>) and placed
    /// beside the primary file (probed 2026-09-30: the reference's
    /// WideWorldImporters import). The digits here are a hash of the names,
    /// so an import is repeatable where real's differ per import.
    /// </para>
    /// </summary>
    private static void EmitFilegroup(XElement element, string? elementName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(elementName))
            throw new InvalidDataException("bacpac: SqlFilegroup element missing Name attribute.");
        var database = ((SimulatedDbConnection)connection).CurrentDatabase;
        var filegroup = Unbracket(elementName);
        var dataSpaceId = database.RegisterFilegroup(filegroup);
        // A MEMORY_OPTIMIZED_DATA filegroup gets one container, the directory
        // its memory-optimized tables need, in place of a data file.
        var memoryOptimized = ReadBoolProperty(element, "ContainsMemoryOptimizedData", defaultValue: false);
        if (memoryOptimized)
            database.MemoryOptimizedFilegroupId = dataSpaceId;
        var hash = Simulation.Fnv1a32.Initial;
        hash.Mix(database.Name);
        hash.Mix(filegroup);
        var fileName = $"{filegroup}_{hash.Value:X8}";
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"ALTER DATABASE CURRENT ADD FILE (NAME = N'{fileName.Replace("'", "''", StringComparison.Ordinal)}', "
            + $"FILENAME = N'/var/opt/mssql/data/{$"{database.Name}_{fileName}".Replace("'", "''", StringComparison.Ordinal)}{(memoryOptimized ? "" : ".mdf")}') TO FILEGROUP {BracketName(filegroup)};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE [PRIMARY] XML INDEX name ON table(col) [USING XML INDEX
    /// primary FOR {PATH | PROPERTY | VALUE}]</c> for a <c>SqlXmlIndex</c>
    /// element. A primary index (<c>IsPrimary=True</c>) carries just the
    /// indexed <c>Column</c> + <c>IndexedObject</c>; a secondary carries a
    /// <c>UsingPrimaryXmlIndex</c> reference plus a <c>PrimaryXmlIndexUsage</c>
    /// property (1 = PATH, 2 = PROPERTY, 3 = VALUE — DacFx's enum). The engine
    /// models both forms (see <c>docs/xml.md</c>); the index surfaces
    /// through <c>sys.xml_indexes</c> for the export round-trip.
    /// </summary>
    private static void EmitXmlIndex(XElement element, string? indexName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(indexName))
            throw new InvalidDataException("bacpac: SqlXmlIndex element missing Name attribute.");
        var indexedObject = ReadSingleReference(element, "IndexedObject")
            ?? throw new InvalidDataException($"bacpac: SqlXmlIndex '{indexName}' missing IndexedObject.");
        var column = ReadSingleReference(element, "Column")
            ?? throw new InvalidDataException($"bacpac: SqlXmlIndex '{indexName}' missing Column.");

        string sql;
        if (ReadBoolProperty(element, "IsPrimary", defaultValue: false))
        {
            sql = $"CREATE PRIMARY XML INDEX {Leaf(indexName)} ON {indexedObject} ({Leaf(column)});";
        }
        else
        {
            var primaryRef = ReadSingleReference(element, "UsingPrimaryXmlIndex")
                ?? throw new InvalidDataException($"bacpac: secondary SqlXmlIndex '{indexName}' missing UsingPrimaryXmlIndex.");
            var forClause = ReadStringProperty(element, "PrimaryXmlIndexUsage") switch
            {
                "1" => "PATH",
                "2" => "PROPERTY",
                "3" => "VALUE",
                var usage => throw new InvalidDataException($"bacpac: SqlXmlIndex '{indexName}' has unrecognized PrimaryXmlIndexUsage '{usage}'."),
            };
            sql = $"CREATE XML INDEX {Leaf(indexName)} ON {indexedObject} ({Leaf(column)}) USING XML INDEX {Leaf(primaryRef)} FOR {forClause};";
        }

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = sql;
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE FULLTEXT CATALOG name WITH ACCENT_SENSITIVITY = {ON|OFF}
    /// [AS DEFAULT] [AUTHORIZATION owner]</c> for a <c>SqlFullTextCatalog</c>
    /// element. The catalog name is 1-part; the <c>Authorizer</c> relationship
    /// names the owning principal (default <c>dbo</c>). Emitted in phase 1 so
    /// the full-text indexes (phase 8) that reference it resolve.
    /// </summary>
    private static void EmitFullTextCatalog(XElement element, string? catalogName, DbConnection connection)
    {
        if (string.IsNullOrEmpty(catalogName))
            throw new InvalidDataException("bacpac: SqlFullTextCatalog element missing Name attribute.");

        var accentClause = ReadBoolProperty(element, "IsAccentSensitive", defaultValue: true) ? "ON" : "OFF";
        var defaultClause = ReadBoolProperty(element, "IsDefault", defaultValue: false) ? " AS DEFAULT" : "";
        var authorizer = ReadSingleReference(element, "Authorizer");
        var authClause = string.IsNullOrEmpty(authorizer) ? "" : $" AUTHORIZATION {authorizer}";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE FULLTEXT CATALOG {catalogName} WITH ACCENT_SENSITIVITY = {accentClause}{defaultClause}{authClause};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// Emits <c>CREATE FULLTEXT INDEX ON table (col [TYPE COLUMN typeCol]
    /// [LANGUAGE n], …) KEY INDEX keyName ON catalog</c> for a
    /// <c>SqlFullTextIndex</c> element. Each <c>SqlFullTextIndexColumnSpecifier</c>
    /// under the <c>Columns</c> relationship carries the indexed <c>Column</c>,
    /// an optional <c>TypeColumn</c> (AW's <c>Production.Document</c> varbinary +
    /// extension-column pairing), and a <c>LanguageId</c> LCID. <c>Catalog</c> /
    /// <c>IndexedObject</c> / <c>KeyName</c> relationships supply the ON /
    /// target / KEY INDEX clauses. The engine models the DDL + catalog surface
    /// (see <c>docs/full-text.md</c>); query-time predicates stay
    /// skip-with-diagnostic.
    /// </summary>
    /// <remarks>
    /// <paramref name="deferred"/> is the phase-5 retry list: a CREATE that
    /// fails because the KEY INDEX is a standalone unique index (phase 8) parks
    /// the element there instead of raising, and phase 8 re-runs it with a null
    /// list so the second failure reports for real. Null means "this is the
    /// retry" (or a caller with no deferral to offer).
    /// </remarks>
    private static void EmitFullTextIndex(XElement element, string? elementName, DbConnection connection, List<XElement>? deferred)
    {
        if (string.IsNullOrEmpty(elementName))
            throw new InvalidDataException("bacpac: SqlFullTextIndex element missing Name attribute.");

        var indexedObject = ReadSingleReference(element, "IndexedObject")
            ?? throw new InvalidDataException($"bacpac: SqlFullTextIndex '{elementName}' missing IndexedObject.");
        var catalog = ReadSingleReference(element, "Catalog")
            ?? throw new InvalidDataException($"bacpac: SqlFullTextIndex '{elementName}' missing Catalog.");
        var keyName = ReadSingleReference(element, "KeyName")
            ?? throw new InvalidDataException($"bacpac: SqlFullTextIndex '{elementName}' missing KeyName.");
        var columnsRel = element.Elements(Ns + "Relationship")
            .FirstOrDefault(r => r.Attribute("Name")?.Value == "Columns")
            ?? throw new InvalidDataException($"bacpac: SqlFullTextIndex '{elementName}' missing Columns relationship.");

        var columnClauses = new List<string>();
        foreach (var spec in columnsRel.Elements(Ns + "Entry").Elements(Ns + "Element"))
        {
            if (spec.Attribute("Type")?.Value != "SqlFullTextIndexColumnSpecifier")
                continue;
            var column = ReadSingleReference(spec, "Column")
                ?? throw new InvalidDataException($"bacpac: SqlFullTextIndex '{elementName}' column specifier missing Column.");
            var typeColumn = ReadSingleReference(spec, "TypeColumn");
            var languageId = ReadStringProperty(spec, "LanguageId");
            var typeClause = typeColumn is null ? "" : $" TYPE COLUMN {Leaf(typeColumn)}";
            var languageClause = languageId is null ? "" : $" LANGUAGE {languageId}";
            columnClauses.Add($"{Leaf(column)}{typeClause}{languageClause}");
        }
        if (columnClauses.Count == 0)
            throw new InvalidDataException($"bacpac: SqlFullTextIndex '{elementName}' has no column specifiers.");

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"CREATE FULLTEXT INDEX ON {indexedObject} ({string.Join(", ", columnClauses)}) KEY INDEX {Leaf(keyName)} ON {catalog};";
#pragma warning restore CA2100
        if (deferred is null)
        {
            _ = command.ExecuteNonQuery();
            return;
        }

        try
        {
            _ = command.ExecuteNonQuery();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not StackOverflowException)
        {
            deferred.Add(element);
        }
    }

    /// <summary>
    /// Emits <c>ALTER TABLE table ADD CONSTRAINT name DEFAULT (raw_expression) FOR column</c>.
    /// </summary>
    /// <remarks>
    /// A default written inline in the source table's DDL carries no Name
    /// attribute of its own — the server-generated <c>DF__…</c> name shows up
    /// on a sibling <c>SqlInlineConstraintAnnotation</c> instead, the same
    /// shape <see cref="EmitKeyConstraint"/> reads for an unnamed UNIQUE.
    /// Taking the name from there reproduces the source database's own
    /// constraint name rather than letting the simulator allocate a different
    /// one.
    /// </remarks>
    private static void EmitDefaultConstraint(XElement element, string? constraintName, DbConnection connection)
    {
        constraintName = string.IsNullOrEmpty(constraintName)
            ? ReadInlineConstraintName(element)
            : constraintName;
        if (string.IsNullOrEmpty(constraintName))
            throw new InvalidDataException("bacpac: SqlDefaultConstraint missing Name attribute.");
        var definingTable = ReadSingleReference(element, "DefiningTable")
            ?? throw new InvalidDataException($"bacpac: DEFAULT '{constraintName}' missing DefiningTable.");
        var forColumn = ReadSingleReference(element, "ForColumn")
            ?? throw new InvalidDataException($"bacpac: DEFAULT '{constraintName}' missing ForColumn.");
        var script = ReadScriptProperty(element, "DefaultExpressionScript")
            ?? throw new InvalidDataException($"bacpac: DEFAULT '{constraintName}' missing DefaultExpressionScript.");
        // DACFx already parenthesizes the default expression (e.g.
        // "(NEXT VALUE FOR [Sequences].[InvoiceID])"). The ALTER-DEFAULT parser
        // re-derives sys.default_constraints.definition as "(<inner>)", so
        // wrapping an already-parenthesized script here would double the parens
        // (real SQL Server stores a single outer pair). Only wrap when the
        // script isn't already a parenthesized group.
        var wrapped = script.StartsWith('(') ? script : $"({script})";

        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // bacpac content is caller-trusted; the loader is a translator, not an end-user input handler
        command.CommandText = $"ALTER TABLE {definingTable} ADD CONSTRAINT {Leaf(constraintName)} DEFAULT {wrapped} FOR {Leaf(forColumn)};";
#pragma warning restore CA2100
        _ = command.ExecuteNonQuery();
    }
}
