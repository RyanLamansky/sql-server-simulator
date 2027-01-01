using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Detects an <c>&lt;qualifier&gt;.*</c> star reference at the current
    /// cursor position. When present, leaves the cursor on the <c>*</c>
    /// operator (caller appends the expansion then calls
    /// <see cref="ParserContext.MoveNextOptional"/>) and returns the
    /// qualifier name. When absent (the cursor sees a regular expression
    /// or a qualified non-star reference), restores to the original
    /// position and returns <see langword="false"/> so the caller can
    /// fall through to <see cref="Expression.Parse"/>.
    /// </summary>
    /// <remarks>
    /// Probe-confirmed against SQL Server 2025 (2026-05-13): <c>INSERTED.*</c>
    /// expands to every column of the destination table in storage order
    /// (including identity / computed / default-bearing columns); <c>DELETED.*</c>
    /// is the same shape; in MERGE OUTPUT the source-alias <c>s.*</c>
    /// expands to the source's projected columns. Each expanded column
    /// takes the underlying column's leaf name (not the qualified form).
    /// <c>foo.* AS alias</c> isn't a valid shape — real SQL Server raises
    /// Msg 102 ("Incorrect syntax near 'alias'"); the simulator inherits
    /// that since star expansion advances past <c>*</c> and the parser
    /// loop's alias-check sees the next token as either <c>,</c> or
    /// statement-boundary, never a bare Name.
    /// </remarks>
    private static bool TryDetectStarReference(ParserContext context, out string qualifier)
    {
        qualifier = string.Empty;
        if (context.Token is not Name namedToken)
            return false;
        var name = namedToken.Value;
        var checkpoint = context.SaveCheckpoint();
        if (!context.MoveNext() || context.Token is not Operator { Character: '.' })
        {
            context.RestoreCheckpoint(checkpoint);
            return false;
        }
        if (!context.MoveNext() || context.Token is not Operator { Character: '*' })
        {
            context.RestoreCheckpoint(checkpoint);
            return false;
        }
        qualifier = name;
        return true;
    }

    /// <summary>
    /// Appends one synthesized <see cref="Reference"/> per column in
    /// <paramref name="columnNames"/> qualified by
    /// <paramref name="qualifier"/>. Used by all three OUTPUT parsers
    /// (mutation / insert / merge) for <c>INSERTED.* / DELETED.* /
    /// &lt;source&gt;.*</c> expansion. The qualified Reference resolves
    /// through the same per-row resolver that handles regular
    /// <c>INSERTED.col</c> refs — no separate runtime path.
    /// </summary>
    private static void AppendStarExpansion(
        string qualifier,
        string[] columnNames,
        List<Expression> expressions,
        List<string> names)
    {
        for (var i = 0; i < columnNames.Length; i++)
        {
            expressions.Add(new Reference(qualifier, columnNames[i]));
            names.Add(columnNames[i]);
        }
    }

    /// <summary>
    /// OUTPUT-clause parser for UPDATE / DELETE. Supports literal /
    /// parameter expressions, <c>INSERTED.&lt;col&gt;</c> /
    /// <c>DELETED.&lt;col&gt;</c> column references and their star forms,
    /// and the columns of a joined write's other sources
    /// (<paramref name="partners"/>).
    /// <paramref name="allowInserted"/> and <paramref name="allowDeleted"/>
    /// gate which qualifier the call site permits — UPDATE allows both;
    /// DELETE allows only DELETED (INSERTED.col on DELETE is rejected at
    /// parse time with Msg 4104, matching the probed real-server
    /// behavior). The returned <see cref="OutputProjection"/> is
    /// re-runnable once per affected row.
    /// </summary>
    /// <remarks>
    /// On entry the cursor sits at the first lookahead token after the
    /// preceding clause (SET assignments for UPDATE; the table-name slot
    /// for DELETE). The schema resolves at parse time with a type-only
    /// resolver that mirrors the run-time resolver — bare column refs
    /// (<c>name.Count == 1</c>) raise Msg 207
    /// (<c>"Invalid column name 'X'."</c>); qualifiers other than
    /// INSERTED / DELETED and a partner's raise Msg 4104, as INSERTED on a
    /// DELETE does, star form included (Msg 207 stays for the bare-name
    /// case to match SQL Server's probe-confirmed shape).
    /// </remarks>
    private static OutputProjection? TryParseOutputClauseForMutation(
        ParserContext context,
        HeapTable table,
        bool allowInserted,
        bool allowDeleted,
        ViewOutputShape? view = null,
        OutputProjection? logged = null,
        OutputPartnerScope? partners = null)
    {
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Output })
            return null;

        // An OUTPUT clause rejects NEXT VALUE FOR (Msg 11720), one of the
        // clauses real names in that message.
        using var rejection = context.EnterNextValueForScope(NextValueForScope.Clause);
        context.Batch.BindErrors?.EnterClause(context.Token, BindClause.Output);
        return ParseOutputClauseBody(context, table, allowInserted, allowDeleted, view, logged, partners);
    }

    /// <summary>
    /// The <c>FROM</c> clause of a joined <c>UPDATE</c> / <c>DELETE</c> as its
    /// <c>OUTPUT</c> clause binds against it: a column of any source but the
    /// target, named through its qualifier, is the value the row the target
    /// row was written with — the first partner, as the <c>SET</c> values
    /// read — and a source's <c>*</c> expands to its columns; the target's own
    /// name or alias is Msg 4104 and an unqualified name Msg 207 as anywhere
    /// in the clause (probed 2026-10-01 against SQL Server 2025).
    /// <paramref name="targetIndex"/> is -1 for a target the clause doesn't
    /// introduce.
    /// </summary>
    private sealed class OutputPartnerScope(IReadOnlyList<FromSource> sources, int targetIndex)
    {
        /// <summary>The source <paramref name="qualifier"/> names other than the target, or -1.</summary>
        public int SourceNamed(Collation collation, string qualifier)
        {
            for (var s = 0; s < sources.Count; s++)
            {
                if (s != targetIndex && sources[s].Qualifier is { } named && collation.Equals(named, qualifier))
                    return s;
            }
            return -1;
        }

        public FromSource this[int index] => sources[index];
    }

    /// <summary>
    /// The partner row each written row of a joined <c>UPDATE</c> /
    /// <c>DELETE</c> took its values from, by the written row's address, over
    /// the sources the statement enumerated — what an <c>OUTPUT</c> clause
    /// reading those sources reads (see <see cref="OutputPartnerScope"/>).
    /// </summary>
    private sealed class OutputPartnerRows(FromSource[] sources)
    {
        public readonly FromSource[] Sources = sources;

        public readonly Dictionary<(int Page, int Slot), byte[]?[]> Tuples = [];

        /// <summary>Notes <paramref name="tuple"/>, which the join reuses, as the row at <paramref name="address"/>'s partners.</summary>
        public void Note((int Page, int Slot) address, byte[]?[] tuple) => this.Tuples[address] = (byte[]?[])tuple.Clone();

        /// <summary>The noted partners of the row at (<paramref name="page"/>, <paramref name="slot"/>), or null.</summary>
        public (FromSource[] Sources, byte[]?[] Tuple)? For(int page, int slot) =>
            this.Tuples.TryGetValue((page, slot), out var tuple) ? (this.Sources, tuple) : null;
    }

    /// <summary>Body of <see cref="TryParseOutputClauseForMutation"/>.</summary>
    private static OutputProjection? ParseOutputClauseBody(
        ParserContext context,
        HeapTable table,
        bool allowInserted,
        bool allowDeleted,
        ViewOutputShape? view,
        OutputProjection? logged,
        OutputPartnerScope? partners)
    {
        var collation = context.Batch.CurrentDatabase.Collation;
        var pseudoTables = PseudoTableNames(context.Batch, table);
        var readsPartners = false;
        var columns = view?.Columns ?? table.Columns;
        var expressions = new List<Expression>();
        var names = new List<string>();
        // A spatial column's property (`inserted.loc.STSrid`) tells itself
        // apart from a three-part column name by the pseudo-tables' types.
        var enclosing = context.OuterTypeResolver;
        SqlType PseudoColumnType(MultiPartName reference) =>
            reference.Count == 2 && BuiltInToken.EqualsAny(reference.ImmediateQualifier, "INSERTED", "DELETED")
                && Array.Find(columns, column => reference.LeafNames(column.Name, pseudoTables)) is { } column
                ? column.Type
                : enclosing is not null ? enclosing(reference) : throw SimulatedSqlException.InvalidColumnName(reference);
        using var pseudoColumns = ParserScope.Enter(ref context.OuterTypeResolver, PseudoColumnType);
        do
        {
            context.MoveNextRequired();
            if (TryDetectStarReference(context, out var starQualifier))
            {
                var insertedRef = BuiltInToken.Equals(starQualifier, "INSERTED");
                var deletedRef = BuiltInToken.Equals(starQualifier, "DELETED");
                if (!insertedRef && !deletedRef && partners?.SourceNamed(collation, starQualifier) is >= 0 and var partner)
                {
                    readsPartners = true;
                    AppendStarExpansion(starQualifier, partners[partner].ColumnNames, expressions, names);
                    context.MoveNextOptional();
                    continue;
                }
                if ((insertedRef && !allowInserted) || (deletedRef && !allowDeleted) || (!insertedRef && !deletedRef))
                    throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound($"{starQualifier}.*");
                var columnNameList = new string[columns.Length];
                for (var i = 0; i < columns.Length; i++)
                    columnNameList[i] = columns[i].Name;
                AppendStarExpansion(starQualifier, columnNameList, expressions, names);
                context.MoveNextOptional();
                continue;
            }
            var expr = ParseOutputItem(context);
            GraphColumns.BindPseudoReferences(expr, columns);
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.As }:
                    expr = Expression.AssignName(expr, context.GetNextRequired<Name>());
                    context.MoveNextOptional();
                    break;
                case Name aliasName when aliasName is not UnquotedString { IsLabelDeclaration: true }:
                    expr = Expression.AssignName(expr, aliasName);
                    context.MoveNextOptional();
                    break;
            }
            expressions.Add(expr);
            names.Add(expr.Name);
        } while (context.Token is Operator { Character: ',' });

        var outputTarget = TryParseOutputIntoTarget(context, expressions.Count, table.Name, logged);

        SqlType ResolveOutputType(MultiPartName reference)
        {
            if (reference.Count == 1)
                throw SimulatedSqlException.InvalidColumnName(reference);

            var insertedRef = BuiltInToken.Equals(reference.ImmediateQualifier, "INSERTED");
            var deletedRef = BuiltInToken.Equals(reference.ImmediateQualifier, "DELETED");

            if (!insertedRef && !deletedRef && reference.Count == 2 && partners?.SourceNamed(collation, reference.ImmediateQualifier!) is >= 0 and var partner)
            {
                readsPartners = true;
                var source = partners[partner];
                var column = reference.IsExact ? Array.IndexOf(source.ColumnNames, reference.Leaf) : Array.FindIndex(source.ColumnNames, name => MultiPartName.Same(source.ColumnNaming, name, reference.Leaf));
                return column >= 0 ? source.Columns[column].Type : throw SimulatedSqlException.InvalidColumnName(new MultiPartName(reference.Leaf));
            }
            // A pseudo-table's name followed by an empty part reads as its
            // column named by the empty part (probed 2026-10-21 against SQL
            // Server 2025: `OUTPUT deleted..id` is Msg 207 on '').
            if (reference.Count >= 3 && reference[1].Length == 0 && BuiltInToken.EqualsAny(reference[0], "INSERTED", "DELETED"))
                throw SimulatedSqlException.InvalidColumnName("");
            if (insertedRef && !allowInserted)
                throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(reference.ToString());
            if (deletedRef && !allowDeleted)
                throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(reference.ToString());
            if (!insertedRef && !deletedRef)
                throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(reference.ToString());

            for (var i = 0; i < columns.Length; i++)
            {
                if (reference.LeafNames(columns[i].Name, pseudoTables))
                {
                    if (view is null)
                        RejectDataAccessingComputedColumn(context.Batch, columns[i], insertedRef ? "inserted" : "deleted");
                    return view?.Admit(i, insertedRef) ?? columns[i].Type;
                }
            }
            // A pseudo-table's unknown column is Msg 207 on the leaf (probed
            // 2026-09-24 against SQL Server 2025).
            throw SimulatedSqlException.InvalidColumnName(new MultiPartName(reference.Leaf));
        }

        var schema = new SqlType[expressions.Count];
        try
        {
            for (var i = 0; i < expressions.Count; i++)
            {
                schema[i] = expressions[i].GetSqlType(context.Batch, ResolveOutputType);
                RefuseDataAccessInOutput(expressions[i]);
            }
        }
        catch (SimulatedSqlException error) when (view?.Refusals is { Count: > 0 } refusals)
        {
            refusals.Add(error);
        }
        view?.ThrowRefusals();
        outputTarget?.RequireAssignable(expressions, schema, context.Batch);

        var projection = NoteClientOutput(context.Batch, new OutputProjection([.. expressions], [.. names], schema, table, source: null, context.Batch, outputTarget, view: view, logged: logged)
        {
            ReadsPartners = readsPartners || logged?.ReadsPartners == true,
            Nullability = outputTarget is null
                ? InferOutputNullability(context.Batch, expressions, name =>
                    !BuiltInToken.EqualsAny(name.ImmediateQualifier, "INSERTED", "DELETED") || PseudoColumnIsNullable(pseudoTables, columns, name), ResolveOutputType)
                : null,
            WireFlags = outputTarget is not null ? null : OutputCharacters(expressions, pseudoTables, columns, isView: view is not null, name =>
                partners?.SourceNamed(collation, name.ImmediateQualifier ?? "") is >= 0 and var partner
                    && Array.FindIndex(partners[partner].ColumnNames, column => MultiPartName.Same(partners[partner].ColumnNaming, column, name.Leaf)) is >= 0 and var ordinal
                    ? Selection.SourceColumnWireFlags(partners[partner], ordinal, catalog: false)
                    : ColumnCharacter.UpdatableUnknown),
        });
        return IsClientOutputAfterInto(context, projection)
            ? TryParseOutputClauseForMutation(context, table, allowInserted, allowDeleted, view, logged: projection, partners)
            : projection;
    }

    /// <summary><see cref="OutputProjection.WireFlags"/>, <paramref name="partner"/> answering for a joined source's column.</summary>
    private static byte[] OutputCharacters(List<Expression> expressions, Collation pseudoTables, HeapColumn[] columns, bool isView, Func<MultiPartName, byte>? partner = null)
    {
        var characters = new byte[expressions.Count];
        for (var i = 0; i < characters.Length; i++)
        {
            var expression = expressions[i];
            while (expression is NamedExpression or Parenthesized)
                expression = expression is NamedExpression named ? named.Inner : ((Parenthesized)expression).Wrapped;
            characters[i] = expression switch
            {
                MergeActionReference => ColumnCharacter.Derived,
                Reference { ReferencedName: var name } when !BuiltInToken.EqualsAny(name.ImmediateQualifier, "INSERTED", "DELETED") => partner?.Invoke(name) ?? ColumnCharacter.UpdatableUnknown,
                Reference { ReferencedName: var name } when Array.Find(columns, column => name.LeafNames(column.Name, pseudoTables)) is { } column =>
                    isView ? ColumnCharacter.AsCatalogColumn(column.IdentitySource is null ? Selection.CharacterOf(column) : ColumnCharacter.Identity) : Selection.CharacterOf(column),
                Reference => ColumnCharacter.UpdatableUnknown,
                _ => ColumnCharacter.Computed,
            };
        }
        return characters;
    }

    /// <summary>
    /// Whether a client-bound <c>OUTPUT</c> clause follows an <c>OUTPUT … INTO</c>
    /// one, which real accepts in that order only: the statement writes the
    /// target and returns the second clause's rows (probed 2026-10-01 against
    /// SQL Server 2025 for all four verbs). The reverse order reads the second
    /// <c>OUTPUT</c> as the first clause's column alias, so it is the syntax
    /// error at the token after it, and a second <c>INTO</c> is Msg 156 at that
    /// keyword (see <see cref="TryParseOutputIntoTarget"/>).
    /// </summary>
    private static bool IsClientOutputAfterInto(ParserContext context, OutputProjection projection) =>
        projection.HasTarget && context.Token is UnquotedString { ContextualKeyword: ContextualKeyword.Output };

    /// <summary>Parses one <c>OUTPUT</c> item, where a subquery is Msg 10705 and an aggregate Msg 158.</summary>
    private static Expression ParseOutputItem(ParserContext context)
    {
        using var outputItem = ParserScope.Enter(ref context.InOutputItem, true);
        var aggregates = new List<AggregateExpression>();
        Expression parsed;
        using (ParserScope.Enter(ref context.AggregateCollector, aggregates))
            parsed = Expression.Parse(context);
        Selection.RefuseClauseAggregates(context.Batch, aggregates, static () => SimulatedSqlException.AggregateInOutputClause());
        return parsed;
    }

    /// <summary>
    /// Refuses an <c>OUTPUT</c> item calling a function that may read data
    /// (Msg 345): one not schema-bound, or bound to a body that reaches a table.
    /// </summary>
    private static void RefuseDataAccessInOutput(Expression item)
    {
        Schemas.ScalarFunction? reading = null;
        item.Walk(ref reading, static (node, _, ref reading) =>
        {
            if (node is Parser.Expressions.UserFunctionCall { Function: var called }
                && (!called.IsSchemaBound || Schemas.SchemaBinding.ReadsUserData(called.Schema.Database, called)))
            {
                reading = called;
            }
            return reading is null;
        });
        if (reading is not null)
            throw SimulatedSqlException.DataAccessInOutputClause($"{reading.Schema.Name}.{reading.Name}");
    }

    /// <summary>
    /// Renders the OUTPUT target's name for Msg 8101: schema-qualified for a
    /// regular table, bare for a <c>#temp</c> or <c>@table</c> variable (which
    /// have no schema), matching what real puts in the message slot.
    /// </summary>
    private static string QualifiedOutputTargetName(MultiPartName written, HeapTable table) =>
        table.IsTableVariable || table.Name.StartsWith('#')
            ? table.Name
            : $"{(written.Count > 1 ? written.ImmediateQualifier : Database.DefaultSchemaName)}.{table.Name}";

    /// <summary>
    /// Parses an optional <c>INTO &lt;target&gt; [(col_list)]</c> suffix on an
    /// OUTPUT clause. Returns <see langword="null"/> when no INTO keyword is
    /// present. The target can be either a table variable (<c>@t</c>) or a
    /// regular heap table — probe-confirmed against SQL Server 2025
    /// (2026-05-12) that both shapes accept the same column-mapping rules.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Column mapping resolves at parse time: with no column list, projection
    /// column i maps to the target's i-th <em>non-identity</em> column, so the
    /// projection count must equal that narrower count — fewer is Msg 213,
    /// more would have to write the identity column and is Msg 8101
    /// (probe-confirmed matrix: a target of identity + N plain columns accepts
    /// exactly N). With a column list, projection column i maps to the target
    /// column whose name matches list[i], and naming the identity column is
    /// Msg 544 — which <c>SET IDENTITY_INSERT</c> on the target does not
    /// unlock.
    /// </para>
    /// <para>
    /// Probe-confirmed: a table variable must already be declared (Msg 1087
    /// otherwise); regular table targets surface Msg 208; the projection count
    /// must match a column list's — Msg 121 when it has more items, Msg 120
    /// when fewer (probed 2026-09-26 against SQL Server 2025); columns named in
    /// the list must exist in the target (Msg 207). Target columns not
    /// covered by the projection receive their column-level
    /// <c>DEFAULT</c> (or NULL when none is declared) — see
    /// <see cref="OutputTarget.Append"/>.
    /// </para>
    /// </remarks>
    /// <param name="context">Parser state, positioned after the clause's projection list.</param>
    /// <param name="projectionColumnCount">How many columns the clause projects.</param>
    /// <param name="mutationTargetName">The DML statement's own target, which Msg 544 names.</param>
    /// <param name="logged">
    /// The <c>OUTPUT … INTO</c> clause this one follows, if any: only one clause
    /// may write a target, so an <c>INTO</c> here is the syntax error at it.
    /// </param>
    private static OutputTarget? TryParseOutputIntoTarget(ParserContext context, int projectionColumnCount, string mutationTargetName, OutputProjection? logged)
    {
        if (context.Token is not ReservedKeyword { Keyword: Keyword.Into })
            return null;
        if (logged is not null)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();

        // Accept both @t (table variable) and regular heap-table targets. The
        // resolver's failure mode differs by leaf prefix: @t -> Msg 1087
        // ("must declare the table variable"), regular -> Msg 208 ("invalid
        // object name") — same convention the DML routing uses.
        var targetName = BatchContext.ParseObjectName(context, acceptTableVariable: true);
        var enteredSessionScoped = context.Batch.HasSessionScopedReference;
        var enteredBindings = context.Batch.StatementTempTables?.Count ?? 0;
        if (!context.Batch.TryResolveTable(targetName, out var targetTable))
        {
            throw BatchContext.IsTableVariableName(targetName)
                ? SimulatedSqlException.MustDeclareTableVariable(targetName.Leaf)
                : context.Batch.TryResolveView(targetName, out _) || context.CteBindings?.ContainsKey(targetName.Leaf) == true
                ? SimulatedSqlException.OutputIntoViewTarget(targetName.ToString())
                : SimulatedSqlException.InvalidObjectName(targetName);
        }
        RejectHistoryWrite(targetTable, context.Batch, "INSERT");
        RejectRestrictedOutputIntoTarget(context.Batch, targetTable, targetName.ToString());
        // An INSERT's lock on its table, which the statement takes though it
        // writes no row (probed 2026-12-27 against SQL Server 2025).
        _ = context.Batch.AcquireDataLockIfApplicable(targetTable, default, isWrite: true, readsRows: false);
        // A table variable the batch declares is found again by name in each
        // batch that runs the statement (see OutputTarget), so naming one leaves
        // the statement's plan shareable; a parameter's rows are another matter.
        var declaredTableVariable = targetTable is { IsTableVariable: true, IsTableValuedParameter: false };
        if (declaredTableVariable)
        {
            context.Batch.HasSessionScopedReference = enteredSessionScoped;
            if (context.Batch.StatementTempTables is { } bound && bound.Count > enteredBindings)
                bound.RemoveRange(enteredBindings, bound.Count - enteredBindings);
        }
        context.MoveNextOptional();

        int[] columnOrdinals;
        if (context.Token is Operator { Character: '(' })
        {
            var ordinals = new List<int>();
            do
            {
                var columnNameTok = ReadListedColumn(context, out _);
                var matched = -1;
                for (var i = 0; i < targetTable.Columns.Length; i++)
                {
                    if (targetTable.Names.Equals(targetTable.Columns[i].Name, columnNameTok.Value))
                    {
                        matched = i;
                        break;
                    }
                }
                if (matched < 0)
                    throw SimulatedSqlException.InvalidColumnName(new MultiPartName(columnNameTok.Value));
                if (targetTable.Columns[matched] is { Computed: not null, IsColumnSet: false })
                    throw SimulatedSqlException.ColumnCannotBeModified(targetTable.Columns[matched].Name);
                if (ordinals.Contains(matched))
                    throw SimulatedSqlException.ColumnAssignedMoreThanOnce(targetTable.Columns[matched].Name);
                ordinals.Add(matched);
            } while (context.Token is Operator { Character: ',' });
            if (context.Token is not Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
            if (projectionColumnCount > ordinals.Count)
                throw SimulatedSqlException.InsertSelectListMoreThanInsertList();
            if (projectionColumnCount < ordinals.Count)
                throw SimulatedSqlException.InsertSelectListFewerThanInsertList();
            // An explicit list may not name the target's identity column, and
            // SET IDENTITY_INSERT on the target does not unlock it (probed).
            // The arity check above runs first, matching real's ordering.
            foreach (var ordinal in ordinals)
            {
                if (targetTable.Columns[ordinal].Identity is not null)
                    throw SimulatedSqlException.CannotInsertExplicitIdentity(mutationTargetName);
            }

            columnOrdinals = [.. ordinals];
        }
        else
        {
            // Positional mapping fills the target's *non-identity* columns in
            // order — the identity column is skipped and generates its own
            // value. So the projection is measured against that narrower count:
            // fewer is Msg 213, more would have to write the identity column
            // and is Msg 8101 (probe-confirmed matrix against SQL Server 2025 —
            // a target of identity + N plain columns accepts exactly N).
            // A computed column takes no value either (probed 2026-10-01).
            // A column set stands for the sparse columns.
            var hasColumnSet = Array.Exists(targetTable.Columns, static column => column.IsColumnSet);
            var fillable = new List<int>(targetTable.Columns.Length);
            var computed = 0;
            for (var i = 0; i < targetTable.Columns.Length; i++)
            {
                // Nor does a hidden period column, or a graph table's own (probed 2026-12-26).
                if (targetTable.Columns[i] is { Computed: not null, IsColumnSet: false } or { IsHidden: true } or { GraphKind: not GraphColumnKind.None } || (hasColumnSet && targetTable.Columns[i].IsSparse))
                    computed++;
                else if (targetTable.Columns[i].Identity is null)
                    fillable.Add(i);
            }

            if (projectionColumnCount > fillable.Count)
            {
                throw fillable.Count + computed == targetTable.Columns.Length
                    ? SimulatedSqlException.ColumnCountDoesNotMatchTableDefinition()
                    : SimulatedSqlException.ExplicitIdentityNeedsColumnList(QualifiedOutputTargetName(targetName, targetTable));
            }

            if (projectionColumnCount < fillable.Count)
                throw SimulatedSqlException.ColumnCountDoesNotMatchTableDefinition();
            columnOrdinals = [.. fillable];
        }

        return new OutputTarget(
            targetTable,
            columnOrdinals,
            declaredTableVariable ? targetName.Leaf : null,
            replayable: declaredTableVariable || (!targetTable.IsTableVariable && !BlocksDmlPlan(context.Batch, targetTable, clientOutput: false)),
            targetTable.IsTableVariable || BatchContext.IsLocalTempName(targetName.Leaf) || BatchContext.IsGlobalTempName(targetName.Leaf) ? null : targetName);
    }

    /// <summary>
    /// Refuses an <c>OUTPUT … INTO</c> target with an enabled trigger (Msg
    /// 331), on either side of an enabled foreign key (Msg 332), or with an
    /// enabled check constraint or a bound rule (Msg 333). Real settles these
    /// as the statement compiles, so a trigger the same batch disables still
    /// refuses it (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    private static void RejectRestrictedOutputIntoTarget(BatchContext batch, HeapTable target, string writtenName)
    {
        if (target.IsTableVariable)
            return;
        foreach (var trigger in TriggersAttachedTo(batch, target))
        {
            if (!trigger.IsDisabled)
                throw SimulatedSqlException.OutputIntoTriggeredTarget(writtenName);
        }
        foreach (var key in target.OutgoingForeignKeys)
        {
            if (!key.IsDisabled)
                throw SimulatedSqlException.OutputIntoForeignKeyTarget(writtenName, key.Name);
        }
        foreach (var key in target.IncomingForeignKeys)
        {
            if (!key.IsDisabled)
                throw SimulatedSqlException.OutputIntoForeignKeyTarget(writtenName, key.Name);
        }
        foreach (var check in target.CheckConstraints)
        {
            if (!check.IsDisabled)
                throw SimulatedSqlException.OutputIntoCheckedTarget(writtenName, check.Name);
        }
        foreach (var column in target.Columns)
        {
            if (column.BoundRule is { } rule)
                throw SimulatedSqlException.OutputIntoCheckedTarget(writtenName, rule.Name);
        }
    }

    /// <summary>
    /// Resolved <c>OUTPUT … INTO &lt;target&gt;</c> binding: the heap table the
    /// projection appends rows to (table variable or regular table), and
    /// <see cref="ProjectionToTargetOrdinal"/>, which maps projection
    /// column index to target table column ordinal (positional fill if INTO
    /// had no explicit column list).
    /// </summary>
    private sealed class OutputTarget(HeapTable target, int[] projectionToTargetOrdinal, string? tableVariable, bool replayable, MultiPartName? checkedName)
    {
        /// <summary>
        /// The table written, unless it is a table variable: that one belongs
        /// to the batch that declared it, so a plan shared across batches holds
        /// its name instead and finds it in the executing batch
        /// (<see cref="TargetIn"/>). Every batch running the same text declares
        /// it the same way, so the column mapping holds for each.
        /// </summary>
        private readonly HeapTable? table = tableVariable is null ? target : null;
        public readonly int[] ProjectionToTargetOrdinal = projectionToTargetOrdinal;

        /// <summary>The target's columns, which every batch's table variable of the name shares.</summary>
        private readonly HeapColumn[] targetColumns = target.Columns;

        /// <summary>
        /// Each projected column meets its target column's one-way assignment
        /// rule as the statement compiles — an <c>int</c> into a <c>date</c>
        /// is Msg 206 (probed 2026-10-01 against SQL Server 2025).
        /// </summary>
        /// <remarks>
        /// A period column takes no value, and a rowversion none but NULL,
        /// which generates it (probed 2026-12-26 against SQL Server 2025).
        /// </remarks>
        public void RequireAssignable(List<Expression> expressions, SqlType[] schema, BatchContext batch)
        {
            for (var i = 0; i < schema.Length && i < this.ProjectionToTargetOrdinal.Length; i++)
            {
                var column = this.targetColumns[this.ProjectionToTargetOrdinal[i]];
                if (column.GeneratedAs != GeneratedAlwaysAsRow.None && this.table is { } versioned)
                    throw SimulatedSqlException.CannotInsertExplicitGeneratedAlways(QualifyTableName(versioned, batch.DatabaseFor(versioned)));
                if (column.Type == SqlType.RowVersion)
                {
                    if (!IsConstantNull(expressions[i], batch))
                        throw SimulatedSqlException.CannotInsertExplicitTimestamp();
                    continue;
                }
                if (schema[i] is { } type)
                    AssignmentRules.RequireAssignable(expressions[i], type, this.targetColumns[this.ProjectionToTargetOrdinal[i]].Type);
            }
        }

        /// <summary>
        /// Whether a cached DML plan may hold this target: a table variable the
        /// batch declares, or a table nothing in <see cref="BlocksDmlPlan"/> names.
        /// </summary>
        public readonly bool Replayable = replayable;

        /// <summary>
        /// Checks the <c>INSERT</c> permission writing the target takes, which
        /// a table variable or a temporary table, holding no name to check
        /// through, doesn't: real checks it after every other permission the
        /// statement needs, the target's and its sources' alike (probed
        /// 2026-10-25 against SQL Server 2025).
        /// </summary>
        public void CheckInsert(BatchContext batch)
        {
            if (checkedName is { } name && this.table is { } written && !PermissionEnforcement.Bypasses(batch.Connection, batch.DatabaseFor(written)))
                PermissionEnforcement.CheckReference(batch, "INSERT", name, written);
        }

        /// <summary>Whether what it writes feeds an indexed view, to be judged once the statement has written every row.</summary>
        public bool FeedsIndexedView(BatchContext batch) => !this.TargetIn(batch).DependentIndexedViews.IsEmpty;

        /// <summary>The table this target writes in <paramref name="batch"/>.</summary>
        private HeapTable TargetIn(BatchContext batch) =>
            this.table
            ?? (batch.TryGetTableVariable(tableVariable![1..], out var declared) ? declared : throw SimulatedSqlException.MustDeclareTableVariable(tableVariable));

        /// <summary>
        /// Appends one row to the target table. Columns named in the
        /// projection map by ordinal via <see cref="ProjectionToTargetOrdinal"/>;
        /// any target column not covered generates an identity value if it is
        /// an identity column, else evaluates the column's <c>DEFAULT</c>
        /// expression if declared, else falls through to NULL (probe-confirmed
        /// against SQL Server 2025: unfilled OUTPUT-INTO target columns receive
        /// the target's DEFAULT, not NULL, and an identity column fills from
        /// its own sequence). Mutations
        /// route through the same undo log as direct DML on the target:
        /// table variables use the per-statement
        /// <see cref="BatchContext.CurrentTableVarUndoLog"/>; regular tables
        /// use the connection's
        /// <see cref="BatchContext.CurrentUndoLog"/> of the executing <paramref name="batch"/>.
        /// The target's PRIMARY KEY / UNIQUE constraints and unique indexes are
        /// enforced as an INSERT's are, <c>IGNORE_DUP_KEY</c> dropping the row
        /// (probed 2026-10-01 against SQL Server 2025).
        /// </summary>
        public void Append(SqlValue[] projectedValues, BatchContext batch)
        {
            var target = this.TargetIn(batch);
            var targetValues = new SqlValue[target.Columns.Length];
            var covered = new bool[target.Columns.Length];
            for (var i = 0; i < projectedValues.Length; i++)
            {
                var ordinal = this.ProjectionToTargetOrdinal[i];
                // Coerce to the destination column's type, the same way the
                // uncovered-column defaults below do. The projection's type
                // comes from the source table, which need not match the
                // target's — an ORM writing `SELECT TOP 0 CAST(id AS bigint)
                // … INTO #tmp` then `OUTPUT INSERTED.id INTO #tmp` hands an
                // int to a bigint column. Storing it raw reaches the row
                // encoder's type check as a bare ArgumentException, which over
                // the wire aborts the response mid-stream and the client
                // reports a severe protocol error rather than anything useful.
                targetValues[ordinal] = CoerceForInsert(EnforceMaxLength(projectedValues[i], target.Columns[ordinal], target, batch), target.Columns[ordinal]);
                covered[ordinal] = true;
            }
            for (var i = 0; i < targetValues.Length; i++)
            {
                var column = target.Columns[i];
                if (covered[i] && column.Type != SqlType.RowVersion)
                    continue;
                // An uncovered identity column generates its own value, as it
                // does for a direct INSERT that omits it — the positional map
                // skips identity columns entirely, and a column list may too.
                targetValues[i] = column.Identity is not null
                    ? CoerceForIdentity(GenerateIdentity(column), column)
                    : column.Type == SqlType.RowVersion
                    ? SqlValue.FromRowVersion(batch.DatabaseFor(target).AllocateRowVersion())
                    : column.Default is { } defaultExpression
                        ? CoerceForInsert(defaultExpression.Run(new RuntimeContext(NoColumnResolver, batch)), column)
                        : SqlValue.Null(column.Type);
            }
            if (Array.FindIndex(target.Columns, static column => column.IsColumnSet) is >= 0 and var columnSet && covered[columnSet])
                Parser.Expressions.ColumnSetValue.Write(target, target.Columns[columnSet], targetValues, targetValues[columnSet]);
            if (target.GraphKind != GraphTableKind.None)
                SettleGraphColumns(target, targetValues, [.. target.Columns.Where((_, i) => covered[i])], batch);
            StampInsertedPeriod(target, targetValues, batch);
            EvaluateComputedColumns(target, targetValues, batch);
            EnforceNotNull(target, targetValues);
            RowSecurity.EnforceBlock(batch, target, Schemas.BlockOperation.AfterInsert, targetValues);
            var undoLog = target.IsTableVariable ? batch.CurrentTableVarUndoLog : batch.CurrentUndoLog;
            var storedValues = ProjectStoredValues(target, targetValues);
            // A guard per row, so a key set the statement cached for a
            // computed key can't have missed another session's rows.
            var guard = BeginUniqueKeyGuard(batch, target);
            if (guard is not null)
                ForgetComputedKeySets(batch, target);
            if (EnforceRowKeys(target, targetValues, storedValues, batch) == RowKeyVerdict.SkipDuplicate
                || !InsertCheckedRow(batch, target, targetValues, storedValues, RowEncoder.EncodeRow(target.StoredColumns, storedValues, target.Heap), undoLog, guard))
            {
                return;
            }
            batch.Connection.StatementIo?.CountWrite(target);
            target.ChangeTracking?.RecordRow(batch, target, targetValues, ChangeTrackingOperation.Insert);
            ChangeDataCapture.Insert(batch, target, targetValues);
        }
    }

    /// <summary>
    /// Detects the contextual <c>OUTPUT</c> keyword on the current token and,
    /// if present, parses the comma-separated projection list following the
    /// rules documented on <see cref="OutputProjection"/>. Returns
    /// <see langword="null"/> when <c>OUTPUT</c> is absent (the surrounding
    /// statement just continues with VALUES).
    /// </summary>
    /// <param name="context">Parser state, positioned on the token after the column-list closer.</param>
    /// <param name="destinationTable">The INSERT target — supplies the columns reachable through <c>INSERTED</c>.</param>
    /// <param name="sourceColumnNames">For MERGE only: the source alias's column names. <see langword="null"/> for plain INSERT.</param>
    /// <param name="view">The shape <c>INSERTED</c> takes when the INSERT writes through a view; null for a table.</param>
    /// <param name="logged">The <c>OUTPUT … INTO</c> clause a client-bound one follows; see <see cref="IsClientOutputAfterInto"/>.</param>
    private static OutputProjection? TryParseOutputClause(ParserContext context, HeapTable destinationTable, (MergeNames Names, string SourceAlias, string[] SourceColumns, SqlType[] SourceTypes)? sourceColumnNames, ViewOutputShape? view = null, OutputProjection? logged = null)
    {
        if (context.Token is not UnquotedString { ContextualKeyword: ContextualKeyword.Output })
            return null;

        // Msg 11720, as on the mutation-side OUTPUT entry above.
        using var rejection = context.EnterNextValueForScope(NextValueForScope.Clause);
        context.Batch.BindErrors?.EnterClause(context.Token, BindClause.Output);
        return ParseInsertOutputClauseBody(context, destinationTable, sourceColumnNames, view, logged);
    }

    /// <summary>Body of <see cref="TryParseOutputClause"/>.</summary>
    private static OutputProjection? ParseInsertOutputClauseBody(ParserContext context, HeapTable destinationTable, (MergeNames Names, string SourceAlias, string[] SourceColumns, SqlType[] SourceTypes)? sourceColumnNames, ViewOutputShape? view, OutputProjection? logged)
    {
        var columns = view?.Columns ?? destinationTable.Columns;
        var pseudoTables = PseudoTableNames(context.Batch, destinationTable);
        var expressions = new List<Expression>();
        var columnNames = new List<string>();

        SqlType ResolveOutputType(MultiPartName name)
        {
            // An unqualified name, or INSERTED's unknown column, is Msg 207 on
            // the leaf; any other qualifier is Msg 4104 (probed 2026-09-24
            // against SQL Server 2025).
            if (name.Count == 1)
                throw SimulatedSqlException.InvalidColumnName(name);
            // INSERTED followed by an empty part reads as its column named by
            // the empty part (probed 2026-10-21 against SQL Server 2025).
            if (name.Count >= 3 && name[1].Length == 0 && BuiltInToken.Equals(name[0], "INSERTED"))
                throw SimulatedSqlException.InvalidColumnName("");
            if (BuiltInToken.Equals(name.ImmediateQualifier, "INSERTED"))
            {
                for (var i = 0; i < columns.Length; i++)
                {
                    if (name.LeafNames(columns[i].Name, pseudoTables))
                    {
                        if (view is null)
                            RejectDataAccessingComputedColumn(context.Batch, columns[i], "inserted");
                        return view?.Admit(i, inserted: true) ?? columns[i].Type;
                    }
                }
                throw SimulatedSqlException.InvalidColumnName(new MultiPartName(name.Leaf));
            }
            else if (sourceColumnNames is var (sourceNames, sourceAlias, sourceCols, sourceTypes)
                && MergeSourceOrdinal(sourceNames, name, sourceAlias, sourceCols) is var sourceOrdinal and >= 0)
            {
                return sourceTypes[sourceOrdinal];
            }
            throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString());
        }

        do
        {
            context.MoveNextRequired();
            if (TryDetectStarReference(context, out var starQualifier))
            {
                if (BuiltInToken.Equals(starQualifier, "INSERTED"))
                {
                    var cols = new string[columns.Length];
                    for (var i = 0; i < columns.Length; i++)
                        cols[i] = columns[i].Name;
                    AppendStarExpansion(starQualifier, cols, expressions, columnNames);
                }
                else
                {
                    throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound($"{starQualifier}.*");
                }
                context.MoveNextOptional();
                continue;
            }
            var expr = ParseOutputItem(context);
            GraphColumns.BindPseudoReferences(expr, columns);
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.As }:
                    expr = Expression.AssignName(expr, context.GetNextRequired<Name>());
                    context.MoveNextOptional();
                    break;
                case Name aliasName when aliasName is not UnquotedString { IsLabelDeclaration: true }:
                    expr = Expression.AssignName(expr, aliasName);
                    context.MoveNextOptional();
                    break;
            }
            expressions.Add(expr);
            columnNames.Add(expr.Name);
        }
        while (context.Token is Operator { Character: ',' });

        var outputTarget = TryParseOutputIntoTarget(context, expressions.Count, destinationTable.Name, logged);

        var schema = new SqlType[expressions.Count];
        try
        {
            for (var i = 0; i < expressions.Count; i++)
            {
                schema[i] = expressions[i].GetSqlType(context.Batch, ResolveOutputType);
                RefuseDataAccessInOutput(expressions[i]);
            }
        }
        catch (SimulatedSqlException error) when (view?.Refusals is { Count: > 0 } refusals)
        {
            refusals.Add(error);
        }
        view?.ThrowRefusals();
        outputTarget?.RequireAssignable(expressions, schema, context.Batch);

        var projection = NoteClientOutput(context.Batch, new OutputProjection(expressions, [.. columnNames], schema, destinationTable, sourceColumnNames, context.Batch, outputTarget, view: view, logged: logged)
        {
            Nullability = outputTarget is null
                ? InferOutputNullability(context.Batch, expressions, name =>
                    !BuiltInToken.Equals(name.ImmediateQualifier, "INSERTED") || PseudoColumnIsNullable(pseudoTables, columns, name), ResolveOutputType)
                : null,
            WireFlags = outputTarget is null ? OutputCharacters(expressions, pseudoTables, columns, isView: view is not null) : null,
        });
        return IsClientOutputAfterInto(context, projection)
            ? TryParseOutputClause(context, destinationTable, sourceColumnNames, view, logged: projection)
            : projection;
    }

    /// <summary>
    /// Raises Msg 4186 for an <c>OUTPUT</c> reference to a computed column
    /// whose definition calls a function real assumes reads data, under the
    /// pseudo-table's lowercase name whatever the reference's spelling.
    /// </summary>
    private static void RejectDataAccessingComputedColumn(BatchContext batch, HeapColumn column, string pseudoTable)
    {
        if (column.ComputedDefinition is { } definition
            && Schemas.ModuleDeterminism.ComputedColumnAccessesData(batch.CurrentDatabase, definition))
        {
            throw SimulatedSqlException.OutputComputedColumnAccessesData($"{pseudoTable}.{column.Name}");
        }
    }

    /// <summary>
    /// Each <c>OUTPUT</c> column's nullability on the wire, inferred as a
    /// <c>SELECT</c> projection's is: <c>INSERTED.c</c> / <c>DELETED.c</c>
    /// take column <c>c</c>'s declaration, a literal and <c>ISNULL</c> are
    /// NOT NULL, arithmetic is nullable (probed 2026-10-01 against SQL Server
    /// 2025). <paramref name="columnIsNullable"/> answers for the names the
    /// clause reads; a target with enabled triggers refuses a client-bound
    /// clause (Msg 334), so no trigger's rows reach this inference.
    /// </summary>
    private static bool[] InferOutputNullability(BatchContext batch, List<Expression> expressions, Func<MultiPartName, bool> columnIsNullable, Func<MultiPartName, SqlType> columnType)
    {
        var context = new NullabilityContext(batch, columnIsNullable, columnType);
        var nullability = new bool[expressions.Count];
        for (var i = 0; i < nullability.Length; i++)
            nullability[i] = expressions[i].ResultIsNullable(context);
        return nullability;
    }

    /// <summary>
    /// What the columns of <paramref name="table"/>'s <c>INSERTED</c> and
    /// <c>DELETED</c> compare under: neither tells case apart where the
    /// table's database or the one the statement is written in doesn't, the
    /// first of the columns so named being read (probed 2026-12-28 against
    /// SQL Server 2025).
    /// </summary>
    private static Collation PseudoTableNames(BatchContext batch, HeapTable table) =>
        table.Naming is null ? table.Names : batch.CurrentDatabase.Collation;

    /// <summary>
    /// Whether the <c>INSERTED</c> / <c>DELETED</c> column <paramref name="name"/>
    /// names in <paramref name="columns"/> is declared nullable; an unknown
    /// name answers nullable.
    /// </summary>
    private static bool PseudoColumnIsNullable(Collation collation, HeapColumn[] columns, MultiPartName name)
    {
        for (var i = 0; i < columns.Length; i++)
        {
            if (name.LeafNames(columns[i].Name, collation))
                return columns[i].Nullable;
        }
        return true;
    }

    /// <summary>
    /// Records a client-bound <c>OUTPUT</c> clause's shape on the statement, so
    /// an error a <c>TRY</c> frame catches can still end it with the empty
    /// result set real sends (see <c>CaughtWriteCount</c>).
    /// </summary>
    private static OutputProjection NoteClientOutput(BatchContext batch, OutputProjection projection)
    {
        if (!projection.HasTarget)
        {
            batch.CurrentStatement.ClientOutputShape = (projection.Schema, projection.ColumnNames);
            FunctionBodyShape.NoteClientOutput(batch);
        }
        return projection;
    }

    /// <summary>
    /// Holds the parsed <c>OUTPUT</c> projection together with its statically
    /// resolved schema and the column-name resolvers it needs at row time.
    /// Backs both <c>INSERT ... OUTPUT</c> and <c>MERGE ... OUTPUT</c>; the
    /// MERGE source-alias plumbing is opt-in via the constructor. Holds no
    /// batch: a cached DML plan shares it across executions, so each row
    /// projects against the batch its caller passes.
    /// </summary>
    private sealed class OutputProjection(
        IReadOnlyList<Expression> expressions,
        string[] columnNames,
        SqlType[] schema,
        HeapTable destinationTable,
        (MergeNames Names, string SourceAlias, string[] SourceColumns, SqlType[] SourceTypes)? source,
        BatchContext parseBatch,
        OutputTarget? outputTarget,
        DataMask?[]? sourceMasks = null,
        ViewOutputShape? view = null,
        OutputProjection? logged = null)
    {
        public readonly SqlType[] Schema = schema;

        /// <summary>
        /// Each client-bound column's nullability (see
        /// <see cref="InferOutputNullability"/>), or null to claim all nullable.
        /// </summary>
        public bool[]? Nullability;

        /// <summary>
        /// Each client-bound column's character (<see cref="ColumnCharacter"/>):
        /// the target's or a joined source's own, through a view what its
        /// catalog entry describes, and computed for an expression (probed
        /// 2026-12-30 against SQL Server 2025).
        /// </summary>
        public byte[]? WireFlags;

        /// <summary>
        /// The columns <c>INSERTED</c> / <c>DELETED</c> name: the target
        /// table's, or through a view the view's own.
        /// </summary>
        private readonly HeapColumn[] columns = view?.Columns ?? destinationTable.Columns;

        private readonly Collation names = PseudoTableNames(parseBatch, destinationTable);
        public readonly string[] ColumnNames = columnNames;

        /// <summary>
        /// Per OUTPUT column, how it masks for a principal without
        /// <c>UNMASK</c>: <c>INSERTED</c> / <c>DELETED</c> read the target's
        /// masked columns as a SELECT would (probed 2026-09-27 against SQL
        /// Server 2025), both to the client and into an <c>INTO</c> target,
        /// and a MERGE's source columns as its source query projects them.
        /// </summary>
        public readonly DataMask?[]? Masks = MasksOf(parseBatch, expressions, destinationTable, source, sourceMasks, view);

        // A static helper rather than a field initializer's lambdas, so no
        // closure over the parsing batch outlives the constructor.
        private static DataMask?[]? MasksOf(
            BatchContext batch,
            IReadOnlyList<Expression> expressions,
            HeapTable destinationTable,
            (MergeNames Names, string SourceAlias, string[] SourceColumns, SqlType[] SourceTypes)? source,
            DataMask?[]? sourceMasks,
            ViewOutputShape? view) =>
            DataMask.OfProjection(
                batch,
                [.. expressions],
                name => BuiltInToken.Equals(name.ImmediateQualifier, "INSERTED") || BuiltInToken.Equals(name.ImmediateQualifier, "DELETED")
                    ? Array.FindIndex(view?.Columns ?? destinationTable.Columns, column => name.LeafNames(column.Name, PseudoTableNames(batch, destinationTable))) is var ordinal and >= 0
                        ? view is not null ? view.Columns[ordinal].DerivedMask : DataMask.ForTableColumn(destinationTable, ordinal)
                        : null
                    : source is var (sourceNames, sourceAlias, sourceColumns, _)
                        && MergeSourceOrdinal(sourceNames, name, sourceAlias, sourceColumns) is var sourceOrdinal and >= 0
                        ? sourceMasks?[sourceOrdinal]
                        : null,
                typeOf: null);

        /// <summary>
        /// True when this OUTPUT clause includes an <c>INTO</c> target.
        /// The dispatching caller suppresses the per-row result-set yield in
        /// this case and surfaces the statement as a non-query (matches real
        /// SQL Server: <c>OUTPUT … INTO target</c> directs rows to the target
        /// only, without returning them to the client). A client-bound clause
        /// following an <c>INTO</c> one is false here.
        /// </summary>
        public bool HasTarget => outputTarget is not null;

        /// <summary>
        /// Whether this clause, or the <c>OUTPUT … INTO</c> clause it follows,
        /// reads a joined write's other sources (see <see cref="OutputPartnerScope"/>),
        /// so the write notes each row's partners for it.
        /// </summary>
        public bool ReadsPartners;

        /// <summary>
        /// Whether the target this clause or the one it follows writes keeps a
        /// cached DML plan from being shared (see <see cref="OutputTarget.Replayable"/>).
        /// </summary>
        public bool TargetBlocksDmlPlan => outputTarget is { Replayable: false } || logged?.TargetBlocksDmlPlan == true;

        /// <summary>
        /// Calls <paramref name="visit"/> on each expression this clause, and
        /// the <c>OUTPUT … INTO</c> clause it follows, projects — what a
        /// MERGE's demand on its <c>USING</c> query counts as read.
        /// </summary>
        public void VisitExpressions(Action<Expression> visit)
        {
            foreach (var expression in expressions)
                visit(expression);
            logged?.VisitExpressions(visit);
        }

        /// <summary>
        /// Adds the columns this clause, or the <c>OUTPUT … INTO</c> clause it
        /// follows, reads through <c>INSERTED</c> / <c>DELETED</c> to
        /// <paramref name="read"/>, the target's columns the statement reads:
        /// real checks SELECT on them as on its other reads of the target, so
        /// a principal who may write a column but not read it can't read it
        /// back this way either (probed 2026-10-25 against SQL Server 2025).
        /// </summary>
        public void NoteTargetReads(ColumnReadTarget read) => this.VisitTargetReads(read.Add);

        /// <summary>Whether <see cref="NoteTargetReads"/> notes any column.</summary>
        public bool ReadsTargetColumn()
        {
            var reads = false;
            this.VisitTargetReads(_ => reads = true);
            return reads;
        }

        /// <summary>Calls <paramref name="visit"/> on each name <see cref="NoteTargetReads"/> notes.</summary>
        public void VisitTargetReads(Action<MultiPartName> visit) =>
            this.VisitExpressions(expression => expression.VisitColumnReferences(name =>
            {
                if (BuiltInToken.EqualsAny(name.ImmediateQualifier, "INSERTED", "DELETED"))
                    visit(name);
            }));

        /// <summary>Checks the <c>INSERT</c> permission on this clause's <c>INTO</c> target, or that of the clause it follows (<see cref="OutputTarget.CheckInsert"/>).</summary>
        public bool LogsUnderIndexedView(BatchContext batch) => logged?.FeedsIndexedView(batch) == true;

        private bool FeedsIndexedView(BatchContext batch) => outputTarget?.FeedsIndexedView(batch) == true;

        public void CheckIntoTarget(BatchContext batch)
        {
            logged?.CheckIntoTarget(batch);
            outputTarget?.CheckInsert(batch);
        }

        // A non-persisted computed column is evaluated when OUTPUT reads it,
        // so an expression that fails for the row raises here rather than
        // having failed the write.
        private SqlValue ReadOutputColumn(SqlValue[] row, int ordinal, BatchContext batch) =>
            view is not null
                ? view.Read is { } read ? read(row, ordinal, batch) : row[ordinal]
                : destinationTable.Columns[ordinal] is { Computed: not null, IsPersisted: false }
                ? EvaluateComputedColumn(destinationTable, row, ordinal, batch)
                : row[ordinal];

        /// <summary>
        /// Encodes one OUTPUT row, running each parsed expression against a
        /// per-row resolver over <c>INSERTED</c> / <c>DELETED</c> and — for
        /// MERGE — the source alias. Returns the encoded projection bytes, or
        /// <see langword="null"/> when an INTO target consumed the row (the
        /// caller then skips its per-row result-set append).
        /// </summary>
        /// <param name="batch">The executing batch.</param>
        /// <param name="insertedValues">Post-image row, or null where the statement has none (DELETE).</param>
        /// <param name="deletedValues">Pre-image row, or null where the statement has none (INSERT).</param>
        /// <param name="sourceValues">MERGE's matched source row; null for the other statements.</param>
        /// <param name="action">
        /// MERGE's per-row <c>$action</c> verb, or null when the statement has
        /// no <c>$action</c> to report.
        /// </param>
        /// <param name="partners">
        /// A joined write's sources and the partner row the written row took
        /// its values from, for the clause's reads of those sources; null
        /// elsewhere.
        /// </param>
        /// <remarks>
        /// A reference to a side the statement doesn't have reads as a typed
        /// NULL rather than throwing. The parser already rejects the
        /// statically impossible cases (INSERTED on DELETE, say), so this only
        /// covers rows a path legitimately leaves unpopulated — a MERGE
        /// branch's absent half, or an UPDATE whose caller didn't pre-capture
        /// the old values.
        /// </remarks>
        public byte[]? ProjectRow(
            BatchContext batch,
            SqlValue[]? insertedValues,
            SqlValue[]? deletedValues,
            SqlValue[]? sourceValues = null,
            string? action = null,
            (FromSource[] Sources, byte[]?[] Tuple)? partners = null)
        {
            // The OUTPUT … INTO clause a client-bound one follows writes its
            // row first; it returns nothing.
            _ = logged?.ProjectRow(batch, insertedValues, deletedValues, sourceValues, action, partners);

            SqlValue Resolve(MultiPartName name)
            {
                if (name.IsSameInstanceAs(MergeActionReference.Column))
                    return action is null ? SqlValue.Null(MergeActionReference.TypeIn(batch)) : SqlValue.FromNVarchar(action).CoerceTo(MergeActionReference.TypeIn(batch));
                if (BuiltInToken.Equals(name.ImmediateQualifier, "INSERTED"))
                {
                    for (var i = 0; i < this.columns.Length; i++)
                    {
                        if (name.LeafNames(this.columns[i].Name, this.names))
                            return insertedValues is null ? SqlValue.Null(this.columns[i].Type) : this.ReadOutputColumn(insertedValues, i, batch);
                    }
                }
                else if (BuiltInToken.Equals(name.ImmediateQualifier, "DELETED"))
                {
                    for (var i = 0; i < this.columns.Length; i++)
                    {
                        if (name.LeafNames(this.columns[i].Name, this.names))
                            return deletedValues is null ? SqlValue.Null(this.columns[i].Type) : this.ReadOutputColumn(deletedValues, i, batch);
                    }
                }
                else if (source is var (sourceNames, sourceAlias, sourceCols, sourceTypes)
                    && MergeSourceOrdinal(sourceNames, name, sourceAlias, sourceCols) is var sourceOrdinal and >= 0)
                {
                    return sourceValues is null ? SqlValue.Null(sourceTypes[sourceOrdinal]) : sourceValues[sourceOrdinal];
                }
                else if (partners is var (partnerSources, tuple))
                {
                    return ResolveAcrossMutationTuple(partnerSources, tuple, name, batch);
                }
                throw SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString());
            }

            var projected = new SqlValue[expressions.Count];
            var runtime = new RuntimeContext(Resolve, batch);
            for (var i = 0; i < expressions.Count; i++)
            {
                projected[i] = expressions[i].Run(runtime);
            }

            // Which masks apply is the executing principal's to answer; an
            // OUTPUT clause declaring none never asks.
            if (this.Masks is not null && DataMasking.Applying(batch, this.Masks) is { } applying)
                projected = DataMasking.MaskRowForStorage(projected, applying, this.Schema);

            if (outputTarget is null)
                return RowEncoder.EncodeRow(this.Schema, projected);
            outputTarget.Append(projected, batch);
            return null;
        }
    }
}
