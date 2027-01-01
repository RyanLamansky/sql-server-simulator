using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses <c>DROP TABLE [IF EXISTS] name[, name...]</c>. Routes <c>#foo</c>
    /// names to the connection's <see cref="SimulatedDbConnection.TempTables"/>
    /// dict; everything else to the named schema's heap-table dict (or the
    /// default <c>dbo</c> schema for an unqualified reference). Missing
    /// table without <c>IF EXISTS</c> raises Msg 3701 St 5 (probe-confirmed
    /// against SQL Server 2025 for both regular and temp targets); with
    /// <c>IF EXISTS</c> the miss is silent.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The comma-list form (<c>DROP TABLE a, b, c</c>) is real SQL Server
    /// syntax — modeled here because it composes naturally with the single-
    /// table case and the parser's lookahead doesn't have to backtrack.
    /// </para>
    /// <para>
    /// Three-part qualifiers on a <c>#</c>-prefixed leaf are accepted and
    /// ignored (probe-confirmed: <c>tempdb..#foo</c>, <c>tempdb.dbo.#foo</c>,
    /// and even <c>claude..#foo</c> all resolve to the same session-local
    /// table). Qualified non-<c>#</c> names are rejected today — the
    /// simulator has a single database and no <c>USE</c>, so a database
    /// qualifier other than the current one would have no resolution target.
    /// </para>
    /// </remarks>
    private static bool TryParseDrop(ParserContext context)
    {
        if (TryParseAuditDdl(context, "DROP"))
            return true;
        if (TryParseDropOfUnbuiltKind(context))
            return true;
        if (TryParseDropSensitivityClassification(context))
            return true;
        RefuseUnbuiltStatement(context, "DROP");
        // DROP INDEX has a distinct grammar — `name ON table [, name ON table, …]`
        // (not just `name`). Route it through its own parser before the
        // shared comma-list path below.
        if (context.GetNextRequired() is ReservedKeyword { Keyword: Keyword.Index })
            return TryParseDropIndex(context);

        // DROP USER / DROP ROLE / DROP FULLTEXT go through dedicated parsers
        // — they have their own [IF EXISTS] / comma-list-free / sub-keyword
        // grammars and live in per-database dicts rather than per-schema.
        switch (context.Token)
        {
            case UnquotedString when TryParseBrokerDdl(context, "DROP"):
                return true;
            case ReservedKeyword { Keyword: Keyword.Database } when AtDatabaseScopedCredential(context):
                return TryParseDropDatabaseScopedCredential(context);
            case ReservedKeyword { Keyword: Keyword.Database }:
                return TryParseDropDatabase(context);
            case ReservedKeyword { Keyword: Keyword.User }:
                return TryParseDropUser(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Role }:
                return TryParseDropRole(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Login }:
                return TryParseDropLogin(context);
            case Name serverWord when serverWord.Value.Equals("SERVER", StringComparison.OrdinalIgnoreCase):
                return TryParseDropServerRole(context);
            case Name appWord when appWord.Value.Equals("APPLICATION", StringComparison.OrdinalIgnoreCase):
                return TryParseDropApplicationRole(context);
            case Name credentialWord when credentialWord.Value.Equals("CREDENTIAL", StringComparison.OrdinalIgnoreCase):
                return TryParseDropCredential(context);
            case Name eventWord when eventWord.Value.Equals("EVENT", StringComparison.OrdinalIgnoreCase) && AtEventSession(context):
                return TryParseDropEventSession(context);
            case UnquotedString masterWord when masterWord.Value.Equals("MASTER", StringComparison.OrdinalIgnoreCase):
                return TryParseDropMasterKey(context);
            case UnquotedString certificateWord when certificateWord.Value.Equals("CERTIFICATE", StringComparison.OrdinalIgnoreCase):
                return TryParseDropCertificate(context);
            case ReservedKeyword { Keyword: Keyword.Column }:
                return TryParseDropColumnKey(context);
            case UnquotedString symmetricWord when symmetricWord.Value.Equals("SYMMETRIC", StringComparison.OrdinalIgnoreCase):
                return TryParseDropSymmetricKey(context);
            case UnquotedString asymmetricWord when asymmetricWord.Value.Equals("ASYMMETRIC", StringComparison.OrdinalIgnoreCase):
                return TryParseDropAsymmetricKey(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.FullText }:
                return Simulation.TryParseDropFullText(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Xml }:
                return Simulation.TryParseDropXml(context);
            case Name securityWord when securityWord.Value.Equals("SECURITY", StringComparison.OrdinalIgnoreCase):
                return TryParseDropSecurityPolicy(context);
            case Name assemblyWord when assemblyWord.Value.Equals("ASSEMBLY", StringComparison.OrdinalIgnoreCase):
                return TryParseDropAssembly(context);
            // DROP STATISTICS takes `table.name` entries rather than the plain
            // object names the shared comma-list path below resolves.
            case ReservedKeyword { Keyword: Keyword.Statistics }:
                return TryParseDropStatistics(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Partition }:
                return TryParseDropPartition(context);
        }

        var targetKind = context.Token switch
        {
            ReservedKeyword { Keyword: Keyword.Table } => DropTargetKind.Table,
            ReservedKeyword { Keyword: Keyword.Function } => DropTargetKind.Function,
            ReservedKeyword { Keyword: Keyword.View } => DropTargetKind.View,
            ReservedKeyword { Keyword: Keyword.Procedure or Keyword.Proc } => DropTargetKind.Procedure,
            ReservedKeyword { Keyword: Keyword.Trigger } => DropTargetKind.Trigger,
            ReservedKeyword { Keyword: Keyword.Schema } => DropTargetKind.Schema,
            UnquotedString { ContextualKeyword: ContextualKeyword.Type } => DropTargetKind.Type,
            UnquotedString { ContextualKeyword: ContextualKeyword.Sequence } => DropTargetKind.Sequence,
            ReservedKeyword { Keyword: Keyword.Default } => DropTargetKind.Default,
            ReservedKeyword { Keyword: Keyword.Rule } => DropTargetKind.Rule,
            Name { Value: var word } when word.Equals("AGGREGATE", StringComparison.OrdinalIgnoreCase) => DropTargetKind.Aggregate,
            Name { Value: var word } when word.Equals("SYNONYM", StringComparison.OrdinalIgnoreCase) => DropTargetKind.Synonym,
            _ => DropTargetKind.None,
        };
        if (targetKind == DropTargetKind.None)
            return RejectUnknownObjectType(context);

        context.MoveNextRequired();
        var ifExists = false;
        if (context.Token is ReservedKeyword { Keyword: Keyword.If })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Exists })
                return false;
            ifExists = true;
            context.MoveNextRequired();
        }

        // A name the list can't drop — missing, or still referenced — is
        // reported and the list goes on to the next (probed 2026-10-01 against
        // SQL Server 2025: `DROP TABLE nope, t` drops t), but inside a TRY,
        // whose CATCH the first takes over from the statement, t staying
        // (probed 2026-12-28).
        List<SimulatedSqlException>? refused = null;
        while (true)
        {
            var name = BatchContext.ParseObjectName(context);
            if (targetKind == DropTargetKind.Schema && name.Count > 1)
                throw SimulatedSqlException.SyntaxErrorNear('.');
            // A temporary table's or procedure's database part is ignored with
            // Msg 2701, and a table's server part is Msg 117 (probed 2026-10-16
            // against SQL Server 2025).
            if (targetKind == DropTargetKind.Procedure)
                name = BatchContext.TemporaryTableName(context, name);
            else if (targetKind == DropTargetKind.Table)
                name = BatchContext.TableDefinitionName(context, name);
            if (targetKind == DropTargetKind.Type && name.Count > 2)
                throw SimulatedSqlException.TooManyTypeNamePrefixes(name.ToString());
            if (targetKind is not (DropTargetKind.Table or DropTargetKind.Type or DropTargetKind.Schema))
                RejectDatabasePrefix(name, $"DROP {targetKind.ToString().ToUpperInvariant()}");
            try
            {
                switch (targetKind)
                {
                    case DropTargetKind.Function:
                        DropOneFunction(context, name, ifExists);
                        break;
                    case DropTargetKind.Aggregate:
                        DropOneFunction(context, name, ifExists, aggregate: true);
                        break;
                    case DropTargetKind.View:
                        DropOneView(context, name, ifExists);
                        break;
                    case DropTargetKind.Procedure:
                        DropOneProcedure(context, name, ifExists);
                        break;
                    case DropTargetKind.Type:
                        DropOneType(context, name, ifExists);
                        break;
                    case DropTargetKind.Sequence:
                        DropOneSequence(context, name, ifExists);
                        break;
                    case DropTargetKind.Synonym:
                        DropOneSynonym(context, name, ifExists);
                        break;
                    case DropTargetKind.Trigger:
                        DropOneTrigger(context, name, ifExists);
                        break;
                    case DropTargetKind.Schema:
                        DropOneSchema(context, name, ifExists);
                        break;
                    case DropTargetKind.Default:
                    case DropTargetKind.Rule:
                        DropOneBindable(context, name, ifExists, isRule: targetKind == DropTargetKind.Rule);
                        break;
                    default:
                        DropOneTable(context, name, ifExists);
                        break;
                }
            }
            catch (SimulatedSqlException timedOut) when (timedOut.Number == 1222 && NoteDropTimeout(context.Batch, timedOut, targetKind))
            {
                throw;
            }
            catch (SimulatedSqlException error) when (error.Number is 3705 or 3716 or 3729 && context.Connection.CurrentTransaction is not null)
            {
                // One of another kind, or with something bound to it, ends a
                // transaction and the batch with it, unless a TRY catches it
                // (probed 2026-12-28 against SQL Server 2025).
                var ending = refused is null ? error : SimulatedSqlException.Aggregate([.. refused, error]);
                ending.EndsDefinitionTransaction = true;
                throw ending;
            }
            catch (SimulatedSqlException error) when (error.Number is 3701 or 3705 or 3716 or 3726 or 3729 or 13552 && context.Connection.OpenTryFrames == 0)
            {
                (refused ??= []).Add(error);
            }

            // ParseObjectName leaves the cursor on the last name segment;
            // peek for the comma list separator without permanently advancing
            // past statement-boundary tokens.
            context.MoveNextOptional();

            // A numbered procedure can't be dropped alone: `DROP PROCEDURE p;2`
            // is a syntax error at its `;` (probed 2026-09-26 against SQL
            // Server 2025), and `DROP PROCEDURE p` drops the whole group.
            if (targetKind == DropTargetKind.Procedure && context.Token is Operator { Character: ';' })
            {
                var atSemicolon = context.SaveCheckpoint();
                var followedByNumber = context.GetNextOptional() is Numeric;
                context.RestoreCheckpoint(atSemicolon);
                if (followedByNumber)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }

            if (context.Token is not Operator { Character: ',' })
                break;
            // These two take one name (probed 2026-12-28 against SQL Server 2025).
            if (targetKind is DropTargetKind.Type or DropTargetKind.Schema)
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextRequired();
        }
        return refused is null ? true : throw SimulatedSqlException.Aggregate(refused);
    }

    private enum DropTargetKind { None, Table, Function, View, Procedure, Type, Sequence, Synonym, Trigger, Schema, Default, Rule, Aggregate }

    /// <summary>
    /// Parses <c>DROP DATABASE [IF EXISTS] name[, name...]</c>. Each name is a
    /// single identifier (bare or bracketed / quoted). Cursor on entry is the
    /// <c>DATABASE</c> keyword. Per-name outcomes (probe-confirmed against SQL
    /// Server 2025): a system database (<c>master</c> / <c>tempdb</c> /
    /// <c>model</c> / <c>msdb</c>) → Msg 3708; a database in use → Msg 3702, at
    /// once for the session's own and past
    /// <see cref="ExclusiveAccessWaitMillis"/> for one another session uses; a
    /// missing database → Msg 3701 unless <c>IF EXISTS</c> is present (then a
    /// silent no-op). What an earlier name of the list dropped stays dropped.
    /// </summary>
    private static bool TryParseDropDatabase(ParserContext context)
    {
        context.MoveNextRequired();
        var ifExists = false;
        if (context.Token is ReservedKeyword { Keyword: Keyword.If })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Exists })
                return false;
            ifExists = true;
            context.MoveNextRequired();
        }

        var simulation = context.Batch.Connection.Simulation;
        // One that can't be dropped holds none of the others back, and each
        // has its error (probed 2027-01-01 against SQL Server 2025).
        var refused = new List<SimulatedSqlException>();
        while (true)
        {
            if (context.Token is not Name nameToken)
                return false;
            try
            {
                DropOneDatabase(context, simulation, nameToken.Value, ifExists);
            }
            catch (SimulatedSqlException refusal) when (!refusal.EndedLockWait)
            {
                refused.Add(refusal);
            }

            // The name is a single token; peek the next for the comma separator.
            context.MoveNextOptional();
            if (context.Token is not Operator { Character: ',' })
                break;
            context.MoveNextRequired();
        }
        return refused.Count switch
        {
            0 => true,
            1 => throw refused[0],
            _ => throw SimulatedSqlException.Aggregate(refused),
        };
    }

    /// <summary>
    /// Applies the <see cref="TryParseDropDatabase"/> rejection ladder to one
    /// database name and removes it from <see cref="Simulation.Databases"/>
    /// (freeing its <c>database_id</c> for the next <c>CREATE DATABASE</c> /
    /// import to reuse). No-ops in skip mode.
    /// </summary>
    private static void DropOneDatabase(ParserContext context, Simulation simulation, string name, bool ifExists)
    {
        if (context.Batch.IsSkipping)
            return;
        if (Simulation.SystemDatabaseNames.Contains(name))
            throw SimulatedSqlException.CannotDropSystemDatabase(name);
        // DROP DATABASE answers at server scope like its CREATE sibling: ALTER
        // ANY DATABASE, or dbcreator membership; and to who controls the
        // database, as Microsoft documents. The denial is Msg 3701 at
        // severity 11 state 2 — a different shape from every object drop's
        // severity 14 state 20 (probe-confirmed).
        var found = simulation.Databases.TryGetValue(name, out var target);
        if (!PermissionEnforcement.HasDatabaseDdlAuthority(context.Batch, Permission.AlterAnyDatabase)
            && !(found && PermissionEnforcement.HoldsOnDatabase(context.Batch, target!, Permission.Control)))
        {
            throw SimulatedSqlException.DropDatabasePermissionDenied(name);
        }
        if (target is not null)
            simulation.RejectWhileSnapshotsExist(target, "drop", 2);
        if (BuiltInToken.Comparer.Equals(context.CurrentDatabase.Name, name))
            throw SimulatedSqlException.CannotDropDatabaseInUse(name, state: 3);
        if (target is not null && !HasDatabaseToItself(context.Batch, target))
            throw SimulatedSqlException.CannotDropDatabaseInUse(name, state: 4);
        bool removed;
        Database? droppedDatabase;
        lock (simulation.Databases)
        {
            removed = simulation.Databases.TryRemove(name, out droppedDatabase);
            if (!removed && !ifExists)
                throw SimulatedSqlException.CannotDropDatabaseNotFound(name);
        }
        if (removed)
        {
            if (droppedDatabase!.ChangeDataCapture is not null)
                _ = simulation.RemoveCaptureJobs(context.Batch, droppedDatabase.Id).Count();
            // An offline database's files stay on the disk, attachable (probed
            // 2026-10-16 against SQL Server 2025).
            if (droppedDatabase.State == DatabaseState.Offline)
                simulation.KeepDroppedOfflineFiles(droppedDatabase);
            ExtendedEvents.XeObjectEvents.NoteDatabase(context.Batch, ExtendedEvents.XeEventKind.ObjectDeleted, droppedDatabase);
            RecordServerDdlEvent(context, "DROP_DATABASE", name, loginName: null);
        }
    }

    /// <summary>
    /// Removes one entry from <see cref="Database.Schemas"/>. Missing schema
    /// without <c>IF EXISTS</c> → Msg 15151; reserved schema names (<c>dbo</c>,
    /// <c>sys</c>, <c>INFORMATION_SCHEMA</c>) → Msg 15150; non-empty schema
    /// (any heap table / view / function / procedure / sequence / trigger /
    /// table type) → Msg 3729 naming the first object encountered. Probe-
    /// confirmed verbatim wording for all three rejection paths against SQL
    /// Server 2025. The schema name is read from the 1-part leaf — real
    /// SQL Server's grammar rejects qualified <c>db.schema</c> at parse;
    /// the simulator's <see cref="BatchContext.ParseObjectName"/> accepts
    /// up to 4 parts but the qualifier is ignored here (no <c>USE</c>).
    /// </summary>
    private static void DropOneSchema(ParserContext context, MultiPartName name, bool ifExists)
    {
        if (context.Batch.IsSkipping)
            return;
        // Ahead of every other check, even a missing or protected schema's and
        // IF EXISTS (probed 2026-09-25 against SQL Server 2025).
        context.CurrentDatabase.RejectWriteWhenReadOnly();
        var schemaName = name.Leaf;
        if (IsReservedSchemaName(context.CurrentDatabase.Collation, schemaName) || context.CurrentDatabase.Collation.Equals(schemaName, "guest"))
            throw SimulatedSqlException.CannotDropProtectedSchema(schemaName);
        if (!LockSchema(context.Batch, context.CurrentDatabase, schemaName, namesChange: true, out var schema))
        {
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropSchemaDoesNotExist(schemaName);
        }
        // DROP SCHEMA needs CONTROL on the schema or the database-scope ALTER
        // ANY SCHEMA — probe-confirmed that schema ALTER alone is NOT enough,
        // unlike every object drop. The denial is the same 15151 a missing
        // schema earns.
        if (!PermissionEnforcement.HasSchemaControl(context.Batch, schema)
            && !PermissionEnforcement.HasDatabasePermission(context.Batch, context.CurrentDatabase, Permission.AlterAnySchema))
        {
            throw SimulatedSqlException.CannotDropSchemaDoesNotExist(schemaName);
        }
        var blocker = FirstSchemaResident(schema);
        if (blocker is not null)
            throw SimulatedSqlException.CannotDropSchemaBecauseNotEmpty(schemaName, blocker);
        if (context.CurrentDatabase.Schemas.TryRemove(schemaName, out var droppedSchema))
            RecordSlotUndo(context, context.CurrentDatabase.Schemas, schemaName, droppedSchema);
        DropSecurablePermissions(context, context.CurrentDatabase, PermissionChecker.ClassSchema, schema.SchemaId);
        if (droppedSchema is not null)
            ExtendedEvents.XeObjectEvents.Note(context.Batch, ExtendedEvents.XeEventKind.ObjectDeleted, context.CurrentDatabase, droppedSchema.SchemaId, "SC", 0, droppedSchema.Name);
        RecordDdlEvent(context, "DROP_SCHEMA", schemaName, schemaName, "SCHEMA", ownerName: Ownership.PrincipalName(context.CurrentDatabase, schema.PrincipalId));
    }

    /// <summary>
    /// Marks the lock timeout of a <c>DROP</c> of <paramref name="kind"/> with
    /// what it ends, whichever of its locks it waited for; always false, for
    /// its filter to let the error go on.
    /// </summary>
    private static bool NoteDropTimeout(BatchContext batch, SimulatedSqlException timedOut, DropTargetKind kind)
    {
        // It doesn't fail as the statements that change a table do.
        if (kind == DropTargetKind.Table)
            batch.CurrentStatement.ChangesTableStructure = false;
        return BatchContext.NoteDefinitionTimeout(timedOut, kind switch
        {
            DropTargetKind.Table or DropTargetKind.Schema => DefinitionTimeout.Statement,
            DropTargetKind.Type => DefinitionTimeout.AsUnderXactAbort,
            _ => DefinitionTimeout.Transaction,
        });
    }

    /// <summary>
    /// Locks an object about to be dropped, and what is granted on it: a
    /// transaction dropping a grantee has taken its rows, and may give them
    /// back.
    /// </summary>
    private static void LockDroppedObject(BatchContext batch, Schema schema, SchemaObject target)
    {
        if (batch.IsSkipping)
            return;
        LockHolders(batch, schema.Database, PermissionChecker.ClassObject, target.ObjectId, target.OwnerPrincipalId);
        batch.LockDefinition(schema, target);
        LockSecurableOwner(batch, schema.Database, PermissionChecker.ClassObject, target.ObjectId);
    }

    /// <summary>What a dropped object takes along: every permission on it goes (probed 2026-12-27 against SQL Server 2025).</summary>
    private static void NoteDroppedObject(ParserContext context, Schema schema, SchemaObject dropped)
    {
        DropSecurablePermissions(context, schema.Database, PermissionChecker.ClassObject, dropped.ObjectId);
        ExtendedEvents.XeObjectEvents.Note(context.Batch, ExtendedEvents.XeEventKind.ObjectDeleted, schema.Database, dropped);
    }

    /// <summary>
    /// The <c>DROP TYPE</c> gate — schema ALTER (or the CONTROL that covers it),
    /// or CONTROL on the type itself. Denial is Msg 218, the same record a
    /// missing type earns, naming the type as written.
    /// </summary>
    private static void RejectUnauthorizedTypeDrop(ParserContext context, Schema schema, MultiPartName name, int userTypeId)
    {
        if (!PermissionEnforcement.HasSchemaAlter(context.Batch, schema)
            && !PermissionEnforcement.HoldsPermission(context.Batch, schema.Database, Permission.Control, PermissionChecker.ClassType, userTypeId, schema.SchemaId))
        {
            throw SimulatedSqlException.TypeDoesNotExist(name.ToString());
        }
    }

    /// <summary>
    /// The object the non-empty-schema rejection names: the first in name
    /// order of everything <paramref name="schema"/> holds in the shared
    /// namespace, its tables' constraints included — so a primary key's
    /// <c>PK__…</c> name comes ahead of its own table's (probed 2026-10-06
    /// against SQL Server 2025) — else a table type of the parallel type
    /// namespace. Null when the schema is completely empty.
    /// </summary>
    private static string? FirstSchemaResident(Schema schema)
    {
        var collation = schema.Database.Collation;
        string? first = null;
        void Consider(string? name)
        {
            if (name is not null && (first is null || collation.Compare(name, first) < 0))
                first = name;
        }
        foreach (var obj in schema.SchemaObjects())
        {
            Consider(obj.Name);
            if (obj is not HeapTable table)
                continue;
            foreach (var key in table.KeyConstraints)
                Consider(key.Name);
            foreach (var check in table.CheckConstraints)
                Consider(check.Name);
            foreach (var foreignKey in table.OutgoingForeignKeys)
                Consider(foreignKey.Name);
            foreach (var column in table.Columns)
                Consider(column.DefaultConstraint?.Name);
            foreach (var edgeConstraint in table.EdgeConstraints)
                Consider(edgeConstraint.Name);
        }
        if (first is not null)
            return first;
        // Then its types and, last, its XML schema collections (probed
        // 2026-12-27 against SQL Server 2025).
        foreach (var (_, tableType) in schema.TableTypes)
            Consider(tableType.Name);
        foreach (var (_, aliasType) in schema.AliasTypes)
            Consider(aliasType.Name);
        if (first is not null)
            return first;
        foreach (var (_, collection) in schema.XmlSchemaCollections)
            Consider(collection.Name);
        return first;
    }

    /// <summary>
    /// Removes one entry from the target schema's <see cref="Schema.Triggers"/>
    /// dict (DML trigger), or from <see cref="Database.DdlTriggers"/> if the
    /// caller follows the trigger name with <c>ON DATABASE</c>. Missing
    /// trigger → Msg 3701 (trigger variant) unless <paramref name="ifExists"/>
    /// is set. Probe-confirmed wording.
    /// </summary>
    /// <remarks>
    /// SQL Server's <c>DROP TRIGGER</c> grammar requires <c>ON DATABASE</c>
    /// for database-scope DDL triggers and forbids it for DML triggers
    /// (probe-confirmed). The simulator peeks the next token to discriminate;
    /// if it's <c>ON</c> followed by <c>DATABASE</c>, the DDL-trigger
    /// dictionary is consulted, otherwise the per-schema DML-trigger dict.
    /// </remarks>
    private static void DropOneTrigger(ParserContext context, MultiPartName name, bool ifExists)
    {
        // The ON { DATABASE | ALL SERVER } trailer scopes every name in the
        // comma list, so look past the rest of the list for it; the last name
        // consumes it, leaving the cursor on its final token for the caller's
        // advance step.
        var scope = PeekTriggerDropScope(context);
        if (scope != TriggerDropScope.Object)
        {
            var checkpoint = context.SaveCheckpoint();
            if (context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.On })
            {
                context.MoveNextRequired();
                _ = IsAllServer(context);
            }
            else
            {
                context.RestoreCheckpoint(checkpoint);
            }
            if (name.Count > 1)
                throw SimulatedSqlException.SchemaPrefixOnScopedTrigger();
        }

        if (context.Batch.IsSkipping)
            return;

        if (scope == TriggerDropScope.Server)
        {
            var registry = context.Simulation.ServerTriggers;
            if (!registry.TryGetValue(name.Leaf, out var existingServer))
            {
                if (ifExists)
                    return;
                throw SimulatedSqlException.CannotDropTriggerDoesNotExist(name.ToString());
            }
            if (!context.Simulation.SessionHoldsServerPermission(context.Connection, Permission.ControlServer))
                throw SimulatedSqlException.DropObjectPermissionDenied("trigger", name.Leaf);
            context.Batch.AcquireStatementLock(existingServer.SchemaLock, LockMode.SchemaModification);
            if (registry.Remove(name.Leaf, out var removedServer) && removedServer is not null)
                RecordDdlUndo(context, () => _ = registry.Set(removedServer));
            return;
        }

        if (scope == TriggerDropScope.Database)
        {
            if (!context.CurrentDatabase.DdlTriggers.TryGetValue(name.Leaf, out var existingDdl))
            {
                if (ifExists)
                    return;
                throw SimulatedSqlException.CannotDropTriggerDoesNotExist(name.ToString());
            }
            if (!PermissionEnforcement.HasDatabasePermission(context.Batch, context.CurrentDatabase, Permission.AlterAnyDatabaseDdlTrigger))
                throw SimulatedSqlException.DropObjectPermissionDenied("trigger", name.Leaf);
            context.Batch.AcquireStatementLock(existingDdl.SchemaLock, LockMode.SchemaModification);
            if (!context.CurrentDatabase.DdlTriggers.TryRemove(name.Leaf, out var removedDdl) && !ifExists)
                throw SimulatedSqlException.CannotDropTriggerDoesNotExist(name.ToString());
            if (removedDdl is not null)
                RecordSlotUndo(context, context.CurrentDatabase.DdlTriggers, name.Leaf, removedDdl);
            RecordDdlEvent(context, "DROP_TRIGGER", EventSchemaName(name), name.Leaf, "TRIGGER");
            return;
        }

        var schema = context.Batch.TryResolveSchemaToChange(name, types: false, out var resolved) ? resolved : null;
        if (schema is not null)
        {
            // Its table ahead of its name (see LockObjectThenName).
            LockObjectThenName(context.Batch, schema, schema.Triggers, name.Leaf, standing =>
            {
                if (standing.Parent is HeapTable changed && !schema.Database.IsReadOnly
                    && PermissionEnforcement.HasObjectAlter(context.Batch, schema.Database, changed.ObjectId, changed.SchemaId))
                {
                    context.Batch.AcquireTableRedefinitionLock(changed);
                }
            });
            RejectDropOfOtherKind(schema, name, "TRIGGER");
        }
        if (schema is null || !schema.Triggers.TryGetValue(name.Leaf, out var existing))
        {
            if (schema is not null)
                context.Batch.ReleaseDefinitionName(schema, name.Leaf);
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropTriggerDoesNotExist(name.ToString());
        }

        // A read-only database refuses the drop, but only once the object
        // is known to exist — real reports the ordinary not-found error first.
        schema.Database.RejectWriteWhenReadOnly();

        // A DML trigger isn't a grantable securable of its own: real gates its
        // DROP on ALTER of the parent table / view (probe-confirmed).
        if (!PermissionEnforcement.HasObjectAlter(
                context.Batch, schema.Database, existing.Parent.ObjectId, existing.Parent.SchemaId))
        {
            throw SimulatedSqlException.DropObjectPermissionDenied("trigger", name.Leaf);
        }
        context.Batch.LockDefinition(schema, existing);
        RejectChangeOfPlanGuideModule(schema.Database, existing, name.ToString(), alter: false);
        if (existing.Parent is HeapTable parent)
        {
            context.Batch.AcquireTableRedefinitionLock(parent);
            HoldChangedTableName(context.Batch, parent);
        }
        else
        {
            context.Batch.AcquireTransactionLock(existing.Parent.SchemaLock, LockMode.SchemaModification);
        }
        if (!schema.Triggers.TryRemove(name.Leaf, out var removed) && !ifExists)
            throw SimulatedSqlException.CannotDropTriggerDoesNotExist(name.ToString());
        if (removed is not null)
        {
            RecordSlotUndo(context, schema.Triggers, name.Leaf, removed);
            if (existing.Parent is HeapTable parentTable)
                VersionStore.NoteDefinitionChange(context.Batch, parentTable);
        }
        if (removed is not null)
            ExtendedEvents.XeObjectEvents.Note(context.Batch, ExtendedEvents.XeEventKind.ObjectDeleted, schema.Database, removed);
        RecordDdlEvent(
            context, "DROP_TRIGGER", schema.Name, name.Leaf, "TRIGGER",
            existing.Parent.Name,
            existing.Parent is View ? "VIEW" : "TABLE");
    }

    private enum TriggerDropScope { Object, Database, Server }

    /// <summary>
    /// The scope a <c>DROP TRIGGER</c> list names: past the remaining
    /// <c>, name</c> entries, an <c>ON DATABASE</c> or <c>ON ALL SERVER</c>
    /// trailer, else a DML trigger's schema scope. The cursor doesn't move.
    /// </summary>
    private static TriggerDropScope PeekTriggerDropScope(ParserContext context)
    {
        var checkpoint = context.SaveCheckpoint();
        try
        {
            while (true)
            {
                switch (context.GetNextOptional())
                {
                    case Operator { Character: ',' }:
                        if (context.GetNextOptional() is not Name)
                            return TriggerDropScope.Object;
                        _ = BatchContext.ParseObjectName(context);
                        continue;
                    case ReservedKeyword { Keyword: Keyword.On }:
                        context.MoveNextOptional();
                        // A DML trigger takes no ON: anything but DATABASE or
                        // ALL SERVER after it is a syntax error there (probed
                        // 2026-10-04 against SQL Server 2025).
                        return context.Token is ReservedKeyword { Keyword: Keyword.Database } ? TriggerDropScope.Database
                            : IsAllServer(context) ? TriggerDropScope.Server
                            : throw SimulatedSqlException.SyntaxErrorNear(context);
                    default:
                        return TriggerDropScope.Object;
                }
            }
        }
        finally
        {
            context.RestoreCheckpoint(checkpoint);
        }
    }

    /// <summary>
    /// Removes one entry from the target schema's <see cref="Schema.Sequences"/>
    /// dict. Missing sequence → Msg 3701 (sequence variant) unless
    /// <paramref name="ifExists"/> is set.
    /// </summary>
    private static void DropOneSequence(ParserContext context, MultiPartName name, bool ifExists)
    {
        if (context.Batch.IsSkipping)
            return;
        var schema = context.Batch.TryResolveSchemaToChange(name, types: false, out var resolved) ? resolved : null;
        if (schema is not null)
        {
            context.Batch.LockDefinitionName(schema, name.Leaf);
            RejectDropOfOtherKind(schema, name, "SEQUENCE");
        }
        if (schema is null || !schema.Sequences.TryGetValue(name.Leaf, out var existing))
        {
            if (schema is not null)
                context.Batch.ReleaseDefinitionName(schema, name.Leaf);
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropSequenceDoesNotExist(name.ToString());
        }

        // A read-only database refuses the drop, but only once the object
        // is known to exist — real reports the ordinary not-found error first.
        schema.Database.RejectWriteWhenReadOnly();

        if (!PermissionEnforcement.HasDropAuthority(context.Batch, schema, existing.ObjectId))
            throw SimulatedSqlException.DropObjectPermissionDenied("sequence", name.Leaf);
        // A column default drawing from the sequence holds it, and real names
        // the default constraint (probed 2026-10-04 against SQL Server 2025).
        if (DefaultConstraintDrawingFrom(schema.Database, existing) is { } holder)
            throw SimulatedSqlException.CannotDropReferencedBySchemaBoundObject("DROP SEQUENCE", name.ToString(), holder);
        LockDroppedObject(context.Batch, schema, existing);
        if (!schema.Sequences.TryRemove(name.Leaf, out var removed) && !ifExists)
            throw SimulatedSqlException.CannotDropSequenceDoesNotExist(name.ToString());
        if (removed is not null)
            RecordSlotUndo(context, schema.Sequences, name.Leaf, removed);
        if (removed is not null)
            NoteDroppedObject(context, schema, removed);
        RecordDdlEvent(context, "DROP_SEQUENCE", schema.Name, name.Leaf, "SEQUENCE");
    }

    /// <summary>
    /// The name of a default constraint in <paramref name="database"/> whose
    /// expression draws from <paramref name="sequence"/>, or null when none does.
    /// </summary>
    private static string? DefaultConstraintDrawingFrom(Database database, Sequence sequence)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
            {
                foreach (var column in table.Columns)
                {
                    if (column is not { DefaultConstraint: { } constraint, Default: { } expression })
                        continue;
                    var draws = false;
                    expression.Walk((node, _) =>
                    {
                        draws |= node is Parser.Expressions.NextValueFor reference && ReferenceEquals(reference.Sequence, sequence);
                        return !draws;
                    });
                    if (draws)
                        return constraint.Name;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Removes one entry from the target schema's <see cref="Schema.TableTypes"/>
    /// or <see cref="Schema.AliasTypes"/> dict (the two share the type-name
    /// namespace). Probe-confirmed wording on the two failure modes against
    /// SQL Server 2025: missing without IF EXISTS → Msg 218; table-type
    /// referenced by at least one procedure → Msg 3732 (the simulator scans
    /// every procedure in the database and names the first one found — real
    /// SQL Server does the same, naming a single referencing object even
    /// when more than one exists). Types don't participate in the undo log
    /// (same convention as CREATE / DROP regular tables — only temp-table
    /// DDL is transactional).
    /// </summary>
    private static void DropOneType(ParserContext context, MultiPartName name, bool ifExists)
    {
        if (context.Batch.IsSkipping)
            return;
        var schema = context.Batch.TryResolveSchemaToChange(name, types: true, out var resolved) ? resolved : null;
        if (schema is not null)
            context.Batch.LockDefinitionName(schema, name.Leaf, types: true);
        if (schema is not null && schema.AliasTypes.TryGetValue(name.Leaf, out var alias))
        {
            schema.Database.RejectWriteWhenReadOnly();
            RejectUnauthorizedTypeDrop(context, schema, name, alias.UserTypeId);
            LockHolders(context.Batch, schema.Database, PermissionChecker.ClassType, alias.UserTypeId, alias.OwnerPrincipalId);
            LockSecurableOwner(context.Batch, schema.Database, PermissionChecker.ClassType, alias.UserTypeId);
            if (FirstAliasTypeReference(context.Simulation, schema.Database, alias) is { } referencing)
                throw SimulatedSqlException.CannotDropTypeBecauseReferenced(name.ToString(), referencing);
            if (schema.AliasTypes.TryRemove(name.Leaf, out var droppedAlias))
            {
                RecordSlotUndo(context, schema.AliasTypes, name.Leaf, droppedAlias);
                DropSecurablePermissions(context, schema.Database, PermissionChecker.ClassType, droppedAlias.UserTypeId);
            }
            if (droppedAlias is not null)
                ExtendedEvents.XeObjectEvents.Note(context.Batch, ExtendedEvents.XeEventKind.ObjectDeleted, schema.Database, droppedAlias.UserTypeId, "TY", 0, droppedAlias.Name);
            RecordDdlEvent(context, "DROP_TYPE", schema.Name, name.Leaf, "TYPE");
            return;
        }
        if (schema is null || !schema.TableTypes.TryGetValue(name.Leaf, out var tableType))
        {
            if (schema is not null)
                context.Batch.ReleaseDefinitionName(schema, name.Leaf, types: true);
            if (ifExists)
                return;
            throw SimulatedSqlException.TypeDoesNotExist(name.ToString());
        }

        // A read-only database refuses the drop, but only once the object
        // is known to exist — real reports the ordinary not-found error first.
        schema.Database.RejectWriteWhenReadOnly();

        RejectUnauthorizedTypeDrop(context, schema, name, tableType.UserTypeId);
        LockHolders(context.Batch, schema.Database, PermissionChecker.ClassType, tableType.UserTypeId, tableType.OwnerPrincipalId);
        context.Batch.LockDefinition(schema, tableType, types: true);
        LockSecurableOwner(context.Batch, schema.Database, PermissionChecker.ClassType, tableType.UserTypeId);
        // Any parameter of the type keeps it, a temporary procedure's too.
        foreach (var proc in ProceduresOver(context.Simulation, schema.Database))
        {
            if (Array.Exists(proc.Parameters, param => ReferenceEquals(param.TableType, tableType)))
                throw SimulatedSqlException.CannotDropTypeBecauseReferenced(name.ToString(), proc.Name);
        }
        foreach (var (_, s) in schema.Database.Schemas)
        {
            foreach (var (_, function) in s.Functions)
            {
                foreach (var param in function.Parameters)
                {
                    if (ReferenceEquals(param.TableType, tableType))
                        throw SimulatedSqlException.CannotDropTypeBecauseReferenced(name.ToString(), function.Name);
                }
            }
        }
        if (schema.TableTypes.TryRemove(name.Leaf, out var droppedTableType))
        {
            RecordSlotUndo(context, schema.TableTypes, name.Leaf, droppedTableType);
            DropSecurablePermissions(context, schema.Database, PermissionChecker.ClassType, droppedTableType.UserTypeId);
        }
        if (droppedTableType is not null)
            ExtendedEvents.XeObjectEvents.Note(context.Batch, ExtendedEvents.XeEventKind.ObjectDeleted, schema.Database, droppedTableType.UserTypeId, "TY", 0, droppedTableType.Name);
        RecordDdlEvent(context, "DROP_TYPE", schema.Name, name.Leaf, "TYPE");
    }

    /// <summary>The procedures whose names resolve in <paramref name="database"/>, the temporary ones created there included, which live in <c>tempdb</c>.</summary>
    private static IEnumerable<Procedure> ProceduresOver(Simulation simulation, Database database)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, procedure) in schema.Procedures)
            {
                if (procedure.TemporaryBindingDatabase is null)
                    yield return procedure;
            }
        }
        foreach (var (_, procedure) in simulation.TempdbDbo.Procedures)
        {
            if (ReferenceEquals(procedure.TemporaryBindingDatabase, database))
                yield return procedure;
        }
    }

    /// <summary>
    /// The object an alias type still types a column or parameter of — a
    /// table, a table type (by its backing name), a procedure or a function —
    /// which <c>DROP TYPE</c>'s Msg 3732 names; real names the one of lowest
    /// object id when several do (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static string? FirstAliasTypeReference(Simulation simulation, Database database, AliasType alias)
    {
        (int Id, string Name)? first = null;
        void Consider(int id, string name)
        {
            if (first is null || id < first.Value.Id)
                first = (id, name);
        }
        static bool Types(HeapColumn[] columns, AliasType alias) =>
            Array.Exists(columns, column => ReferenceEquals(column.AliasType, alias));

        foreach (var procedure in ProceduresOver(simulation, database))
        {
            if (Array.Exists(procedure.Parameters, parameter => ReferenceEquals(parameter.AliasType, alias)))
                Consider(procedure.ObjectId, procedure.Name);
        }
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
            {
                if (Types(table.Columns, alias))
                    Consider(table.ObjectId, table.Name);
            }
            foreach (var (_, tableType) in schema.TableTypes)
            {
                if (Types(tableType.Columns, alias))
                    Consider(tableType.ObjectId, tableType.BackingTableName);
            }
            foreach (var (_, function) in schema.Functions)
            {
                if (Array.Exists(function.Parameters, parameter => ReferenceEquals(parameter.AliasType, alias))
                    || (function is ScalarFunction scalar && ReferenceEquals(scalar.ReturnAliasType, alias))
                    || (function is MultiStatementTableValuedFunction multiStatement && Types(multiStatement.OutputColumns, alias)))
                {
                    Consider(function.ObjectId, function.Name);
                }
            }
        }
        return first?.Name;
    }

    /// <summary>
    /// Removes one entry from the target schema's <see cref="Schema.Procedures"/>
    /// dict. Missing procedure → Msg 3701 (procedure variant) unless
    /// <paramref name="ifExists"/> is set. Same shape as
    /// <see cref="DropOneFunction"/> / <see cref="DropOneView"/> —
    /// procedures don't participate in the undo log either.
    /// </summary>
    private static void DropOneProcedure(ParserContext context, MultiPartName name, bool ifExists)
    {
        if (context.Batch.IsSkipping)
            return;
        if (BatchContext.IsLocalTempName(name.Leaf) || BatchContext.IsGlobalTempName(name.Leaf))
        {
            DropTemporaryProcedure(context, name.Leaf, ifExists);
            return;
        }
        var schema = context.Batch.TryResolveSchemaToChange(name, types: false, out var resolved) ? resolved : null;
        if (schema is not null)
        {
            context.Batch.LockDefinitionName(schema, name.Leaf);
            RejectDropOfOtherKind(schema, name, "PROCEDURE");
        }
        if (schema is null || !schema.Procedures.TryGetValue(name.Leaf, out var existing))
        {
            if (schema is not null)
                context.Batch.ReleaseDefinitionName(schema, name.Leaf);
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropProcedureDoesNotExist(name.ToString());
        }

        // A read-only database refuses the drop, but only once the object
        // is known to exist — real reports the ordinary not-found error first.
        schema.Database.RejectWriteWhenReadOnly();

        if (!PermissionEnforcement.HasDropAuthority(context.Batch, schema, existing.ObjectId))
            throw SimulatedSqlException.DropObjectPermissionDenied("procedure", name.Leaf);
        LockDroppedObject(context.Batch, schema, existing);
        RejectChangeOfPlanGuideModule(schema.Database, existing, name.ToString(), alter: false);
        if (!schema.Procedures.TryRemove(name.Leaf, out var removed) && !ifExists)
            throw SimulatedSqlException.CannotDropProcedureDoesNotExist(name.ToString());
        if (removed is not null)
            RecordSlotUndo(context, schema.Procedures, name.Leaf, removed);
        if (removed is not null)
            NoteDroppedObject(context, schema, removed);
        RecordDdlEvent(context, "DROP_PROCEDURE", schema.Name, name.Leaf, "PROCEDURE");
    }

    /// <summary>
    /// <see cref="DropOneProcedure"/> for a temporary procedure, which any
    /// session that sees it may drop: a temporary table of the name is Msg
    /// 3705, and a name the session doesn't see Msg 3701 naming the leaf
    /// (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static void DropTemporaryProcedure(ParserContext context, string leaf, bool ifExists)
    {
        var schema = context.Simulation.TempdbDbo;
        var key = context.Batch.TemporaryProcedureKey(leaf);
        context.Batch.LockDefinitionName(schema, key);
        if (!schema.Procedures.TryGetValue(key, out var existing))
        {
            context.Batch.ReleaseDefinitionName(schema, key);
            if (BatchContext.IsLocalTempName(leaf) ? context.Batch.Connection.TempTables.ContainsKey(leaf) : context.Simulation.GlobalTempTables.ContainsKey(leaf))
                throw SimulatedSqlException.CannotUseDropWithObjectKind("PROCEDURE", leaf, "table", "TABLE");
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropProcedureDoesNotExist(leaf);
        }
        context.Batch.LockDefinition(schema, existing);
        if (schema.Procedures.TryRemove(key, out var removed))
            RecordSlotUndo(context, schema.Procedures, key, removed);
    }

    /// <summary>
    /// Removes one entry from the target schema's <see cref="Schema.Views"/>
    /// dict. Missing view → Msg 3701 (view variant) unless
    /// <paramref name="ifExists"/> is set.
    /// </summary>
    private static void DropOneView(ParserContext context, MultiPartName name, bool ifExists)
    {
        if (context.Batch.IsSkipping)
            return;
        var schema = context.Batch.TryResolveSchemaToChange(name, types: false, out var resolved) ? resolved : null;
        if (schema is not null)
        {
            context.Batch.LockDefinitionName(schema, name.Leaf);
            RejectDropOfOtherKind(schema, name, "VIEW");
        }
        if (schema is null || !schema.Views.TryGetValue(name.Leaf, out var droppedView))
        {
            if (schema is not null)
                context.Batch.ReleaseDefinitionName(schema, name.Leaf);
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropViewDoesNotExist(name.ToString());
        }

        // A read-only database refuses the drop, but only once the object
        // is known to exist — real reports the ordinary not-found error first.
        schema.Database.RejectWriteWhenReadOnly();

        if (!PermissionEnforcement.HasDropAuthority(context.Batch, schema, droppedView.ObjectId))
            throw SimulatedSqlException.DropObjectPermissionDenied("view", name.Leaf);
        LockDroppedObject(context.Batch, schema, droppedView);
        RejectDropOfSchemaBoundReferent(context.CurrentDatabase, droppedView, "DROP VIEW", name);
        if (!schema.Views.TryRemove(name.Leaf, out _))
        {
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropViewDoesNotExist(name.ToString());
        }
        var formerBases = droppedView.ReferencedBaseTables;
        DetachIndexedViewDependencies(droppedView);
        RecordDdlUndo(context, () =>
        {
            schema.Views[name.Leaf] = droppedView;
            ReattachIndexedViewDependencies(droppedView, formerBases);
        });
        CascadeDropTriggers(context, droppedView);
        NoteDroppedObject(context, schema, droppedView);
        RecordDdlEvent(context, "DROP_VIEW", schema.Name, name.Leaf, "VIEW");
    }

    /// <summary>
    /// Drops one function — or, for <c>DROP AGGREGATE</c>
    /// (<paramref name="aggregate"/>), one CLR aggregate, which shares the
    /// function namespace but answers only to its own <c>DROP</c> (Msg 3705
    /// either way round, probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// Routing mirrors <see cref="DropOneTable"/>'s regular-table branch:
    /// resolve the schema, lookup the leaf, raise Msg 3701 (function variant)
    /// on miss unless <paramref name="ifExists"/> is set.
    /// </remarks>
    private static void DropOneFunction(ParserContext context, MultiPartName name, bool ifExists, bool aggregate = false)
    {
        if (context.Batch.IsSkipping)
            return;
        var schema = context.Batch.TryResolveSchemaToChange(name, types: false, out var resolved) ? resolved : null;
        if (schema is not null)
        {
            context.Batch.LockDefinitionName(schema, name.Leaf);
            RejectDropOfOtherKind(schema, name, aggregate ? "AGGREGATE" : "FUNCTION");
        }
        if (schema is null || !schema.Functions.TryGetValue(name.Leaf, out var existing))
        {
            if (schema is not null)
                context.Batch.ReleaseDefinitionName(schema, name.Leaf);
            if (ifExists)
                return;
            throw aggregate
                ? SimulatedSqlException.CannotDropAggregateDoesNotExist(name.ToString())
                : SimulatedSqlException.CannotDropFunctionDoesNotExist(name.ToString());
        }

        // A read-only database refuses the drop, but only once the object
        // is known to exist — real reports the ordinary not-found error first.
        schema.Database.RejectWriteWhenReadOnly();

        if (!PermissionEnforcement.HasDropAuthority(context.Batch, schema, existing.ObjectId))
            throw SimulatedSqlException.DropObjectPermissionDenied("function", name.Leaf);
        LockDroppedObject(context.Batch, schema, existing);
        RejectDropOfSchemaBoundReferent(context.CurrentDatabase, existing, "DROP FUNCTION", name);
        RejectChangeOfPlanGuideModule(schema.Database, existing, name.ToString(), alter: false);
        if (existing is UserDefinedFunction function && SchemaBinding.FindReferencingConstraint(context.CurrentDatabase, function) is { } constraint)
            throw SimulatedSqlException.CannotDropReferencedBySchemaBoundObject("DROP FUNCTION", name.ToString(), constraint);
        if (!schema.Functions.TryRemove(name.Leaf, out var removed) && !ifExists)
            throw SimulatedSqlException.CannotDropFunctionDoesNotExist(name.ToString());
        if (removed is not null)
            RecordSlotUndo(context, schema.Functions, name.Leaf, removed);
        if (removed is not null)
            NoteDroppedObject(context, schema, removed);
        if (!aggregate)
            RecordDdlEvent(context, "DROP_FUNCTION", schema.Name, name.Leaf, "FUNCTION");
    }

    private static void DropOneTable(ParserContext context, MultiPartName name, bool ifExists)
    {
        // In a skipped IF branch, gate both the existence check (Msg 3701)
        // and the dict removal: `IF OBJECT_ID('foo','U') IS NOT NULL DROP
        // TABLE foo` when foo doesn't exist should silently skip the un-taken
        // branch rather than raise.
        if (context.Batch.IsSkipping)
            return;
        var isLocalTempTable = BatchContext.IsLocalTempName(name.Leaf);
        var isGlobalTempTable = BatchContext.IsGlobalTempName(name.Leaf);
        var isTempTable = isLocalTempTable || isGlobalTempTable;
        // For temp tables a qualifier is cosmetic (real SQL Server ignores it
        // — `tempdb..#foo` and `tempdb.dbo.#foo` both resolve the same way,
        // and `##foo` accepts the same qualifier shapes). For regular tables
        // the schema is looked up through CurrentDatabase.Schemas; a missing
        // schema or db-mismatched 3-part name surfaces the standard Msg 3701
        // below.
        Schema? schema = null;
        var destination = isLocalTempTable
            ? context.Batch.Connection.TempTables
            : isGlobalTempTable
                ? context.Batch.Connection.Simulation.GlobalTempTables
                : context.Batch.TryResolveSchemaToChange(name, types: false, out schema) ? schema.HeapTables : null;
        // The table ahead of its name (see LockObjectThenName), whose lock
        // then finds what an uncommitted change to the name left.
        if (schema is not null)
        {
            LockObjectThenName(context.Batch, schema, schema.HeapTables, name.Leaf, standing =>
            {
                if (schema.Database.IsReadOnly || !PermissionEnforcement.HasDropAuthority(context.Batch, schema, standing.ObjectId))
                    return;
                context.Batch.AcquireTableRedefinitionLock(standing);
                LockHolders(context.Batch, schema.Database, PermissionChecker.ClassObject, standing.ObjectId, standing.OwnerPrincipalId);
                LockSecurableOwner(context.Batch, schema.Database, PermissionChecker.ClassObject, standing.ObjectId);
            });
        }
        if (destination is null || !destination.TryGetValue(name.Leaf, out var removedTable))
        {
            // A name belonging to another object kind — a synonym above all,
            // since `DROP TABLE syn` reads as dropping what the synonym points
            // at — raises Msg 3705 naming that kind, and IF EXISTS doesn't
            // suppress it (the object does exist).
            if (schema is not null)
            {
                RejectDropOfOtherKind(schema, name, "TABLE");
                context.Batch.ReleaseDefinitionName(schema, name.Leaf);
            }
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropTableDoesNotExist(name.Written);
        }
        // A read-only database refuses the drop, once the table is known to
        // exist. Temp tables live in tempdb and are exempt however the session's
        // own database is set.
        removedTable.OwningDatabase?.RejectWriteWhenReadOnly();

        // DROP TABLE needs ALTER on the schema or CONTROL on the table itself
        // (a plain object-scope ALTER is insufficient, probe-confirmed); a
        // non-privileged principal gets Msg 3701 sev 14 state 20. Temp tables
        // are session-owned and exempt.
        if (!isTempTable && schema is not null && !PermissionEnforcement.HasDropAuthority(context.Batch, schema, removedTable.ObjectId))
            throw SimulatedSqlException.DropObjectPermissionDenied("table", name.Leaf);
        // Sch-M on the target table, waiting for any concurrent reader or
        // writer to drain and honoring the connection's @@LOCK_TIMEOUT so a
        // stuck one surfaces Msg 1222 instead of hanging the DROP. A
        // permanent table's, taken above, is held to the transaction's end,
        // which a reader finding it meanwhile waits on; a temp table's, out of
        // every other session's reach, to the statement's.
        if (schema is not null)
        {
            context.Batch.NoteDefinedObject(schema, name.Leaf, removedTable.ObjectId, prior: true);
        }
        else
        {
            context.Batch.AcquireStatementLock(removedTable.SchemaLock, LockMode.SchemaModification);
        }
        // DROP TABLE on a system-versioned temporal parent or its history
        // sibling is rejected — caller must ALTER TABLE … SET (SYSTEM_VERSIONING
        // = OFF) first (probe-confirmed Msg 13552 wording against SQL Server
        // 2025). Applies to permanent tables only; temp tables can't be
        // temporal so the gate doesn't fire there.
        if (removedTable.IsCaptureTable)
            throw SimulatedSqlException.CdcTableInUse(name.Written);
        if (!isTempTable && (removedTable.IsHistoryTable || removedTable.SystemVersioning is not null))
            throw SimulatedSqlException.CannotDropTemporalTable(QualifyTableName(removedTable, context.CurrentDatabase));
        // FK protection: refuse to drop a table that is the parent (referenced
        // table) of any FK constraint. Real names the table **as the statement
        // wrote it**, minus any brackets: `DROP TABLE t` reports 't' while
        // both `DROP TABLE dbo.t` and `DROP TABLE [dbo].[t]` report 'dbo.t'
        // (probe-confirmed against SQL Server 2025). Reporting the stored leaf
        // matches only the unqualified spelling. The table's own
        // self-reference doesn't count; it goes with the table.
        if (removedTable.IncomingForeignKeys.Exists(fk => fk.ChildTable != removedTable))
            throw SimulatedSqlException.CannotDropTableReferencedByForeignKey(name.ToString());
        if (schema is not null)
            RejectDropOfPlanGuideTriggerTable(schema.Database, removedTable, name.ToString());
        // A node table an edge constraint names can't go either, though its
        // own edges may (probed 2026-09-27 against SQL Server 2025).
        if (removedTable.GraphKind == GraphTableKind.Node && schema is not null
            && EdgeConstraintsReferencing(schema.Database, removedTable).Exists(pair => !ReferenceEquals(pair.Edge, removedTable)))
        {
            throw SimulatedSqlException.NodeTableReferencedByEdgeConstraint(name.ToString());
        }
        // Schema-binding protection, which real applies after the FK gate
        // (probe-confirmed: a table that is both an FK parent and a
        // schema-bound view's base reports Msg 3726). Temp tables are exempt —
        // a schema-bound body can't name one.
        if (!isTempTable && schema is not null)
        {
            RejectDropOfSchemaBoundReferent(context.CurrentDatabase, removedTable, "DROP TABLE", name);
            RejectDropOfPolicyTarget(context.CurrentDatabase, removedTable, name);
        }
        HoldTemporaryConstraintNames(context.Batch, removedTable);
        if (removedTable.CaptureInstances.Length != 0)
            context.Connection.Simulation.DropInstances(context.Batch, removedTable, removedTable.CaptureInstances);
        if (isLocalTempTable)
        {
            context.Connection.RemoveTempTable(removedTable);
        }
        else if (!destination.TryRemove(name.Leaf, out _))
        {
            if (ifExists)
                return;
            throw SimulatedSqlException.CannotDropTableDoesNotExist(name.Written);
        }
        VersionStore.NoteRedefined(context.Batch, removedTable);
        if (schema is not null)
            DropSecurablePermissions(context, schema.Database, PermissionChecker.ClassObject, removedTable.ObjectId);
        ExtendedEvents.XeObjectEvents.NoteTable(context.Batch, ExtendedEvents.XeEventKind.ObjectDeleted, removedTable);
        // DROP TABLE participates in transaction rollback, restoring the
        // table with its rows (probe-confirmed).
        if (isTempTable && context.Connection.CurrentTransaction is { } tx)
        {
            if (isLocalTempTable)
                tx.UndoLog.RecordLocalTempTableRemoval(context.Connection, removedTable);
            else
                tx.UndoLog.RecordTempTableRemoval(destination, name.Leaf, removedTable);
            VersionStore.SettleDefinitions(context.Batch);
        }
        else
        {
            // Detach the dropped child's outgoing FKs from each parent's
            // IncomingForeignKeys list so future DROP TABLE on the parent
            // doesn't see a stale reference. The FK protection check above
            // guarantees this table had no incoming FKs.
            foreach (var fk in removedTable.OutgoingForeignKeys)
            {
                _ = fk.ReferencedTable.IncomingForeignKeys.RemoveAll(other => ReferenceEquals(other, fk));
                VersionStore.NoteRedefined(context.Batch, fk.ReferencedTable);
            }
            RecordDdlUndo(context, () =>
            {
                destination[name.Leaf] = removedTable;
                foreach (var fk in removedTable.OutgoingForeignKeys)
                {
                    if (!ReferenceEquals(fk.ReferencedTable, removedTable))
                        fk.ReferencedTable.IncomingForeignKeys.Add(fk);
                }
            }, logLength: 3200);
            CascadeDropTriggers(context, removedTable);
            RecordDdlEvent(context, "DROP_TABLE", schema?.Name ?? Database.DefaultSchemaName, name.Leaf, "TABLE");
        }
    }

    /// <summary>
    /// Parses <c>DROP INDEX [IF EXISTS] name ON table [, name ON table, …]</c>.
    /// Cursor on entry: <c>INDEX</c> keyword (already consumed by
    /// <see cref="TryParseDrop"/>). Each entry resolves independently:
    /// missing parent table raises Msg 3701 St 6; missing index on a found
    /// table raises Msg 3701 St 7; dropping a system index that backs a
    /// PRIMARY KEY or UNIQUE constraint raises Msg 3723. <c>IF EXISTS</c>
    /// suppresses the missing-index branches; the dup-on-PK rejection
    /// fires regardless (real SQL Server's behavior — IF EXISTS only
    /// gates the does-not-exist path).
    /// </summary>
    private static bool TryParseDropIndex(ParserContext context)
    {
        context.MoveNextRequired();
        var ifExists = false;
        if (context.Token is ReservedKeyword { Keyword: Keyword.If })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Exists })
                return false;
            ifExists = true;
            context.MoveNextRequired();
        }

        List<(string IndexName, MultiPartName TableName, bool OldSyntax, DropIndexOptions Options)> entries = [];
        while (true)
        {
            var firstName = BatchContext.ParseObjectName(context);
            // The deprecated `db..#t.index` form reads its temporary table's
            // name as any other (probed 2026-10-16 against SQL Server 2025).
            if (firstName.Count == 4 && BatchContext.TemporaryTableName(context, WithoutLeaf(firstName)) is { Count: 1 } temporary)
                firstName = temporary.WithAddedPart(firstName.Leaf);
            context.MoveNextOptional();
            string indexName;
            MultiPartName tableName;
            var oldSyntax = context.Token is not ReservedKeyword { Keyword: Keyword.On };
            var options = default(DropIndexOptions);
            if (!oldSyntax)
            {
                // Standard `index_name ON table` form.
                indexName = firstName.Leaf;
                context.MoveNextRequired();
                tableName = BatchContext.TableDefinitionName(context, BatchContext.ParseObjectName(context));
                context.MoveNextOptional();
                options = ParseDropIndexOptions(context);
            }
            else
            {
                // Deprecated `table.index` (also `schema.table.index`) form,
                // accepted by real SQL Server: the rightmost segment names the
                // index, the remaining left segments name the table. A missing
                // index still raises Msg 3701 through DropOneIndex. It takes no
                // database prefix (Msg 166, probed 2026-10-05 against SQL
                // Server 2025).
                if (firstName.Count < 2)
                    throw SimulatedSqlException.DropIndexNeedsTableAndIndex();
                if (firstName.Count > 3)
                    throw SimulatedSqlException.SecurityPolicyNameDatabaseQualified("DROP INDEX");
                indexName = firstName.Leaf;
                tableName = WithoutLeaf(firstName);
            }
            entries.Add((indexName, tableName, oldSyntax, options));

            if (context.Token is not Operator { Character: ',' })
                break;
            context.MoveNextRequired();
        }
        // An online drop stands alone (probed 2026-10-05 against SQL Server 2025).
        if (entries.Count > 1 && entries.Exists(static entry => entry.Options.Online))
            throw SimulatedSqlException.OnlineDropIndexMustStandAlone();
        foreach (var (indexName, tableName, oldSyntax, options) in entries)
            DropOneIndex(context, indexName, tableName, ifExists, oldSyntax, options);
        return true;
    }

    /// <summary>
    /// What a <c>DROP INDEX … ON table WITH (…)</c> clause wrote:
    /// <c>ONLINE = ON</c>, and whether it named <c>MAXDOP</c> or <c>MOVE TO</c>
    /// (with its filegroup or partition scheme and column), the clauses only a
    /// clustered index's drop takes.
    /// </summary>
    private readonly struct DropIndexOptions(bool online, bool clusteredOnly, Schemas.DataSpaceClause? moveTo)
    {
        public readonly bool Online = online;
        public readonly bool ClusteredOnly = clusteredOnly;
        public readonly Schemas.DataSpaceClause? MoveTo = moveTo;
    }

    /// <summary>
    /// Parses a <c>DROP INDEX</c> entry's <c>WITH ( ONLINE = ON | OFF | MAXDOP
    /// = n | MOVE TO place [, …] )</c> list, refusing what real does while
    /// compiling (probed 2026-10-05 against SQL Server 2025): another index
    /// option is Msg 102 near its name, an unknown name Msg 155 then 102, a
    /// low-priority list after <c>ONLINE</c> Msg 102 near its parenthesis and a
    /// <c>MAXDOP</c> past 32767 Msg 304.
    /// </summary>
    private static DropIndexOptions ParseDropIndexOptions(ParserContext context)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            return default;
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        bool online = false, clusteredOnly = false;
        Schemas.DataSpaceClause? moveTo = null;
        while (true)
        {
            var nameToken = context.GetNextRequired();
            if (nameToken is not StringToken { Span: var name })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (name.Equals("ONLINE", StringComparison.OrdinalIgnoreCase))
            {
                if (context.GetNextRequired() is not Operator { Character: '=' }
                    || context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.On or Keyword.Off } toggle)
                {
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                }
                online = toggle.Keyword == Keyword.On;
            }
            else if (name.Equals("MAXDOP", StringComparison.OrdinalIgnoreCase))
            {
                if (context.GetNextRequired() is not Operator { Character: '=' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.MoveNextRequired();
                if (ReadIntegerOptionLiteral(context) > 32767)
                    throw SimulatedSqlException.IndexMaxDopOutOfRange(context.Token.Source.ToString());
                clusteredOnly = true;
            }
            else if (name.Equals("MOVE", StringComparison.OrdinalIgnoreCase))
            {
                if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.To })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                context.MoveNextRequired();
                var place = ReadDataSpaceName(context);
                List<string>? columns = null;
                if (context.GetNextRequired() is Operator { Character: '(' })
                {
                    columns = [];
                    do
                    {
                        if (context.GetNextRequired() is not Name column)
                            throw SimulatedSqlException.SyntaxErrorNear(context);
                        columns.Add(column.Value);
                        context.MoveNextRequired();
                    } while (context.Token is Operator { Character: ',' });
                    if (context.Token is not Operator { Character: ')' })
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    context.MoveNextRequired();
                }
                moveTo = new Schemas.DataSpaceClause(place, columns);
                clusteredOnly = true;
                if (context.Token is Operator { Character: ',' })
                    continue;
                if (context.Token is not Operator { Character: ')' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                break;
            }
            else
            {
                throw IndexOptionNames.Contains(nameToken.Source.ToString())
                    ? SimulatedSqlException.SyntaxErrorNear(context)
                    : SimulatedSqlException.Aggregate([SimulatedSqlException.UnrecognizedIndexOption(nameToken.Source.ToString(), "DROP INDEX"), SimulatedSqlException.SyntaxErrorNear(context)]);
            }
            if (context.GetNextRequired() is Operator { Character: ',' })
                continue;
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            break;
        }
        context.MoveNextOptional();
        return new DropIndexOptions(online, clusteredOnly, moveTo);
    }

    /// <summary>
    /// Drops an indexed view's index: its clustered index takes every other
    /// index on the view with it, and the view stops being maintained — a
    /// rollback puts them back (probed 2026-10-04 against SQL Server 2025).
    /// False when the view has no index of that name.
    /// </summary>
    private static bool DropViewIndex(ParserContext context, View view, string indexName, MultiPartName writtenName)
    {
        var index = view.Indexes.Find(candidate => context.Batch.CurrentDatabase.Collation.Equals(candidate.Name, indexName));
        if (index is null)
            return false;
        if (!PermissionEnforcement.HasObjectAlter(context.Batch, context.Batch.DatabaseFor(view), view.ObjectId, view.SchemaId))
            throw SimulatedSqlException.CannotFindObjectForAlterIndex($"{writtenName}.{indexName}");
        view.Schema.Database.RejectWriteWhenReadOnly();
        Storage.Index[] before = [.. view.Indexes];
        var bases = view.ReferencedBaseTables;
        if (index.IsClustered)
        {
            view.Indexes.Clear();
            DetachIndexedViewDependencies(view);
        }
        else
        {
            _ = view.Indexes.Remove(index);
        }
        RecordDdlUndo(context, () =>
        {
            view.Indexes.Clear();
            view.Indexes.AddRange(before);
            if (index.IsClustered)
                ReattachIndexedViewDependencies(view, bases);
        });
        RecordDdlEvent(context, "DROP_INDEX", EventSchemaName(writtenName), indexName, "INDEX", view.Name, "VIEW");
        return true;
    }

    /// <summary>
    /// Builds the table-name portion of a deprecated <c>DROP INDEX
    /// table.index</c> reference by dropping the rightmost (index-name)
    /// segment.
    /// </summary>
    private static MultiPartName WithoutLeaf(MultiPartName name)
    {
        var result = new MultiPartName(name[0]);
        for (var i = 1; i < name.Count - 1; i++)
            result = result.WithAddedPart(name[i]);
        return result;
    }

    /// <summary>
    /// Resolves the target table, then removes the matching entry from
    /// <see cref="HeapTable.Indexes"/>, or else its XML or spatial index of
    /// that name. Surfaces:
    /// <list type="bullet">
    /// <item>Msg 3701 St 6 when the parent table itself doesn't exist
    /// (unless <c>IF EXISTS</c>).</item>
    /// <item>Msg 3701 St 7 when the table exists but has no such index
    /// (unless <c>IF EXISTS</c>).</item>
    /// <item>Msg 3723 when the named index is a PK/UQ-backing constraint
    /// (fires regardless of <c>IF EXISTS</c> — probed against SQL Server
    /// 2025).</item>
    /// </list>
    /// </summary>
    private static void DropOneIndex(ParserContext context, string indexName, MultiPartName tableName, bool ifExists, bool oldSyntax, DropIndexOptions options = default)
    {
        if (context.Batch.IsSkipping)
        {
            // Real refuses the old form for an XML or spatial index while
            // compiling, so nothing ahead of it in the batch runs (probed
            // 2026-09-26 against SQL Server 2025).
            if (oldSyntax && context.Batch.TryResolveTable(tableName, out var compiled))
            {
                if (FindXmlOrSpatialIndex(context, compiled, indexName))
                {
                    // A spatial index's refusal carries state 2 (probed 2026-10-05).
                    var isXml = compiled.XmlIndexes.Exists(candidate => context.Batch.CurrentDatabase.Collation.Equals(candidate.Name, indexName));
                    throw SimulatedSqlException.XmlIndexDropNeedsOnSyntax($"{tableName}.{indexName}", isXml ? (byte)1 : (byte)2);
                }
                if (FindJsonIndex(context, compiled, indexName) is not null)
                    throw SimulatedSqlException.JsonIndexDropNeedsOnSyntax($"{tableName}.{indexName}");
                if (FindVectorIndex(context, compiled, indexName) is not null)
                    throw SimulatedSqlException.VectorIndexDropNeedsOnSyntax($"{tableName}.{indexName}");
            }
            _ = BindTableToChange(context.Batch, tableName);
            return;
        }

        // DROP INDEX is gated on ALTER of the parent table; real reports the
        // written table name plus the index leaf, at Msg 1088 state 9.
        void admit(HeapTable target)
        {
            RejectOnMemoryOptimized(target, "The operation 'DROP INDEX'", 106);
            if (!PermissionEnforcement.HasObjectAlter(context.Batch, context.Batch.DatabaseFor(target), target.ObjectId, target.SchemaId))
                throw SimulatedSqlException.CannotFindObjectForAlterIndex($"{tableName}.{indexName}");
        }
        // Real drops an index under the table's Sch-M (probed 2026-10-07
        // against SQL Server 2025: LCK_M_SCH_M behind an open insert, held to
        // the transaction's end).
        if (!TryResolveTableToChange(context.Batch, tableName, admit, out var table))
        {
            if (context.Batch.TryResolveView(tableName, out var indexedView) && DropViewIndex(context, indexedView, indexName, tableName))
                return;
            if (ifExists)
                return;
            // Msg 3701 names the table as written, missing or not (probed
            // 2026-09-24 against SQL Server 2025).
            throw SimulatedSqlException.CannotDropIndexDoesNotExist(tableName.ToString(), indexName, state: 6);
        }

        RecordTableDdlUndo(context, table);

        var qualifiedTableName = FormatQualifiedTableName(tableName, table);
        foreach (var kc in table.KeyConstraints)
        {
            if (context.Batch.CurrentDatabase.Collation.Equals(kc.Name, indexName))
            {
                throw kc.Kind == KeyConstraintKind.PrimaryKey
                    ? SimulatedSqlException.ExplicitDropIndexNotAllowed(tableName.ToString(), indexName, "PRIMARY KEY", state: 4)
                    : SimulatedSqlException.ExplicitDropIndexNotAllowed(tableName.ToString(), indexName, "UNIQUE KEY", state: 5);
            }
        }

        foreach (var dropped in table.Indexes)
        {
            if (context.Batch.CurrentDatabase.Collation.Equals(dropped.Name, indexName))
            {
                // Real refuses the read-only database only once the index has
                // resolved: a DROP INDEX naming a missing table or a missing
                // index still reports its own Msg 3701 (probe-confirmed).
                table.OwningDatabase?.RejectWriteWhenReadOnly();
                // The refusal names the table as written (probed 2026-10-04
                // against SQL Server 2025).
                if (dropped.IsClustered && RetentionCleanupDependsOn(context, table))
                    throw SimulatedSqlException.CannotDropRetentionCleanupIndex(tableName.ToString(), indexName);
                // Only a clustered index's drop takes ONLINE = ON, MAXDOP and
                // MOVE TO (probed 2026-10-05 against SQL Server 2025).
                if (!dropped.IsClustered && options.Online)
                    throw SimulatedSqlException.OnlyClusteredIndexDropsOnline();
                if (!dropped.IsClustered && options.ClusteredOnly)
                    throw SimulatedSqlException.NonclusteredDropWithClusteredClause($"{tableName}.{indexName}");
                table.SettleIndexIds();
                var indexId = dropped.IndexId;
                if (table.IncomingForeignKeys.Exists(fk => BuiltInResources.ResolveForeignKeyIndexId(fk) == indexId))
                    throw SimulatedSqlException.ExplicitDropIndexNotAllowed(tableName.ToString(), indexName, "FOREIGN KEY", state: 6);
                if (table.FullTextIndex is { } fullText && context.Batch.CurrentDatabase.Collation.Equals(indexName, fullText.KeyIndexName))
                    throw SimulatedSqlException.FullTextKeyIndexDropped(dropped.Name, tableName.ToString(), state: 2);
                // MOVE TO puts the rows left behind on its filegroup or, with
                // a column, its partition scheme (probed 2026-10-07 against
                // SQL Server 2025).
                if (options.MoveTo is { } moveTo)
                {
                    var placement = ResolveDataSpaceClause(context.Batch, moveTo, table);
                    table.FilegroupId = FilegroupFor(context.Batch, table, moveTo);
                    table.Partitioning = placement;
                }
                ExtendedEvents.XeObjectEvents.NoteIndex(context.Batch, ExtendedEvents.XeEventKind.ObjectDeleted, ExtendedEvents.XeObjectEvents.DatabaseOf(context.Batch, table), table.ObjectId, dropped.IndexId, dropped.Name, statistics: false);
                table.RemoveIndex(dropped);
                if (dropped.IsClustered)
                    NoteClusteredIndexDropped(context.Batch, table);
                RecordDdlEvent(context, "DROP_INDEX", EventSchemaName(tableName), indexName, "INDEX", table.Name, "TABLE");
                return;
            }
        }

        var hypothetical = table.HypotheticalIndexes.FindIndex(index => context.Batch.CurrentDatabase.Collation.Equals(index.Name, indexName));
        if (hypothetical >= 0)
        {
            table.OwningDatabase?.RejectWriteWhenReadOnly();
            table.HypotheticalIndexes.RemoveAt(hypothetical);
            RecordDdlEvent(context, "DROP_INDEX", EventSchemaName(tableName), indexName, "INDEX", table.Name, "TABLE");
            return;
        }

        if (DropXmlOrSpatialIndex(context, table, indexName, tableName, oldSyntax))
            return;

        // A JSON index can't be named in the deprecated `table.index` form
        // either (Msg 3766, probed 2026-09-27 against SQL Server 2025).
        if (FindJsonIndex(context, table, indexName) is { } jsonIndex)
        {
            if (oldSyntax)
                throw SimulatedSqlException.JsonIndexDropNeedsOnSyntax($"{tableName}.{indexName}");
            table.OwningDatabase?.RejectWriteWhenReadOnly();
            _ = table.JsonIndexes.Remove(jsonIndex);
            RecordDdlEvent(context, "DROP_INDEX", EventSchemaName(tableName), indexName, "INDEX", table.Name, "TABLE");
            return;
        }

        // A vector index likewise (Msg 3766 state 1, probed 2026-09-29
        // against SQL Server 2025); dropping one makes the table writable
        // again.
        if (FindVectorIndex(context, table, indexName) is { } vectorIndex)
        {
            if (oldSyntax)
                throw SimulatedSqlException.VectorIndexDropNeedsOnSyntax($"{tableName}.{indexName}");
            table.OwningDatabase?.RejectWriteWhenReadOnly();
            _ = table.VectorIndexes.Remove(vectorIndex);
            RecordDdlEvent(context, "DROP_INDEX", EventSchemaName(tableName), indexName, "INDEX", table.Name, "TABLE");
            return;
        }

        if (!ifExists)
            throw SimulatedSqlException.CannotDropIndexDoesNotExist(tableName.ToString(), indexName, state: 7);
        LetChangedTableNameGo(context.Batch);
    }

    private static Schemas.VectorIndex? FindVectorIndex(ParserContext context, HeapTable table, string indexName)
    {
        var collation = context.Batch.CurrentDatabase.Collation;
        return table.VectorIndexes.Find(candidate => collation.Equals(candidate.Name, indexName));
    }

    /// <summary>
    /// Drops the XML or spatial index <paramref name="indexName"/> names on
    /// <paramref name="table"/>, answering whether one did. A primary XML
    /// index takes the secondaries built over it along, and neither kind may
    /// be named in the deprecated <c>table.index</c> form — Msg 3749 even
    /// under <c>IF EXISTS</c> (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    private static bool DropXmlOrSpatialIndex(ParserContext context, HeapTable table, string indexName, MultiPartName tableName, bool oldSyntax)
    {
        if (!FindXmlOrSpatialIndex(context, table, indexName))
            return false;
        var collation = context.Batch.CurrentDatabase.Collation;
        var xmlIndex = table.XmlIndexes.Find(candidate => collation.Equals(candidate.Name, indexName));
        // A spatial index's refusal carries state 2 (probed 2026-10-05).
        if (oldSyntax)
            throw SimulatedSqlException.XmlIndexDropNeedsOnSyntax($"{tableName}.{indexName}", xmlIndex is null ? (byte)2 : (byte)1);

        table.OwningDatabase?.RejectWriteWhenReadOnly();
        if (xmlIndex is not null)
        {
            _ = table.XmlIndexes.RemoveAll(candidate => ReferenceEquals(candidate, xmlIndex)
                || (xmlIndex.IsPrimary && collation.Equals(candidate.UsingPrimaryIndexName, xmlIndex.Name)));
        }
        else
        {
            _ = table.SpatialIndexes.RemoveAll(candidate => collation.Equals(candidate.Name, indexName));
        }
        RecordDdlEvent(context, "DROP_INDEX", EventSchemaName(tableName), indexName, "INDEX", table.Name, "TABLE");
        return true;
    }

    private static Schemas.JsonIndex? FindJsonIndex(ParserContext context, HeapTable table, string indexName)
    {
        var collation = context.Batch.CurrentDatabase.Collation;
        return table.JsonIndexes.Find(candidate => collation.Equals(candidate.Name, indexName));
    }

    private static bool FindXmlOrSpatialIndex(ParserContext context, HeapTable table, string indexName)
    {
        var collation = context.Batch.CurrentDatabase.Collation;
        return table.XmlIndexes.Exists(candidate => collation.Equals(candidate.Name, indexName))
            || table.SpatialIndexes.Exists(candidate => collation.Equals(candidate.Name, indexName));
    }

    /// <summary>
    /// Whether <paramref name="table"/> is a history sibling whose base is on a
    /// finite <c>HISTORY_RETENTION_PERIOD</c> — the state that pins the
    /// history table's clustered index in place (Msg 13766). Real releases the
    /// index the moment the base returns to INFINITE retention or versioning is
    /// turned off, both probe-confirmed, so this asks the live link rather than
    /// recording a flag on the index.
    /// </summary>
    private static bool RetentionCleanupDependsOn(ParserContext context, HeapTable table)
    {
        if (!table.IsHistoryTable)
            return false;
        foreach (var (_, schema) in context.Batch.DatabaseFor(table).Schemas)
        {
            foreach (var (_, candidate) in schema.HeapTables)
            {
                if (ReferenceEquals(candidate.SystemVersioning, table))
                    return candidate.HistoryRetentionUnit != HistoryRetentionUnit.Infinite;
            }
        }
        return false;
    }

    /// <summary>
    /// Raises Msg 3729 state 3 when a security policy that isn't schema bound
    /// has a predicate on the table being dropped: such a policy pins its
    /// table by id though not its columns or function (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    private static void RejectDropOfPolicyTarget(Database database, HeapTable table, MultiPartName writtenName)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, policy) in schema.SecurityPolicies)
            {
                if (Array.Exists(policy.State.Predicates, predicate => ReferenceEquals(predicate.Target, table)))
                    throw SimulatedSqlException.CannotDropReferencedBySchemaBoundObject("DROP TABLE", writtenName.ToString(), policy.Name, state: 3);
            }
        }
    }

    /// <summary>
    /// Raises <strong>Msg 3729</strong> when a <c>WITH SCHEMABINDING</c>
    /// module references the object being dropped. <paramref name="statement"/>
    /// is the verb pair real echoes; the target is echoed <b>as the statement
    /// spelled it</b> — `DROP TABLE t` reports <c>'t'</c> and
    /// `DROP TABLE dbo.t` reports <c>'dbo.t'</c> (probe-confirmed) — and the
    /// blocker surfaces as its bare leaf.
    /// </summary>
    private static void RejectDropOfSchemaBoundReferent(
        Database database, SchemaObject target, string statement, MultiPartName writtenName)
    {
        if (SchemaBinding.FindReferencingModule(database, target) is { } referencing)
        {
            throw SimulatedSqlException.CannotDropReferencedBySchemaBoundObject(
                statement, writtenName.ToString(), referencing.Name);
        }
    }

    /// <summary>
    /// Removes every trigger across the database whose <see cref="Trigger.Parent"/>
    /// matches the dropped object. Cascading from DROP TABLE / DROP VIEW
    /// matches real SQL Server's "you can't have a trigger without its parent"
    /// invariant. Triggers don't participate in the undo log; this fires
    /// unconditionally on DROP outside transactional temp-table scope.
    /// </summary>
    private static void CascadeDropTriggers(ParserContext context, SchemaObject droppedParent)
    {
        foreach (var (_, schema) in context.CurrentDatabase.Schemas)
        {
            string[]? names = null;
            foreach (var kv in schema.Triggers)
            {
                if (ReferenceEquals(kv.Value.Parent, droppedParent))
                {
                    names ??= [];
                    Array.Resize(ref names, names.Length + 1);
                    names[^1] = kv.Key;
                }
            }
            if (names is null) continue;
            foreach (var n in names)
            {
                if (schema.Triggers.TryRemove(n, out var trigger))
                    RecordSlotUndo(context, schema.Triggers, n, trigger);
            }
        }
    }
}
