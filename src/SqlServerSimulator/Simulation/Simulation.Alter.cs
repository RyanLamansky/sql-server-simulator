using System.Collections.Frozen;
using System.Globalization;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Dispatches the <c>ALTER</c> statements by the word after <c>ALTER</c>;
    /// <c>ALTER DATABASE</c> and <c>ALTER DATABASE SCOPED CONFIGURATION</c>
    /// are parsed here.
    /// </summary>
    private static bool TryParseAlter(ParserContext context)
    {
        if (TryParseAuditDdl(context, "ALTER"))
            return true;
        RefuseUnbuiltStatement(context, "ALTER");
        switch (context.GetNextRequired())
        {
            case UnquotedString when TryParseBrokerDdl(context, "ALTER"):
                return true;
            case ReservedKeyword { Keyword: Keyword.Procedure or Keyword.Proc }:
                // ALTER PROCEDURE is identical in shape to CREATE PROCEDURE —
                // same parameter grammar, same options, same body capture —
                // differing only in the existence-check direction (must exist
                // vs must not). Reuse the CREATE PROCEDURE parser with the
                // isAlter flag set.
                return TryParseCreateProcedure(context, isAlter: true, createOrAlter: false);
            case ReservedKeyword { Keyword: Keyword.Trigger }:
                // Same shape-sharing pattern as ALTER PROCEDURE — body /
                // actions replace in place, ObjectId is preserved.
                return TryParseCreateTrigger(context, isAlter: true, createOrAlter: false);
            case ReservedKeyword { Keyword: Keyword.View }:
                return TryParseCreateView(context, isAlter: true, createOrAlter: false);
            case ReservedKeyword { Keyword: Keyword.Function }:
                return TryParseCreateFunction(context, isAlter: true, createOrAlter: false);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Sequence }:
                return TryParseAlterSequence(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Partition }:
                return TryParseAlterPartition(context);
            case ReservedKeyword { Keyword: Keyword.Schema }:
                return PastLastToken(context, TryParseAlterSchemaTransfer(context));
            case ReservedKeyword { Keyword: Keyword.Table }:
                return TryParseAlterTable(context);
            case ReservedKeyword { Keyword: Keyword.Index }:
                return TryParseAlterIndex(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Role }:
                return TryParseAlterRole(context);
            case ReservedKeyword { Keyword: Keyword.User }:
                return TryParseAlterUser(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Login }:
                return TryParseAlterLogin(context);
            case Name serverWord when serverWord.Value.Equals("SERVER", StringComparison.OrdinalIgnoreCase):
                return TryParseAlterServerRole(context);
            case Name appWord when appWord.Value.Equals("APPLICATION", StringComparison.OrdinalIgnoreCase):
                return TryParseAlterApplicationRole(context);
            case Name credentialWord when credentialWord.Value.Equals("CREDENTIAL", StringComparison.OrdinalIgnoreCase):
                return TryParseAlterCredential(context);
            case Name eventWord when eventWord.Value.Equals("EVENT", StringComparison.OrdinalIgnoreCase) && AtEventSession(context):
                return TryParseAlterEventSession(context);
            case UnquotedString masterWord when masterWord.Value.Equals("MASTER", StringComparison.OrdinalIgnoreCase):
                return TryParseAlterMasterKey(context);
            case ReservedKeyword { Keyword: Keyword.Column }:
                return TryParseAlterColumnKey(context);
            case UnquotedString symmetricWord when symmetricWord.Value.Equals("SYMMETRIC", StringComparison.OrdinalIgnoreCase):
                return TryParseAlterSymmetricKey(context);
            case UnquotedString asymmetricWord when asymmetricWord.Value.Equals("ASYMMETRIC", StringComparison.OrdinalIgnoreCase):
                return TryParseAlterKeyPair(context, certificate: false);
            case UnquotedString certificateWord when certificateWord.Value.Equals("CERTIFICATE", StringComparison.OrdinalIgnoreCase):
                return TryParseAlterKeyPair(context, certificate: true);
            case Name securityWord when securityWord.Value.Equals("SECURITY", StringComparison.OrdinalIgnoreCase):
                return TryParseAlterSecurityPolicy(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.FullText }:
                return TryParseAlterFullText(context);
            case ReservedKeyword { Keyword: Keyword.Authorization }:
                return TryParseAlterAuthorization(context);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Xml }:
                return TryParseAlterXmlSchemaCollection(context);
            case ReservedKeyword { Keyword: Keyword.Database } when AtDatabaseScopedCredential(context):
                return TryParseAlterDatabaseScopedCredential(context);
            case ReservedKeyword { Keyword: Keyword.Database }:
                break;
            default:
                return RejectUnknownObjectType(context);
        }

        // Cursor is on DATABASE; advance to the token after it (a db name, the
        // CURRENT keyword, or the SCOPED contextual keyword routing to the
        // database-scoped-configuration path).
        var afterDatabase = context.GetNextRequired();
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Scoped })
            return TryParseAlterDatabaseScopedConfiguration(context);

        // Otherwise a database name (or CURRENT), which names the database the
        // option lands on — not necessarily the session's. After the name the
        // only legal continuations are SET <option> and COLLATE <name>.
        if (afterDatabase is not (Name or ReservedKeyword { Keyword: Keyword.Current }))
            return false;

        // A target that can't be altered still has the rest of the statement
        // read before the refusal, as real parses it before running it: skip
        // mode walks the tail without applying it, so the error ends the whole
        // statement rather than leaving a `SET …` tail to be dispatched as a
        // statement of its own.
        Database target;
        SimulatedSqlException? refusal = null;
        try
        {
            target = ResolveAlterDatabaseTarget(context, afterDatabase);
        }
        catch (SimulatedSqlException ex) when (ex.Number is 5011 or 5052 or 5093)
        {
            refusal = ex;
            target = context.CurrentDatabase;
        }

        var batch = context.Batch;
        var savedSkip = batch.SkipModeFlag;
        if (refusal is not null)
            batch.SkipModeFlag = true;
        bool parsed;
        var renames = false;
        // Only SET reports a refusal with Msg 5069 after it; the COLLATE,
        // MODIFY, ADD and REMOVE forms name a database that doesn't exist with
        // Msg 911 instead, and a read-only one with a plain Msg 3906 (probed
        // 2026-09-27 against SQL Server 2025).
        var verb = context.GetNextRequired();
        var isSet = verb is ReservedKeyword { Keyword: Keyword.Set };
        try
        {
            if (!isSet && refusal is not null && afterDatabase is Name missing
                && !context.Connection.Simulation.Databases.ContainsKey(missing.Value)
                && verb switch
                {
                    ReservedKeyword { Keyword: Keyword.Collate or Keyword.Add } => true,
                    Name { Value: var word } => BuiltInToken.Equals(word, "MODIFY") || BuiltInToken.Equals(word, "REMOVE"),
                    _ => false,
                })
            {
                throw SimulatedSqlException.DatabaseDoesNotExist(missing.Value);
            }
            parsed = verb switch
            {
                ReservedKeyword { Keyword: Keyword.Set } => PastLastToken(context, TryParseAlterDatabaseSet(context, target)),
                ReservedKeyword { Keyword: Keyword.Collate } => PastLastToken(context, TryParseAlterDatabaseCollate(context, target)),
                Name modify when BuiltInToken.Equals(modify.Value, "MODIFY") => context.GetNextRequired() switch
                {
                    ReservedKeyword { Keyword: Keyword.File } => TryParseAlterDatabaseModifyFile(context, target),
                    Name { Value: var what } when BuiltInToken.Equals(what, "FILEGROUP") => TryParseAlterDatabaseModifyFilegroup(context, target),
                    _ => renames = TryParseAlterDatabaseModifyName(context, target),
                },
                ReservedKeyword { Keyword: Keyword.Add } => TryParseAlterDatabaseFilegroup(context, target, add: true),
                Name remove when BuiltInToken.Equals(remove.Value, "REMOVE") => TryParseAlterDatabaseFilegroup(context, target, add: false),
                _ => false,
            };
        }
        catch (SimulatedSqlException ex) when (ex.Number is 3906 or 12438 && (isSet || verb is ReservedKeyword { Keyword: Keyword.Collate }))
        {
            throw SimulatedSqlException.FollowedByAlterDatabaseFailed(ex);
        }
        finally
        {
            batch.SkipModeFlag = savedSkip;
        }

        if (parsed && refusal is not null)
        {
            throw refusal.Number == 5093 && renames
                ? SimulatedSqlException.RenameOfSnapshot()
                : SimulatedSqlException.FollowedByAlterDatabaseFailed(refusal);
        }
        if (parsed)
            RecordServerDdlEvent(context, "ALTER_DATABASE", target.Name, loginName: null);
        return parsed;
    }

    /// <summary>
    /// The database an <c>ALTER DATABASE</c> statement targets: the session's
    /// for <c>CURRENT</c>, else the named one. A name this
    /// <see cref="Simulation"/> doesn't host raises Msg 5011 (state 5), and a
    /// principal without ALTER on the database it did find raises the same
    /// number at state 9 — probe-confirmed, so a restricted caller can't tell
    /// the two apart — and a database in the middle of a restore Msg 5052. The caller follows the refusal with Msg 5069 once the
    /// statement has parsed. Resolution is suppressed in skip mode, where the
    /// statement parses but doesn't run.
    /// </summary>
    private static Database ResolveAlterDatabaseTarget(ParserContext context, Token afterDatabase)
    {
        if (afterDatabase is not Name && !context.Batch.IsSkipping && SystemDatabaseNames.Contains(context.CurrentDatabase.Name))
            throw SimulatedSqlException.AlterCurrentSystemDatabase(context.CurrentDatabase.Name);
        var target = afterDatabase is not Name named ? context.CurrentDatabase
            : context.Connection.Simulation.Databases.TryGetValue(named.Value, out var named_) ? named_
            : context.Batch.IsSkipping ? context.CurrentDatabase
            : throw SimulatedSqlException.CannotAlterDatabase(named.Value);
        if (!context.Batch.IsSkipping && !PermissionEnforcement.MayAlterDatabase(context.Batch, target))
            throw SimulatedSqlException.AlterDatabasePermissionDenied(target.Name);
        // A database in the middle of a restore takes no ALTER DATABASE (probed 2026-10-16 against SQL Server 2025).
        return context.Batch.IsSkipping ? target
            : target.State == DatabaseState.Restoring ? throw SimulatedSqlException.AlterDatabaseWhileRestoring()
            : target.SnapshotOf is not null ? throw SimulatedSqlException.AlterDatabaseOfSnapshot()
            : target;
    }

    /// <summary>
    /// Parses <c>ALTER DATABASE name MODIFY NAME = newname</c>, entered with the
    /// cursor on <c>NAME</c>, and renames the database — re-keying
    /// <see cref="Databases"/> — with real's Msg 5021 notice, plus Msg 5701
    /// when the session sits in the renamed database. A system database is
    /// Msg 5016 and a name another database holds Msg 1801 state 4; renaming a
    /// database to its own name, in any case, succeeds (all probed 2026-09-25
    /// against SQL Server 2025), and one other sessions keep on using Msg 5030.
    /// </summary>
    private static bool TryParseAlterDatabaseModifyName(ParserContext context, Database target)
    {
        if (context.Token is not Name nameWord || !BuiltInToken.Equals(nameWord.Value, "NAME"))
            return false;
        if (context.GetNextRequired() is not Operator { Character: '=' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.GetNextRequired() is not Name newNameToken)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        // The rename takes no further clause: a comma is Msg 102 before
        // anything is renamed (probed 2026-09-25).
        if (context.GetNextOptional() is Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (context.Batch.IsSkipping)
            return true;

        // An offline database can't be renamed (probed 2026-10-10 against SQL
        // Server 2025), though its SET options still move.
        target.RejectWhenOffline(context.Connection);
        RenameDatabaseTo(context.Batch, target, newNameToken.Value);
        return true;
    }

    /// <summary>
    /// Renames <paramref name="target"/>, re-keying <see cref="Databases"/>,
    /// with real's Msg 5021 notice and, for a session sitting in it, Msg 5701 —
    /// the rename <c>ALTER DATABASE … MODIFY NAME</c> and <c>sp_rename</c>'s
    /// <c>DATABASE</c> form share. A system database is Msg 5016 and a name
    /// another database holds Msg 1801 state 4.
    /// </summary>
    private static void RenameDatabaseTo(BatchContext batch, Database target, string newName)
    {
        if (SystemDatabaseNames.Contains(target.Name))
            throw SimulatedSqlException.CannotRenameSystemDatabase(target.Name);
        if (!HasDatabaseToItself(batch, target))
            throw SimulatedSqlException.DatabaseNotExclusivelyLocked(target.Name, state: 2);
        var databases = batch.Connection.Simulation.Databases;
        lock (databases)
        {
            if (databases.TryGetValue(newName, out var holder) && holder != target)
                throw SimulatedSqlException.DatabaseAlreadyExists(newName, state: 4);
            _ = databases.TryRemove(target.Name, out _);
            target.Name = newName;
            target.CreateDate = batch.CurrentStatement.UtcNow;
            databases[newName] = target;
        }
        var messages = batch.Connection.PendingMessages;
        messages.Enqueue(SimulatedSqlException.DatabaseNameSetMessage(batch, newName));
        if (batch.CurrentDatabase == target)
        {
            var changed = SimulatedSqlException.DatabaseContextChangedMessage(batch, newName);
            changed.RenamedDatabase = true;
            messages.Enqueue(changed);
        }
    }

    /// <summary>
    /// Dispatches <c>ALTER DATABASE name SET &lt;option&gt; …</c>. The four
    /// load-bearing options (COMPATIBILITY_LEVEL, ALLOW_SNAPSHOT_ISOLATION,
    /// READ_COMMITTED_SNAPSHOT, RECURSIVE_TRIGGERS) carry semantic effect and
    /// route to dedicated
    /// helpers; the remaining accept-list (RECOVERY, ANSI_NULLS, QUERY_STORE,
    /// TARGET_RECOVERY_TIME, ACCELERATED_DATABASE_RECOVERY, …) is parse-and-
    /// discard — see <see cref="RecognizedDatabaseOptions"/> for the closed
    /// list, sourced from a probe matrix against SQL Server 2025 (2026-05-14).
    /// </summary>
    private static bool TryParseAlterDatabaseSet(ParserContext context, Database target)
    {
        // Whether the statement may run depends on how it ends — a termination
        // clause refuses a snapshot-isolation change (Msg 5083, probed
        // 2026-09-24 against SQL Server 2025) — while each option applies as it
        // parses, so a skip-mode pass reads the whole statement first.
        var batch = context.Batch;
        var start = context.SaveCheckpoint();
        var savedSkip = batch.SkipModeFlag;
        batch.SkipModeFlag = true;
        bool parsed;
        AlterDatabaseSetShape shape;
        try
        {
            parsed = TryParseAlterDatabaseSetList(context, target, asked: default, out shape);
        }
        finally
        {
            batch.SkipModeFlag = savedSkip;
        }
        if (!parsed || batch.IsSkipping)
            return parsed;
        if (shape.ChangesSnapshotIsolation && shape.Termination != TerminationClause.None)
            throw SimulatedSqlException.FollowedByAlterDatabaseFailed(SimulatedSqlException.TerminationWithVersioningChange());
        if (shape.CombinesChangeTracking)
            throw SimulatedSqlException.ChangeTrackingCombinedWithOtherOptions();
        if (shape.ChangesSnapshotIsolation && shape.ChangesDatabaseState)
            throw SimulatedSqlException.FollowedByAlterDatabaseFailed(SimulatedSqlException.VersioningChangeWithAnotherState(target.Name));
        if (shape.Restarts && !BuiltInToken.EqualsAny(target.Name, MasterDatabaseName, TempdbDatabaseName))
            ClearDatabase(batch, target, shape, static _ => true);

        context.RestoreCheckpoint(start);
        return TryParseAlterDatabaseSetList(context, target, shape, out _);
    }

    /// <summary>What the whole of an <c>ALTER DATABASE … SET</c> says, which decides whether its options may apply.</summary>
    private struct AlterDatabaseSetShape
    {
        public bool ChangesSnapshotIsolation;

        /// <summary>Whether an option of it changes a state <c>ALLOW_SNAPSHOT_ISOLATION</c> can't change beside: the other versioning option, the access mode, the user access or the state.</summary>
        public bool ChangesDatabaseState;
        public bool CombinesChangeTracking;

        /// <summary>Whether an option of it restarts the database (<see cref="RestartsDatabase"/>).</summary>
        public bool Restarts;
        public TerminationClause Termination;
        public int RollbackAfterSeconds;
    }

    /// <summary>
    /// The options of one <c>SET</c> — a comma-separated list (probed
    /// 2026-09-24 against SQL Server 2025), each leaving the cursor on its own
    /// last token — then an optional termination clause, which is the whole
    /// list's: the options that end other sessions find it in
    /// <paramref name="asked"/>, what a first pass read.
    /// </summary>
    private static bool TryParseAlterDatabaseSetList(ParserContext context, Database target, AlterDatabaseSetShape asked, out AlterDatabaseSetShape shape)
    {
        shape = default;
        // CHANGE_TRACKING must stand alone in its SET list (Msg 22114, probed
        // 2026-09-27 against SQL Server 2025).
        var options = 0;
        var changeTracking = false;
        var queryStore = false;
        var broker = false;
        List<(string Setting, string Value)>? settings = null;
        while (true)
        {
            options++;
            var beforeOption = context.SaveCheckpoint();
            var optionName = context.GetNextOptional() as UnquotedString;
            changeTracking |= optionName is not null && BuiltInToken.Equals(optionName.Value, "CHANGE_TRACKING");
            // One QUERY_STORE clause per statement (Msg 12417, probed
            // 2026-09-29 against SQL Server 2025), refused before the second
            // clause's own values are read.
            if (optionName is not null && BuiltInToken.Equals(optionName.Value, "QUERY_STORE"))
            {
                if (queryStore)
                    throw SimulatedSqlException.QueryStoreOptionGivenTwice();
                queryStore = true;
            }
            // One Service Broker switch per list (Msg 5062, probed 2026-09-30
            // against SQL Server 2025), naming the second.
            if (optionName is not null && RecognizedDatabaseOptions.TryGetValue(optionName.Value, out var optionKind) && optionKind == AlterDatabaseOptionKind.Broker)
            {
                if (broker)
                    throw SimulatedSqlException.DatabaseOptionConflicts(optionName.Value.ToUpperInvariant(), state: 5);
                broker = true;
            }
            context.RestoreCheckpoint(beforeOption);
            if (!TryParseAlterDatabaseSetOption(context, target, asked, ref shape))
                return false;
            shape.Restarts |= RestartsDatabase(optionName!.Value, context.Token, target);
            NoteOptionValue(ref settings, optionName.Value, context.Token, ref shape);
            var afterOption = context.SaveCheckpoint();
            if (context.GetNextOptional() is not Operator { Character: ',' })
            {
                context.RestoreCheckpoint(afterOption);
                break;
            }
        }
        shape.CombinesChangeTracking = changeTracking && options > 1;
        return TryConsumeTerminationClause(context, out shape.Termination, out shape.RollbackAfterSeconds);
    }

    /// <summary>
    /// Refuses a second value for one setting of a list, whether by the
    /// option's own name or, for the access mode, the user access and the
    /// state, by another of its group's (Msg 5062); the options written with an
    /// <c>=</c> take their last (probed 2026-12-28 against SQL Server 2025 over
    /// every kind).
    /// </summary>
    private static void NoteOptionValue(ref List<(string Setting, string Value)>? settings, string option, Token? last, ref AlterDatabaseSetShape shape)
    {
        var name = option.ToUpperInvariant();
        var group = name switch
        {
            "EMERGENCY" or "OFFLINE" or "ONLINE" => "state",
            "MULTI_USER" or "RESTRICTED_USER" or "SINGLE_USER" => "user access",
            "READ_ONLY" or "READ_WRITE" => "access mode",
            _ => null,
        };
        shape.ChangesDatabaseState |= group is not null || name == "READ_COMMITTED_SNAPSHOT";
        if (group is null
            && name is not ("ALLOW_SNAPSHOT_ISOLATION" or "DB_CHAINING" or "READ_COMMITTED_SNAPSHOT" or "RECOVERY" or "RECURSIVE_TRIGGERS" or "TRUSTWORTHY")
            && (!RecognizedDatabaseOptions.TryGetValue(name, out var kind) || kind is not (AlterDatabaseOptionKind.OnOff or AlterDatabaseOptionKind.EnumIdent)))
        {
            return;
        }
        var (setting, value) = (group ?? name, group is null ? last switch { ReservedKeyword { Keyword: var keyword } => keyword.ToString(), Name { Value: var word } => word, _ => "" } : name);
        foreach (var (earlier, was) in settings ??= [])
        {
            if (earlier == setting && !BuiltInToken.Equals(was, value))
                throw SimulatedSqlException.DatabaseOptionConflicts(name, group is null ? (byte)1 : (byte)3);
        }
        settings.Add((setting, value));
    }

    private static bool TryParseAlterDatabaseSetOption(ParserContext context, Database target, AlterDatabaseSetShape asked, ref AlterDatabaseSetShape shape)
    {
        context.MoveNextRequired();
        shape.ChangesSnapshotIsolation |= context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Allow_Snapshot_Isolation };
        // Load-bearing options keep their dedicated handlers. Routing on
        // ContextualKeyword first means the existing 3 paths are unchanged
        // and the new parse-and-discard surface lives on a parallel dict.
        return context.Token switch
        {
            UnquotedString { ContextualKeyword: ContextualKeyword.Compatibility_Level } => TryParseAlterDatabaseSetCompatibilityLevel(context, target),
            UnquotedString changeTracking when BuiltInToken.Equals(changeTracking.Value, "CHANGE_TRACKING") => TryParseAlterDatabaseSetChangeTracking(context, target),
            UnquotedString { ContextualKeyword: ContextualKeyword.Allow_Snapshot_Isolation } => TryParseAlterDatabaseSetBooleanOption(context, target, DatabaseBooleanOption.AllowSnapshotIsolation),
            UnquotedString { ContextualKeyword: ContextualKeyword.Read_Committed_Snapshot } => TryParseAlterDatabaseSetBooleanOption(context, target, DatabaseBooleanOption.ReadCommittedSnapshot),
            UnquotedString { ContextualKeyword: ContextualKeyword.Recursive_Triggers } => TryParseAlterDatabaseSetBooleanOption(context, target, DatabaseBooleanOption.RecursiveTriggers),
            UnquotedString { ContextualKeyword: ContextualKeyword.Trustworthy } => TryParseAlterDatabaseSetBooleanOption(context, target, DatabaseBooleanOption.Trustworthy),
            UnquotedString { ContextualKeyword: ContextualKeyword.Db_Chaining } => TryParseAlterDatabaseSetBooleanOption(context, target, DatabaseBooleanOption.CrossDatabaseChaining),
            UnquotedString { ContextualKeyword: ContextualKeyword.Read_Only } => TryParseAlterDatabaseSetAccessMode(context, target, readOnly: true),
            UnquotedString { ContextualKeyword: ContextualKeyword.Read_Write } => TryParseAlterDatabaseSetAccessMode(context, target, readOnly: false),
            UnquotedString recovery when recovery.Value.Equals("RECOVERY", StringComparison.OrdinalIgnoreCase) => TryParseAlterDatabaseSetRecovery(context, target),
            UnquotedString unquoted when RecognizedDatabaseOptions.TryGetValue(unquoted.Value, out var kind) => ConsumeDatabaseOptionTail(context, target, unquoted.Value, kind, asked),
            _ => false,
        };
    }

    private static bool TryParseAlterDatabaseSetCompatibilityLevel(ParserContext context, Database target)
    {
        if (context.GetNextRequired() is not Operator { Character: '=' })
            return false;

        // An int literal; a decimal or float one is Msg 102 near it (probed
        // 2026-10-25 against SQL Server 2025).
        if (context.GetNextRequired() is not Numeric { Value: { IsNull: false } numericValue } || numericValue.Type != SqlType.Int32)
            return false;

        var requested = numericValue.AsInt32;
        if (context.Batch.IsSkipping)
            return true;

        // The one SET option a read-only database refuses (probe-confirmed
        // 2026-08-04): the level lives in the database's own metadata, so real
        // raises Msg 3906 here while ALLOW_SNAPSHOT_ISOLATION /
        // READ_COMMITTED_SNAPSHOT / RECURSIVE_TRIGGERS / ANSI_NULLS / RECOVERY —
        // and READ_WRITE itself — all move freely.
        target.RejectWriteWhenReadOnly();
        if (!Enum.IsDefined((CompatibilityLevel)requested))
            throw SimulatedSqlException.InvalidCompatibilityLevel();

        target.CompatibilityLevel = (CompatibilityLevel)requested;
        LogDatabaseOption(context.Batch, target, "COMPATIBILITY_LEVEL", requested.ToString(CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>
    /// Parses <c>ALTER DATABASE name SET { READ_ONLY | READ_WRITE }</c>:
    /// <see cref="Database.IsReadOnly"/> gates every write to the database.
    /// <para><c>master</c> and <c>tempdb</c> pin the option and raise
    /// <strong>Msg 5058</strong> for either value asked for, at their own states
    /// (5 and 4); <c>model</c> and <c>msdb</c> accept it. All probe-confirmed
    /// against SQL Server 2025 (2026-08-04).</para>
    /// </summary>
    private static bool TryParseAlterDatabaseSetAccessMode(ParserContext context, Database target, bool readOnly)
    {
        if (context.Batch.IsSkipping)
            return true;

        if (BuiltInToken.EqualsAny(target.Name, MasterDatabaseName, TempdbDatabaseName))
            throw SimulatedSqlException.OptionCannotBeSetInDatabase(readOnly ? "READ_ONLY" : "READ_WRITE", target.Name);

        var changed = target.IsReadOnly != readOnly;
        target.IsReadOnly = readOnly;
        LogDatabaseOption(context.Batch, target, readOnly ? "READ_ONLY" : "READ_WRITE", "ON");
        // The database restarts to change its access mode.
        if (changed)
            LogDatabaseStartup(context.Batch, target);
        return true;
    }

    /// <summary>
    /// Parses <c>ALTER DATABASE name SET RECOVERY { FULL | BULK_LOGGED | SIMPLE }</c>.
    /// </summary>
    /// <remarks>
    /// The simulator has no transaction log, so the setting drives nothing —
    /// but it is what <c>sys.databases.recovery_model</c> /
    /// <c>recovery_model_desc</c> report, and a bacpac carries the source
    /// database's value, so tracking it is what lets an imported database
    /// describe itself the way the original did. An unrecognized value falls
    /// through to the caller's Msg 102 path.
    /// </remarks>
    private static bool TryParseAlterDatabaseSetRecovery(ParserContext context, Database target)
    {
        // FULL tokenizes as a reserved keyword; BULK_LOGGED and SIMPLE as
        // bare identifiers.
        var model = context.GetNextRequired() switch
        {
            ReservedKeyword { Keyword: Keyword.Full } => RecoveryModel.Full,
            Name or UnquotedString => context.Token switch
            {
                UnquotedString { Value: var v } when v.Equals("SIMPLE", StringComparison.OrdinalIgnoreCase) => RecoveryModel.Simple,
                UnquotedString { Value: var v } when v.Equals("BULK_LOGGED", StringComparison.OrdinalIgnoreCase) => RecoveryModel.BulkLogged,
                Name { Value: var v } when v.Equals("SIMPLE", StringComparison.OrdinalIgnoreCase) => RecoveryModel.Simple,
                Name { Value: var v } when v.Equals("BULK_LOGGED", StringComparison.OrdinalIgnoreCase) => RecoveryModel.BulkLogged,
                _ => (RecoveryModel?)null,
            },
            _ => null,
        };
        if (model is null)
            return RefuseOptionValue(context);
        if (context.Batch.IsSkipping)
            return true;

        target.RecoveryModel = model.Value;
        // SIMPLE recovery truncates the log, so no log backup can continue
        // the chain; a full or differential backup starts the next (probed
        // 2026-10-16 against SQL Server 2025).
        if (model == RecoveryModel.Simple)
        {
            target.BackupChain.BreakLogChain();
            target.ResetLog(target.Log.CurrentSequence());
        }
        LogDatabaseOption(context.Batch, target, "RECOVERY", model.Value switch
        {
            RecoveryModel.Simple => "SIMPLE",
            RecoveryModel.BulkLogged => "BULK_LOGGED",
            _ => "FULL",
        });
        return true;
    }

    /// <summary>The per-database flags whose SET form is a bare <c>ON</c> / <c>OFF</c>.</summary>
    private enum DatabaseBooleanOption
    {
        AllowSnapshotIsolation,
        ReadCommittedSnapshot,
        RecursiveTriggers,
        Trustworthy,
        CrossDatabaseChaining,
    }

    /// <summary>
    /// Parses <c>ALTER DATABASE name SET (ALLOW_SNAPSHOT_ISOLATION | READ_COMMITTED_SNAPSHOT | RECURSIVE_TRIGGERS | TRUSTWORTHY | DB_CHAINING) { ON | OFF }</c>.
    /// Real gates ALLOW_SNAPSHOT_ISOLATION ON behind a brief stabilization
    /// wait, where the flip takes effect immediately here.
    /// TRUSTWORTHY and DB_CHAINING each refuse a set of system databases —
    /// see <see cref="RejectSystemDatabaseFlag"/>.
    /// </summary>
    private static bool TryParseAlterDatabaseSetBooleanOption(ParserContext context, Database target, DatabaseBooleanOption option)
    {
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: var on } || on is not (Keyword.On or Keyword.Off))
            return RefuseOptionValue(context);
        if (context.Batch.IsSkipping)
            return true;
        // Either would carry what is held in this database into others, so
        // Microsoft documents both as the server's to give.
        if (option is DatabaseBooleanOption.Trustworthy or DatabaseBooleanOption.CrossDatabaseChaining
            && !context.Connection.Simulation.SessionHoldsServerPermission(context.Connection, option == DatabaseBooleanOption.Trustworthy ? Permission.ControlServer : Permission.AlterAnyDatabase))
        {
            throw SimulatedSqlException.UserDoesNotHavePermission();
        }
        RejectSystemDatabaseFlag(target, option);
        var value = on == Keyword.On;
        var database = target;
        // Changing READ_COMMITTED_SNAPSHOT restarts the database.
        var restarts = option == DatabaseBooleanOption.ReadCommittedSnapshot && database.ReadCommittedSnapshot != value;
        switch (option)
        {
            case DatabaseBooleanOption.AllowSnapshotIsolation: database.AllowSnapshotIsolation = value; break;
            case DatabaseBooleanOption.ReadCommittedSnapshot: database.ReadCommittedSnapshot = value; break;
            case DatabaseBooleanOption.Trustworthy:
                database.Trustworthy = value;
                if (value)
                    context.Connection.Simulation.RedeliverUntrusted(context.Batch, database);
                break;
            case DatabaseBooleanOption.CrossDatabaseChaining: database.CrossDatabaseChaining = value; break;
            default: database.RecursiveTriggers = value; break;
        }
        LogDatabaseOption(context.Batch, database, option switch
        {
            DatabaseBooleanOption.AllowSnapshotIsolation => "ALLOW_SNAPSHOT_ISOLATION",
            DatabaseBooleanOption.ReadCommittedSnapshot => "READ_COMMITTED_SNAPSHOT",
            DatabaseBooleanOption.Trustworthy => "TRUSTWORTHY",
            DatabaseBooleanOption.CrossDatabaseChaining => "DB_CHAINING",
            _ => "RECURSIVE_TRIGGERS",
        }, value ? "ON" : "OFF");
        if (restarts)
            LogDatabaseStartup(context.Batch, database);
        return true;
    }

    /// <summary>
    /// The two cross-database-widening flags real refuses to move on some system
    /// databases, whatever the value asked for (probe-confirmed against SQL
    /// Server 2025): <c>TRUSTWORTHY</c> on <c>model</c> / <c>tempdb</c> raises
    /// Msg 15309, and <c>DB_CHAINING</c> on <c>master</c> / <c>model</c> /
    /// <c>tempdb</c> raises Msg 5600. <c>msdb</c> accepts both — it ships
    /// trustworthy and chained.
    /// </summary>
    private static void RejectSystemDatabaseFlag(Database target, DatabaseBooleanOption option)
    {
        switch (option)
        {
            case DatabaseBooleanOption.Trustworthy
                when BuiltInToken.EqualsAny(target.Name, ModelDatabaseName, TempdbDatabaseName):
                throw SimulatedSqlException.CannotAlterTrustworthyState();
            case DatabaseBooleanOption.CrossDatabaseChaining
                when BuiltInToken.EqualsAny(target.Name, MasterDatabaseName, ModelDatabaseName, TempdbDatabaseName):
                throw SimulatedSqlException.CannotSetCrossDatabaseChaining();
            default:
                break;
        }
    }

    /// <summary>
    /// Value-shape of each recognized parse-and-discard ALTER DATABASE option.
    /// Sourced from a probe matrix against SQL Server 2025 (2026-05-14);
    /// shapes that differ from the canonical T-SQL syntax raise Msg 156/102
    /// at the offending token in <see cref="ConsumeDatabaseOptionTail"/>.
    /// </summary>
    private enum AlterDatabaseOptionKind
    {
        /// <summary>Bare ON/OFF after the option name (no <c>=</c>).</summary>
        OnOff,
        /// <summary><c>= ON|OFF</c> — the <c>=</c> is required.</summary>
        EqualsOnOff,
        /// <summary>Bare identifier value (RECOVERY FULL, CURSOR_DEFAULT GLOBAL, …).</summary>
        EnumIdent,
        /// <summary><c>= N {SECONDS|MINUTES}</c> — TARGET_RECOVERY_TIME.</summary>
        IntegerWithUnit,
        /// <summary>
        /// <c>= ON [( opt = val [, …] )] | = OFF | CLEAR [ALL]</c> — QUERY_STORE.
        /// The only option here that retains what it parses, in
        /// <see cref="ParseQueryStoreTail"/>.
        /// </summary>
        QueryStore,
        /// <summary>
        /// A bare access-mode state (SINGLE_USER / MULTI_USER / RESTRICTED_USER)
        /// with no <c>=</c> value, optionally followed by a termination clause
        /// <c>WITH ROLLBACK IMMEDIATE | WITH ROLLBACK AFTER n [SECONDS] | WITH NO_WAIT</c>,
        /// read by <see cref="ApplyAccessModeOption"/>. Emitted by mssql-django's
        /// test-database teardown and by restore harnesses (<c>SET SINGLE_USER WITH
        /// ROLLBACK IMMEDIATE</c> before DROP DATABASE or RESTORE DATABASE).
        /// </summary>
        AccessMode,
        /// <summary>
        /// A bare Service Broker switch (ENABLE_BROKER / DISABLE_BROKER /
        /// NEW_BROKER / ERROR_BROKER_CONVERSATIONS), recorded on
        /// <see cref="Database.BrokerEnabled"/>; at most one per SET list.
        /// </summary>
        Broker,
        /// <summary>
        /// A bare database state (ONLINE / OFFLINE / EMERGENCY) with an optional
        /// termination clause, read by <see cref="ApplyDatabaseStateOption"/>.
        /// </summary>
        State,
        /// <summary>
        /// An option with a value grammar of its own, read by
        /// <see cref="ConsumeSpecialDatabaseOption"/>.
        /// </summary>
        Special,
    }

    /// <summary>
    /// Closed accept-list of ALTER DATABASE option names whose value shape
    /// fits one of the <see cref="AlterDatabaseOptionKind"/> classes. The
    /// three load-bearing options (COMPATIBILITY_LEVEL, ALLOW_SNAPSHOT_ISOLATION,
    /// READ_COMMITTED_SNAPSHOT) are dispatched via their dedicated helpers
    /// upstream and are intentionally absent here. Each entry mirrors the
    /// option's syntax shape as probed against SQL Server 2025 — see
    /// <c>/tmp/dbopts-probe</c> for the verification matrix.
    /// </summary>
    private static readonly FrozenDictionary<string, AlterDatabaseOptionKind> RecognizedDatabaseOptions = new Dictionary<string, AlterDatabaseOptionKind>
    {
        ["ANSI_NULL_DEFAULT"] = AlterDatabaseOptionKind.OnOff,
        ["ANSI_NULLS"] = AlterDatabaseOptionKind.OnOff,
        ["ANSI_PADDING"] = AlterDatabaseOptionKind.OnOff,
        ["ANSI_WARNINGS"] = AlterDatabaseOptionKind.OnOff,
        ["ARITHABORT"] = AlterDatabaseOptionKind.OnOff,
        ["CONCAT_NULL_YIELDS_NULL"] = AlterDatabaseOptionKind.OnOff,
        ["NUMERIC_ROUNDABORT"] = AlterDatabaseOptionKind.OnOff,
        ["QUOTED_IDENTIFIER"] = AlterDatabaseOptionKind.OnOff,
        ["TORN_PAGE_DETECTION"] = AlterDatabaseOptionKind.OnOff,
        ["TEMPORAL_HISTORY_RETENTION"] = AlterDatabaseOptionKind.OnOff,
        ["MEMORY_OPTIMIZED_ELEVATE_TO_SNAPSHOT"] = AlterDatabaseOptionKind.OnOff,
        ["AUTO_CLOSE"] = AlterDatabaseOptionKind.OnOff,
        ["AUTO_SHRINK"] = AlterDatabaseOptionKind.OnOff,
        ["AUTO_CREATE_STATISTICS"] = AlterDatabaseOptionKind.OnOff,
        ["AUTO_UPDATE_STATISTICS"] = AlterDatabaseOptionKind.OnOff,
        ["AUTO_UPDATE_STATISTICS_ASYNC"] = AlterDatabaseOptionKind.OnOff,
        ["CURSOR_CLOSE_ON_COMMIT"] = AlterDatabaseOptionKind.OnOff,
        ["DATE_CORRELATION_OPTIMIZATION"] = AlterDatabaseOptionKind.OnOff,
        ["HONOR_BROKER_PRIORITY"] = AlterDatabaseOptionKind.OnOff,
        ["MIXED_PAGE_ALLOCATION"] = AlterDatabaseOptionKind.OnOff,
        ["SUPPLEMENTAL_LOGGING"] = AlterDatabaseOptionKind.OnOff,
        ["PARAMETERIZATION"] = AlterDatabaseOptionKind.EnumIdent,
        ["RECOVERY"] = AlterDatabaseOptionKind.EnumIdent,
        ["PAGE_VERIFY"] = AlterDatabaseOptionKind.EnumIdent,
        ["CURSOR_DEFAULT"] = AlterDatabaseOptionKind.EnumIdent,
        ["ACCELERATED_DATABASE_RECOVERY"] = AlterDatabaseOptionKind.EqualsOnOff,
        ["OPTIMIZED_LOCKING"] = AlterDatabaseOptionKind.EqualsOnOff,
        ["TARGET_RECOVERY_TIME"] = AlterDatabaseOptionKind.IntegerWithUnit,
        ["QUERY_STORE"] = AlterDatabaseOptionKind.QueryStore,
        ["SINGLE_USER"] = AlterDatabaseOptionKind.AccessMode,
        ["MULTI_USER"] = AlterDatabaseOptionKind.AccessMode,
        ["RESTRICTED_USER"] = AlterDatabaseOptionKind.AccessMode,
        ["ENABLE_BROKER"] = AlterDatabaseOptionKind.Broker,
        ["DISABLE_BROKER"] = AlterDatabaseOptionKind.Broker,
        ["NEW_BROKER"] = AlterDatabaseOptionKind.Broker,
        ["ERROR_BROKER_CONVERSATIONS"] = AlterDatabaseOptionKind.Broker,
        ["ONLINE"] = AlterDatabaseOptionKind.State,
        ["OFFLINE"] = AlterDatabaseOptionKind.State,
        ["EMERGENCY"] = AlterDatabaseOptionKind.State,
        ["AUTOMATIC_TUNING"] = AlterDatabaseOptionKind.Special,
        ["CONTAINMENT"] = AlterDatabaseOptionKind.Special,
        ["DEFAULT_FULLTEXT_LANGUAGE"] = AlterDatabaseOptionKind.Special,
        ["DEFAULT_LANGUAGE"] = AlterDatabaseOptionKind.Special,
        ["DELAYED_DURABILITY"] = AlterDatabaseOptionKind.Special,
        ["ENCRYPTION"] = AlterDatabaseOptionKind.Special,
        ["FILESTREAM"] = AlterDatabaseOptionKind.Special,
        ["NESTED_TRIGGERS"] = AlterDatabaseOptionKind.Special,
        ["REMOTE_DATA_ARCHIVE"] = AlterDatabaseOptionKind.Special,
        ["SUSPEND_FOR_SNAPSHOT_BACKUP"] = AlterDatabaseOptionKind.Special,
        ["TRANSFORM_NOISE_WORDS"] = AlterDatabaseOptionKind.Special,
        ["TWO_DIGIT_YEAR_CUTOFF"] = AlterDatabaseOptionKind.Special,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Cursor enters on the option name. Advances past the value tail per
    /// <paramref name="kind"/>; returns true on shape match, false to fall
    /// through to the caller's Msg 102 path on bad trailers.
    /// </summary>
    /// <remarks>
    /// Each option takes its own closed set of values, as real's grammar does:
    /// a word outside it is <see cref="RefuseOptionValue"/>'s Msg 102 at state 6.
    /// </remarks>
    private static bool ConsumeDatabaseOptionTail(ParserContext context, Database target, string name, AlterDatabaseOptionKind kind, AlterDatabaseSetShape asked)
    {
        switch (kind)
        {
            case AlterDatabaseOptionKind.OnOff:
                var atName = context.SaveCheckpoint();
                // The one bare toggle that may be written with an `=` too, as
                // its documentation has it (probed 2026-12-28 against SQL
                // Server 2025).
                if (context.GetNextRequired() is Operator { Character: '=' } && name.Equals("MEMORY_OPTIMIZED_ELEVATE_TO_SNAPSHOT", StringComparison.OrdinalIgnoreCase))
                    context.MoveNextRequired();
                if (context.Token is not ReservedKeyword { Keyword: Keyword.On or Keyword.Off } toggle)
                {
                    // An `=` where the bare toggle belongs is Msg 102 near the
                    // option's name (probed 2026-10-09 against SQL Server 2025).
                    if (context.Token is Operator { Character: '=' })
                        context.RestoreCheckpoint(atName);
                    return RefuseOptionValue(context);
                }
                // AUTO_CREATE_STATISTICS ON takes an optional (INCREMENTAL = ON | OFF).
                bool? incremental = null;
                if (toggle.Keyword == Keyword.On && name.Equals("AUTO_CREATE_STATISTICS", StringComparison.OrdinalIgnoreCase))
                {
                    var afterToggle = context.SaveCheckpoint();
                    if (context.GetNextOptional() is Operator { Character: '(' })
                    {
                        if (context.GetNextRequired() is not UnquotedString { Value: var option } || !option.Equals("INCREMENTAL", StringComparison.OrdinalIgnoreCase)
                            || context.GetNextRequired() is not Operator { Character: '=' })
                        {
                            return false;
                        }
                        incremental = context.GetNextRequired() switch
                        {
                            ReservedKeyword { Keyword: Keyword.On } => true,
                            ReservedKeyword { Keyword: Keyword.Off } => false,
                            _ => null,
                        };
                        if (incremental is null || context.GetNextRequired() is not Operator { Character: ')' })
                            return false;
                    }
                    else
                    {
                        context.RestoreCheckpoint(afterToggle);
                    }
                }
                if (!context.Batch.IsSkipping)
                {
                    RejectPinnedSwitch(target, name);
                    // The batch compiled its CREATE TABLEs' nullability under
                    // the value it began with (probed 2026-09-28 against SQL
                    // Server 2025).
                    if (BuiltInToken.Equals(name, "ANSI_NULL_DEFAULT"))
                        _ = (context.Batch.CompiledAnsiNullDefaults ??= []).TryAdd(target, (target.Switches & DatabaseSwitches.AnsiNullDefault) != 0);
                    RecordDatabaseSwitch(target, name, toggle.Keyword == Keyword.On, incremental);
                    LogDatabaseSwitch(context.Batch, target, name, toggle.Keyword == Keyword.On, incremental);
                }
                return true;
            case AlterDatabaseOptionKind.EqualsOnOff:
                if (!ConsumeEqualsOnOff(context))
                    return RefuseOptionValue(context);
                if (!context.Batch.IsSkipping)
                    LogDatabaseOption(context.Batch, target, BuiltInToken.Equals(name, "OPTIMIZED_LOCKING") ? "optimized_locking" : "accelerated_database_recovery", context.Token is ReservedKeyword { Keyword: Keyword.On } ? "ON" : "OFF");
                return true;
            case AlterDatabaseOptionKind.EnumIdent:
                if (context.GetNextRequired() is not Name { Value: var word } || !TakesEnumValue(name, word))
                    return RefuseOptionValue(context);
                if (!context.Batch.IsSkipping)
                {
                    var enumValue = context.Token!.Source.ToString();
                    RecordDatabaseEnumOption(target, name, enumValue);
                    LogDatabaseOption(context.Batch, target, name.ToUpperInvariant(), enumValue.ToUpperInvariant());
                }
                return true;
            case AlterDatabaseOptionKind.IntegerWithUnit:
                return ConsumeIntegerWithUnit(context, target);
            case AlterDatabaseOptionKind.QueryStore:
                return ParseQueryStoreTail(context, target);
            case AlterDatabaseOptionKind.Broker:
                if (!context.Batch.IsSkipping)
                {
                    var change = BuiltInToken.Equals(name, "DISABLE_BROKER") ? BrokerSwitch.Disable
                        : BuiltInToken.Equals(name, "ERROR_BROKER_CONVERSATIONS") ? BrokerSwitch.ErrorConversations
                        : BuiltInToken.Equals(name, "NEW_BROKER") ? BrokerSwitch.New
                        : BrokerSwitch.Enable;
                    if (!context.Connection.Simulation.TrySwitchBroker(context.Batch, target, change))
                        throw SimulatedSqlException.BrokerIdAlreadyEnabled(target.Name);
                    LogDatabaseOption(context.Batch, target, name.ToUpperInvariant(), "ON");
                }
                return true;
            case AlterDatabaseOptionKind.State:
                return ApplyDatabaseStateOption(context.Batch, target, name, asked);
            case AlterDatabaseOptionKind.Special:
                return ConsumeSpecialDatabaseOption(context, target, name);
            case AlterDatabaseOptionKind.AccessMode:
                return ApplyAccessModeOption(context.Batch, target, name, asked);
            default:
                return false;
        }
    }

    /// <summary>
    /// Logs an ON / OFF switch as real does: its own line, and for
    /// <c>AUTO_CREATE_STATISTICS</c> the incremental mode's too — ahead of it
    /// when <c>ON (INCREMENTAL = …)</c> names one, after it when <c>OFF</c>
    /// takes it away (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    private static void LogDatabaseSwitch(BatchContext batch, Database target, string name, bool on, bool? incremental)
    {
        var autoCreate = BuiltInToken.Equals(name, "AUTO_CREATE_STATISTICS");
        if (autoCreate && incremental is { } named)
            LogDatabaseOption(batch, target, "INCREMENTAL", named ? "ON" : "OFF");
        LogDatabaseOption(batch, target, name.ToUpperInvariant(), on ? "ON" : "OFF");
        if (autoCreate && !on)
            LogDatabaseOption(batch, target, "INCREMENTAL", "OFF");
    }

    /// <summary>Records an ON / OFF option on <paramref name="target"/>'s <see cref="Database.Switches"/>.</summary>
    private static void RecordDatabaseSwitch(Database target, string name, bool on, bool? incremental)
    {
        // TORN_PAGE_DETECTION is PAGE_VERIFY's legacy spelling.
        // Turning it off clears only torn-page detection itself: a CHECKSUM
        // database keeps CHECKSUM (probed 2026-09-30 against SQL Server 2025).
        if (BuiltInToken.Equals(name, "TORN_PAGE_DETECTION"))
        {
            target.PageVerify = on ? (byte)1 : target.PageVerify == 1 ? (byte)0 : target.PageVerify;
            return;
        }
        Span<char> upper = stackalloc char[name.Length];
        _ = name.AsSpan().ToUpperInvariant(upper);
        var flag = upper switch
        {
            "ANSI_NULLS" => DatabaseSwitches.AnsiNulls,
            "ANSI_NULL_DEFAULT" => DatabaseSwitches.AnsiNullDefault,
            "ANSI_PADDING" => DatabaseSwitches.AnsiPadding,
            "ANSI_WARNINGS" => DatabaseSwitches.AnsiWarnings,
            "ARITHABORT" => DatabaseSwitches.ArithAbort,
            "AUTO_CLOSE" => DatabaseSwitches.AutoClose,
            "AUTO_CREATE_STATISTICS" => DatabaseSwitches.AutoCreateStatistics,
            "AUTO_SHRINK" => DatabaseSwitches.AutoShrink,
            "AUTO_UPDATE_STATISTICS" => DatabaseSwitches.AutoUpdateStatistics,
            "AUTO_UPDATE_STATISTICS_ASYNC" => DatabaseSwitches.AutoUpdateStatisticsAsync,
            "CONCAT_NULL_YIELDS_NULL" => DatabaseSwitches.ConcatNullYieldsNull,
            "CURSOR_CLOSE_ON_COMMIT" => DatabaseSwitches.CursorCloseOnCommit,
            "DATE_CORRELATION_OPTIMIZATION" => DatabaseSwitches.DateCorrelationOptimization,
            "HONOR_BROKER_PRIORITY" => DatabaseSwitches.HonorBrokerPriority,
            "MEMORY_OPTIMIZED_ELEVATE_TO_SNAPSHOT" => DatabaseSwitches.MemoryOptimizedElevateToSnapshot,
            "MIXED_PAGE_ALLOCATION" => DatabaseSwitches.MixedPageAllocation,
            "NUMERIC_ROUNDABORT" => DatabaseSwitches.NumericRoundAbort,
            "QUOTED_IDENTIFIER" => DatabaseSwitches.QuotedIdentifier,
            "SUPPLEMENTAL_LOGGING" => DatabaseSwitches.SupplementalLogging,
            "TEMPORAL_HISTORY_RETENTION" => DatabaseSwitches.TemporalHistoryRetention,
            _ => DatabaseSwitches.None,
        };
        target.Switches = on ? target.Switches | flag : target.Switches & ~flag;
        // Turning automatic statistics creation off takes its incremental mode with it.
        if (flag == DatabaseSwitches.AutoCreateStatistics && (!on || incremental is not null))
        {
            target.Switches = on && incremental == true
                ? target.Switches | DatabaseSwitches.AutoCreateStatisticsIncremental
                : target.Switches & ~DatabaseSwitches.AutoCreateStatisticsIncremental;
        }
    }

    /// <summary>Records a PAGE_VERIFY / CURSOR_DEFAULT / PARAMETERIZATION value on <paramref name="target"/>.</summary>
    private static void RecordDatabaseEnumOption(Database target, string name, string value)
    {
        if (BuiltInToken.Equals(name, "CURSOR_DEFAULT"))
        {
            SetSwitch(target, DatabaseSwitches.LocalCursorDefault, BuiltInToken.Equals(value, "LOCAL"));
        }
        else if (BuiltInToken.Equals(name, "PAGE_VERIFY"))
        {
            target.PageVerify = BuiltInToken.Equals(value, "CHECKSUM") ? (byte)2
                : BuiltInToken.Equals(value, "TORN_PAGE_DETECTION") ? (byte)1
                : (byte)0;
        }
        else if (BuiltInToken.Equals(name, "PARAMETERIZATION"))
        {
            SetSwitch(target, DatabaseSwitches.ParameterizationForced, BuiltInToken.Equals(value, "FORCED"));
        }

        static void SetSwitch(Database database, DatabaseSwitches flag, bool on) =>
            database.Switches = on ? database.Switches | flag : database.Switches & ~flag;
    }

    /// <summary>Which termination clause an <c>ALTER DATABASE … SET</c> option ended with.</summary>
    private enum TerminationClause
    {
        None,
        NoWait,
        Rollback,
    }

    /// <summary>
    /// Consumes the optional <c>WITH &lt;termination&gt;</c> clause after a
    /// <c>SET</c> list, the cursor on the list's last token and left on the
    /// clause's (or where it was when no WITH follows): which it is and, for
    /// <c>ROLLBACK AFTER n</c>, its seconds (0 for <c>ROLLBACK IMMEDIATE</c>).
    /// </summary>
    private static bool TryConsumeTerminationClause(ParserContext context, out TerminationClause clause, out int rollbackAfterSeconds)
    {
        clause = TerminationClause.None;
        rollbackAfterSeconds = 0;
        var beforeWith = context.SaveCheckpoint();
        if (context.GetNextOptional() is not ReservedKeyword { Keyword: Keyword.With })
        {
            context.RestoreCheckpoint(beforeWith);
            return true;
        }
        // WITH <termination>. Only ROLLBACK and WITH tokenize as keywords;
        // IMMEDIATE / AFTER / SECONDS / NO_WAIT are plain identifiers matched by
        // text. Parse the exact forms rather than scanning to a boundary — a
        // scan can't stop reliably because ROLLBACK is itself a statement-
        // starting keyword. Cursor is left on the clause's last token.
        var termination = context.GetNextRequired();
        if (IsBareWord(termination, "NO_WAIT"))
        {
            clause = TerminationClause.NoWait;
            return true;
        }
        if (termination is not ReservedKeyword { Keyword: Keyword.Rollback })
            return false;
        clause = TerminationClause.Rollback;
        var rollbackKind = context.GetNextRequired();
        if (IsBareWord(rollbackKind, "IMMEDIATE"))
            return true;
        if (!IsBareWord(rollbackKind, "AFTER"))
            return false;
        if (context.GetNextRequired() is not Numeric { Value: { IsNull: false } seconds })
            return false;
        rollbackAfterSeconds = seconds.AsInt32;
        // Optional trailing SECONDS.
        var beforeSeconds = context.SaveCheckpoint();
        if (!IsBareWord(context.GetNextOptional(), "SECONDS"))
            context.RestoreCheckpoint(beforeSeconds);
        return true;
    }

    /// <summary>
    /// Case-insensitive text match for a bare-identifier token. <see cref="UnquotedString"/>
    /// derives from <see cref="Name"/>, so matching <see cref="Name"/> covers both the
    /// contextual-keyword and plain-identifier tokenizations the termination words take.
    /// </summary>
    private static bool IsBareWord(Token? token, string word) =>
        token is Name name && name.Value.Equals(word, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A value an <c>ALTER DATABASE … SET</c> option doesn't take: a word there
    /// is Msg 102 near it at state 6, as real reports one (probed 2026-10-21
    /// against SQL Server 2025: <c>RECOVERY MAYBE</c>, <c>ANSI_NULLS MAYBE</c>,
    /// <c>PAGE_VERIFY BOGUS</c>, <c>TARGET_RECOVERY_TIME = 60 BOGUS</c>); any
    /// other token answers false, for the ordinary syntax error at it.
    /// </summary>
    private static bool RefuseOptionValue(ParserContext context) =>
        context.Token is Name ? throw SimulatedSqlException.SyntaxErrorNear(context.Token, state: 6) : false;

    /// <summary>Whether the enumerated option <paramref name="name"/> takes <paramref name="value"/>.</summary>
    private static bool TakesEnumValue(string name, string value) =>
        BuiltInToken.Equals(name, "CURSOR_DEFAULT") ? BuiltInToken.EqualsAny(value, "GLOBAL", "LOCAL")
        : BuiltInToken.Equals(name, "PAGE_VERIFY") ? BuiltInToken.EqualsAny(value, "CHECKSUM", "NONE", "TORN_PAGE_DETECTION")
        : BuiltInToken.Equals(name, "PARAMETERIZATION") && BuiltInToken.EqualsAny(value, "FORCED", "SIMPLE");

    private static bool ConsumeEqualsOnOff(ParserContext context) =>
        context.GetNextRequired() switch
        {
            Operator { Character: '=' } => context.GetNextRequired() is ReservedKeyword { Keyword: Keyword.On or Keyword.Off },
            _ => false,
        };

    /// <summary>
    /// <c>TARGET_RECOVERY_TIME = n { SECONDS | MINUTES }</c>, recorded on
    /// <see cref="Database.TargetRecoveryTimeSeconds"/>.
    /// </summary>
    private static bool ConsumeIntegerWithUnit(ParserContext context, Database target)
    {
        if (context.GetNextRequired() is not Operator { Character: '=' }
            || context.GetNextRequired() is not Numeric { Value: { IsNull: false } amount }
            || context.GetNextRequired() is not UnquotedString { Value: var unit })
        {
            return false;
        }
        if (!BuiltInToken.Equals(unit, "SECONDS") && !BuiltInToken.Equals(unit, "MINUTES"))
            return RefuseOptionValue(context);
        if (!context.Batch.IsSkipping)
        {
            if (BuiltInToken.Equals(unit, "SECONDS"))
                target.TargetRecoveryTimeSeconds = amount.AsInt32;
            else if (BuiltInToken.Equals(unit, "MINUTES"))
                target.TargetRecoveryTimeSeconds = amount.AsInt32 * 60;
            // The amount as written, without its unit.
            LogDatabaseOption(context.Batch, target, "target_recovery_time", amount.AsInt32.ToString(CultureInfo.InvariantCulture));
        }
        return true;
    }

    /// <summary>
    /// Cursor on the QUERY_STORE name token. Accepts four shapes per probe:
    /// <c>= OFF</c>, <c>= ON</c> [optional <c>( … )</c> options block], a bare
    /// options block, and <c>CLEAR [ALL]</c>. Every form lands on
    /// <see cref="Database.QueryStore"/>, whose state and capture mode decide
    /// what the store records.
    /// </summary>
    /// <remarks>
    /// The whole tail parses into a copy and swaps in only at the end, so an
    /// options block that raises partway through leaves the configuration as it
    /// was. A bare options block configures without moving the state — an OFF
    /// store stays OFF (probed 2026-09-29) — while its <c>OPERATION_MODE</c>
    /// moves an enabled one. <c>CLEAR</c> / <c>CLEAR ALL</c> forget everything
    /// captured and touch neither the state nor the configuration. The value
    /// checks raise as the batch compiles, so a batch carrying one runs none of
    /// its statements.
    /// </remarks>
    private static bool ParseQueryStoreTail(ParserContext context, Database target)
    {
        var pending = target.QueryStore.Copy();
        var written = new QueryStoreWrites();
        // CLEAR / CLEAR ALL — no `=`.
        var next = context.GetNextRequired();
        if (IsBareWord(next, "CLEAR"))
        {
            // Optional trailing ALL.
            var checkpoint = context.SaveCheckpoint();
            if (context.GetNextOptional() is not ReservedKeyword { Keyword: Keyword.All })
                context.RestoreCheckpoint(checkpoint);
            RejectQueryStoreOnSystemDatabase(context, target);
            if (!context.Batch.IsSkipping)
            {
                target.QueryStoreData.Clear();
                LogDatabaseOption(context.Batch, target, "query_store", "clear");
            }
            return true;
        }
        string? stateLogged = null;
        if (next is Operator { Character: '(' })
        {
            var wasOff = pending.DesiredState == QueryStoreState.Off;
            if (!ParseQueryStoreOptionsBlock(context, pending, written))
                return false;
            if (wasOff)
                pending.DesiredState = QueryStoreState.Off;
        }
        else if (next is not Operator { Character: '=' })
        {
            return false;
        }
        else
        {
            switch (context.GetNextRequired())
            {
                case ReservedKeyword { Keyword: Keyword.Off }:
                    pending.DesiredState = QueryStoreState.Off;
                    stateLogged = "off";
                    break;
                case ReservedKeyword { Keyword: Keyword.On }:
                    // A bare ON, and an ON carrying only unrelated sub-options,
                    // both land READ_WRITE; an OPERATION_MODE entry overrides it.
                    pending.DesiredState = QueryStoreState.ReadWrite;
                    var afterOn = context.SaveCheckpoint();
                    if (context.GetNextOptional() is Operator { Character: '(' })
                    {
                        if (!ParseQueryStoreOptionsBlock(context, pending, written))
                            return false;
                    }
                    else
                    {
                        context.RestoreCheckpoint(afterOn);
                    }
                    break;
                default:
                    return false;
            }
        }
        RejectQueryStoreOnSystemDatabase(context, target);
        if (!context.Batch.IsSkipping)
        {
            var before = target.QueryStore;
            target.QueryStore = pending;
            // An ON naming its OPERATION_MODE logs the mode in its place.
            if (stateLogged is null && next is Operator { Character: '=' } && !written.OperationMode)
                stateLogged = "on";
            LogQueryStoreChanges(context.Batch, target, before, pending, written, stateLogged);
        }
        return true;
    }

    /// <summary>What a QUERY_STORE clause wrote, beyond the values it leaves on the options, for its error-log lines.</summary>
    private sealed class QueryStoreWrites
    {
        public bool OperationMode;

        /// <summary>The top-level options the clause names, upper-cased.</summary>
        public readonly HashSet<string> Named = new(StringComparer.Ordinal);
        public bool ExecutionCount;
        public bool TotalCompileCpuTimeMs;
        public bool TotalExecutionCpuTimeMs;

        /// <summary>The threshold as real logs it: the amount, then <c>day</c> / <c>days</c> / <c>hour</c> / <c>hours</c> as written.</summary>
        public string? StaleCapturePolicyThreshold;
    }

    /// <summary>
    /// Writes a QUERY_STORE clause's lines as real does (probed 2026-10-16
    /// against SQL Server 2025): <c>= ON</c> / <c>= OFF</c> each time, an
    /// <c>OPERATION_MODE</c> each time it is written (an <c>ON</c> naming one
    /// logs only the mode), each other option when it changes the value or
    /// an <c>OPERATION_MODE</c> is written beside it, and each capture-policy
    /// entry each time it is written — in real's own order, whatever the
    /// order written.
    /// </summary>
    private static void LogQueryStoreChanges(BatchContext batch, Database target, QueryStoreOptions before, QueryStoreOptions after, QueryStoreWrites written, string? state)
    {
        if (state is not null)
            LogDatabaseOption(batch, target, "query_store", state);
        if (written.OperationMode)
            LogDatabaseOption(batch, target, "query_store", after.DesiredState == QueryStoreState.ReadOnly ? "read_only" : "read_write");
        Changed("MAX_STORAGE_SIZE_MB", "max_storage_size_mb", before.MaxStorageSizeMb, after.MaxStorageSizeMb);
        Changed("DATA_FLUSH_INTERVAL_SECONDS", "flush_interval_seconds", before.FlushIntervalSeconds, after.FlushIntervalSeconds);
        Changed("INTERVAL_LENGTH_MINUTES", "interval_length_minutes", before.IntervalLengthMinutes, after.IntervalLengthMinutes);
        Changed("CLEANUP_POLICY", "stale_query_threshold_days", before.StaleQueryThresholdDays, after.StaleQueryThresholdDays);
        Changed("MAX_PLANS_PER_QUERY", "max_plans_per_query", before.MaxPlansPerQuery, after.MaxPlansPerQuery);
        if (Logs("QUERY_CAPTURE_MODE", before.CaptureMode != after.CaptureMode))
            Sub("query_capture_mode", after.CaptureMode switch { QueryStoreCaptureMode.All => "all", QueryStoreCaptureMode.None => "none", QueryStoreCaptureMode.Custom => "custom", _ => "auto" });
        if (Logs("SIZE_BASED_CLEANUP_MODE", before.SizeBasedCleanupAuto != after.SizeBasedCleanupAuto))
            Sub("size_based_cleanup_mode", after.SizeBasedCleanupAuto ? "auto" : "off");
        if (written.ExecutionCount)
            Sub("execution_count", after.CapturePolicyExecutionCount.ToString(CultureInfo.InvariantCulture));
        if (written.TotalCompileCpuTimeMs)
            Sub("total_compile_cpu_time_ms", after.CapturePolicyTotalCompileCpuTimeMs.ToString(CultureInfo.InvariantCulture));
        if (written.TotalExecutionCpuTimeMs)
            Sub("total_execution_cpu_time_ms", after.CapturePolicyTotalExecutionCpuTimeMs.ToString(CultureInfo.InvariantCulture));
        if (written.StaleCapturePolicyThreshold is { } threshold)
            Sub("stale_capture_policy_threshold", threshold);
        if (Logs("WAIT_STATS_CAPTURE_MODE", before.WaitStatsCaptureOn != after.WaitStatsCaptureOn))
            Sub("wait_stats_capture_mode", after.WaitStatsCaptureOn ? "on" : "off");

        bool Logs(string name, bool changed) => written.Named.Contains(name) && (changed || written.OperationMode);

        void Changed(string name, string option, long was, long now)
        {
            if (Logs(name, was != now))
                Sub(option, now.ToString(CultureInfo.InvariantCulture));
        }

        void Sub(string option, string value) => LogDatabaseOption(batch, target, "query_store " + option, value);
    }

    /// <summary>
    /// Raises <strong>Msg 12438</strong> when the statement named <c>master</c>
    /// or <c>tempdb</c>. Real refuses every QUERY_STORE form on those two —
    /// <c>= OFF</c> and <c>CLEAR</c> included — and accepts them on
    /// <c>model</c> and <c>msdb</c> (probe-confirmed 2026-08-08). Called after
    /// the tail has parsed, so a malformed statement still reports its syntax
    /// error first, the way real does.
    /// </summary>
    private static void RejectQueryStoreOnSystemDatabase(ParserContext context, Database target)
    {
        if (!context.Batch.IsSkipping && BuiltInToken.EqualsAny(target.Name, MasterDatabaseName, TempdbDatabaseName))
            throw SimulatedSqlException.QueryStoreCannotBeEnabledOnSystemDatabase(target.Name);
    }

    /// <summary>
    /// Cursor on the opening <c>(</c> of a QUERY_STORE options block. Walks
    /// comma-separated <c>SUB_OPTION = value</c> entries onto
    /// <paramref name="pending"/>. An unrecognized sub-option name raises
    /// Msg 102 at the name — real's own behavior, at both nesting levels.
    /// </summary>
    private static bool ParseQueryStoreOptionsBlock(ParserContext context, QueryStoreOptions pending, QueryStoreWrites written)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            context.MoveNextRequired();
            if (context.Token is not UnquotedString sub)
                return false;
            // A repeated entry is refused ahead of its value (Msg 12401,
            // probed 2026-09-29 against SQL Server 2025).
            if (!seen.Add(sub.Value) && IsQueryStoreSubOption(sub.Value))
                throw SimulatedSqlException.QueryStoreOptionRepeated(sub.Value.ToUpperInvariant());
            _ = written.Named.Add(sub.Value.ToUpperInvariant());
            if (context.GetNextRequired() is not Operator { Character: '=' })
                return false;
            if (!ParseQueryStoreSubOption(context, pending, sub, written))
                return false;
            // Comma → another entry; ) → done.
            var sep = context.GetNextRequired();
            if (sep is Operator { Character: ',' })
                continue;
            return sep is Operator { Character: ')' };
        }
    }

    /// <summary>
    /// Cursor on the <c>=</c> of one <c>SUB_OPTION = value</c> entry; consumes
    /// the value and leaves the cursor on its last token. The two policy
    /// sub-options take a parenthesized block of their own, which
    /// <see cref="ParseQueryStoreCleanupPolicy"/> /
    /// <see cref="ParseQueryStoreCapturePolicy"/> handle.
    /// </summary>
    private static bool ParseQueryStoreSubOption(ParserContext context, QueryStoreOptions pending, UnquotedString name, QueryStoreWrites written)
    {
        Span<char> upper = stackalloc char[name.Value.Length];
        _ = name.Value.AsSpan().ToUpperInvariant(upper);
        switch (upper)
        {
            case "CLEANUP_POLICY":
                return ConsumeSubBlockOpen(context) && ParseQueryStoreCleanupPolicy(context, pending);
            case "DATA_FLUSH_INTERVAL_SECONDS":
                if (!TryReadInteger(context, out pending.FlushIntervalSeconds))
                    return false;
                if (pending.FlushIntervalSeconds < 60)
                    throw SimulatedSqlException.QueryStoreOptionInvalid("flush_interval_seconds", 15, 5);
                return true;
            case "INTERVAL_LENGTH_MINUTES":
                if (!TryReadInteger(context, out pending.IntervalLengthMinutes))
                    return false;
                if (pending.IntervalLengthMinutes is not (1 or 5 or 10 or 15 or 30 or 60 or 1440))
                    throw SimulatedSqlException.QueryStoreOptionInvalid("interval_length_minutes", 16, 6);
                return true;
            case "MAX_PLANS_PER_QUERY":
                return TryReadInteger(context, out pending.MaxPlansPerQuery);
            case "MAX_STORAGE_SIZE_MB":
                return TryReadInteger(context, out pending.MaxStorageSizeMb);
            case "OPERATION_MODE":
                // READ_ONLY / READ_WRITE only — real answers `OPERATION_MODE = OFF`
                // with Msg 156, which RejectQueryStoreValue raises.
                var operationMode = context.GetNextRequired();
                if (IsBareWord(operationMode, "READ_ONLY"))
                    pending.DesiredState = QueryStoreState.ReadOnly;
                else if (IsBareWord(operationMode, "READ_WRITE"))
                    pending.DesiredState = QueryStoreState.ReadWrite;
                else
                    return RejectQueryStoreValue(operationMode);
                written.OperationMode = true;
                return true;
            case "QUERY_CAPTURE_MODE":
                // ALL tokenizes as a reserved keyword; AUTO / CUSTOM / NONE as
                // bare identifiers.
                var captureMode = context.GetNextRequired();
                var mode = captureMode switch
                {
                    ReservedKeyword { Keyword: Keyword.All } => QueryStoreCaptureMode.All,
                    Name word when word.Value.Equals("AUTO", StringComparison.OrdinalIgnoreCase) => QueryStoreCaptureMode.Auto,
                    Name word when word.Value.Equals("CUSTOM", StringComparison.OrdinalIgnoreCase) => QueryStoreCaptureMode.Custom,
                    Name word when word.Value.Equals("NONE", StringComparison.OrdinalIgnoreCase) => QueryStoreCaptureMode.None,
                    _ => (QueryStoreCaptureMode?)null,
                };
                if (mode is null)
                    return RejectQueryStoreValue(captureMode);
                pending.CaptureMode = mode.Value;
                return true;
            case "QUERY_CAPTURE_POLICY":
                return ConsumeSubBlockOpen(context) && ParseQueryStoreCapturePolicy(context, pending, written);
            case "SIZE_BASED_CLEANUP_MODE":
                // { AUTO | OFF }: AUTO is a bare identifier, OFF a reserved
                // keyword — and ON is Msg 156 on real, not a synonym for AUTO.
                var cleanup = context.GetNextRequired();
                pending.SizeBasedCleanupAuto = !IsOffKeyword(cleanup);
                return IsOffKeyword(cleanup) || IsBareWord(cleanup, "AUTO") || RejectQueryStoreValue(cleanup);
            case "WAIT_STATS_CAPTURE_MODE":
                // { ON | OFF }, both reserved keywords; AUTO is Msg 102.
                var waitStats = context.GetNextRequired();
                pending.WaitStatsCaptureOn = !IsOffKeyword(waitStats);
                return waitStats is ReservedKeyword { Keyword: Keyword.On or Keyword.Off } || RejectQueryStoreValue(waitStats);
            default:
                throw SimulatedSqlException.SyntaxErrorNear(name);
        }
    }

    /// <summary>
    /// Cursor on the <c>=</c> before a sub-option's own parenthesized block;
    /// advances onto the opening <c>(</c>.
    /// </summary>
    private static bool ConsumeSubBlockOpen(ParserContext context) =>
        context.GetNextRequired() is Operator { Character: '(' };

    /// <summary>
    /// Cursor on the opening <c>(</c> of <c>CLEANUP_POLICY = ( … )</c>, whose
    /// single entry is <c>STALE_QUERY_THRESHOLD_DAYS = N</c>.
    /// </summary>
    private static bool ParseQueryStoreCleanupPolicy(ParserContext context, QueryStoreOptions pending)
    {
        while (true)
        {
            context.MoveNextRequired();
            if (context.Token is not UnquotedString entry)
                return false;
            if (!entry.Value.Equals("STALE_QUERY_THRESHOLD_DAYS", StringComparison.OrdinalIgnoreCase))
                throw SimulatedSqlException.SyntaxErrorNear(entry);
            if (context.GetNextRequired() is not Operator { Character: '=' })
                return false;
            if (!TryReadInteger(context, out pending.StaleQueryThresholdDays))
                return false;
            var sep = context.GetNextRequired();
            if (sep is Operator { Character: ',' })
                continue;
            return sep is Operator { Character: ')' };
        }
    }

    /// <summary>
    /// Cursor on the opening <c>(</c> of <c>QUERY_CAPTURE_POLICY = ( … )</c>.
    /// Its threshold entry carries a mandatory <c>DAYS</c> / <c>HOURS</c> unit
    /// (singular accepted) that the catalog column normalizes to hours; real
    /// reports Msg 102 at the entry name both for a missing unit and for an
    /// unrecognized one (probed 2026-08-08), which is where the throw lands.
    /// </summary>
    private static bool ParseQueryStoreCapturePolicy(ParserContext context, QueryStoreOptions pending, QueryStoreWrites written)
    {
        while (true)
        {
            context.MoveNextRequired();
            if (context.Token is not UnquotedString entry)
                return false;
            if (context.GetNextRequired() is not Operator { Character: '=' })
                return false;
            Span<char> upper = stackalloc char[entry.Value.Length];
            _ = entry.Value.AsSpan().ToUpperInvariant(upper);
            switch (upper)
            {
                case "EXECUTION_COUNT":
                    if (!TryReadInteger(context, out var executions))
                        return false;
                    if (executions < 1)
                        throw SimulatedSqlException.QueryStoreCapturePolicyValueInvalid(executions, "execution_count", 1);
                    pending.CapturePolicyExecutionCount = (int)executions;
                    written.ExecutionCount = true;
                    break;
                case "STALE_CAPTURE_POLICY_THRESHOLD":
                    if (!TryReadInteger(context, out var threshold))
                        return false;
                    var unit = context.GetNextRequired();
                    var hoursPerUnit = IsBareWord(unit, "DAYS") || IsBareWord(unit, "DAY") ? 24
                        : IsBareWord(unit, "HOURS") || IsBareWord(unit, "HOUR") ? 1
                        : throw SimulatedSqlException.SyntaxErrorNear(entry);
                    if (threshold * hoursPerUnit is < 1 or > 7 * 24)
                        throw SimulatedSqlException.QueryStoreStaleThresholdInvalid();
                    pending.CapturePolicyStaleThresholdHours = (int)threshold * hoursPerUnit;
                    written.StaleCapturePolicyThreshold = string.Create(CultureInfo.InvariantCulture, $"{threshold} {(hoursPerUnit == 24 ? "day" : "hour")}{(threshold == 1 ? "" : "s")}");
                    break;
                case "TOTAL_COMPILE_CPU_TIME_MS":
                    if (!TryReadInteger(context, out pending.CapturePolicyTotalCompileCpuTimeMs))
                        return false;
                    if (pending.CapturePolicyTotalCompileCpuTimeMs < 1)
                        throw SimulatedSqlException.QueryStoreCapturePolicyValueInvalid(pending.CapturePolicyTotalCompileCpuTimeMs, "total_compile_cpu_time_ms", 1);
                    written.TotalCompileCpuTimeMs = true;
                    break;
                case "TOTAL_EXECUTION_CPU_TIME_MS":
                    if (!TryReadInteger(context, out pending.CapturePolicyTotalExecutionCpuTimeMs))
                        return false;
                    if (pending.CapturePolicyTotalExecutionCpuTimeMs < 1)
                        throw SimulatedSqlException.QueryStoreCapturePolicyValueInvalid(pending.CapturePolicyTotalExecutionCpuTimeMs, "total_execution_cpu_time_ms", 2);
                    written.TotalExecutionCpuTimeMs = true;
                    break;
                default:
                    throw SimulatedSqlException.SyntaxErrorNear(entry);
            }
            var sep = context.GetNextRequired();
            if (sep is Operator { Character: ',' })
                continue;
            return sep is Operator { Character: ')' };
        }
    }

    /// <summary>
    /// Reads the integer value after a sub-option's <c>=</c>: an unsigned
    /// <c>int</c> literal. One past <c>int</c> range is Msg 102 at the number
    /// and a sign Msg 102 at the sign, as real's grammar has them (probed
    /// 2026-09-29 against SQL Server 2025).
    /// </summary>
    private static bool TryReadInteger(ParserContext context, out long value)
    {
        value = 0;
        if (context.GetNextRequired() is not Numeric { Value: { IsNull: false } numeric } token)
            return false;
        if (numeric.Type is not Int32SqlType)
            throw SimulatedSqlException.SyntaxErrorNear(token);
        value = numeric.AsInt32;
        return true;
    }

    /// <summary>Whether <paramref name="name"/> is one of the top-level QUERY_STORE sub-options, which may each appear once.</summary>
    private static bool IsQueryStoreSubOption(string name) => BuiltInToken.EqualsAny(name,
        "CLEANUP_POLICY", "DATA_FLUSH_INTERVAL_SECONDS", "INTERVAL_LENGTH_MINUTES", "MAX_PLANS_PER_QUERY", "MAX_STORAGE_SIZE_MB",
        "OPERATION_MODE", "QUERY_CAPTURE_MODE", "QUERY_CAPTURE_POLICY", "SIZE_BASED_CLEANUP_MODE", "WAIT_STATS_CAPTURE_MODE");

    private static bool IsOffKeyword(Token token) => token is ReservedKeyword { Keyword: Keyword.Off };

    /// <summary>
    /// A QUERY_STORE sub-option value the grammar doesn't accept. Real splits
    /// these by what the offending token <em>is</em>: a reserved keyword gets
    /// Msg 156 (<c>OPERATION_MODE = OFF</c>, <c>SIZE_BASED_CLEANUP_MODE = ON</c>)
    /// and anything else Msg 102, which is what the <see langword="false"/>
    /// return reaches through the caller's fall-through.
    /// </summary>
    private static bool RejectQueryStoreValue(Token token) => token is ReservedKeyword keyword
        ? throw SimulatedSqlException.SyntaxErrorNearKeyword(keyword)
        : false;

    /// <summary>
    /// Parses <c>ALTER DATABASE name COLLATE &lt;collation_name&gt;</c>.
    /// Validates the name against <see cref="Collation.IsRecognized"/> and
    /// updates the target database's <see cref="Database.Collation"/> +
    /// <see cref="Database.CollationName"/>. Subsequent identifier compares
    /// route through the new collation; pre-existing catalog dict comparers
    /// don't rebuild (existing objects keep their original identifier
    /// registration — matches real SQL Server), and existing columns keep the
    /// collation they took. An unrecognized name is Msg 448
    /// state 3, ending the batch while it compiles (probed 2026-10-21 against
    /// SQL Server 2025); the BACPAC loader checks the name first and records a
    /// warning instead.
    /// </summary>
    private static bool TryParseAlterDatabaseCollate(ParserContext context, Database target)
    {
        if (context.GetNextRequired() is not UnquotedString token)
            return false;
        var resolved = Collation.TryGet(token.Value) ?? throw SimulatedSqlException.InvalidCollation(token.Value, state: 3);
        if (context.Batch.IsSkipping)
            return true;
        var database = target;
        // Its own collation asks nothing of anyone (probed 2026-12-28 against
        // SQL Server 2025).
        if (string.Equals(database.CollationName, resolved.Name, StringComparison.Ordinal))
            return true;
        bool alone;
        try
        {
            alone = HasDatabaseToItself(context.Batch, database);
        }
        catch (SimulatedSqlException deadlocked) when (deadlocked.Number == 1205)
        {
            throw SimulatedSqlException.NewCollationFailed(deadlocked, database.Name, resolved.Name);
        }
        if (!alone)
            throw SimulatedSqlException.DatabaseCollationNotSet(database.Name, resolved.Name);
        if (BoundToDatabaseCollation(database) is { Count: > 0 } dependents)
            throw SimulatedSqlException.DatabaseCollationInUse(dependents, database.Name, resolved.Name);
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables)
            {
                foreach (var column in table.Columns)
                {
                    if (column.Collation is null && SqlType.IsCollatedString(column.Type))
                        column.Collation = column.Type.Collation?.Name;
                }
            }
        }
        database.Collation = resolved;
        database.CollationName = resolved.Name;
        // A module's parameters and results follow (probed 2026-12-27 against
        // SQL Server 2025).
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, procedure) in schema.Procedures)
            {
                foreach (var member in (IEnumerable<Procedure>)(procedure.Numbered is { } numbered ? [procedure, .. numbered.Values] : [procedure]))
                {
                    foreach (var parameter in member.Parameters)
                        parameter.Type = InDatabaseCollation(parameter.Type, database);
                }
            }
            foreach (var (_, function) in schema.Functions)
            {
                foreach (var parameter in function.Parameters)
                    parameter.Type = InDatabaseCollation(parameter.Type, database);
                if (function is ScalarFunction scalar)
                    scalar.ReturnType = InDatabaseCollation(scalar.ReturnType, database);
            }
        }
        return true;
    }

    /// <summary>
    /// What keeps a database's collation as it is, whatever it computes: the
    /// tables' computed columns, CHECK constraints and filtered indexes, the
    /// schema-bound modules, and the multi-statement functions returning a
    /// string column of the database's collation (probed 2026-12-28 against
    /// SQL Server 2025).
    /// </summary>
    private static List<string> BoundToDatabaseCollation(Database database)
    {
        var found = new List<string>();
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, table) in schema.HeapTables.OrderBy(static pair => pair.Value.ObjectId))
            {
                foreach (var column in table.Columns)
                {
                    if (column.Computed is not null)
                        found.Add($"column '{table.Name}.{column.Name}'");
                }
                foreach (var constraint in table.CheckConstraints)
                    found.Add($"object '{constraint.Name}'");
                foreach (var index in table.Indexes)
                {
                    if (index.Filter is not null)
                        found.Add($"statistics '{table.Name}.{index.Name}'");
                }
            }
            foreach (var (_, view) in schema.Views)
            {
                if (view.IsSchemaBound)
                    found.Add($"object '{view.Name}'");
            }
            foreach (var (_, function) in schema.Functions)
            {
                if (function.IsSchemaBound
                    || (function is MultiStatementTableValuedFunction table && Array.Exists(table.OutputColumns, static column => column.Collation is null && SqlType.IsCollatedString(column.Type))))
                {
                    found.Add($"object '{function.Name}'");
                }
            }
        }
        return found;
    }

    /// <summary>
    /// Parses <c>ALTER SEQUENCE [schema.]name [RESTART [WITH n]] [INCREMENT BY n]
    /// [MINVALUE n | NO MINVALUE] [MAXVALUE n | NO MAXVALUE] [CYCLE | NO CYCLE]
    /// [CACHE [n] | NO CACHE]</c>. Entered with <see cref="ParserContext.Token"/>
    /// on the <c>SEQUENCE</c> contextual keyword. The options are read whole —
    /// their grammar refusals (Msg 11710 / 11711 / 11712 / 11715) are real's
    /// parse errors — then checked against the sequence and applied together,
    /// so a refused statement leaves it as it was.
    /// </summary>
    /// <remarks>
    /// Probed 2026-10-04 against SQL Server 2025: <c>NO MINVALUE</c> /
    /// <c>NO MAXVALUE</c> restore the type's bounds; equal bounds are Msg
    /// 11705; a <c>RESTART WITH</c> outside the new range is Msg 11703, and
    /// without one a current value outside it is Msg 11704; without
    /// <c>RESTART</c> the next draw follows the last one by the new increment
    /// (<see cref="Sequence.RepositionAfterAlter"/>); the statement rolls back
    /// with its transaction; and it sends Msg 11729 when it leaves the cache
    /// longer than the values left.
    /// </remarks>
    private static bool TryParseAlterSequence(ParserContext context)
    {
        context.MoveNextRequired();
        if (context.Token is not Name)
            return false;
        var sequenceName = BatchContext.ParseObjectName(context);
        RejectDatabasePrefix(sequenceName, "CREATE SEQUENCE", serverToo: true);

        var seen = new SequenceOptionsSeen();
        Int128? restartWith = null;
        bool restartFractional = false, incrementFractional = false, minFractional = false, maxFractional = false;
        Int128? increment = null;
        (Int128? Value, bool Written) minValue = default, maxValue = default;
        bool? cycle = null;
        (long? Size, bool Written) cache = default;
        var any = false;
        while (context.MoveNext())
        {
            switch (context.Token)
            {
                case UnquotedString { ContextualKeyword: ContextualKeyword.Restart }:
                    {
                        NoteSequenceOption(ref seen.Restart, "RESTART");
                        var afterRestart = context.SaveCheckpoint();
                        if (context.MoveNext() && context.Token is ReservedKeyword { Keyword: Keyword.With })
                            restartWith = ReadSignedIntegerLiteral(context, out restartFractional);
                        else
                            context.RestoreCheckpoint(afterRestart);
                        break;
                    }
                case UnquotedString { ContextualKeyword: ContextualKeyword.Start }:
                    throw SimulatedSqlException.SequenceArgumentNotInAlter("START WITH");
                case ReservedKeyword { Keyword: Keyword.As }:
                    throw SimulatedSqlException.SequenceArgumentNotInAlter("AS");
                case UnquotedString { ContextualKeyword: ContextualKeyword.Increment }:
                    NoteSequenceOption(ref seen.Increment, "INCREMENT BY");
                    if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.By })
                        return false;
                    increment = ReadSignedIntegerLiteral(context, out incrementFractional);
                    break;
                case UnquotedString { ContextualKeyword: ContextualKeyword.MinValue }:
                    NoteSequenceOption(ref seen.MinValue, "MINVALUE");
                    minValue = (ReadSignedIntegerLiteral(context, out minFractional), true);
                    break;
                case UnquotedString { ContextualKeyword: ContextualKeyword.MaxValue }:
                    NoteSequenceOption(ref seen.MaxValue, "MAXVALUE");
                    maxValue = (ReadSignedIntegerLiteral(context, out maxFractional), true);
                    break;
                case UnquotedString { ContextualKeyword: ContextualKeyword.Cycle }:
                    NoteSequenceOption(ref seen.Cycle, "CYCLE");
                    cycle = true;
                    break;
                case UnquotedString { ContextualKeyword: ContextualKeyword.No }:
                    switch (context.GetNextRequired())
                    {
                        case UnquotedString { ContextualKeyword: ContextualKeyword.Cycle }:
                            NoteSequenceOption(ref seen.Cycle, "CYCLE");
                            cycle = false;
                            break;
                        case UnquotedString { ContextualKeyword: ContextualKeyword.Cache }:
                            NoteSequenceOption(ref seen.Cache, "CACHE");
                            cache = (0, true);
                            break;
                        case UnquotedString { ContextualKeyword: ContextualKeyword.MinValue }:
                            NoteSequenceOption(ref seen.MinValue, "MINVALUE");
                            minValue = (null, true);
                            break;
                        case UnquotedString { ContextualKeyword: ContextualKeyword.MaxValue }:
                            NoteSequenceOption(ref seen.MaxValue, "MAXVALUE");
                            maxValue = (null, true);
                            break;
                        default:
                            return false;
                    }
                    break;
                case UnquotedString { ContextualKeyword: ContextualKeyword.Cache }:
                    NoteSequenceOption(ref seen.Cache, "CACHE");
                    cache = (ReadOptionalCacheSize(context), true);
                    if (cache.Size == 0 && !context.Batch.IsSkipping)
                        throw SimulatedSqlException.SequenceCacheMustBePositive(sequenceName.ToString());
                    break;
                default:
                    goto optionsRead;
            }
            any = true;
        }
    optionsRead:
        // A word no option opens is the syntax error at it, ahead of the
        // empty list's refusal (probed 2026-10-21 against SQL Server 2025:
        // `ALTER SEQUENCE s s RESTART` is near 's').
        if (!EndsStatement(context.Token) && !IsLabelDeclaration(context))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        if (!any)
            throw SimulatedSqlException.AlterSequenceWithoutOptions();
        if (context.Batch.IsSkipping)
            return true;

        Sequence? sequence;
        try
        {
            if (!context.Batch.TryResolveSequence(sequenceName, out sequence))
                throw SimulatedSqlException.CannotAlterSequence(sequenceName.Leaf);
        }
        catch (SimulatedSqlException timedOut) when (timedOut.Number == 1222 && BatchContext.NoteDefinitionTimeout(timedOut, DefinitionTimeout.AsUnderXactAbort))
        {
            throw;
        }
        // ALTER SEQUENCE needs ALTER on the sequence (schema ALTER / object
        // CONTROL cover it) — Msg 15151, the same record a missing sequence
        // earns, naming the leaf (probe-confirmed).
        sequence.Schema.Database.RejectWriteWhenReadOnly();
        if (!PermissionEnforcement.HasObjectAlter(
                context.Batch, context.Batch.DatabaseFor(sequence), sequence.ObjectId, sequence.SchemaId))
        {
            throw SimulatedSqlException.CannotAlterSequence(sequenceName.Leaf);
        }
        // TryResolveSequence took Sch-S; upgrade to Sch-M, to the
        // transaction's end, before mutating the sequence's option fields.
        // Other connections reading the sequence (NEXT VALUE FOR) wait on it.
        context.Batch.LockDefinitionName(sequence.Schema, sequence.Name, timeoutEnds: DefinitionTimeout.AsUnderXactAbort);
        context.Batch.LockDefinition(sequence.Schema, sequence, timeoutEnds: DefinitionTimeout.AsUnderXactAbort);

        var displayName = sequenceName.ToString();
        var type = sequence.DeclaredType;
        var (typeMin, typeMax) = SequenceTypeBounds(type);
        if (increment == 0 && !incrementFractional)
            throw SimulatedSqlException.SequenceIncrementCannotBeZero(displayName);
        if (increment is { } writtenIncrement && (incrementFractional || IsOutsideSequenceType(type, writtenIncrement)))
            throw SimulatedSqlException.SequenceArgumentOutOfRange("INCREMENT BY");
        if (minValue.Value is { } writtenMin && (minFractional || IsOutsideSequenceType(type, writtenMin)))
            throw SimulatedSqlException.SequenceArgumentOutOfRange("MINVALUE");
        if (maxValue.Value is { } writtenMax && (maxFractional || IsOutsideSequenceType(type, writtenMax)))
            throw SimulatedSqlException.SequenceArgumentOutOfRange("MAXVALUE");
        if (restartWith is { } writtenRestart && (restartFractional || IsOutsideSequenceType(type, writtenRestart)))
            throw SimulatedSqlException.SequenceArgumentOutOfRange("RESTART WITH");

        var newMin = minValue.Written ? minValue.Value ?? typeMin : sequence.MinValue;
        var newMax = maxValue.Written ? maxValue.Value ?? typeMax : sequence.MaxValue;
        if (newMin >= newMax)
            throw SimulatedSqlException.SequenceMinNotBelowMax(displayName);
        lock (sequence.Gate)
        {
            if (seen.Restart)
            {
                var restartAt = restartWith ?? sequence.StartValue;
                if (restartAt < newMin || restartAt > newMax)
                    throw SimulatedSqlException.SequenceStartOutOfRange(displayName);
            }
            else
            {
                var current = sequence.LastUsedValue ?? sequence.CurrentValue;
                if (current < newMin || current > newMax)
                    throw SimulatedSqlException.SequenceCurrentValueOutOfRange(current.ToString(System.Globalization.CultureInfo.InvariantCulture), displayName);
            }

            var before = (sequence.StartValue, sequence.CurrentValue, sequence.Increment, sequence.MinValue, sequence.MaxValue, sequence.Cycle, sequence.CacheSize, sequence.IsExhausted, sequence.LastUsedValue);
            sequence.MinValue = newMin;
            sequence.MaxValue = newMax;
            if (increment is { } newIncrement)
                sequence.Increment = newIncrement;
            if (cycle is { } newCycle)
                sequence.Cycle = newCycle;
            if (cache.Written)
                sequence.CacheSize = cache.Size;
            if (seen.Restart)
            {
                // RESTART WITH n moves the sequence's *start* as well as its
                // position — probe-confirmed against SQL Server 2025:
                // sys.sequences.start_value reports n afterwards, and a later bare
                // RESTART returns to n rather than to the value the sequence was
                // declared with. RESTART clears the last-used marker too.
                if (restartWith is { } restart)
                    sequence.StartValue = restart;
                sequence.CurrentValue = sequence.StartValue;
                sequence.IsExhausted = false;
                sequence.LastUsedValue = null;
            }
            else
            {
                sequence.RepositionAfterAlter();
            }
            RecordDdlUndo(context, () =>
            {
                lock (sequence.Gate)
                    (sequence.StartValue, sequence.CurrentValue, sequence.Increment, sequence.MinValue, sequence.MaxValue, sequence.Cycle, sequence.CacheSize, sequence.IsExhausted, sequence.LastUsedValue) = before;
            });
        }
        ExtendedEvents.XeObjectEvents.Note(context.Batch, ExtendedEvents.XeEventKind.ObjectAltered, sequence.Schema.Database, sequence);
        RecordDdlEvent(context, "ALTER_SEQUENCE", sequence.Schema.Name, sequence.Name, "SEQUENCE");
        SendSequenceCacheMessages(context.Batch, sequence);
        return true;
    }

    /// <summary>
    /// Parses <c>ALTER SCHEMA dest TRANSFER [ (OBJECT | TYPE | XML SCHEMA
    /// COLLECTION)::] source.obj</c>. Entered with
    /// <see cref="ParserContext.Token"/> on the <c>SCHEMA</c> keyword. Routes
    /// the named object between schemas:
    /// <list type="bullet">
    /// <item><c>OBJECT</c> class (default if no prefix given): the
    /// shared-namespace kinds — tables, views, functions, procedures,
    /// sequences, synonyms, rules and defaults. Triggers and constraints are
    /// not directly transferable — they move along with their parent
    /// automatically (Msg 15347 if named directly).</item>
    /// <item><c>TYPE</c> class: table and alias types.</item>
    /// <item><c>XML SCHEMA COLLECTION</c> class.</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// <para>
    /// Probe-confirmed error paths (SQL Server 2025, 2026-05-13):
    /// </para>
    /// <list type="bullet">
    /// <item>Destination schema doesn't exist → <strong>Msg 15151</strong>
    /// alter-schema variant.</item>
    /// <item>Source object/type doesn't exist → <strong>Msg 15151</strong>
    /// find-object / find-type variant (leaf name only — qualifier not
    /// echoed).</item>
    /// <item>Source = destination schema and the object exists in source →
    /// silent no-op (probe-confirmed).</item>
    /// <item>Object with same leaf already exists in destination →
    /// <strong>Msg 15530</strong>.</item>
    /// <item>Source is a trigger or constraint → <strong>Msg 15347</strong>
    /// (each follows its parent's schema; can't be transferred directly).</item>
    /// </list>
    /// <para>
    /// When the transferred object is a heap table or view, any attached
    /// triggers automatically reseat into the destination schema's
    /// <see cref="Schema.Triggers"/> dict and their <see cref="Trigger.Schema"/>
    /// reference + <see cref="SchemaObject.SchemaId"/> update — mirrors
    /// real SQL Server's "triggers belong to their parent's schema" rule.
    /// </para>
    /// </remarks>
    private static bool TryParseAlterSchemaTransfer(ParserContext context)
    {
        if (context.GetNextRequired() is not Name destSchemaToken)
            return false;
        var destSchemaName = destSchemaToken.Value;

        if (context.GetNextRequired() is not UnquotedString { ContextualKeyword: ContextualKeyword.Transfer })
            return false;

        // Optional class prefix: OBJECT::, TYPE:: or XML SCHEMA COLLECTION::.
        // Object and Type are contextual keywords, and the :: separator
        // tokenizes as two adjacent single-character ':' operators.
        var classIsType = false;
        var classIsXmlSchemaCollection = false;
        var afterTransfer = context.SaveCheckpoint();
        if (context.MoveNext() && context.Token is UnquotedString { ContextualKeyword: var ck }
            && ck is ContextualKeyword.Object or ContextualKeyword.Type or ContextualKeyword.Xml)
        {
            if (ck == ContextualKeyword.Xml)
            {
                if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Schema })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                if (context.GetNextRequired() is not Name { Value: var collectionWord } || !BuiltInToken.Equals(collectionWord, "COLLECTION"))
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                classIsXmlSchemaCollection = true;
            }
            var first = context.GetNextRequired();
            var second = context.GetNextRequired();
            if (first is not Operator { Character: ':' } || second is not Operator { Character: ':' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            classIsType = ck == ContextualKeyword.Type;
            context.MoveNextRequired();
        }
        else
        {
            context.RestoreCheckpoint(afterTransfer);
            context.MoveNextRequired();
        }

        var sourceName = BatchContext.ParseObjectName(context);

        if (context.Batch.IsSkipping)
            return true;

        // Real refuses the read-only database ahead of every resolution here —
        // a TRANSFER naming a missing object still reports Msg 3906
        // (probe-confirmed).
        context.CurrentDatabase.RejectWriteWhenReadOnly();

        if (!context.CurrentDatabase.Schemas.TryGetValue(destSchemaName, out var destSchema))
            throw SimulatedSqlException.CannotAlterSchemaDoesNotExist(destSchemaName);
        // The two system schemas take nothing (probed 2026-10-04 against SQL
        // Server 2025: Msg 2710 naming the schema).
        if (destSchema.SchemaId is Database.SysSchemaId or Database.InformationSchemaId)
            throw SimulatedSqlException.NotTheSpecifiedOwner(destSchema.Name);
        // ALTER on the destination schema is the first half of real's gate, and
        // reports the same Msg 15151 a missing destination earns.
        if (!PermissionEnforcement.HasSchemaAlter(context.Batch, destSchema))
            throw SimulatedSqlException.CannotAlterSchemaDoesNotExist(destSchemaName);

        if (!context.Batch.TryResolveSchema(sourceName, out var sourceSchema))
        {
            throw classIsType ? SimulatedSqlException.CannotFindType(sourceName.Leaf)
                : classIsXmlSchemaCollection ? SimulatedSqlException.CannotFindXmlSchemaCollection(sourceName.Leaf)
                : SimulatedSqlException.CannotFindObject(sourceName.Leaf);
        }
        // The second half is CONTROL on the object being moved — probe-confirmed
        // that ALTER on the *source* schema is not enough, and that the refusal
        // is its own Msg 15151 wording.
        RejectUnauthorizedSchemaTransfer(context, sourceSchema, sourceName, classIsType || classIsXmlSchemaCollection);

        if (!ReferenceEquals(sourceSchema, destSchema))
            LockTransfer(context.Batch, sourceSchema, destSchema, sourceName.Leaf, classIsType, classIsXmlSchemaCollection);
        var objectType = classIsType ? TransferType(sourceSchema, destSchema, sourceName.Leaf, context.Batch)
            : classIsXmlSchemaCollection ? TransferXmlSchemaCollection(sourceSchema, destSchema, sourceName.Leaf, context.Batch)
            : TransferObject(sourceSchema, destSchema, sourceName.Leaf, context.Batch);
        // An object moved to another schema leaves its permissions behind
        // (probed 2026-10-04 against SQL Server 2025).
        if (!classIsType && !classIsXmlSchemaCollection && !ReferenceEquals(sourceSchema, destSchema)
            && destSchema.TryFindInSharedNamespace(sourceName.Leaf, out var moved))
        {
            DropSecurablePermissions(context, context.CurrentDatabase, PermissionChecker.ClassObject, moved.ObjectId);
        }
        // Real reports the transferred object, not the schema — SchemaName is
        // the destination, ObjectName the object and ObjectType its kind
        // (TABLE, RULE, TYPE, XML SCHEMA COLLECTION …, probed 2026-09-26).
        ExtendedEvents.XeObjectEvents.Note(context.Batch, ExtendedEvents.XeEventKind.ObjectAltered, context.CurrentDatabase, destSchema.SchemaId, "SC", 0, destSchema.Name);
        RecordDdlEvent(context, "ALTER_SCHEMA", destSchemaName, sourceName.Leaf, objectType);
        return true;
    }

    /// <summary>
    /// Holds both schemas of a transfer, then the object, what is granted on
    /// it and its name in each, to the transaction's end, and the grants on the
    /// destination, which let it in. An object that is another by then is
    /// missing.
    /// </summary>
    private static void LockTransfer(BatchContext batch, Schema source, Schema destination, string leaf, bool isType, bool isXmlSchemaCollection)
    {
        // Principals come ahead of anything granted, the schema moved into
        // among it. The owner is free, as it is on real: it still owns what
        // was moved.
        if (!isType && source.TryFindInSharedNamespace(leaf, out var asked))
            LockHolders(batch, source.Database, PermissionChecker.ClassObject, asked.ObjectId, former: null);
        Schema[] schemas = source.SchemaId < destination.SchemaId ? [source, destination] : [destination, source];
        foreach (var schema in schemas)
            batch.HoldSchema(schema);
        // One another transaction had only created may be gone by now.
        if (!(destination.Database.Schemas.TryGetValue(destination.Name, out var stands) && ReferenceEquals(stands, destination)))
            throw SimulatedSqlException.CannotAlterSchemaDoesNotExist(destination.Name);
        batch.LockSecurity(destination.Database.SecurityLocks, new(SecurityThing.Securable, destination.SchemaId, PermissionChecker.ClassSchema), LockMode.Shared);
        if (isXmlSchemaCollection)
            return;
        while (true)
        {
            var moving = !isType && source.TryFindInSharedNamespace(leaf, out var found) ? found : null;
            // A table ahead of its names, anything else after them, as every
            // change to one takes them.
            if (moving is HeapTable table)
                batch.AcquireTableRedefinitionLock(table);
            foreach (var schema in schemas)
                batch.LockDefinitionName(schema, leaf, ReferenceEquals(schema, destination) ? DefinitionNameUse.Creates : DefinitionNameUse.Changes, types: isType, timeoutEnds: DefinitionTimeout.Statement);
            if (moving is not (null or HeapTable))
                batch.AcquireTransactionLock(moving.SchemaLock, LockMode.SchemaModification);
            if (isType || ReferenceEquals(source.TryFindInSharedNamespace(leaf, out var standing) ? standing : null, moving))
            {
                if (moving is not null)
                    LockSecurableOwner(batch, source.Database, PermissionChecker.ClassObject, moving.ObjectId);
                return;
            }
            if (moving is not null)
                throw SimulatedSqlException.CannotFindObject(leaf);
            // It came after the look, and may be a table.
            foreach (var schema in schemas)
                batch.ReleaseDefinitionName(schema, leaf);
        }
    }

    /// <summary>
    /// The moved-object half of the <c>ALTER SCHEMA … TRANSFER</c> gate: CONTROL
    /// on the object (or the type's or XML schema collection's owning schema,
    /// since the simulator's GRANT surface carries neither securable class). Denial is Msg 15151
    /// <c>Cannot transfer the object '…'</c>. No-op when the name resolves to
    /// nothing — the caller's own not-found record still runs.
    /// </summary>
    private static void RejectUnauthorizedSchemaTransfer(ParserContext context, Schema sourceSchema, MultiPartName sourceName, bool classIsType)
    {
        if (classIsType)
        {
            if ((sourceSchema.TableTypes.ContainsKey(sourceName.Leaf) || sourceSchema.AliasTypes.ContainsKey(sourceName.Leaf) || sourceSchema.XmlSchemaCollections.ContainsKey(sourceName.Leaf))
                && !PermissionEnforcement.HasSchemaControl(context.Batch, sourceSchema))
            {
                throw SimulatedSqlException.CannotTransferObject(sourceName.Leaf);
            }
            return;
        }
        foreach (var candidate in sourceSchema.SchemaObjects())
        {
            if (!sourceSchema.Database.Collation.Equals(candidate.Name, sourceName.Leaf))
                continue;
            if (!PermissionEnforcement.HasObjectControl(context.Batch, sourceSchema.Database, candidate.ObjectId, candidate.SchemaId))
                throw SimulatedSqlException.CannotTransferObject(sourceName.Leaf);
            return;
        }
    }

    /// <summary>
    /// Moves a user-defined table or alias type between schemas, answering the
    /// DDL event's object type. A type of either kind already named so in the
    /// destination is Msg 15530 (probed 2026-09-26).
    /// </summary>
    private static string TransferType(Schema sourceSchema, Schema destSchema, string leafName, BatchContext batch)
    {
        var sameSchema = ReferenceEquals(sourceSchema, destSchema);
        var collides = destSchema.TableTypes.ContainsKey(leafName) || destSchema.AliasTypes.ContainsKey(leafName);
        if (sourceSchema.TableTypes.TryGetValue(leafName, out var tableType))
        {
            if (sameSchema)
                return "TYPE";
            if (collides)
                throw SimulatedSqlException.ObjectAlreadyExistsInDestination(leafName, "type");
            batch.AcquireStatementLock(tableType.SchemaLock, LockMode.SchemaModification);
            Ownership.MoveName(sourceSchema.Database, sourceSchema.TableTypes, leafName, destSchema.TableTypes, leafName, tableType);
            tableType.Schema = destSchema;
            tableType.SchemaId = destSchema.SchemaId;
            RecordDdlUndo(batch, () =>
            {
                Ownership.MoveName(sourceSchema.Database, destSchema.TableTypes, leafName, sourceSchema.TableTypes, leafName, tableType);
                tableType.Schema = sourceSchema;
                tableType.SchemaId = sourceSchema.SchemaId;
            });
            return "TYPE";
        }
        if (!sourceSchema.AliasTypes.TryGetValue(leafName, out var aliasType))
            throw SimulatedSqlException.CannotFindType(leafName);
        if (sameSchema)
            return "TYPE";
        if (collides)
            throw SimulatedSqlException.ObjectAlreadyExistsInDestination(leafName, "type");
        Ownership.MoveName(sourceSchema.Database, sourceSchema.AliasTypes, leafName, destSchema.AliasTypes, leafName, aliasType);
        aliasType.Schema = destSchema;
        RecordDdlUndo(batch, () =>
        {
            Ownership.MoveName(sourceSchema.Database, destSchema.AliasTypes, leafName, sourceSchema.AliasTypes, leafName, aliasType);
            aliasType.Schema = sourceSchema;
        });
        return "TYPE";
    }

    /// <summary>
    /// Moves an XML schema collection between schemas; the xml columns and
    /// variables typed by it follow, since they hold the collection itself.
    /// </summary>
    private static string TransferXmlSchemaCollection(Schema sourceSchema, Schema destSchema, string leafName, BatchContext batch)
    {
        if (!sourceSchema.XmlSchemaCollections.TryGetValue(leafName, out var collection))
            throw SimulatedSqlException.CannotFindXmlSchemaCollection(leafName);
        if (ReferenceEquals(sourceSchema, destSchema))
            return "XML SCHEMA COLLECTION";
        if (destSchema.XmlSchemaCollections.ContainsKey(leafName))
            throw SimulatedSqlException.ObjectAlreadyExistsInDestination(leafName, "xml schema collection");
        Ownership.MoveName(sourceSchema.Database, sourceSchema.XmlSchemaCollections, leafName, destSchema.XmlSchemaCollections, leafName, collection);
        collection.SchemaId = destSchema.SchemaId;
        RecordDdlUndo(batch, () =>
        {
            Ownership.MoveName(sourceSchema.Database, destSchema.XmlSchemaCollections, leafName, sourceSchema.XmlSchemaCollections, leafName, collection);
            collection.SchemaId = sourceSchema.SchemaId;
        });
        return "XML SCHEMA COLLECTION";
    }

    /// <summary>
    /// Moves an object between schemas, answering the DDL event's object type.
    /// Walks the source schema's shared-namespace dicts — first hit by leaf
    /// name wins. A trigger or a constraint raises Msg 15347, since each
    /// belongs to its parent and follows the parent's schema. After the move,
    /// HeapTable / View transfers reseat any attached triggers — they belong
    /// to the destination schema after the transfer.
    /// </summary>
    private static string TransferObject(Schema sourceSchema, Schema destSchema, string leafName, BatchContext batch)
    {
        if (sourceSchema.Triggers.ContainsKey(leafName) || sourceSchema.HasConstraintNamed(leafName))
            throw SimulatedSqlException.CannotTransferObjectOwnedByParent();

        var sameSchema = ReferenceEquals(sourceSchema, destSchema);

        if (sourceSchema.HeapTables.TryGetValue(leafName, out var heap))
        {
            if (sameSchema) return "TABLE";
            if (destSchema.HasNameInSharedNamespace(leafName))
                throw SimulatedSqlException.ObjectAlreadyExistsInDestination(leafName);
            RejectTransferOfSchemaBoundReferent(batch, heap);
            batch.AcquireTableRedefinitionLock(heap);
            if (!sourceSchema.HeapTables.TryGetValue(leafName, out var standing) || !ReferenceEquals(standing, heap))
                throw SimulatedSqlException.CannotFindObject(leafName);
            Ownership.MoveName(sourceSchema.Database, sourceSchema.HeapTables, leafName, destSchema.HeapTables, leafName, heap);
            heap.SchemaId = destSchema.SchemaId;
            heap.OwningDatabase = destSchema.Database;
            ReseatAttachedTriggers(sourceSchema, destSchema, heap);
            RecordDdlUndo(batch, () =>
            {
                Ownership.MoveName(sourceSchema.Database, destSchema.HeapTables, leafName, sourceSchema.HeapTables, leafName, heap);
                heap.SchemaId = sourceSchema.SchemaId;
                heap.OwningDatabase = sourceSchema.Database;
                ReseatAttachedTriggers(destSchema, sourceSchema, heap);
            });
            return "TABLE";
        }
        if (sourceSchema.Views.TryGetValue(leafName, out var view))
        {
            if (sameSchema) return "VIEW";
            if (destSchema.HasNameInSharedNamespace(leafName))
                throw SimulatedSqlException.ObjectAlreadyExistsInDestination(leafName);
            RejectTransferOfSchemaBoundReferent(batch, view);
            batch.AcquireStatementLock(view.SchemaLock, LockMode.SchemaModification);
            Ownership.MoveName(sourceSchema.Database, sourceSchema.Views, leafName, destSchema.Views, leafName, view);
            view.Schema = destSchema;
            view.SchemaId = destSchema.SchemaId;
            ReseatAttachedTriggers(sourceSchema, destSchema, view);
            RecordDdlUndo(batch, () =>
            {
                Ownership.MoveName(sourceSchema.Database, destSchema.Views, leafName, sourceSchema.Views, leafName, view);
                view.Schema = sourceSchema;
                view.SchemaId = sourceSchema.SchemaId;
                ReseatAttachedTriggers(destSchema, sourceSchema, view);
            });
            return "VIEW";
        }
        if (sourceSchema.Functions.TryGetValue(leafName, out var fn))
        {
            if (sameSchema) return "FUNCTION";
            if (destSchema.HasNameInSharedNamespace(leafName))
                throw SimulatedSqlException.ObjectAlreadyExistsInDestination(leafName);
            RejectTransferOfSchemaBoundReferent(batch, fn);
            return MoveSchemaObject(sourceSchema.Functions, destSchema.Functions, fn, leafName, sourceSchema, destSchema, batch, static (moved, schema) => moved.Schema = schema, "FUNCTION");
        }
        if (sourceSchema.Procedures.TryGetValue(leafName, out var proc))
            return sameSchema ? "PROCEDURE" : MoveSchemaObject(sourceSchema.Procedures, destSchema.Procedures, proc, leafName, sourceSchema, destSchema, batch, static (moved, schema) => moved.Schema = schema, "PROCEDURE");
        if (sourceSchema.Sequences.TryGetValue(leafName, out var seq))
        {
            RejectTransferOfSchemaBoundReferent(batch, seq);
            return sameSchema ? "SEQUENCE" : MoveSchemaObject(sourceSchema.Sequences, destSchema.Sequences, seq, leafName, sourceSchema, destSchema, batch, static (moved, schema) => moved.Schema = schema, "SEQUENCE");
        }
        // A synonym moves as a plain name indirection: its stored base name is
        // untouched by the transfer (probe-confirmed — base_object_name still
        // reads [dbo].[t] after the synonym lands in another schema).
        if (sourceSchema.Synonyms.TryGetValue(leafName, out var synonym))
            return sameSchema ? "SYNONYM" : MoveSchemaObject(sourceSchema.Synonyms, destSchema.Synonyms, synonym, leafName, sourceSchema, destSchema, batch, static (moved, schema) => moved.Schema = schema, "SYNONYM");
        if (sourceSchema.Rules.TryGetValue(leafName, out var rule))
            return sameSchema ? "RULE" : MoveSchemaObject(sourceSchema.Rules, destSchema.Rules, rule, leafName, sourceSchema, destSchema, batch, static (moved, schema) => moved.Schema = schema, "RULE");
        if (sourceSchema.Defaults.TryGetValue(leafName, out var defaultObject))
            return sameSchema ? "DEFAULT" : MoveSchemaObject(sourceSchema.Defaults, destSchema.Defaults, defaultObject, leafName, sourceSchema, destSchema, batch, static (moved, schema) => moved.Schema = schema, "DEFAULT");
        if (sourceSchema.SecurityPolicies.TryGetValue(leafName, out var policy))
            return sameSchema ? "SECURITY POLICY" : MoveSchemaObject(sourceSchema.SecurityPolicies, destSchema.SecurityPolicies, policy, leafName, sourceSchema, destSchema, batch, static (moved, schema) => moved.Schema = schema, "SECURITY POLICY");
        // A queue moves with its services still bound and its object id kept;
        // one real ships is Msg 15349 (probed 2026-10-16 against SQL Server 2025).
        if (sourceSchema.Queues.TryGetValue(leafName, out var queue))
            return sameSchema ? "QUEUE" : MoveSchemaObject(sourceSchema.Queues, destSchema.Queues, queue, leafName, sourceSchema, destSchema, batch, static (moved, schema) => moved.Schema = schema, "QUEUE");
        if (sourceSchema.SchemaId == Database.DboSchemaId && DatabaseBroker.IsSystemQueueName(leafName)
            && sourceSchema.Database.ServiceBroker.FindQueue(sourceSchema, leafName) is { IsMsShipped: true })
        {
            throw SimulatedSqlException.CannotTransferMsShippedObject();
        }

        throw SimulatedSqlException.CannotFindObject(leafName);
    }

    /// <summary>
    /// The move shared by the kinds with nothing attached that follows them:
    /// out of the source schema's dictionary and into the destination's, the
    /// object's schema re-pointed, and all of it undone with the transaction.
    /// Answers <paramref name="objectType"/> for the caller's DDL event.
    /// </summary>
    private static string MoveSchemaObject<T>(
        System.Collections.Concurrent.ConcurrentDictionary<string, T> source,
        System.Collections.Concurrent.ConcurrentDictionary<string, T> destination,
        T moving,
        string leafName,
        Schema sourceSchema,
        Schema destSchema,
        BatchContext batch,
        Action<T, Schema> repoint,
        string objectType)
        where T : SchemaObject
    {
        if (destSchema.HasNameInSharedNamespace(leafName))
            throw SimulatedSqlException.ObjectAlreadyExistsInDestination(leafName);
        batch.AcquireStatementLock(moving.SchemaLock, LockMode.SchemaModification);
        Ownership.MoveName(sourceSchema.Database, source, leafName, destination, leafName, moving);
        repoint(moving, destSchema);
        moving.SchemaId = destSchema.SchemaId;
        RecordDdlUndo(batch, () =>
        {
            Ownership.MoveName(sourceSchema.Database, destination, leafName, source, leafName, moving);
            repoint(moving, sourceSchema);
            moving.SchemaId = sourceSchema.SchemaId;
        });
        return objectType;
    }

    /// <summary>
    /// Raises <strong>Msg 15348</strong> when a <c>WITH SCHEMABINDING</c>
    /// module references the object being transferred — a schema-bound
    /// reference is two-part, so moving the referent would break it. Real
    /// gates only the referenced side: transferring the schema-bound module
    /// itself succeeds (probe-confirmed).
    /// </summary>
    private static void RejectTransferOfSchemaBoundReferent(BatchContext batch, SchemaObject target)
    {
        if (SchemaBinding.FindReferencingModule(batch.CurrentDatabase, target) is not null || SchemaBinding.FindReferencingConstraint(batch.CurrentDatabase, target) is not null)
            throw SimulatedSqlException.CannotTransferSchemaBoundObject();
    }

    /// <summary>
    /// The Msg 117 an <c>ALTER TABLE</c> naming a server raises, the cursor on
    /// the name's last token, with the Msg 102 real adds near the column a
    /// column clause goes on to name.
    /// </summary>
    private static SimulatedSqlException AlterTableNameNamesServer(ParserContext context, MultiPartName tableName)
    {
        var nameLine = context.Token?.LineNumber ?? 0;
        var verb = context.GetNextOptional();
        var next = context.GetNextOptional();
        if (verb is ReservedKeyword { Keyword: Keyword.Alter or Keyword.Drop } && next is ReservedKeyword { Keyword: Keyword.Column })
            next = context.GetNextOptional();
        else if (verb is not ReservedKeyword { Keyword: Keyword.Add })
            next = null;
        return SimulatedSqlException.AlterTableNameNamesServer(tableName, nameLine, next as Name);
    }

    /// <summary>
    /// Parses the modeled <c>ALTER TABLE</c> shapes: <c>SET (SYSTEM_VERSIONING
    /// = OFF)</c>, <c>[WITH CHECK | WITH NOCHECK] ADD [CONSTRAINT name]
    /// (PRIMARY KEY | UNIQUE | FOREIGN KEY | CHECK | DEFAULT) …</c>, and
    /// <c>DROP CONSTRAINT [IF EXISTS] name [, …]</c>. Every other shape (ADD /
    /// DROP COLUMN, ALTER COLUMN, REBUILD, SET other options, ENABLE /
    /// DISABLE, etc.) raises <see cref="NotSupportedException"/> at the
    /// post-name dispatch point. Entered with <see cref="ParserContext.Token"/>
    /// on the <c>TABLE</c> keyword.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Probe-confirmed error paths (SQL Server 2025, 2026-05-13):
    /// </para>
    /// <list type="bullet">
    /// <item>Target name doesn't resolve → <strong>Msg 4902</strong>
    /// (alter-table-specific table-not-found variant; distinct from Msg 208's
    /// generic name-resolution wording).</item>
    /// <item>SET (SYSTEM_VERSIONING = OFF) on a plain regular table or
    /// history sibling → <strong>Msg 13591</strong>.</item>
    /// <item>Unmodeled ALTER TABLE shapes → <see cref="NotSupportedException"/>.</item>
    /// </list>
    /// <para>
    /// ADD / DROP CONSTRAINT paths are documented on
    /// <see cref="TryParseAlterTableAddConstraint"/> and
    /// <see cref="TryParseAlterTableDropConstraint"/>.
    /// </para>
    /// </remarks>
    private static bool TryParseAlterTable(ParserContext context)
    {
        if (!context.Batch.IsSkipping || context.Batch.CompilingForRun)
            return ParseAlterTable(context);

        // A module is created whatever its ALTER TABLE couldn't do, a
        // collation that doesn't exist aside, and the statement refused as the
        // module is called (probed 2026-12-30 against SQL Server 2025).
        var start = context.SaveCheckpoint();
        try
        {
            return ParseAlterTable(context);
        }
        catch (SimulatedSqlException refused) when (refused.Class == 16 && !refused.EndedLockWait && refused.Number is not (448 or 4902))
        {
            StatementLifecycle.SkipToNextStatement(context, start);
            return true;
        }
    }

    private static bool ParseAlterTable(ParserContext context)
    {
        // The names it writes compare as its table's database compares them.
        using var columnsDatabase = ParserScope.Save(ref context.ColumnsDatabase);
        using var nextValueScope = ParserScope.Save(ref context.NextValueForRejection);
        context.MoveNextRequired();
        if (context.Token is not Name)
            return false;
        var tableName = BatchContext.ParseObjectName(context);
        if (tableName.Count == 4)
            throw AlterTableNameNamesServer(context, tableName);
        context.Batch.RequireNamedDatabase(tableName);
        tableName = BatchContext.TemporaryTableName(context, tableName);
        if (context.Batch.TryResolveTable(tableName, out var named))
            context.ColumnsDatabase = TableDatabaseFor(context.Batch, named.Name, named.OwningDatabase ?? context.Batch.CurrentDatabase);

        // Sch-M for the ALTER's lifetime — acquired here at the dispatcher
        // entry so every sub-parser (ADD / DROP / ALTER COLUMN / ADD CONSTRAINT
        // / DROP CONSTRAINT / CHECK / NOCHECK / SET SYSTEM_VERSIONING) runs
        // under exclusive schema modification. Sub-parsers still call
        // TryResolveTable themselves to surface their own context-specific
        // missing-table error (Msg 4902 / 4904 / etc.); the additional Sch-S
        // those acquires take is harmless under same-owner Sch-M reentrance.
        // Skip the early acquire when the table doesn't exist — the sub-
        // parser's TryResolveTable then raises the right error code without
        // having acquired anything.
        void admit(HeapTable target)
        {
            // ALTER TABLE needs ALTER on the object (object-scope suffices,
            // probe-confirmed); a non-privileged principal gets Msg 1088 state 13.
            // Temp tables / table variables are session-owned and exempt.
            target.OwningDatabase?.RejectWriteWhenReadOnly(state: 12);
            if (!target.IsTableVariable
                && !BatchContext.IsLocalTempName(target.Name)
                && !BatchContext.IsGlobalTempName(target.Name)
                && !PermissionEnforcement.HasObjectAlter(context.Batch, context.Batch.DatabaseFor(target), target.ObjectId, target.SchemaId))
            {
                throw SimulatedSqlException.AlterTablePermissionDenied(tableName.Leaf);
            }
        }
        if (!context.Batch.IsSkipping && TryResolveTableToChange(context.Batch, tableName, admit, out var alterTarget, followsName: true))
        {
            RecordTableDdlUndo(context, alterTarget);
        }
        else if (!context.Batch.IsSkipping && (context.Batch.TryResolveView(tableName, out _) || context.Batch.TryResolveQueue(tableName, out _)))
        {
            throw SimulatedSqlException.AlterTableNonTable(tableName.ToString());
        }

        // Cursor is on the last name segment; advance to the post-name token.
        context.MoveNextRequired();

        // Optional WITH CHECK | WITH NOCHECK preceding ADD or CHECK / NOCHECK
        // CONSTRAINT. Default differs by action: ADD defaults to validate
        // (= WITH CHECK), CHECK CONSTRAINT defaults to skip-validate (= WITH
        // NOCHECK). Track tri-state so each branch can apply its own default.
        bool? withCheckExplicit = null;
        if (!context.Batch.IsSkipping && !context.Connection.SuppressDdlTriggers
            && context.Batch.TryResolveTable(tableName, out var ofCapture) && ofCapture.IsCaptureTable)
        {
            throw SimulatedSqlException.CdcTableInUse(tableName.Written, 3);
        }
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            withCheckExplicit = context.GetNextRequired() switch
            {
                ReservedKeyword { Keyword: Keyword.Check } => true,
                ReservedKeyword { Keyword: Keyword.NoCheck } => false,
                _ => throw SimulatedSqlException.SyntaxErrorNear(context),
            };
            context.MoveNextRequired();
        }

        // A key's index the action adds fires its own object event ahead of
        // the table's (probed 2026-10-16 against SQL Server 2025).
        var keyIndexes = !context.Batch.IsSkipping && ExtendedEvents.XeObjectEvents.AnyTaken(context.Simulation) && context.Batch.TryResolveTable(tableName, out var observed) && !observed.IsTableVariable
            ? ExtendedEvents.XeObjectEvents.KeyIndexIds(observed)
            : null;
        var actions = RaisesDdlEvents(context) ? new AlterTableActions() : null;
        HashSet<string>? beforeColumns = null;
        HashSet<(int Id, string Name)>? beforeConstraints = null;
        if (actions is not null && context.Batch.TryResolveTable(tableName, out var original))
            (beforeColumns, beforeConstraints) = TableParts(original);
        bool handled;
        var capturedColumns = !context.Batch.IsSkipping && context.Batch.TryResolveTable(tableName, out var captured) && captured.CaptureInstances.Length != 0 ? captured.Columns : null;
        using (ParserScope.Enter(ref context.DeclaresInTempdb, tableName.Leaf is ['#', ..]))
        using (ParserScope.Enter(ref context.AlterTableActions, actions))
            handled = TryParseAlterTableAction(context, tableName, withCheckExplicit);
        // Every accepted shape raises one ALTER_TABLE event, its action list
        // naming what it did.
        if (handled)
        {
            var resolved = context.Batch.TryResolveTable(tableName, out var altered);
            if (capturedColumns is not null && resolved)
                context.Connection.Simulation.NoteCapturedAlteration(context.Batch, altered!, capturedColumns);
            if (keyIndexes is not null && resolved)
            {
                ExtendedEvents.XeObjectEvents.NoteKeyIndexes(context.Batch, ExtendedEvents.XeEventKind.ObjectCreated, altered!, keyIndexes);
                ExtendedEvents.XeObjectEvents.NoteTable(context.Batch, ExtendedEvents.XeEventKind.ObjectAltered, altered!);
            }
            if (actions is not null && beforeColumns is not null && beforeConstraints is not null && resolved)
            {
                // What the statement created is what the table holds now and
                // didn't before: columns in table order, constraints in the
                // order they were made.
                foreach (var column in altered!.Columns)
                {
                    if (!beforeColumns.Contains(column.Name))
                        actions.CreatedColumns.Add(column.Name);
                }
                foreach (var (id, name) in TableParts(altered).Constraints.OrderBy(static constraint => constraint.Id))
                {
                    if (!beforeConstraints.Contains((id, name)))
                        actions.CreatedConstraints.Add(name);
                }
            }
            RecordDdlEvent(context, "ALTER_TABLE", EventSchemaName(tableName), tableName.Leaf, "TABLE",
                trailingElements: actions is null ? null : RenderAlterTableActions(actions));
        }
        return handled;
    }

    /// <summary>
    /// A table's column names and its constraints' ids and names, to tell
    /// what an <c>ALTER TABLE</c> made; by name, since altering a column
    /// replaces it.
    /// </summary>
    private static (HashSet<string> Columns, HashSet<(int Id, string Name)> Constraints) TableParts(HeapTable table)
    {
        var constraints = new HashSet<(int Id, string Name)>();
        foreach (var key in table.KeyConstraints)
            _ = constraints.Add((key.ObjectId, key.Name));
        foreach (var check in table.CheckConstraints)
            _ = constraints.Add((check.ObjectId, check.Name));
        foreach (var foreignKey in table.OutgoingForeignKeys)
            _ = constraints.Add((foreignKey.ObjectId, foreignKey.Name));
        foreach (var edge in table.EdgeConstraints)
            _ = constraints.Add((edge.ObjectId, edge.Name));
        foreach (var column in table.Columns)
        {
            if (column.DefaultConstraint is { } defaultConstraint)
                _ = constraints.Add((defaultConstraint.ObjectId, defaultConstraint.Name));
        }
        return (table.Columns.Select(static column => column.Name).ToHashSet(StringComparer.Ordinal), constraints);
    }

    /// <summary>
    /// Routes the post-name body of <c>ALTER TABLE</c> to the sub-parser its
    /// leading keyword names. Split from <see cref="TryParseAlterTable"/> so the
    /// caller has one success point to raise the DDL event from.
    /// </summary>
    private static bool TryParseAlterTableAction(ParserContext context, MultiPartName tableName, bool? withCheckExplicit)
    {
        switch (context.Token)
        {
            case ReservedKeyword { Keyword: Keyword.Set }:
                if (withCheckExplicit.HasValue)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                return PastLastToken(context, TryParseAlterTableSetSystemVersioning(context, tableName));
            case ReservedKeyword { Keyword: Keyword.Add }:
                {
                    // ADD defaults to validate; only explicit WITH NOCHECK skips.
                    // A variable in what it adds is Msg 112, where a SWITCH's
                    // partition number takes one (probed 2026-10-06).
                    using var refused = ParserScope.Enter(ref context.VariablesRefusedIn, "ALTER TABLE");
                    using var options = ParserScope.Enter(ref context.ColumnIndexOptions, IndexOptionStatement.AlterTable);
                    return TryParseAlterTableAddConstraint(context, tableName, withNoCheck: withCheckExplicit == false);
                }
            case ReservedKeyword { Keyword: Keyword.Drop }:
                if (withCheckExplicit.HasValue)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                return TryParseAlterTableDropConstraint(context, tableName);
            case ReservedKeyword { Keyword: Keyword.Check }:
                // CHECK CONSTRAINT — re-enable enforcement on existing
                // constraint(s). Default skip-validate; explicit WITH CHECK
                // revalidates and clears IsNotTrusted on success.
                return TryParseAlterTableTrustToggle(context, tableName, disable: false, revalidate: withCheckExplicit == true);
            case ReservedKeyword { Keyword: Keyword.NoCheck }:
                // NOCHECK CONSTRAINT — disable enforcement. WITH-prefix is
                // semantically irrelevant (NOCHECK always implies "don't
                // validate"); probe shows real SQL Server accepts but ignores
                // the prefix here.
                return TryParseAlterTableTrustToggle(context, tableName, disable: true, revalidate: false);
            case ReservedKeyword { Keyword: Keyword.Alter }:
                if (withCheckExplicit.HasValue)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                var beforeAlterTarget = context.SaveCheckpoint();
                if (context.GetNextRequired() is ReservedKeyword { Keyword: Keyword.Index })
                    return TryParseAlterTableAlterIndex(context, tableName);
                context.RestoreCheckpoint(beforeAlterTarget);
                return TryParseAlterTableAlterColumn(context, tableName);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Rebuild }:
                if (withCheckExplicit.HasValue)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                return TryParseAlterTableRebuild(context, tableName);
            case Name switchWord when switchWord.Value.Equals("SWITCH", StringComparison.OrdinalIgnoreCase):
                if (withCheckExplicit.HasValue)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                return TryParseAlterTableSwitch(context, tableName);
            case UnquotedString { ContextualKeyword: ContextualKeyword.Enable or ContextualKeyword.Disable } toggle:
                if (withCheckExplicit.HasValue)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                return IsChangeTrackingAhead(context)
                    ? TryParseAlterTableChangeTracking(context, tableName, disable: toggle.ContextualKeyword == ContextualKeyword.Disable)
                    : TryParseAlterTableTriggerToggle(context, tableName, disable: toggle.ContextualKeyword == ContextualKeyword.Disable);
            // Every ALTER TABLE action is built, so any other word — AS
            // included, since a table can't be turned into a node or edge
            // table — is the syntax error at it (probed 2026-10-05 and
            // 2026-10-21 against SQL Server 2025).
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
    }

    /// <summary>
    /// Parses <c>ALTER TABLE … { ENABLE | DISABLE } TRIGGER { ALL | name [, …] }</c>,
    /// the table-scoped sibling of the standalone <c>ENABLE / DISABLE TRIGGER</c>
    /// statement. A name that isn't one of the table's triggers is Msg 4920 and
    /// toggles none of them (probed 2026-09-25 against SQL Server 2025). Cursor
    /// on entry: <c>ENABLE</c> / <c>DISABLE</c>.
    /// </summary>
    private static bool TryParseAlterTableTriggerToggle(ParserContext context, MultiPartName tableName, bool disable)
    {
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Trigger })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        var allTriggers = false;
        var triggerNames = new List<string>();
        if (context.GetNextRequired() is ReservedKeyword { Keyword: Keyword.All })
        {
            allTriggers = true;
            context.MoveNextOptional();
        }
        else
        {
            while (true)
            {
                if (context.Token is not Name triggerName)
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                triggerNames.Add(triggerName.Value);
                if (context.GetNextOptional() is not Operator { Character: ',' })
                    break;
                context.MoveNextRequired();
            }
        }

        if (context.Batch.IsSkipping)
            return true;
        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());

        var tableTriggers = new List<Trigger>();
        foreach (var (_, schema) in context.CurrentDatabase.Schemas)
        {
            foreach (var (_, trigger) in schema.Triggers)
            {
                if (ReferenceEquals(trigger.Parent, table))
                    tableTriggers.Add(trigger);
            }
        }
        if (context.AlterTableActions is { } actions)
        {
            actions.Toggle = disable ? "Disable" : "Enable";
            actions.ToggleTriggers = true;
            actions.ToggleNames = allTriggers ? null : triggerNames;
        }
        // Each trigger that changes state redefines the table itself.
        VersionStore.KeepDefinitions(context.Batch);
        if (allTriggers)
        {
            foreach (var trigger in tableTriggers)
                SetTriggerDisabled(context.Batch, trigger, disable);
            return true;
        }

        var collation = context.CurrentDatabase.Collation;
        var named = new List<Trigger>(triggerNames.Count);
        foreach (var name in triggerNames)
        {
            named.Add(tableTriggers.Find(trigger => collation.Equals(trigger.Name, name))
                ?? throw SimulatedSqlException.AlterTableTriggerMissing(name, tableName.Leaf));
        }
        foreach (var trigger in named)
            SetTriggerDisabled(context.Batch, trigger, disable);
        return true;
    }

    /// <summary>
    /// Parses <c>ALTER TABLE … SET (SYSTEM_VERSIONING = OFF | ON [(&lt;options&gt;)])</c>,
    /// where the options are the <c>HISTORY_TABLE</c> /
    /// <c>HISTORY_RETENTION_PERIOD</c> / <c>DATA_CONSISTENCY_CHECK</c> list
    /// shared with CREATE TABLE. Cursor is on the <c>SET</c> keyword on entry.
    /// Probe-confirmed flow for OFF: target table must resolve (Msg 4902
    /// otherwise), must be system-versioned (Msg 13591 otherwise); the
    /// parent's link to its history sibling clears and the sibling's
    /// history-role flag flips. Period / GENERATED-ALWAYS column metadata is
    /// preserved. For ON: the base must have a PERIOD FOR SYSTEM_TIME
    /// declaration (Msg 13510 otherwise); a named history table that exists is
    /// shape-validated against the base and linked, one that doesn't is
    /// created from the base's shape, and an omitted name auto-generates one.
    /// </summary>
    private static bool TryParseAlterTableSetSystemVersioning(ParserContext context, MultiPartName tableName)
    {
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        // LOCK_ESCALATION = {TABLE | DISABLE | AUTO}, which SSMS's table
        // designer scripts: recorded for sys.tables, and DISABLE stops the
        // row-lock escalation to table-X (AUTO is TABLE for an unpartitioned
        // table). A SYSTEM_VERSIONING option may follow it after a comma
        // (probed 2026-09-25 against SQL Server 2025).
        if (context.GetNextRequired() is StringToken option && option.Span.Equals("LOCK_ESCALATION", StringComparison.OrdinalIgnoreCase))
        {
            if (context.GetNextRequired() is not Operator { Character: '=' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var escalation = context.GetNextRequired() switch
            {
                ReservedKeyword { Keyword: Keyword.Table } => (byte)0,
                StringToken value when value.Span.Equals("DISABLE", StringComparison.OrdinalIgnoreCase) => (byte)1,
                StringToken value when value.Span.Equals("AUTO", StringComparison.OrdinalIgnoreCase) => (byte)2,
                StringToken value => throw SimulatedSqlException.NotARecognizedAlterTableOption(value.Span.ToString()),
                _ => throw SimulatedSqlException.SyntaxErrorNear(context),
            };
            var afterOption = context.GetNextRequired();
            if (afterOption is not Operator { Character: ')' or ',' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (!context.Batch.IsSkipping)
            {
                if (!context.Batch.TryResolveTable(tableName, out var escalatingTable))
                    throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
                RejectOnMemoryOptimized(escalatingTable, "The option 'LOCK_ESCALATION'", 127);
                escalatingTable.LockEscalation = escalation;
            }
            if (afterOption is Operator { Character: ')' })
                return true;
            context.MoveNextRequired();
        }

        // The other options real takes aren't built; a word that is no option
        // is the syntax error at it (probed 2026-10-21 against SQL Server 2025).
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.System_Versioning })
        {
            throw context.Token is UnquotedString { Span: var word } && (word.Equals("DATA_DELETION", StringComparison.OrdinalIgnoreCase)
                    || word.Equals("FILESTREAM_ON", StringComparison.OrdinalIgnoreCase) || word.Equals("FILETABLE_DIRECTORY", StringComparison.OrdinalIgnoreCase)
                    || word.Equals("REMOTE_DATA_ARCHIVE", StringComparison.OrdinalIgnoreCase))
                ? new NotSupportedException("Only ALTER TABLE … SET (SYSTEM_VERSIONING | LOCK_ESCALATION = …) is supported.")
                : SimulatedSqlException.SyntaxErrorNear(context);
        }

        if (context.GetNextRequired() is not Operator { Character: '=' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var onOff = context.GetNextRequired();
        if (onOff is ReservedKeyword { Keyword: Keyword.Off })
        {
            if (context.GetNextRequired() is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);

            if (context.Batch.IsSkipping)
                return true;

            if (!context.Batch.TryResolveTable(tableName, out var table))
                throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());

            if (table.SystemVersioning is null)
                throw SimulatedSqlException.SystemVersioningNotOn(QualifyTableName(table, context.CurrentDatabase));

            var historyTable = table.SystemVersioning;
            RecordTableDdlUndo(context, historyTable);
            table.SystemVersioning = null;
            historyTable.IsHistoryTable = false;
            return true;
        }

        if (onOff is not ReservedKeyword { Keyword: Keyword.On })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var options = ParseSystemVersioningOnOptions(context);
        if (context.GetNextRequired() is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var baseTable))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        if (baseTable.PeriodColumns is null)
            throw SimulatedSqlException.SystemVersioningRequiresPeriod(state: 1);
        if (baseTable.SystemVersioning is null && !baseTable.KeyConstraints.Exists(static key => key.Kind == KeyConstraintKind.PrimaryKey))
            throw SimulatedSqlException.TemporalTableRequiresPrimaryKey(QualifyTableName(baseTable, context.CurrentDatabase));

        // Re-issuing SET ON against the sibling the base already has is how a
        // retention period is changed in place; every other re-issue is a
        // rejection, and real reports the existing link before it resolves the
        // name it was handed (probe-confirmed: an unresolvable name reports
        // Msg 13757 rather than Msg 4902).
        if (baseTable.SystemVersioning is { } currentHistory)
        {
            // Without the history table's name a retention period says what
            // changes (probed 2027-01-01 against SQL Server 2025).
            if (options.HistoryTable is not { } requested)
            {
                if (!options.NamesRetention)
                    throw SimulatedSqlException.SystemVersioningAlreadyOn(QualifyTableName(baseTable, context.CurrentDatabase));
                RequireHistoryCleanupIndex(context, baseTable, currentHistory, options);
                baseTable.HistoryRetentionPeriod = options.RetentionPeriod;
                baseTable.HistoryRetentionUnit = options.RetentionUnit;
                return true;
            }
            if (!HistorySchemaNamed(context, context.Batch.DatabaseFor(baseTable), requested).HeapTables.TryGetValue(requested.Leaf, out var requestedHistory))
                throw SimulatedSqlException.TemporalTableAlreadyHasHistoryTable(QualifyTableName(baseTable, context.CurrentDatabase));
            if (!ReferenceEquals(requestedHistory, currentHistory))
            {
                throw SimulatedSqlException.TemporalHistoryTableNameNotCorrect(
                    QualifyTableName(requestedHistory, context.CurrentDatabase),
                    QualifyTableName(baseTable, context.CurrentDatabase));
            }
            RequireHistoryCleanupIndex(context, baseTable, currentHistory, options);
            baseTable.HistoryRetentionPeriod = options.RetentionPeriod;
            baseTable.HistoryRetentionUnit = options.RetentionUnit;
            return true;
        }

        HeapTable resolvedHistory;
        if (options.HistoryTable is { } historyName && HistorySchemaNamed(context, context.Batch.DatabaseFor(baseTable), historyName).HeapTables.TryGetValue(historyName.Leaf, out var existingHistory))
        {
            RejectUnusableHistoryTable(context, existingHistory);
            ValidateHistoryTableShape(context, baseTable, existingHistory);
            RequireHistoryCleanupIndex(context, baseTable, existingHistory, options);
            CheckHistoryConsistency(context, baseTable, existingHistory, options);
            RecordTableDdlUndo(context, existingHistory);
            resolvedHistory = existingHistory;
        }
        else
        {
            // A history table that doesn't exist yet is created from the
            // base's shape, named as written or auto-named from the base's
            // object id — probe-confirmed: real creates it rather than
            // rejecting the ALTER.
            var historySchema = HistoryDestinationSchema(context, baseTable, options.HistoryTable);
            resolvedHistory = BuildHistoryTable(baseTable, options.HistoryTable?.Leaf ?? AutoHistoryTableName(historySchema, baseTable.ObjectId), historySchema.SchemaId, context);
            resolvedHistory.OwningDatabase = historySchema.Database;
            if (!historySchema.HeapTables.TryAdd(resolvedHistory.Name, resolvedHistory))
                throw SimulatedSqlException.ThereIsAlreadyAnObject(resolvedHistory.Name);
            // A transaction that rolls back takes the built table with it
            // (probed 2026-10-04 against SQL Server 2025).
            RecordSlotUndo<HeapTable>(context, historySchema.HeapTables, resolvedHistory.Name, null);
        }

        baseTable.SystemVersioning = resolvedHistory;
        baseTable.HistoryRetentionPeriod = options.RetentionPeriod;
        baseTable.HistoryRetentionUnit = options.RetentionUnit;
        resolvedHistory.IsHistoryTable = true;
        return true;
    }

    /// <summary>
    /// Resolves the schema a to-be-created history table lands in: the one the
    /// name qualifies, or the base table's own for an unqualified or
    /// auto-generated name.
    /// </summary>
    private static Schema HistoryDestinationSchema(ParserContext context, HeapTable baseTable, MultiPartName? historyName)
    {
        var database = context.Batch.DatabaseFor(baseTable);
        if (historyName is { } name && name.Count >= 2)
            return HistorySchemaNamed(context, database, name);
        foreach (var (_, schema) in database.Schemas)
        {
            if (schema.SchemaId == baseTable.SchemaId)
                return schema;
        }
        throw SimulatedSqlException.SpecifiedSchemaNameDoesNotExist(Database.DefaultSchemaName);
    }

    /// <summary>
    /// Moves every trigger whose <see cref="Trigger.Parent"/> matches
    /// <paramref name="movedParent"/> from <paramref name="sourceSchema"/>'s
    /// <see cref="Schema.Triggers"/> dict into <paramref name="destSchema"/>'s
    /// — mirrors SQL Server's "trigger schema follows parent" rule.
    /// Pre-existing destination-schema triggers with the same leaf are
    /// impossible in practice (a trigger's name shares the shared namespace
    /// via <see cref="Schema.HasNameInSharedNamespace"/>, which the upstream
    /// collision check has already rejected via Msg 15530 before this point).
    /// </summary>
    private static void ReseatAttachedTriggers(Schema sourceSchema, Schema destSchema, SchemaObject movedParent)
    {
        if (ReferenceEquals(sourceSchema, destSchema))
            return;
        string[]? names = null;
        foreach (var kv in sourceSchema.Triggers)
        {
            if (ReferenceEquals(kv.Value.Parent, movedParent))
            {
                names ??= [];
                Array.Resize(ref names, names.Length + 1);
                names[^1] = kv.Key;
            }
        }
        if (names is null) return;
        foreach (var n in names)
        {
            if (!sourceSchema.Triggers.TryRemove(n, out var trigger))
                continue;
            destSchema.Triggers[n] = trigger;
            trigger.Schema = destSchema;
            trigger.SchemaId = destSchema.SchemaId;
        }
    }

    /// <summary>
    /// The index options <c>ALTER TABLE … REBUILD WITH (…)</c> takes, those a
    /// rebuild of one partition doesn't mapped to false (probed 2026-12-27
    /// against SQL Server 2025).
    /// </summary>
    private static readonly System.Collections.Frozen.FrozenDictionary<string, bool> RebuildOptions =
        new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            ["ALLOW_PAGE_LOCKS"] = false,
            ["ALLOW_ROW_LOCKS"] = false,
            ["DATA_COMPRESSION"] = true,
            ["FILLFACTOR"] = false,
            ["IGNORE_DUP_KEY"] = false,
            ["MAXDOP"] = true,
            ["ONLINE"] = true,
            ["PAD_INDEX"] = false,
            ["SORT_IN_TEMPDB"] = true,
            ["STATISTICS_INCREMENTAL"] = false,
            ["STATISTICS_NORECOMPUTE"] = false,
            ["XML_COMPRESSION"] = true,
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Refuses an option a table's rebuild doesn't take: one some other index
    /// statement does as the rebuild's, any other as <c>ALTER TABLE</c>'s,
    /// with Msg 153 after it where its value is a number (probed 2026-12-27
    /// against SQL Server 2025). Cursor on the option's name.
    /// </summary>
    private static void CheckTableRebuildOption(ParserContext context, string name, bool onePartition)
    {
        var statement = onePartition ? "ALTER TABLE REBUILD PARTITION" : "ALTER TABLE REBUILD";
        if (RebuildOptions.TryGetValue(name, out var ofOnePartition))
        {
            if (onePartition && !ofOnePartition)
                throw SimulatedSqlException.UnrecognizedIndexOption(name, statement);
            return;
        }
        if (BuiltInToken.Equals(name, "WAIT_AT_LOW_PRIORITY"))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        RefuseStatisticsOnly(name, statement);
        if (BuiltInToken.Equals(name, "BUCKET_COUNT") || BuiltInToken.Equals(name, "COMPRESSION_DELAY")
            || BuiltInToken.Equals(name, "DROP_EXISTING") || BuiltInToken.Equals(name, "OPTIMIZE_FOR_SEQUENTIAL_KEY"))
        {
            throw SimulatedSqlException.UnrecognizedIndexOption(name, statement);
        }
        var unknown = SimulatedSqlException.UnrecognizedAlterTableOption(name);
        throw !IndexOptionNames.Contains(name) && context.MoveNext() && context.Token is Operator { Character: '=' } && context.MoveNext() && context.Token is Numeric
            ? SimulatedSqlException.Aggregate([unknown, SimulatedSqlException.InvalidUsageOfIndexOption(name)])
            : unknown;
    }

    /// <summary>
    /// Parses <c>ALTER TABLE &lt;table&gt; REBUILD [PARTITION = { ALL |
    /// &lt;number&gt; }] [WITH ( option = value [, …] )]</c>. Rebuilding
    /// re-lays-out a table's physical storage, which the simulator's flat page
    /// list has no notion of, so no row is touched, and what is left is what
    /// the index options change (<see cref="ApplyTableRebuild"/>).
    /// </summary>
    /// <remarks>
    /// An option name outside real's list is <b>Msg 155</b>
    /// (<see cref="CheckTableRebuildOption"/>), a bad <c>DATA_COMPRESSION</c>
    /// level or an empty option list is <b>Msg 102</b>, and a partition number
    /// where nothing is partitioned splits three ways exactly as real's does:
    /// <b>Msg 7729</b> State 1 naming the table's clustered index (in real's own
    /// "alter index statement" wording, whichever statement raised it),
    /// <b>Msg 7735</b> naming the table when it carries no index, and
    /// <b>Msg 7729</b> State 3 for the <c>ON PARTITIONS (…)</c> sub-clause.
    /// </remarks>
    private static bool TryParseAlterTableRebuild(ParserContext context, MultiPartName tableName)
    {
        context.MoveNextOptional();
        var partitionAll = IsPartitionAll(context);
        var partitionNumber = ParseOptionalIndexPartitionClause(context);
        var namedPartitionList = ParseOptionalRebuildOptions(context, partitionNumber is not null, out var compressionLevel, out var xmlCompression, out var partitionCompressions, out var xmlPartitionCompressions, out var indexOptions);
        // A rebuild of every partition says so to list some (probed
        // 2026-10-05 against SQL Server 2025), the data compression's
        // refusal ahead of the XML compression's (probed 2026-10-06).
        if (partitionCompressions is not null && !partitionAll && partitionNumber is null)
            throw SimulatedSqlException.CompressionPartitionsWithoutPartitionAll();
        if (xmlPartitionCompressions is not null && !partitionAll && partitionNumber is null)
            throw SimulatedSqlException.XmlCompressionPartitionsWithoutPartitionAll();

        if (context.Batch.IsSkipping)
            return true;

        if (!context.Batch.TryResolveTable(tableName, out var table))
            throw SimulatedSqlException.CannotFindObjectForAlterTable(tableName.ToString());
        RejectOnMemoryOptimized(table, "The operation 'ALTER TABLE REBUILD'", 126);
        if (namedPartitionList && table.Partitioning is null)
            throw SimulatedSqlException.PartitionNumberOnUnpartitionedTable(table.Name);
        long? rebuiltPartition = null;
        if (partitionNumber is not null)
        {
            // The rebuild is of the heap or the clustered index, which a
            // partition number is checked against by name.
            var number = ReadPartitionNumber(context.Batch, partitionNumber, "ALTER TABLE", "table", table.Name);
            rebuiltPartition = number;
            var clusteredName = table.KeyConstraints.FirstOrDefault()?.Name;
            if (clusteredName is not null)
                RejectPartitionNumber(number, table.Partitioning, clusteredName, table.Name);
            else if (table.Partitioning is not { } heapPlacement)
                throw SimulatedSqlException.RebuildPartitionOnUnpartitioned(alterIndex: false, indexName: null, table.Name);
            else if (number > heapPlacement.Fanout)
                throw SimulatedSqlException.AlterTablePartitionNotFound(number, table.Name);
        }

        if (indexOptions.StatisticsIncremental && table.Partitioning is null)
            throw SimulatedSqlException.StatisticsCannotBeIncremental(state: 1);
        // Rebuilding a clustered columnstore table recompresses its index
        // (probed 2026-09-26 against SQL Server 2025).
        if (compressionLevel is not null && table.Indexes.Find(index => index.IsColumnstore && index.IsClustered) is { } columnstore)
        {
            if (compressionLevel.Equals("COLUMNSTORE_ARCHIVE", StringComparison.OrdinalIgnoreCase))
                columnstore.ColumnstoreArchive = true;
            else if (compressionLevel.Equals("COLUMNSTORE", StringComparison.OrdinalIgnoreCase))
                columnstore.ColumnstoreArchive = false;
        }
        else if (compressionLevel is not null && compressionLevel.StartsWith("COLUMNSTORE", StringComparison.OrdinalIgnoreCase))
        {
            throw SimulatedSqlException.RowstoreColumnstoreCompression();
        }
        else if (compressionLevel is not null || xmlCompression is not null || partitionCompressions is not null || xmlPartitionCompressions is not null)
        {
            // A rowstore rebuild recompresses the rows: the heap's, or the
            // clustered index's that holds them (probed 2026-10-05), a
            // partition's alone when it names one.
            byte? level = compressionLevel is null ? null
                : compressionLevel.Equals("ROW", StringComparison.OrdinalIgnoreCase) ? (byte)1
                : compressionLevel.Equals("PAGE", StringComparison.OrdinalIgnoreCase) ? (byte)2
                : (byte)0;
            var options = new IndexOptions(false, null, null, dataCompression: level, xmlCompression: xmlCompression,
                partitionCompressions: partitionCompressions, xmlPartitionCompressions: xmlPartitionCompressions);
            if (IsCompressedOverSparse(table.Columns, options))
            {
                var clustered = table.KeyConstraints.Find(static key => key.IsClustered)?.Name ?? table.Indexes.Find(static index => index.IsClustered)?.Name;
                throw SimulatedSqlException.CompressedIndexOverSparseColumns(clustered ?? table.Name, rebuilding: clustered is null ? "table" : "index");
            }
            if (table.KeyConstraints.Find(static key => key.IsClustered) is { } clusteredKey)
            {
                ApplyRebuildCompressions(ref clusteredKey.DataCompression, ref clusteredKey.PartitionDataCompression, ref clusteredKey.XmlCompression, ref clusteredKey.PartitionXmlCompression,
                    options, rebuiltPartition, table.Partitioning, table.Name, "table");
            }
            else if (table.Indexes.Find(static index => index.IsClustered) is { } clusteredIndex)
            {
                ApplyRebuildCompressions(ref clusteredIndex.DataCompression, ref clusteredIndex.PartitionDataCompression, ref clusteredIndex.XmlCompression, ref clusteredIndex.PartitionXmlCompression,
                    options, rebuiltPartition, table.Partitioning, table.Name, "table");
            }
            else
            {
                ApplyRebuildCompressions(ref table.HeapDataCompression, ref table.HeapPartitionDataCompression, ref table.HeapXmlCompression, ref table.HeapPartitionXmlCompression,
                    options, rebuiltPartition, table.Partitioning, table.Name, "table");
            }
        }

        if (rebuiltPartition is null)
            ApplyTableRebuild(context, table, tableName, indexOptions);

        // The rebuild lays the rows out again: a heap's, with the indexes
        // whose row locators it moves, or the clustered index's.
        if (ClusteredScan.Key(table) is null)
            NoteIndexBuild(context.Batch, table, null, rebuiltPartition);
        else
            NoteIndexBuild(context.Batch, table, 1, rebuiltPartition);
        return true;
    }

    /// <summary>
    /// Rebuilds the clustered index, or a heap with every index it has,
    /// bringing them back into service and giving them
    /// <paramref name="options"/>. <c>IGNORE_DUP_KEY</c> goes to a key
    /// constraint's index too, which <c>ALTER INDEX</c> refuses, and to a
    /// filtered one; a non-unique index passes it over (probed 2026-12-27
    /// against SQL Server 2025). Hangfire's schema sets it so on two tables.
    /// </summary>
    private static void ApplyTableRebuild(ParserContext context, HeapTable table, MultiPartName written, IndexOptions options)
    {
        var heap = !table.KeyConstraints.Exists(static key => key.IsClustered) && !table.Indexes.Exists(static index => index.IsClustered);
        // An index's own rebuild refuses the option on some of them.
        var common = new IndexOptions(false, options.FillFactor, options.PadIndex, allowRowLocks: options.AllowRowLocks, allowPageLocks: options.AllowPageLocks, statisticsNoRecompute: options.StatisticsNoRecompute);
        foreach (var key in table.KeyConstraints)
        {
            if (!heap && !key.IsClustered)
                continue;
            ApplyToConstraint(table, key, AlterIndexForm.Rebuild, ignoreDupKey: null, common, context.Batch, written.ToString());
            if (options.IgnoreDupKeyWritten)
                key.IgnoreDupKey = options.IgnoreDupKey;
        }
        foreach (var index in table.Indexes)
        {
            if ((!heap && !index.IsClustered) || index.IsHypothetical)
                continue;
            ApplyToIndex(context, table, index, AlterIndexForm.Rebuild, ignoreDupKey: null, compressionDelay: null, common, written.ToString());
            if (options.IgnoreDupKeyWritten && index.IsUnique)
                index.IgnoreDupKey = options.IgnoreDupKey;
        }
        if (!heap)
            return;
        table.HeapFillFactor = options.FillFactor ?? table.HeapFillFactor;
        table.HeapIsPadded = options.PadIndex ?? table.HeapIsPadded;
        table.HeapAllowRowLocks = options.AllowRowLocks ?? table.HeapAllowRowLocks;
        table.HeapAllowPageLocks = options.AllowPageLocks ?? table.HeapAllowPageLocks;
    }

    /// <summary>
    /// Parses REBUILD's own <c>WITH ( … )</c> block, returning
    /// <see langword="true"/> when an <c>ON PARTITIONS (…)</c> sub-clause was
    /// written — which nothing here is partitioned enough to satisfy, so the
    /// caller raises real's refusal once the table has resolved. Cursor on
    /// entry: the token after the PARTITION clause. On exit: past the block.
    /// </summary>
    private static bool ParseOptionalRebuildOptions(
        ParserContext context, bool onePartition, out string? compressionLevel, out bool? xmlCompression, out List<PartitionCompressionClause>? partitionCompressions,
        out List<PartitionCompressionClause>? xmlPartitionCompressions, out IndexOptions indexOptions)
    {
        compressionLevel = null;
        xmlCompression = null;
        partitionCompressions = null;
        xmlPartitionCompressions = null;
        indexOptions = default;
        if (context.Token is not ReservedKeyword { Keyword: Keyword.With })
            return false;
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var onPartitions = false;
        byte? fillFactor = null;
        bool? ignoreDupKey = null, padIndex = null, allowRowLocks = null, allowPageLocks = null, noRecompute = null;
        var incremental = false;
        // As long as the longest option, which each has been checked to be.
        Span<char> upper = stackalloc char["STATISTICS_INCREMENTAL".Length];
        while (true)
        {
            if (context.GetNextRequired() is not (StringToken or ReservedKeyword))
                throw SimulatedSqlException.SyntaxErrorNear(context);
            var optionName = context.Token.Source.ToString();
            CheckTableRebuildOption(context, optionName, onePartition);
            // The value as every index statement reads it, the cursor left here.
            ValidateIndexOptionValue(context, optionName, IndexOptionStatement.AlterTable);
            if (context.GetNextRequired() is not Operator { Character: '=' })
                throw SimulatedSqlException.SyntaxErrorNear(context);

            var value = context.GetNextRequired();
            string? writtenLevel = null;
            bool? writtenXml = null;
            if (DataCompressionOption.Equals(optionName, StringComparison.OrdinalIgnoreCase))
            {
                writtenLevel = value.Source.ToString();
            }
            else if (BuiltInToken.Equals(optionName, "FILLFACTOR"))
            {
                fillFactor = ReadFillFactor(context);
            }
            else if (value is ReservedKeyword { Keyword: Keyword.On or Keyword.Off } toggle)
            {
                var on = toggle.Keyword == Keyword.On;
                switch (upper[..optionName.AsSpan().ToUpperInvariant(upper)])
                {
                    case "ALLOW_PAGE_LOCKS":
                        allowPageLocks = on;
                        break;
                    case "ALLOW_ROW_LOCKS":
                        allowRowLocks = on;
                        break;
                    case "IGNORE_DUP_KEY":
                        ignoreDupKey = on;
                        break;
                    case "ONLINE":
                        var beforeClause = context.SaveCheckpoint();
                        if (context.MoveNext() && context.Token is Operator { Character: '(' })
                        {
                            ReadLowPriorityClause(context);
                            if (!on)
                                throw SimulatedSqlException.UnrecognizedIndexOption("WAIT_AT_LOW_PRIORITY", "ALTER TABLE REBUILD");
                        }
                        else
                        {
                            context.RestoreCheckpoint(beforeClause);
                        }
                        break;
                    case "PAD_INDEX":
                        padIndex = on;
                        break;
                    case "STATISTICS_INCREMENTAL":
                        incremental = on;
                        break;
                    case "STATISTICS_NORECOMPUTE":
                        noRecompute = on;
                        break;
                    case "XML_COMPRESSION":
                        writtenXml = on;
                        break;
                }
            }

            context.MoveNextRequired();
            if (context.Token is ReservedKeyword { Keyword: Keyword.On })
            {
                if (context.GetNextRequired() is not Name partitionsWord
                    || !partitionsWord.Value.Equals("PARTITIONS", StringComparison.OrdinalIgnoreCase))
                {
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                }
                onPartitions = true;
                if (context.GetNextRequired() is not Operator { Character: '(' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                var ranges = ReadPartitionRanges(context, "ALTER TABLE");
                if (writtenLevel is not null)
                {
                    // Named for the whole table and for partitions is Msg 7711
                    // (probed 2026-10-05 against SQL Server 2025).
                    if (compressionLevel is not null)
                        throw SimulatedSqlException.DataCompressionSpecifiedTwice();
                    var partitionLevel = writtenLevel.Equals("ROW", StringComparison.OrdinalIgnoreCase) ? (byte)1
                        : writtenLevel.Equals("PAGE", StringComparison.OrdinalIgnoreCase) ? (byte)2
                        : (byte)0;
                    (partitionCompressions ??= []).Add(new PartitionCompressionClause(partitionLevel, ranges));
                    writtenLevel = null;
                }
                if (writtenXml is { } partitionXml)
                {
                    // So is XML_COMPRESSION, Msg 7741 then Msg 1750 state 0 (probed
                    // 2026-10-06).
                    if (xmlCompression is not null)
                        throw SimulatedSqlException.FollowedByConstraintNotCreated(SimulatedSqlException.XmlCompressionSpecifiedTwice(state: 1), state: 0);
                    (xmlPartitionCompressions ??= []).Add(new PartitionCompressionClause(partitionXml ? (byte)1 : (byte)0, ranges));
                    writtenXml = null;
                }
                context.MoveNextRequired();
            }
            if (writtenLevel is not null)
            {
                if (partitionCompressions is not null)
                    throw SimulatedSqlException.DataCompressionSpecifiedTwice();
                compressionLevel = writtenLevel;
            }
            if (writtenXml is not null)
            {
                if (xmlCompression is not null || xmlPartitionCompressions is not null)
                    throw SimulatedSqlException.FollowedByConstraintNotCreated(SimulatedSqlException.XmlCompressionSpecifiedTwice(state: 1), state: 0);
                xmlCompression = writtenXml;
            }

            if (context.Token is not Operator { Character: ',' })
                break;
        }

        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
        indexOptions = new IndexOptions(ignoreDupKey == true, fillFactor, padIndex, allowRowLocks: allowRowLocks, allowPageLocks: allowPageLocks,
            statisticsNoRecompute: noRecompute, statisticsIncremental: incremental, ignoreDupKeyWritten: ignoreDupKey is not null);
        return onPartitions;
    }

    private const string DataCompressionOption = "DATA_COMPRESSION";
}
