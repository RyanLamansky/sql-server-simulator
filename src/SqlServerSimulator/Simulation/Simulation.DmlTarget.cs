using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// An <c>INSERT</c> / <c>UPDATE</c> / <c>DELETE</c> / <c>MERGE</c>
    /// target, resolved once where the statement reads its name, so that each
    /// verb routes on what it found rather than resolving the name its own
    /// way. One of four kinds, told apart by which fields are set:
    /// <list type="bullet">
    /// <item><b>Remote</b> — <see cref="Remote"/>: a linked server's table,
    /// named four-part or through <c>OPENQUERY</c> / <c>OPENROWSET</c>, which
    /// the statement writes through <see cref="RemoteWrite"/>'s local
    /// stand-in, <see cref="Table"/>.</item>
    /// <item><b>View</b> — <see cref="View"/>: a view, through a synonym or
    /// not, or a CTE the statement writes through; <see cref="Table"/> is its
    /// base table when its chain reaches one.</item>
    /// <item><b>Table</b> — <see cref="Table"/> alone: a table, <c>#temp</c>
    /// table or table variable, in any database, through a synonym or not.</item>
    /// <item><b>Missing</b> — none: an <c>UPDATE</c> / <c>DELETE</c> alias
    /// its <c>FROM</c> clause may yet define, else
    /// <see cref="MissingDmlTargetError"/>.</item>
    /// </list>
    /// A value on the parsing stack, never stored: a cached plan holds what it
    /// resolved to, not this.
    /// </summary>
    private readonly struct DmlTarget
    {
        /// <summary>The target as written; an <c>OPENQUERY</c> / <c>OPENROWSET</c> target is named by its stand-in.</summary>
        public readonly MultiPartName Name;

        /// <summary>A remote target's write, whose stand-in is <see cref="Table"/>.</summary>
        public readonly RemoteWrite? Remote;

        /// <summary>A view target.</summary>
        public readonly View? View;

        /// <summary>
        /// The heap the statement writes: the table, a view's base table (null
        /// for a view with none), or the remote stand-in; null for a missing
        /// target.
        /// </summary>
        public readonly HeapTable? Table;

        private DmlTarget(MultiPartName name, RemoteWrite? remote, View? view, HeapTable? table)
        {
            this.Name = name;
            this.Remote = remote;
            this.View = view;
            this.Table = table;
        }

        public static DmlTarget ForRemote(MultiPartName name, RemoteWrite remote) => new(name, remote, view: null, remote.Proxy);

        public static DmlTarget ForView(MultiPartName name, View view) => new(name, remote: null, view, view.BaseTable);

        /// <summary>A table target, or a missing one when <paramref name="table"/> is null.</summary>
        public static DmlTarget ForTable(MultiPartName name, HeapTable? table) => new(name, remote: null, view: null, table);
    }

    /// <summary>
    /// Reads a DML statement's target and resolves it: <see cref="ParseDmlTargetName"/>
    /// then, for a local name, <see cref="ResolveDmlTarget"/>. Entered on the
    /// target's first token, left on its last.
    /// </summary>
    private static DmlTarget ParseDmlTarget(ParserContext context, RemoteWriteKind? remoteKind)
    {
        var name = ParseDmlTargetName(context, remoteKind, out var remote);
        if (remote is not null)
            return DmlTarget.ForRemote(name, remote);
        var target = ResolveDmlTarget(context, name, remoteKind);
        if (target.Table is { } table)
            RejectHistoryWrite(table, context.Batch, remoteKind switch { RemoteWriteKind.Update => "UPDATE", RemoteWriteKind.Delete => "DELETE", _ => "MERGE" });
        return target;
    }

    /// <summary>
    /// Refuses to write a linked history table, by its own name, an alias, a
    /// view or a CTE, as the batch compiles (probed 2026-10-04 and 2026-12-26
    /// against SQL Server 2025).
    /// </summary>
    private static void RejectHistoryWrite(HeapTable table, BatchContext batch, string verb)
    {
        if (!table.IsHistoryTable)
            return;
        var name = QualifyTableName(table, batch.DatabaseFor(table));
        throw verb == "INSERT" ? SimulatedSqlException.CannotInsertIntoTemporalHistoryTable(name) : SimulatedSqlException.CannotWriteTemporalHistoryTable(verb, name);
    }

    /// <summary>
    /// Reads a DML statement's target name — a one- to four-part name, or an
    /// <c>OPENQUERY</c> / <c>OPENROWSET</c> / <c>OPENDATASOURCE</c> form —
    /// and, when it names a linked server's table, builds the
    /// <paramref name="remote"/> write of <paramref name="remoteKind"/>.
    /// A null <paramref name="remoteKind"/> is <c>MERGE</c>'s, whose remote
    /// target is <strong>Msg 5315</strong> however it is spelled — ahead of
    /// anything a remote write would check of the name. Entered on the
    /// target's first token, left on its last.
    /// </summary>
    private static MultiPartName ParseDmlTargetName(ParserContext context, RemoteWriteKind? remoteKind, out RemoteWrite? remote)
    {
        remote = null;
        switch (context.Token)
        {
            case ReservedKeyword { Keyword: Keyword.OpenQuery } when remoteKind is { } kind:
                {
                    var (serverName, query) = Selection.ParseOpenQueryArguments(context);
                    remote = RemoteWrite.ForOpenQuery(context.Batch, serverName, query, kind);
                    return new MultiPartName(remote.Proxy.Name);
                }
            case ReservedKeyword { Keyword: Keyword.OpenRowSet }:
                remote = Selection.ParseAdHocWriteTarget(context, remoteKind ?? RemoteWriteKind.Insert);
                return remoteKind is null
                    ? throw SimulatedSqlException.MergeTargetIsRemote()
                    : new MultiPartName(remote.Proxy.Name);
            case ReservedKeyword { Keyword: Keyword.OpenDataSource } when remoteKind is not null:
                throw Selection.ParseOpenDataSource(context);
        }
        var name = context.Batch.WithoutLocalServer(BatchContext.TemporaryTableName(context, BatchContext.ParseObjectName(context, acceptTableVariable: true), readsOrWrites: true));
        if (remoteKind is { } writeKind)
            remote = RemoteWrite.ForTarget(context.Batch, name, writeKind);
        else if (context.Batch.ExpandSynonym(name).Count >= 4)
            throw SimulatedSqlException.MergeTargetIsRemote();
        // A remote write is never a plan (StatementPlanRecording.TakeParse), so
        // one the compile walk parses for its run goes no further (see
        // ParseWriteForRun).
        if (remote is not null && context.Batch.ParsesForRun)
            throw new RunParseDeclinedException();
        return name;
    }

    /// <summary>
    /// Resolves a local DML target name: a CTE the statement writes through,
    /// then a view, then a table. When none answers, an <c>UPDATE</c> or
    /// <c>DELETE</c> one-part name is noted as the alias a <c>FROM</c> clause may
    /// define over a linked server's table, those being the two verbs with an
    /// alias form.
    /// </summary>
    private static DmlTarget ResolveDmlTarget(ParserContext context, MultiPartName name, RemoteWriteKind? remoteKind)
    {
        if (TryResolveCteTarget(context, name, out var view))
            return DmlTarget.ForView(name, view);
        if (context.Batch.TryResolveView(name, out view))
        {
            context.Simulation.BindWriteTarget(context.Batch, view, name);
            return DmlTarget.ForView(name, view);
        }
        if (TryResolveFunctionWriteTarget(context, name, out view))
            return DmlTarget.ForView(name, view);
        _ = context.Batch.TryResolveTable(name, out var table);
        if (table is null && name.Count == 1 && remoteKind is { } aliasKind and (RemoteWriteKind.Update or RemoteWriteKind.Delete))
        {
            context.Batch.CurrentStatement.RemoteWriteAlias = name.Leaf;
            context.Batch.CurrentStatement.RemoteWriteAliasKind = aliasKind;
        }
        return DmlTarget.ForTable(name, table);
    }

    /// <summary>
    /// A missing DML target's error: Msg 1087 for a table variable, Msg 416
    /// for a queue, otherwise the batch's Msg 208 (or a synonym's Msg 5313) for <paramref name="name"/>.
    /// </summary>
    private static SimulatedSqlException MissingDmlTargetError(BatchContext batch, MultiPartName name) =>
        BatchContext.IsTableVariableName(name)
            ? SimulatedSqlException.MustDeclareTableVariable(name.Leaf)
            : batch.TryResolveQueue(name, out var queue)
            ? SimulatedSqlException.QueueCannotBeUpdated(queue.Name)
            : batch.UnresolvableObjectName(name);

    /// <summary>
    /// What an <c>UPDATE</c>, <c>DELETE</c> or <c>MERGE</c> settles of the
    /// table it writes once resolved: a table-valued parameter is read-only
    /// (Msg 10700), a table variable's write stays outside the transaction
    /// <c>@@TRANCOUNT</c> reads, and a function body may write nothing but a
    /// table variable (Msg 443) — <paramref name="persistent"/> when the
    /// write reaches a persistent object whatever <paramref name="table"/>
    /// is, as a <c>MERGE</c> matching a view's own rows does.
    /// </summary>
    private static void NoteWriteTable(BatchContext batch, MultiPartName name, HeapTable table, string verb, bool persistent = false)
    {
        if (BatchContext.IsTableVariableName(name))
            batch.CurrentStatement.TransactedWrite = false;
        if (table.IsTableValuedParameter)
            throw SimulatedSqlException.TableValuedParameterIsReadOnly(name.Leaf);
        // A trigger's pseudo-tables take no write (probed 2026-10-01 against
        // SQL Server 2025).
        if (batch.TriggerFrame is { } trigger && (ReferenceEquals(table, trigger.Inserted) || ReferenceEquals(table, trigger.Deleted)))
            throw SimulatedSqlException.PseudoTableWrite();
        FunctionBodyShape.NoteTableWrite(batch, verb, persistent ? null : table);
    }

    /// <summary>
    /// Readies the table an <c>UPDATE</c>, <c>DELETE</c> or <c>MERGE</c>
    /// writes, in the order real refuses it: a disabled clustered index, the
    /// SET options its indexed views, filtered indexes or persisted computed
    /// columns want, and — where <paramref name="checkFilegroup"/> settles it
    /// here rather than per written column — a filegroup it can't write;
    /// then its table-level write lock, taken transaction-scoped inside an
    /// explicit transaction. An <c>INSERT</c> locks first and checks after.
    /// A <c>READPAST</c> in the body of the view or CTE the write goes
    /// <paramref name="through"/> counts as the target's.
    /// </summary>
    private static void LockWriteTable(BatchContext batch, HeapTable table, string verb, bool checkFilegroup = false, Selection.TableHintInfo hints = default, View? through = null)
    {
        // Refused as the statement runs, at the levels whose reads keep what
        // they read or read versions; a write under READ UNCOMMITTED reads its
        // target at READ COMMITTED (probed 2026-12-25 against SQL Server 2025).
        if (hints.ReadPast && !batch.IsSkipping && hints.NamedLevel is null
            && batch.Connection.SessionIsolationLevel is System.Data.IsolationLevel.Serializable or System.Data.IsolationLevel.Snapshot)
        {
            throw SimulatedSqlException.ReadPastOutsideReadCommitted();
        }
        hints.ReadPast |= through is { ReadsPastLocks: true };
        // HOLDLOCK on the name beside READPAST in the body, as in one list.
        if (hints is { ReadPast: true, Serializable: true } && !batch.IsSkipping)
            throw SimulatedSqlException.ReadPastOutsideReadCommitted();
        // A memory-optimized table can't be a MERGE target, refused compiling
        // the batch (probed 2026-10-02 against SQL Server 2025).
        if (verb == "MERGE")
            RejectOnMemoryOptimized(table, "The operation 'MERGE'", 94);
        RejectHistoryWrite(table, batch, verb);
        RejectDisabledClusteredIndex(batch, table);
        RejectIncorrectSetOptionsForWrite(table, batch, verb);
        if (checkFilegroup)
            RejectWriteToUnwritableFilegroup(table, batch, verb);
        _ = batch.AcquireDataLockIfApplicable(table, hints, isWrite: true);
    }

    /// <summary>How an <c>INSERT</c>, <c>UPDATE</c> or <c>DELETE</c> writes through a view.</summary>
    private enum DmlViewRoute : byte
    {
        /// <summary>The view's <c>INSTEAD OF</c> trigger for the action takes the write, whatever the view's shape.</summary>
        InsteadOf,

        /// <summary>Through the one base table the view's chain reaches.</summary>
        BaseTable,

        /// <summary>Through the one base table of a join view the statement's columns name.</summary>
        JoinView,

        /// <summary>To the members of the partitioned view the view's chain reaches (<see cref="View.PartitionedBase"/>).</summary>
        Partitioned,

        /// <summary>Real's refusal: Msg 4403 / 4405, or 4406 for a derived column.</summary>
        Refused,
    }

    /// <summary>
    /// Msg 4427: an <c>INSERT</c>, <c>UPDATE</c> or <c>MERGE</c> through a view
    /// whose chain carries <c>WITH CHECK OPTION</c> at or above a level limiting
    /// its rows with <c>TOP</c> or <c>OFFSET</c> — a <c>DELETE</c> passes —
    /// naming the target as written, a <c>MERGE</c>'s alias included (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    private static void RejectCheckOptionOverRowLimit(View view, string written)
    {
        var checkOptionSeen = false;
        for (var level = view; level is not null; level = level.UpstreamView ?? level.SourceView)
        {
            checkOptionSeen |= level.WithCheckOption;
            if (checkOptionSeen && level.IsRowLimited)
                throw SimulatedSqlException.CheckOptionOverRowLimit(written);
        }
    }

    /// <summary>
    /// Routes a write of <paramref name="action"/> through <paramref name="view"/>.
    /// A <c>DELETE</c> through a join view is refused: it removes a whole row
    /// and so reaches every base table (Msg 4405). A write through a view or
    /// CTE over a view carrying an <c>INSTEAD OF</c> trigger for it goes to
    /// that trigger. A write the compile walk parses for its run goes no
    /// further, since some routes run the statement without reaching its split
    /// point (see <see cref="ParseWriteForRun"/>).
    /// </summary>
    private static DmlViewRoute RouteViewWrite(BatchContext batch, View view, TriggerActions action) =>
        batch.ParsesForRun ? throw new RunParseDeclinedException()
        : HasInsteadOfTrigger(batch, view, action) || InsteadOfTriggerViewUnder(batch, view, action) is not null ? DmlViewRoute.InsteadOf
        : view.PartitionedBase is not null ? DmlViewRoute.Partitioned
        : view.BaseTable is not null ? DmlViewRoute.BaseTable
        : view.IsJoinUpdatable && action != TriggerActions.Delete ? DmlViewRoute.JoinView
        : DmlViewRoute.Refused;

    /// <summary>
    /// A view real can't write through, named as the statement wrote it: Msg
    /// 4405 when its body reads several sources, Msg 4426 when a <c>UNION</c>
    /// tops it — what a <c>DELETE</c> meets, an <c>UPDATE</c> or <c>INSERT</c>
    /// naming one of its derived columns first, and a <c>DELETE</c> meeting
    /// 4405 instead when the union's first branch joins — Msg 4406 when it
    /// reads <c>VALUES</c> or a rowset function, whose every column is
    /// derived, and Msg 4403 otherwise; a derived table's own messages for
    /// the union and the last.
    /// </summary>
    private static SimulatedSqlException NonUpdatableViewError(View view, string writtenName, bool delete = false)
    {
        var refusal = view.RejectionReason switch
        {
            ViewUpdatabilityRejection.MultipleSources => SimulatedSqlException.ViewUpdateAffectsMultipleTables(writtenName),
            ViewUpdatabilityRejection.Union or ViewUpdatabilityRejection.UnionAll when delete && view.UnionLeadsWithJoin => SimulatedSqlException.ViewUpdateAffectsMultipleTables(writtenName),
            ViewUpdatabilityRejection.ConstructedRows => SimulatedSqlException.ViewDmlTouchesDerivedField(writtenName),
            ViewUpdatabilityRejection.Union or ViewUpdatabilityRejection.UnionAll => SimulatedSqlException.ViewWithUnionNotUpdatable(writtenName, view.IsDerivedTable),
            _ => SimulatedSqlException.CannotUpdateNonUpdatableView(writtenName, view.IsDerivedTable),
        };
        refusal.Errors[0].WaitsForRun = refusal.Number == 4405;
        return refusal;
    }

    /// <summary>
    /// What of <paramref name="error"/> the <c>CREATE</c> of a module reports,
    /// null for nothing: a write to a view or common table expression real
    /// can't write through is refused as the module runs, and only a column
    /// list spanning two of a join's tables, or a <c>DEFAULT</c> written to a
    /// view over a <c>UNION</c>, as it is created (probed 2026-12-27 against
    /// SQL Server 2025).
    /// </summary>
    private static SimulatedSqlException? WithoutViewRefusals(SimulatedSqlException error)
    {
        List<SimulatedError> kept = [];
        foreach (var entry in error.Errors)
        {
            if (!(entry.WaitsForRun || entry.Number is 4403 or 4406 or 4426 or 4427 or (>= 4431 and <= 4456 and not 4449)))
                kept.Add(entry);
        }
        return kept.Count == error.Errors.Count ? error : kept.Count == 0 ? null : SimulatedSqlException.Aggregate([], kept);
    }

    /// <summary>
    /// The name Msg 334 gives a write's target: the table as written, or,
    /// through a view, the base table whose triggers refuse the
    /// <c>OUTPUT</c> (probed 2026-09-27 against SQL Server 2025).
    /// </summary>
    private static string TriggeredOutputTargetName(MultiPartName writtenName, HeapTable table, View? view) =>
        view is null ? writtenName.ToString() : table.Name;

    /// <summary>
    /// The <c>OUTPUT</c> clause of an <c>UPDATE</c> or <c>DELETE</c>, which
    /// binds against a resolved target — through a view, <c>INSERTED</c> /
    /// <c>DELETED</c> take the view's columns, read off the base rows — and
    /// is Msg 334 to the client over a triggered one. An alias form's target
    /// is the table its <c>FROM</c> clause names, read ahead by the caller as
    /// <paramref name="from"/>, whose other sources the clause may read; a
    /// target still unresolved has its clause stepped over, and one a
    /// <c>FROM</c> follows — an alias naming no table — isn't modeled.
    /// </summary>
    private static OutputProjection? ParseMutationOutput(ParserContext context, MultiPartName name, HeapTable? table, View? view, TriggerActions action, Selection.PreParsedFrom? from)
    {
        if (table is not null)
        {
            var viewShape = view is not null && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output }
                ? SingleBaseViewOutputShape(context.Batch, view, name, table)
                : null;
            var partners = from is null ? null : new OutputPartnerScope(from.Sources, FindMutationTargetIndex(context.Batch.CurrentDatabase.Collation, from.Sources, name, table));
            var output = TryParseOutputClauseForMutation(context, table, allowInserted: action != TriggerActions.Delete, allowDeleted: true, viewShape, partners: partners);
            RejectClientOutputOnTriggeredTarget(context.Batch, table, action, TriggeredOutputTargetName(name, table, view), output is { HasTarget: false });
            return output;
        }
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output })
        {
            // Without a FROM, or with one that has no source of its name, the
            // target is a missing object, whose OUTPUT has nothing to bind, as
            // where the source of its name is one.
            SkipOutputClause(context);
            if (context.Token is ReservedKeyword { Keyword: Keyword.From } && !context.Batch.CurrentStatement.BindsDeferredSource
                && (from is null || Array.Exists([.. from.Sources], source => context.CurrentDatabase.Collation.Equals(source.Qualifier, name.Leaf))))
            {
                if (from is null)
                    Selection.RaiseMutationFromError(context);
                throw new NotSupportedException($"OUTPUT with an alias-form {(action == TriggerActions.Delete ? "DELETE" : "UPDATE")} whose alias names no table isn't modeled.");
            }
        }
        return null;
    }

    /// <summary>
    /// An <c>UPDATE</c> / <c>DELETE</c> writing <paramref name="remote"/>,
    /// read up to its <c>OUTPUT</c> slot: real's provider refuses an
    /// <c>OUTPUT</c> clause outright (Msg 405), and only a target the
    /// statement <paramref name="named"/> four-part, with no <c>FROM</c>
    /// clause, replays as one statement — a joined write, like every
    /// <c>OPENQUERY</c> one, goes row by row.
    /// </summary>
    private static void SettleRemoteMutation(ParserContext context, RemoteWrite remote, RemoteWrite? named)
    {
        if (context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output })
            throw SimulatedSqlException.RemoteDmlTargetWithOutput();
        remote.SingleStatement = named is { WrittenName: not null } && context.Token is not ReservedKeyword { Keyword: Keyword.From };
    }

    /// <summary>
    /// The single-table <c>UPDATE</c> / <c>DELETE</c> target once any
    /// <c>FROM</c> clause is ruled out: a missing one reads the rest of the
    /// statement in the compile pass (<see cref="ParseMissingTargetTail"/>)
    /// and is <see cref="MissingDmlTargetError"/>, and a resolved one takes
    /// <see cref="NoteWriteTable"/>.
    /// </summary>
    private static HeapTable RequireMutationTable(ParserContext context, MultiPartName name, HeapTable? table, string verb)
    {
        if (table is null)
        {
            ParseMissingTargetTail(context);
            throw MissingDmlTargetError(context.Batch, name);
        }
        NoteWriteTable(context.Batch, name, table, verb);
        return table;
    }

    /// <summary>
    /// What real answers a joined write whose target is a table value
    /// constructor or a rowset function, naming its alias: every column is
    /// derived, so an <c>UPDATE</c> is Msg 4421 and a <c>DELETE</c> Msg 4406 —
    /// but an <c>UPDATE</c> of a constructor whose cells read the left side of
    /// an <c>APPLY</c> ends the session, even as the batch compiles (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </summary>
    private static SimulatedSqlException ConstructedRowsTargetError(BatchContext batch, FromSource target, string alias, string verb)
    {
        if (verb == "DELETE")
            return SimulatedSqlException.ViewDmlTouchesDerivedField(alias);
        // A statement reading an object the batch hasn't created yet compiles
        // only as it runs, where the session ends; the refusal held here
        // waits with it.
        if (!target.ConstructorReadsOuterRow || (batch.IsSkipping && batch.CurrentStatement.BindsDeferredSource))
            return SimulatedSqlException.ViewDmlTouchesDerivedField(alias, derivedTable: true);
        batch.Connection.SessionEnding = true;
        return SimulatedSqlException.ConstructedRowsApplyUpdateEndsSession();
    }

    /// <summary>
    /// The table a joined <c>UPDATE</c> / <c>DELETE</c> writes, once its
    /// <c>FROM</c> clause has named it — so the write is classified for a
    /// function body's Msg 443 here rather than at the leading identifier.
    /// </summary>
    private static HeapTable BindJoinedMutationTable(ParserContext context, FromSource[] sources, int targetIndex, string verb)
    {
        var target = sources[targetIndex];
        if (target is { ConstructsRows: true, Qualifier: { } alias })
            throw ConstructedRowsTargetError(context.Batch, target, alias, verb);
        if (target.UnwritableFunctionName is { } function)
            throw SimulatedSqlException.ObjectCannotBeModified(function);
        // A source read FOR SYSTEM_TIME is the union of the table and its
        // history, which the write refuses by its alias as the batch compiles
        // (probed 2026-10-06 against SQL Server 2025).
        if (target is { Rows: TemporalRowSource, Qualifier: { } temporalAlias })
        {
            var refusal = verb == "DELETE"
                ? SimulatedSqlException.ViewWithUnionNotUpdatable(temporalAlias, derivedTable: true)
                : SimulatedSqlException.ViewDmlTouchesDerivedField(temporalAlias, derivedTable: true);
            refusal.BindsWithBatch = true;
            throw refusal;
        }
        var table = target.BackingTable
            ?? throw new NotSupportedException("A joined UPDATE / DELETE whose target is an APPLY's derived table, a table value constructor or a rowset function isn't modeled, nor one whose OUTPUT clause bound a table its alias names.");
        FunctionBodyShape.NoteTableWrite(context.Batch, verb, table);
        RejectHistoryWrite(table, context.Batch, verb);
        RejectIncorrectSetOptionsForWrite(table, context.Batch, verb);
        return table;
    }

    /// <summary>
    /// What a joined <c>UPDATE</c> / <c>DELETE</c> of <paramref name="table"/>
    /// takes once all it <paramref name="reads"/> is bound. The statement reads
    /// every <c>FROM</c> source, target included, and real requires SELECT on
    /// each, checked before the write permission (probe-confirmed); reads
    /// inside a <c>WHERE</c> subquery route through the standard read-source
    /// sink. The table-level lock, which the leading identifier couldn't take
    /// before the <c>FROM</c> clause identified the target, is taken here; row
    /// locks follow at the mutation site, as on the single-table path. The
    /// write is asked of the columns an UPDATE's
    /// <paramref name="rawAssignments"/> name, null for a DELETE's whole rows.
    /// </summary>
    private static void SettleJoinedMutation(
        BatchContext batch, FromSource[] sources, JoinSpec[] joins, int targetIndex, List<ExpressionNode> reads, HeapTable table, List<(string? ColumnName, Expression Expr)>? rawAssignments, OutputProjection? output)
    {
        // Made while parsing, so a replay of the statement's cached plan makes
        // them again in the same place.
        if (!batch.IsSkipping)
        {
            CheckJoinedReadSources(batch, sources, joins, targetIndex, reads, output);
            var synonym = sources[targetIndex].ViaSynonym;
            if (rawAssignments is not null && synonym is null)
            {
                var assigned = new ColumnReadTarget(table);
                foreach (var columnName in SetColumnNames(rawAssignments))
                    assigned.Add(columnName);
                PermissionEnforcement.CheckWhileParsing(batch, new CompiledPermissionCheck(assigned));
            }
            else
            {
                PermissionEnforcement.CheckWhileParsing(batch, rawAssignments is null ? "DELETE" : "UPDATE", writtenName: null, (SchemaObject?)synonym ?? table);
            }
        }
        _ = batch.AcquireDataLockIfApplicable(table, new Selection.TableHintInfo { ReadPast = sources[targetIndex].WrittenHints is { ReadPast: true } }, isWrite: true);
    }

    /// <summary>
    /// The permissions a write through a CTE, a derived table or an inline
    /// function's call checks: <c>SELECT</c> on what its body reads, then
    /// <paramref name="verb"/> all the way down to the table written
    /// (<see cref="CheckWriteBeneath"/>). A CTE and a derived table are no
    /// securable of their own; a function is one, whose body an ownership
    /// chain from it covers.
    /// </summary>
    internal static void CheckUnstoredViewWrite(BatchContext batch, View view, string verb, IEnumerable<string>? assignedColumns)
    {
        if (PermissionEnforcement.BypassesEverywhere(batch.Connection) || batch.CreateTimeBinding)
            return;
        var body = view.UnstoredBody!;
        HashSet<int>? columns = null;
        foreach (var name in assignedColumns ?? [])
        {
            if (IndexOfViewOutputColumn(view, name) is >= 0 and var ordinal)
                _ = (columns ??= []).Add(ordinal);
        }
        if (view.CalledFunction is { } called)
        {
            PermissionEnforcement.CheckSchemaObject(batch, "SELECT", called);
            PermissionEnforcement.CheckSchemaObject(batch, verb, called);
            PermissionEnforcement.CheckModuleBodyReads(batch, called, called.Schema.Database, body);
        }
        else
        {
            PermissionEnforcement.CheckSubqueryReads(batch, body);
        }
        CheckWriteBeneath(batch, body, verb, columns, view.CalledFunction);
    }

    /// <summary>
    /// Checks <paramref name="verb"/> on each object a write through
    /// <paramref name="body"/> passes on its way to the table it changes: the
    /// first one named, against the caller, and each further one where the
    /// ownership chain from the module naming it breaks — the module being
    /// <paramref name="module"/>, null while nothing but CTEs and derived
    /// tables lies above. <paramref name="columns"/> are the body's columns
    /// assigned, by ordinal; without them the write may land in any source.
    /// </summary>
    private static void CheckWriteBeneath(BatchContext batch, Selection body, string verb, HashSet<int>? columns, SchemaObject? module)
    {
        if (body.UpdatabilityProfile is not { } profile)
        {
            // A partitioned view's union, or a body no write passes through,
            // which the statement refuses for what it is; until it does, all
            // it reads counts as written.
            foreach (var read in body.ReferencedSecurables ?? [])
            {
                if (module is not null)
                    PermissionEnforcement.CheckBrokenChainLink(batch, verb, module, read.Securable);
                else
                    PermissionEnforcement.CheckSchemaObject(batch, verb, read.Securable);
            }
            return;
        }
        var reached = new HashSet<int>?[profile.Sources.Length];
        foreach (var ordinal in columns ?? [])
        {
            if (ordinal >= profile.Projections.Length)
                continue;
            profile.Projections[ordinal].VisitColumnReferences(name =>
            {
                var (source, column) = Selection.FindSourceColumn(profile.Sources, name);
                if (source >= 0)
                    _ = (reached[source] ??= []).Add(column);
            });
        }
        var known = Array.Exists(reached, static source => source is not null);
        for (var s = 0; s < profile.Sources.Length; s++)
        {
            if (!known || reached[s] is not null)
                CheckWriteInto(batch, profile.Sources[s], verb, reached[s], module);
        }
    }

    private static void CheckWriteInto(BatchContext batch, FromSource source, string verb, HashSet<int>? columns, SchemaObject? module)
    {
        var named = (SchemaObject?)source.ViaSynonym ?? source.BackingTable ?? source.BackingView ?? (SchemaObject?)source.CalledFunction;
        if (named is null)
        {
            if (source.LateralPlan is { } nested)
                CheckWriteBeneath(batch, nested, verb, columns, module);
            return;
        }
        if (module is not null)
        {
            PermissionEnforcement.CheckBrokenChainLink(batch, verb, module, named);
        }
        else if (verb == "UPDATE" && columns is not null && named is HeapTable or View)
        {
            var assigned = named is View through ? new ColumnReadTarget(through) : new ColumnReadTarget((HeapTable)named);
            foreach (var column in columns)
                assigned.Add(source.ColumnNames[column]);
            PermissionEnforcement.CheckColumns(batch, Permission.Update, assigned);
        }
        else
        {
            PermissionEnforcement.CheckSchemaObject(batch, verb, named);
        }

        if (source.BackingView is { } view)
        {
            // An INSTEAD OF trigger takes the write in its place.
            var action = verb switch { "DELETE" => TriggerActions.Delete, "INSERT" => TriggerActions.Insert, _ => TriggerActions.Update };
            if (!HasInsteadOfTrigger(batch, view, action))
                CheckWriteBeneath(batch, batch.Connection.Simulation.ParseViewBodyPlan(batch, view), verb, columns, view);
        }
        else if (source.InlineCall is var (function, arguments, name))
        {
            CheckWriteBeneath(batch, FunctionDmlView(batch, function, arguments, name).UnstoredBody!, verb, columns, function);
        }
    }

    /// <summary>
    /// An <c>UPDATE</c> or <c>DELETE</c> through a single-table view whose
    /// owner differs from its base table's checks the base table too, after
    /// the view: SELECT on the base columns the <c>WHERE</c> and <c>SET</c>
    /// expressions read, then the write — <c>UPDATE</c> on the columns
    /// assigned, or <c>DELETE</c>, which isn't column-grantable, on the table
    /// (probed 2026-09-27 against SQL Server 2025). An <c>OUTPUT</c> clause's
    /// reads of the view's columns count with the <c>WHERE</c>'s. Under the
    /// action's <c>INSTEAD OF</c> trigger nothing is written through the view,
    /// but its pseudo-tables still read every base column, which takes SELECT
    /// on the whole base table and nothing more.
    /// </summary>
    private static void CheckBrokenChainMutation(
        BatchContext batch,
        View? sourceView,
        TriggerActions action,
        BooleanExpression? where,
        List<(string? ColumnName, Expression Expr)>? rawAssignments,
        OutputProjection? output = null)
    {
        if (sourceView is not { BaseTable: { } baseTable, UnstoredBody: null })
            return;
        if (HasInsteadOfTrigger(batch, sourceView, action))
        {
            PermissionEnforcement.CheckBrokenChainColumns(batch, Permission.Select, sourceView, viewColumns: null);
            return;
        }
        // Each branch's captured reader lives in the branch's own scope, so
        // a table target's early return allocates no closure.
        if (action == TriggerActions.Delete)
        {
            if (where is not null || output is not null)
            {
                var baseRead = new ColumnReadTarget(sourceView);
                where?.VisitOperandExpressions(op => op.VisitColumnReferences(baseRead.Add));
                output?.NoteTargetReads(baseRead);
                PermissionEnforcement.CheckBrokenChainColumns(batch, Permission.Select, sourceView, baseRead);
            }
            PermissionEnforcement.CheckBrokenChainWrite(batch, "DELETE", sourceView, baseTable);
        }
        else
        {
            var read = new ColumnReadTarget(sourceView);
            where?.VisitOperandExpressions(op => op.VisitColumnReferences(read.Add));
            foreach (var (_, expr) in rawAssignments!)
                expr.VisitColumnReferences(read.Add);
            output?.NoteTargetReads(read);
            PermissionEnforcement.CheckBrokenChainColumns(batch, Permission.Select, sourceView, read);
            var assigned = new ColumnReadTarget(sourceView);
            foreach (var columnName in SetColumnNames(rawAssignments))
                assigned.Add(columnName);
            PermissionEnforcement.CheckBrokenChainColumns(batch, Permission.Update, sourceView, assigned);
        }
    }

    /// <summary>
    /// Installs a single-table <c>UPDATE</c> / <c>DELETE</c>'s target as the
    /// query scope of its <c>WHERE</c>, so a <c>CONTAINS</c> / <c>FREETEXT</c>
    /// and a spatial column's property form bind there as they do in a
    /// <c>SELECT</c>'s; the per-row resolver reads the names they bind by
    /// leaf. A view target installs nothing.
    /// </summary>
    private static ParserScope<FromSource[]?> EnterTargetScope(ParserContext context, MultiPartName targetName, HeapTable table, View? view)
    {
        if (view is not null)
            return ParserScope.Save(ref context.ScopeSources);
        var columnNames = new string[table.Columns.Length];
        for (var i = 0; i < columnNames.Length; i++)
            columnNames[i] = table.Columns[i].Name;
        FromSource target = new(targetName.Leaf, columnNames, table.Columns, table.StoredColumns, table.StorageOrdinals, table.Heap, [], backingTable: table);
        return ParserScope.Enter(ref context.ScopeSources, [target]);
    }

    /// <summary>
    /// Reads column <paramref name="name"/> of a single-table <c>UPDATE</c> /
    /// <c>DELETE</c> target's row: through a view by the view's own column
    /// names — off <paramref name="viewRow"/> for a windowed or row-limited
    /// body, else off the base row, a derived column through the view's
    /// projections (probed 2026-10-06 against SQL Server 2025) — and
    /// otherwise by the table's, a graph pseudo-column included. A computed
    /// column whose expression fails for the row, which
    /// <see cref="EvaluateComputedColumns"/> leaves NULL, raises its error here,
    /// where the statement reads it (probed 2026-12-26 against SQL Server 2025).
    /// </summary>
    private static SqlValue ReadTargetRowColumn(BatchContext batch, HeapTable table, View? view, SqlValue[] row, SqlValue[]? viewRow, (int Page, int Slot) address, MultiPartName name)
    {
        if (view is not null)
        {
            if (view.OrdinalOf(name) is var v and >= 0)
            {
                var baseOrd = view.BaseColumnOrdinals[v];
                return viewRow is not null ? viewRow[v]
                    : baseOrd < 0 ? SingleBaseViewReader(batch, view, table)(row, v, batch)
                    : Base(baseOrd);
            }
            throw RowLocator.IsLocatorName(name)
                ? SimulatedSqlException.OnlyBaseTableColumnsInTextPtr()
                : SimulatedSqlException.InvalidColumnName(name);
        }
        for (var k = 0; k < table.Columns.Length; k++)
        {
            if (table.Names.Equals(table.Columns[k].Name, name.Leaf))
                return Base(k);
        }
        return RowLocator.IsLocatorName(name) ? ReadTargetRowLocator(table, row, address, name)
            : GraphColumns.FindPseudoColumn(table.Columns, name) is var pseudo and >= 0 ? row[pseudo]
            : HeapColumn.FindKeyPseudoColumn(table.Columns, name) is var key and >= 0 ? row[key]
            : throw SimulatedSqlException.InvalidColumnName(name);

        SqlValue Base(int ordinal) => row[ordinal].IsNull && table.Columns[ordinal] is { Computed: not null, IsPersisted: false } ? EvaluateComputedColumn(table, row, ordinal, batch) : row[ordinal];
    }

    /// <summary>
    /// The WHERE of an <c>UPDATE</c> or <c>DELETE</c> of one table, asked of row
    /// after row as its walk meets them: it reads the columns it names off the
    /// row's bytes and no other, where a scan that decoded every row whole spent
    /// most of its time on rows it went on to pass over, their off-row values
    /// read with them. One belongs to one statement's run.
    /// </summary>
    private sealed class TargetRowTest
    {
        private readonly HeapTable table;
        private readonly View? view;
        private readonly BatchContext batch;
        private readonly BooleanExpression where;
        private readonly RuntimeContext runtime;

        // The names asked for and the table's column each is, -1 for one that is
        // none of them (a pseudo-column, a locator, a column a view derives), found by the string a name's node hands in every time.
        private (string Leaf, int Ordinal)[] names = [];

        private byte[] bytes = [];
        private (int Page, int Slot) address;
        private SqlValue[]? decoded;

        /// <summary>
        /// Whether nothing is asked of a row ahead of this, as a row filter or a
        /// view's own WHERE is, of the row decoded whole: one it fails is then
        /// never decoded.
        /// </summary>
        public readonly bool ComesFirst;

        private TargetRowTest(HeapTable table, View? view, BooleanExpression where, BatchContext batch)
        {
            this.ComesFirst = view?.VisibilityCheck is null && RowSecurity.For(batch, table)?.Filter is null;
            (this.table, this.view, this.batch, this.where) = (table, view, batch, where);
            this.runtime = new(this.Read, batch);
        }

        /// <summary>Null without a WHERE, and for a view or CTE that numbers or limits its rows, whose WHERE reads the rows it yields.</summary>
        public static TargetRowTest? For(HeapTable table, View? view, BooleanExpression? where, BatchContext batch) =>
            where is null || batch.IsSkipping || IsRowSelective(view)
                ? null
                : new(table, view, where, batch);

        public bool Passes(byte[] bytes, (int Page, int Slot) address)
        {
            (this.bytes, this.address, this.decoded) = (bytes, address, null);
            return this.where.Run(this.runtime) == true;
        }

        private SqlValue Read(MultiPartName name)
        {
            var ordinal = this.Find(name.Leaf);
            if (ordinal >= 0)
            {
                var stored = this.table.StorageOrdinals[ordinal];
                return stored >= 0
                    ? RowDecoder.DecodeColumn(this.table.StoredColumns, this.bytes, stored, this.table.Heap)
                    : EvaluateComputedColumn(this.table, this.decoded ??= DecodeFullRow(this.table, this.bytes), ordinal, this.batch);
            }
            var row = DecodeFullRow(this.table, this.bytes);
            EvaluateComputedColumns(this.table, row, this.batch);
            return ReadTargetRowColumn(this.batch, this.table, this.view, row, viewRow: null, this.address, name);
        }

        private int Find(string leaf)
        {
            foreach (var (known, at) in this.names)
            {
                if (ReferenceEquals(known, leaf))
                    return at;
            }
            var names = this.view?.Names ?? this.table.Names;
            var ordinal = this.view is null
                ? Array.FindIndex(this.table.Columns, column => names.Equals(column.Name, leaf))
                : Array.FindIndex(this.view.OutputColumns, column => names.Equals(column.Name, leaf)) is >= 0 and var output ? this.view.BaseColumnOrdinals[output] : -1;
            // A name some expression spells afresh for every row isn't kept.
            if (this.names.Length < 64)
                this.names = [.. this.names, (leaf, ordinal)];
            return ordinal;
        }
    }

    /// <summary>
    /// A <see cref="RowLocator"/> read of the target row the write is
    /// visiting — a <c>TEXTPTR</c> in its <c>SET</c> or <c>WHERE</c>, or the
    /// row's address.
    /// </summary>
    private static SqlValue ReadTargetRowLocator(HeapTable table, SqlValue[] row, (int Page, int Slot) address, MultiPartName name)
    {
        if (name.Leaf[0] == RowLocator.AddressMarker)
            return SqlValue.FromInt64(RowLocator.Pack(address));
        var leaf = name.Leaf[1..];
        for (var k = 0; k < table.Columns.Length; k++)
        {
            if (table.Names.Equals(table.Columns[k].Name, leaf))
                return LegacyTextPointer.For(table, k, address, row[k]);
        }
        throw SimulatedSqlException.InvalidColumnName(name.WithLeaf(leaf));
    }

    /// <summary>
    /// The shape half of whether a DML statement's plan may be cached: an
    /// <c>OUTPUT … INTO</c> target a plan can hold, nothing
    /// <see cref="BlocksDmlPlan"/> names (the client <c>OUTPUT</c> half of it
    /// only when rows go to the client), and a table target or a stored view
    /// written through to its one base table — its <c>OUTPUT</c> clause's view
    /// columns read through the executing batch — with no trigger on it or
    /// down its chain, since which way a write through a view
    /// routes is settled while parsing from its <c>INSTEAD OF</c> triggers'
    /// enabled state, which no schema change records.
    /// </summary>
    private static bool AdmitsDmlPlan(BatchContext batch, HeapTable table, View? view, OutputProjection? output) =>
        !batch.CurrentStatement.ReadsNestedWrite
        && (view is null || (view is { UnstoredBody: null, WrittenBody: null, PartitionedBase: null } && ReferenceEquals(view.BaseTable, table) && !ViewChainHasTrigger(batch, view)))
        && output is not { TargetBlocksDmlPlan: true }
        && !BlocksDmlPlan(batch, table, clientOutput: output is { HasTarget: false });

    /// <summary>
    /// Whether a DML trigger, enabled or not, is attached to
    /// <paramref name="view"/> or to a view down the chain of single sources
    /// its body reads.
    /// </summary>
    private static bool ViewChainHasTrigger(BatchContext batch, View view)
    {
        var level = view;
        for (var depth = 0; ; depth++)
        {
            if (TriggersAttachedTo(batch, level).Length != 0)
                return true;
            if (LevelSourceView(level) is not { } next)
                return false;
            // A chain deeper than the walk is taken as carrying one.
            if (depth == SimulatedDbConnection.MaxNestingLevel)
                return true;
            level = next;
        }
    }
}
