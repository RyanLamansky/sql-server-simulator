using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Executes a view body and yields its row bytes. Synthesizes a
    /// <see cref="SimulatedDbCommand"/> over <see cref="View.BodyText"/>,
    /// builds a child <see cref="BatchContext"/> sharing the caller's
    /// connection (so the body sees the same schemas / tables / temp tables
    /// / current transaction), and dispatches the body's SELECT through the
    /// regular <see cref="Selection.Parse"/> / <see cref="Selection.Execute"/>
    /// pair. Recursion (a view referencing another view, or a view
    /// referencing a TVF / scalar UDF that re-enters via FROM) counts
    /// against the shared <see cref="SimulatedDbConnection.NestingLevel"/>
    /// — exceeding 32 raises Msg 217.
    /// </summary>
    /// <param name="outerBatch">The batch whose statement referenced the view.</param>
    /// <param name="view">The view to execute.</param>
    /// <param name="columnCount">
    /// How many of the body's columns the reference reads — the count
    /// <see cref="BindViewColumns"/> settled. A body that has grown past it
    /// since CREATE has its extra trailing columns dropped from every row.
    /// </param>
    /// <param name="plan">Where the reference keeps the body from one run to the next.</param>
    /// <param name="pushedPredicates">
    /// WHERE conjunct templates the referencing statement pushed into this
    /// reference, applied to the body plan once it is parsed (a view's own
    /// projection isn't known before that). Null for an ordinary reference; a
    /// body whose shape can't take them keeps running unchanged.
    /// </param>
    /// <param name="systemTime">
    /// The <c>FOR SYSTEM_TIME</c> the reference applies to the body's
    /// system-versioned tables; null for an ordinary reference, whose body then
    /// inherits whatever <paramref name="outerBatch"/> carries — a view nested
    /// in a view read <c>FOR SYSTEM_TIME</c>.
    /// </param>
    /// <remarks>
    /// The body binds and runs in the view's own database, one row at a time,
    /// since the referencing statement consumes it lazily.
    /// </remarks>
    /// <param name="browseFlatten">
    /// Whether a browse statement flattens the body, which then carries its
    /// base tables' hidden browse columns after the recorded ones (see
    /// <see cref="ParserContext.BrowseFlatten"/>), counted in <paramref name="columnCount"/>.
    /// </param>
    /// <param name="rowNumberBounds">
    /// The row-number windows the referencing statement's WHERE pins on the
    /// reference's columns, offered in turn to a <c>ROW_NUMBER()</c> body once
    /// it is parsed; the first naming its row-number column bounds it. Null for
    /// an ordinary reference.
    /// </param>
    /// <param name="graphIdentity">Whether the body carries the graph table it reads through as hidden trailing columns.</param>
    /// <param name="carriesDeferredReads">Whether the body carries the columns its computed columns read as hidden trailing columns (see <see cref="ParserContext.CarriesDeferredReads"/>).</param>
    /// <param name="limit">The rows the referencing statement takes, which the body yields alone where it takes every pushed conjunct (see <see cref="Selection.LimitPushdown"/>).</param>
    /// <param name="readerDemand">
    /// The columns the referencing query reads (see <see cref="Selection.AcceptDemand"/>),
    /// the rest of which the body leaves uncomputed; null when it reads every column.
    /// </param>
    /// <param name="lockHints">The lock hints of the reference and of those it is itself read through, which join those of the tables the body reads.</param>
    internal IEnumerable<byte[]> InvokeView(
        BatchContext outerBatch,
        View view,
        int columnCount,
        InlinedBodyPlan plan,
        List<BooleanExpression>? pushedPredicates = null,
        InheritedSystemTime? systemTime = null,
        bool browseFlatten = false,
        List<Selection.RowNumberBound>? rowNumberBounds = null,
        bool graphIdentity = false,
        bool carriesDeferredReads = false,
        bool[]? readerDemand = null,
        Selection.TableHintInfo lockHints = default,
        BodyLimit? limit = null)
    {
        var connection = outerBatch.Connection;
        if (connection.NestingLevel >= SimulatedDbConnection.MaxNestingLevel)
            throw SimulatedSqlException.MaximumNestingLevelExceeded();
        var rows = InvokeViewCore(outerBatch, view, columnCount, plan, pushedPredicates, systemTime ?? outerBatch.InheritedSystemTime, browseFlatten, rowNumberBounds, graphIdentity, carriesDeferredReads, readerDemand, lockHints, limit);
        return ReferenceEquals(view.Schema.Database, connection.CurrentDatabase)
            ? rows
            : ModuleDatabaseScope.Enumerate(connection, view.Schema.Database, rows);
    }

    /// <summary>
    /// Refuses <paramref name="lockHints"/> on a reference to <paramref name="view"/>
    /// that conflict with a table's own beneath it (Msg 4138), as the batch
    /// compiles; any other error is the bind's or the run's to report.
    /// </summary>
    internal void CheckViewLockHints(BatchContext batch, View view, in Selection.TableHintInfo lockHints)
    {
        try
        {
#if DEBUG
            using var principalIndependent = PlanCacheCaptureAudit.SuspendPrincipalWatch();
#endif
            _ = ParseViewBodyPlan(batch, view, bindsOnly: true, lockHints: lockHints);
        }
        catch (Exception error) when (error is SimulatedSqlException { Number: not 4138, EndedLockWait: false } or NotSupportedException)
        {
        }
    }

    /// <summary>
    /// The columns a reference to <paramref name="view"/> reads, settled the
    /// way real binds one: the body is re-bound against the objects as they
    /// stand now, and its output maps onto the names recorded at CREATE <em>by
    /// position</em>. The names and their count stay the recorded ones; each
    /// column's type is whatever the re-bound body now projects there.
    /// </summary>
    /// <remarks>
    /// Only a <c>SELECT *</c> body over a table changed since CREATE can drift,
    /// and real's positional mapping is observable there (probed 2026-09-23):
    /// a column added to the first table of <c>SELECT * FROM t CROSS JOIN u</c>
    /// reads under <c>u</c>'s recorded column name; a dropped-and-recreated
    /// base table serves its new first column under the old name, typed as
    /// the new column; a body left with fewer columns than recorded names is
    /// Msg 4502. <c>sp_refreshview</c> is what re-records the names on real.
    /// A body that no longer binds — a missing object, column or qualifier,
    /// or an ad hoc <c>OPENROWSET</c> once <c>Ad Hoc Distributed Queries</c>
    /// is off — is that error followed by Msg 4413, while the referencing
    /// statement compiles; any other failure returns the recorded columns
    /// unchanged, so the body's own error surfaces at execution.
    /// <para>
    /// When a browse statement flattens the body (<c>browseFlatten</c>), the
    /// body comes back carrying its base tables' hidden browse columns, which
    /// the returned columns don't include — and so does a body asked to carry
    /// the graph table it reads through (<c>graphIdentity</c>), and so does
    /// one asked to carry the columns its computed columns read
    /// (<c>carriesDeferredReads</c>).
    /// </para>
    /// <para>
    /// The hints of the reference (<c>lockHints</c>) join those of the tables
    /// the body names, and are refused here where they conflict (Msg 4138). A
    /// statement that reads the view (<c>isRead</c>), rather than writing
    /// through it, locks those tables as it binds it.
    /// </para>
    /// </remarks>
    internal HeapColumn[] BindViewColumns(BatchContext outerBatch, View view, MultiPartName writtenName, out Selection? body, ForSystemTimeClause? systemTime = null, bool browseFlatten = false, bool graphIdentity = false, bool carriesDeferredReads = false, Selection.TableHintInfo lockHints = default, bool isRead = false)
    {
        body = null;
        if (outerBatch.Connection.BodiesBeingBound.Contains(view))
            throw SimulatedSqlException.ViewReferencesItself(writtenName.ToString());
        var version = Volatile.Read(ref this.SchemaVersion);
        Selection plan;
        // A FOR SYSTEM_TIME on the reference binds with the body, so a table
        // of it carrying its own is refused here (Msg 13590), and a body that
        // reads no system-versioned table at all is Msg 13544 naming the view
        // (probed 2026-10-04 against SQL Server 2025).
        var inherited = systemTime is { } clause ? new InheritedSystemTime(clause.Kind, null, null) : outerBatch.InheritedSystemTime;
        try
        {
#if DEBUG
            // What the bind reads off the body — its columns' types, masks and
            // reads — no principal changes, since any error but a missing
            // name leaves the recorded columns, and execution parses the body
            // again as the executing principal.
            using var principalIndependent = PlanCacheCaptureAudit.SuspendPrincipalWatch();
#endif
            plan = ParseViewBodyPlan(outerBatch, view, bindsOnly: true, inherited, browseFlatten, graphIdentity, carriesDeferredReads, lockHints, isRead && !outerBatch.RunsBoundBody, keepsNames: true);
        }
        catch (SimulatedSqlException error) when (error.Number is 207 or 208 or 4104 or 4429 or 4502 or 15281 or 13590)
        {
            throw SimulatedSqlException.FollowedByViewBindingFailure(error, writtenName, view.Name);
        }
        catch (Exception error) when (error is SimulatedSqlException { Number: not 4138, EndedLockWait: false } or NotSupportedException)
        {
            return view.OutputColumns;
        }
        if (systemTime is not null && inherited is { Applied: false })
            throw SimulatedSqlException.ForSystemTimeRequiresVersionedTable($"{view.Schema.Database.Name}.{view.Schema.Name}.{view.Name}", state: 1);

        body = plan;
        var columns = ReboundColumns(view.OutputColumns, plan, writtenName);
        // One bound for a browse, a graph's identity or another time stands for
        // none of the view's own binding, which the next reference sees to.
        if (view.BoundAt < version && inherited is null && !browseFlatten && !graphIdentity)
            BindForWrites(outerBatch, view, plan, version);
        return columns;
    }

    /// <summary>
    /// The columns a reference to a view or inline function reads, whose
    /// CREATE recorded <paramref name="recorded"/>, over its body as
    /// <paramref name="plan"/> binds it: the names recorded, over the body's
    /// columns by position.
    /// </summary>
    /// <exception cref="SimulatedSqlException">Msg 4502: the body has fewer columns than names were recorded.</exception>
    private static HeapColumn[] ReboundColumns(HeapColumn[] recorded, Selection plan, MultiPartName writtenName)
    {
        var bound = plan.Schema;
        if (bound.Length < recorded.Length)
            throw SimulatedSqlException.ViewHasMoreColumnNamesThanColumns(writtenName.ToString());

        var nullability = plan.ColumnNullability;
        // A column over a masked one masks as the body projects it, which
        // follows the base table as it stands now rather than at CREATE.
        var masks = plan.ColumnMasks;
        HeapColumn[]? rebound = null;
        for (var i = 0; i < recorded.Length; i++)
        {
            var mask = masks?[i];
            if (ReferenceEquals(bound[i], recorded[i].Type) && ReferenceEquals(mask, recorded[i].DerivedMask))
                continue;
            rebound ??= [.. recorded];
            var nullable = ReferenceEquals(bound[i], recorded[i].Type) ? recorded[i].Nullable : nullability is null || i >= nullability.Length || nullability[i];
            rebound[i] = new HeapColumn(recorded[i].Name, bound[i], maxLength: ReferenceEquals(bound[i], recorded[i].Type) ? recorded[i].MaxLength : null, nullable: nullable, spelledNumeric: recorded[i].SpelledNumeric)
            {
                AliasType = recorded[i].AliasType,
                IdentitySource = recorded[i].IdentitySource,
                PassesRowGuid = recorded[i].PassesRowGuid,
                DerivedMask = mask,
            };
        }
        return rebound ?? recorded;
    }

    /// <summary>
    /// Parses a view's stored body and returns its plan without executing it —
    /// the seam cursor planning uses to look through a view down to the base
    /// tables it reads. Mirrors <see cref="InvokeViewCore"/>'s child-batch
    /// setup (the CREATE-time <c>QUOTED_IDENTIFIER</c> swap, the shared nesting
    /// cap) but stops at parse.
    /// </summary>
    /// <remarks>
    /// Returns null rather than propagating when the body won't parse or bind:
    /// the caller then leaves the cursor STATIC, and the body's own error
    /// surfaces at OPEN through <see cref="InvokeViewCore"/> exactly as it did
    /// before the cursor asked. Declaring a cursor is not the place to report
    /// a broken view. The plan is the one the cursor's fetches run, so the
    /// parse takes the locks its reads want.
    /// </remarks>
    internal Selection? TryParseViewBodyPlan(BatchContext outerBatch, View view, in Selection.TableHintInfo lockHints)
    {
        try
        {
            return ParseViewBodyPlan(outerBatch, view, bindsOnly: false, lockHints: lockHints, declaresCursor: true);
        }
        catch (Exception error) when (error is SimulatedSqlException { EndedLockWait: false } or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// The propagating form of <see cref="TryParseViewBodyPlan"/>, used by
    /// DML through a view: the statement is about to write through the body,
    /// so a body that won't parse or bind is the statement's own error rather
    /// than something to fall back from. The statement-scoped locks the body's
    /// binding took pass to <paramref name="outerBatch"/>, held for the rest
    /// of its statement. A CTE's unstored view answers the body the statement
    /// parsed. While the batch only compiles the body binds alone, or it would
    /// wait for its tables before the <c>LOCK_TIMEOUT</c> of its own batch is set.
    /// </summary>
    internal Selection ParseViewBodyPlan(BatchContext outerBatch, View view) =>
        view.WrittenBody ?? view.UnstoredBody ?? ParseViewBodyPlan(outerBatch, view, bindsOnly: false);

    private Selection ParseViewBodyPlan(BatchContext outerBatch, View view, bool bindsOnly, InheritedSystemTime? systemTime = null, bool browseFlatten = false, bool graphIdentity = false, bool carriesDeferredReads = false, Selection.TableHintInfo lockHints = default, bool locksForOuter = false, bool declaresCursor = false, bool keepsNames = false)
    {
        var connection = outerBatch.Connection;
        if (connection.NestingLevel >= SimulatedDbConnection.MaxNestingLevel)
            throw SimulatedSqlException.MaximumNestingLevelExceeded();

        using var bodyCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // view.BodyText is the view's pre-validated stored body, not external input
        bodyCommand.CommandText = view.BodyText;
#pragma warning restore CA2100
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        // The body binds in the view's own database.
        var moduleScope = ModuleDatabaseScope.Enter(connection, view.Schema.Database, bindsIdentity: false);
        // The captured settings go on before the child batch exists, since
        // it reads QUOTED_IDENTIFIER as it is built.
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        connection.QuotedIdentifiers = view.UsesQuotedIdentifier;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.AnsiNulls = view.UsesAnsiNulls;
        var innerBatch = new BatchContext(bodyCommand, variables, new UdfFrame(SqlType.Int32)) { SuppressDiagnosticsResolution = true, BindsModuleDefinition = true, BindsOnly = bindsOnly || outerBatch.IsSkipping, CursorTables = declaresCursor ? outerBatch.CursorTables ?? [] : null, BoundFor = locksForOuter ? outerBatch : null, InlinedCalls = outerBatch.InlinedCalls, InheritedSystemTime = systemTime, ModuleSchema = view.Schema, LineOffset = view.BodyLineOffset, InheritedLockHints = lockHints };
        innerBatch.AdoptStatementFreezeFrom(outerBatch);
        innerBatch.InheritCallerTriggerFrame(outerBatch);
        innerBatch.ReadForWriteOf(outerBatch);
        connection.NestingLevel++;
        connection.InlinedBodyDepth++;
        connection.BodiesBeingBound.Add(view);
        try
        {
            var parser = innerBatch.Parser;
            parser.MoveNextRequired();
            parser.BrowseFlatten = browseFlatten;
            parser.GraphIdentityPassthrough = graphIdentity;
            parser.CarriesDeferredReads = parser.InCarryingBody = carriesDeferredReads;
            // A write runs this parse, where a read parses the body again.
            parser.Recursion = RecursionLimit.OfTheWrite;
            var body = ParseBodyQuery(parser, position: QueryPosition.Inlined);
            // A join hint in the body warns as the referencing statement compiles.
            outerBatch.Parser.JoinOrderEnforced |= parser.JoinOrderEnforced;
            return body;
        }
        finally
        {
            connection.NestingLevel--;
            connection.InlinedBodyDepth--;
            connection.BodiesBeingBound.RemoveAt(connection.BodiesBeingBound.Count - 1);
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            // The body's batch is never dispatched, so nothing else releases
            // what it took: either now, or — for a reference's binding, or a
            // write about to run through the body — with the outer statement,
            // which owns them from here.
            if (bindsOnly && !keepsNames)
                innerBatch.ReleaseStatementSchemaLocks();
            else
                outerBatch.AdoptStatementLocks(innerBatch);
            moduleScope.Exit();
        }
    }

    private IEnumerable<byte[]> InvokeViewCore(
        BatchContext outerBatch,
        View view,
        int columnCount,
        InlinedBodyPlan plan,
        List<BooleanExpression>? pushedPredicates,
        InheritedSystemTime? systemTime,
        bool browseFlatten,
        List<Selection.RowNumberBound>? rowNumberBounds,
        bool graphIdentity,
        bool carriesDeferredReads,
        bool[]? readerDemand,
        Selection.TableHintInfo lockHints,
        BodyLimit? limit)
    {
        var connection = outerBatch.Connection;
        using var bodyCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // view.BodyText is the view's pre-validated stored body, not external input
        bodyCommand.CommandText = view.BodyText;
#pragma warning restore CA2100

        // Views have no parameters. The empty variables dict + dummy UdfFrame
        // keep the BatchContext signature uniform with scalar UDF / inline
        // TVF invocation — the body's RETURN <value> form is parse-time-
        // rejected here because UdfFrame is set, but that's harmless since
        // a view body is a plain SELECT with no RETURN.
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        var dummyFrame = new UdfFrame(SqlType.Int32);
        // The body parses under the QUOTED_IDENTIFIER captured at CREATE, not
        // the caller's. Swapping the session flag (rather than seeding the
        // child parser) is what carries it to everything else that reads the
        // connection — dynamic SQL, the plan-cache key, the Msg 1934 gates.
        // Restored in the finally below; see docs/grammar.md.
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        connection.QuotedIdentifiers = view.UsesQuotedIdentifier;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.AnsiNulls = view.UsesAnsiNulls;
        // Body errors attribute to the outer statement that referenced the view
        // (probe-confirmed: real reports the outer SELECT's line, no procedure).
        var innerBatch = new BatchContext(bodyCommand, variables, dummyFrame) { SuppressDiagnosticsResolution = true, RunsBoundBody = true, InheritedSystemTime = systemTime, ModuleSchema = view.Schema, InheritedLockHints = lockHints, InheritedRecursion = RecursionLimit.For(outerBatch, plan.Recursion) };
        // The body is part of the referencing statement, not a statement of its
        // own, so its current-time calls read that statement's freeze.
        innerBatch.AdoptStatementFreezeFrom(outerBatch);
        innerBatch.InheritCallerTriggerFrame(outerBatch);
        innerBatch.ReadForWriteOf(outerBatch);
        connection.NestingLevel++;
        connection.InlinedBodyDepth++;
        try
        {
            var parser = innerBatch.Parser;
            parser.MoveNextRequired();
            parser.BrowseFlatten = browseFlatten;
            parser.GraphIdentityPassthrough = graphIdentity;
            parser.CarriesDeferredReads = parser.InCarryingBody = carriesDeferredReads;
            // The columns the reference's query never reads go uncomputed —
            // before the pushdowns below, whose plans read the same select
            // list. A system time binds as the value one run gave it.
            var bodySelection = this.InlinedBody(
                innerBatch, systemTime is null ? plan : new InlinedBodyPlan(), readerDemand, static parser => ParseBodyQuery(parser, position: QueryPosition.Inlined));
            // A view body is inlined into the referencing statement, so its
            // reads reach no ordinary check site — and a same-database one
            // sharing the view's owner is chained anyway. What isn't chained is
            // a read into another database (DB_CHAINING off breaks the chain at
            // that boundary) or of an object with another owner: the caller
            // needs its own rights there (probe-confirmed).
            PermissionEnforcement.CheckModuleBodyReads(outerBatch, view, view.Schema.Database, bodySelection);
            if (outerBatch.WrittenSourceOf(view) is { } writtenPlace)
                innerBatch.WrittenSource = bodySelection.UpdatabilityProfile!.Sources[writtenPlace];
            // A referencing statement's pushed WHERE conjuncts land here, after
            // the body bound (so its own errors report as they always did) and
            // after the permission check (which reads the body as written). A
            // body whose shape can't take them declines and runs unchanged; the
            // conjuncts are still applied by the referencing statement either
            // way, so this only ever narrows what the body produces.
            var pushed = pushedPredicates is null ? null : bodySelection.PredicatePushdown?.Invoke(pushedPredicates);
            // The page is the body's only if the body took every test.
            if (limit is not null && (pushed is not null || pushedPredicates is null))
                pushed = (pushed ?? bodySelection).LimitPushdown?.Invoke(limit) ?? pushed;
            var effective = pushed ?? bodySelection;
            // A row-number bound reaches the body the same way: a ROW_NUMBER()
            // body takes the bound written against the column it projects the
            // row number at, which the reference reads at the same position.
            if (rowNumberBounds is not null && effective.RowNumberBoundPushdown is { } bindRowNumber)
            {
                foreach (var bound in rowNumberBounds)
                {
                    if (bound.Ordinal < columnCount && bindRowNumber(bound) is { } bounded)
                    {
                        effective = bounded;
                        WindowStrategyDiagnostics.Sink?.Add($"RowNumberBound({view.Name},{bound.Lower}..{bound.Upper})");
                        break;
                    }
                }
            }
            // A level over a partitioned view a write reads for one member
            // reads only that member's branch, in the view's own types.
            Selection? memberBranch = null;
            if (outerBatch.PartitionedMemberRun is { } memberRun)
            {
                if (ReferenceEquals(memberRun.Partitioned, view))
                    memberBranch = bodySelection.UnionAllBranches![memberRun.Member];
                else
                    innerBatch.PartitionedMemberRun = memberRun;
            }
            // A plan drained for its rows' base addresses reading this view
            // asks for the address behind each view row, which the
            // re-encoding below would lose: the body then runs carrying the
            // address of its own first source's row, and each encoded row
            // is recorded against it.
            if (outerBatch.RowAddressProbe is not null && outerBatch.CurrentStatement.RowAddresses is { } outerAddresses)
            {
                var bodySchema = effective.Schema;
                var width = Math.Min(columnCount, bodySchema.Length);
                var leadingSchema = width == bodySchema.Length ? bodySchema : bodySchema[..width];
                foreach (var values in (memberBranch ?? effective).ExecuteWithRowAddresses(innerBatch))
                {
                    if (memberBranch is not null)
                    {
                        for (var i = 0; i < width; i++)
                        {
                            var type = leadingSchema[i];
                            if (values[i].Type != type)
                                values[i] = values[i].IsNull ? SqlValue.Null(type) : values[i].CoerceTo(type);
                        }
                    }
                    var bytes = RowEncoder.EncodeRow(leadingSchema, values.AsSpan(0, width));
                    if (values.Length > bodySchema.Length && !values[bodySchema.Length].IsNull)
                    {
                        var (page, slot) = RowLocator.Unpack(values[bodySchema.Length].AsInt64);
                        outerAddresses.Record(bytes, page, slot);
                    }
                    yield return bytes;
                }
                yield break;
            }
            foreach (var rowBytes in LeadingColumns(effective.Execute(innerBatch, outerResolver: null), columnCount))
                yield return rowBytes;
        }
        finally
        {
            connection.NestingLevel--;
            connection.InlinedBodyDepth--;
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            // The body's Sch-S / IS holds are recorded against this inner
            // batch, which the dispatch loop never sees — so without this the
            // referencing statement's own release leaves them behind and they
            // outlive the connection entirely.
            innerBatch.ReleaseStatementSchemaLocks();
            outerBatch.CurrentStatement.TakeNoticesOf(innerBatch.CurrentStatement);
        }
    }

    /// <summary>The rows of a view's or inline function's body, of which a reference reads the <paramref name="columnCount"/> leading columns CREATE recorded names for when the body has grown since.</summary>
    private static IEnumerable<byte[]> LeadingColumns(SimulatedSqlResultSet body, int columnCount)
    {
        return body.Schema.Length > columnCount ? Cut(body, columnCount) : body.RowBytes;

        static IEnumerable<byte[]> Cut(SimulatedSqlResultSet body, int columnCount)
        {
            var leading = body.Schema[..columnCount];
            foreach (var values in body.RowValues)
                yield return RowEncoder.EncodeRow(leading, values.AsSpan(0, columnCount));
        }
    }
}
