using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// Execution-side trunk for <see cref="Selection"/>: the static planner
/// (<see cref="BuildSqlProjection"/>), per-row column resolution, and the
/// non-aggregate / non-window projection paths. Sibling partials own the
/// other phases — set ops (<c>Selection.Execution.SetOps.cs</c>), aggregates
/// (<c>Selection.Execution.Aggregate.cs</c>), windows
/// (<c>Selection.Execution.Window.cs</c>), join enumeration
/// (<c>Selection.Execution.Joins.cs</c>), and ORDER BY key handling
/// (<c>Selection.Execution.OrderBy.cs</c>). The parser-side counterpart lives
/// in <c>Selection.cs</c>.
/// </summary>
internal sealed partial class Selection
{
    /// <summary>
    /// Locates a column reference across all FROM sources. A qualified
    /// reference (<c>alias.col</c> / <c>tableName.col</c>) restricts the
    /// search to the source whose <see cref="FromSource.Qualifier"/>
    /// matches; an unqualified reference searches all sources and raises
    /// <see cref="SimulatedSqlException.AmbiguousColumnName"/> (Msg 209)
    /// if the column name appears in more than one. Returns
    /// <c>(-1, -1)</c> when no source resolves the name — the caller then
    /// falls through to the outer scope.
    /// </summary>
    internal static (int SourceIndex, int ColumnIndex) FindSourceColumn(FromSource[] sources, MultiPartName name, bool reads = true)
    {
        var found = FindSourceColumnOfAnyKind(sources, name);
        // A column the source's body left uncomputed reads as NULL, so a name
        // reaching one is a read NoteProjectionDemand never saw: refused, as a
        // wrong answer would be worse. A caller asking only whether the name
        // binds (`reads: false`) reads nothing.
        if (reads && found.SourceIndex >= 0 && sources[found.SourceIndex].UncomputedColumns is { } uncomputed
            && found.ColumnIndex < uncomputed.Length && uncomputed[found.ColumnIndex])
        {
            throw new InvalidOperationException($"'{name}' reads a column its source's body left uncomputed, as no read of it was recorded.");
        }
        // A graph table's hidden internal columns are there to be read only by
        // the pseudo-columns and MATCH; naming one in a query is Msg 13908
        // (probed 2026-09-27 against SQL Server 2025).
        return name.FromText && found.SourceIndex >= 0
            && sources[found.SourceIndex].Columns[found.ColumnIndex] is { IsHidden: true, GraphKind: not GraphColumnKind.None } internalColumn
            ? throw SimulatedSqlException.InternalGraphColumnAccess(internalColumn.Name, 1)
            : found;
    }

    private static (int SourceIndex, int ColumnIndex) FindSourceColumnOfAnyKind(FromSource[] sources, MultiPartName name)
    {
        if (SourceBindingMemo.For(sources) is not { } memo)
            return ResolveSourceColumnOfAnyKind(sources, name);
        if (memo.TryGet(name, out var found))
            return found;
        found = ResolveSourceColumnOfAnyKind(sources, name);
        memo.Add(name, found);
        return found;
    }

    private static (int SourceIndex, int ColumnIndex) ResolveSourceColumnOfAnyKind(FromSource[] sources, MultiPartName name)
    {
        // Every reference walks every column it may name, so the leaf's
        // ordinal check is made once here and each source's once per source.
        var leaf = name.Leaf;
        var leafOrdinal = BuiltInToken.IsOrdinalComparable(leaf);
        var pseudoColumn = name.IsPseudoColumn;
        var exact = name.IsExact;
        if (name.ImmediateQualifier is not null)
        {
            for (var s = 0; s < sources.Length; s++)
            {
                if (!sources[s].IsNamedBy(name))
                    continue;
                if (name.Count >= 3 && !sources[s].AnswersPrefix(name, name.Count - 1))
                    return (-1, -1);
                var ordinal = leafOrdinal && sources[s].ColumnNamesAreOrdinalComparable();
                if (!pseudoColumn && sources[s].NextColumn(leaf, ordinal, exact) is var column and >= 0)
                    return (s, column);
                // Qualifier matched but the column doesn't exist in that
                // source; fall through to outer (caller handles) — unless the
                // name is a graph pseudo-column the source carries.
                return !name.LeafDelimited && name.Leaf.StartsWith('$') && GraphColumns.FindPseudoColumn(sources[s].ColumnNames, name.Leaf) is var pseudo and >= 0
                    ? (s, pseudo)
                    : sources[s].KeyPseudoColumn(name) is var key and >= 0 ? (s, key) : (-1, -1);
            }
            // No source's qualifier matches the prefix → outer fallthrough.
            return (-1, -1);
        }

        var foundSource = -1;
        var foundColumn = -1;
        var matches = 0;
        for (var s = 0; s < sources.Length && !pseudoColumn; s++)
        {
            var ordinal = leafOrdinal && sources[s].ColumnNamesAreOrdinalComparable();
            for (var c = sources[s].NextColumn(leaf, ordinal, exact); c >= 0; c = sources[s].NextColumn(leaf, ordinal, exact, c + 1))
            {
                if (matches == 0)
                {
                    foundSource = s;
                    foundColumn = c;
                }
                matches++;
            }
        }
        if (matches == 0 && !name.LeafDelimited && (pseudoColumn || name.Leaf.StartsWith('$')))
        {
            for (var s = 0; s < sources.Length; s++)
            {
                if ((GraphColumns.FindPseudoColumn(sources[s].ColumnNames, name.Leaf) is var pseudo and >= 0)
                    || (pseudo = sources[s].KeyPseudoColumn(name)) >= 0)
                {
                    if (matches++ == 0)
                        (foundSource, foundColumn) = (s, pseudo);
                }
            }
        }
        // Ambiguity across real sources is a compile error — unless a
        // placeholder source is in scope, in which case real SQL Server defers
        // the whole statement's binding (the missing object could own the name),
        // so bind to the first match and let the discarded statement carry on.
        return matches > 1
            ? AnyPlaceholderSource(sources) ? (foundSource, foundColumn) : throw SimulatedSqlException.AmbiguousColumnName(name.Leaf)
            : matches == 1 ? (foundSource, foundColumn) : (-1, -1);
    }

    /// <summary>
    /// Records the facts <c>CREATE INDEX</c> judges a view on, when a
    /// validation parse installed a collector (see
    /// <see cref="IndexedViewShape"/>). Everything the battery needs except
    /// subqueries and nondeterministic functions is already in scope here, so
    /// this is the single recording site for the structural half.
    /// </summary>
    private static void RecordIndexedViewShape(
        BatchContext parseBatch,
        FromSource[] sources,
        JoinSpec[] joins,
        FromClause fromClause,
        bool distinct,
        Expression? topExpression,
        List<AggregateExpression> aggregates,
        List<WindowExpression> windows,
        List<Expression> expressions)
    {
        if (parseBatch.Parser.IndexedViewShapeCollector is not { } shape)
            return;

        shape.HasDistinct |= distinct;
        shape.HasHaving |= fromClause.Having is not null;
        shape.HasGroupingSets |= fromClause.GroupingSets.Count > 1 || fromClause.GroupingSetsWritten;
        shape.HasWindow |= windows.Count > 0;
        foreach (var source in sources)
        {
            if (source.DerivedTable is { Correlated: false } derived)
                shape.DerivedTableAlias ??= derived.Alias;
            if (source.BackingView is { } referenced)
                shape.ReferencedView ??= $"{referenced.Schema.Name}.{referenced.Name}";
        }
        var typeOf = ColumnTypeResolverFor(sources);
        // A float or real column a WHERE or GROUP BY reads is Msg 1962.
        void NoteImpreciseColumn(Expression expression)
        {
            if (shape.ImpreciseFilterColumn is null && expression is Reference reference)
            {
                try
                {
                    if (typeOf(reference.ReferencedName) is FloatSqlType or RealSqlType)
                        shape.ImpreciseFilterColumn = reference.ReferencedName.Leaf;
                }
                catch (SimulatedSqlException)
                {
                }
            }
        }
        foreach (var excluder in fromClause.Excluders)
            VisitAll(excluder, NoteImpreciseColumn);
        foreach (var grouping in fromClause.AllGroupingExpressions)
            VisitAll(grouping, NoteImpreciseColumn);
        void NoteImpreciseComputation(Expression expression)
        {
            if (shape.ImpreciseFilterConstant)
                return;
            try
            {
                if (expression.GetSqlType(parseBatch, typeOf) is not (FloatSqlType or RealSqlType))
                    return;
                shape.FiltersOrGroupsImprecisely = true;
                shape.ImpreciseFilterConstant = expression is Value;
            }
            catch (SimulatedSqlException)
            {
            }
        }
        foreach (var excluder in fromClause.Excluders)
            VisitAll(excluder, NoteImpreciseComputation);
        foreach (var grouping in fromClause.AllGroupingExpressions)
            VisitAll(grouping, NoteImpreciseComputation);
        foreach (var join in joins)
        {
            if (join.OnPredicate is { } on)
                VisitAll(on, NoteImpreciseComputation);
        }
        // A grouped view projects each GROUP BY expression (Msg 8660), however
        // either spells its columns, and nothing beside those and its
        // aggregates, a constant included (Msg 8668).
        if (fromClause.AllGroupingExpressions.Count > 0)
        {
            var keys = fromClause.AllGroupingExpressions.ConvertAll(grouping => GroupingKey(sources, Peel(grouping)));
            shape.GroupedOutputs = expressions.ConvertAll(projected => keys.Contains(GroupingKey(sources, Peel(projected))));
            foreach (var grouping in fromClause.AllGroupingExpressions)
            {
                var key = GroupingKey(sources, Peel(grouping));
                if (!expressions.Exists(projected => key.Equals(GroupingKey(sources, Peel(projected)))))
                    shape.GroupingExpressionNotProjected = true;
            }
        }
        foreach (var projected in expressions)
        {
            var inner = Unaliased(projected);
            if (inner is AggregateExpression || (shape.GroupedOutputs is { } grouped && grouped[expressions.IndexOf(projected)]))
                continue;
            shape.ExpressionOverAggregate |= shape.GroupedOutputs is not null;
            VisitAll(inner, expression => shape.ExpressionOverAggregate |= expression is AggregateExpression);
        }
        shape.HasTopOrOffset |= topExpression is not null
            || fromClause.OffsetExpression is not null
            || fromClause.FetchExpression is not null;
        shape.HasGroupBy |= fromClause.GroupingSets.Count > 0;

        foreach (var join in joins)
        {
            shape.HasApply |= join.Kind is JoinKind.CrossApply or JoinKind.OuterApply;
            shape.HasOuterJoin |= join.Kind is JoinKind.Left or JoinKind.Right or JoinKind.Full;
        }

        // Self-join: two FROM sources resolving to the same base table. Real
        // names that table in Msg 1947, so the first duplicate is captured.
        for (var i = 0; shape.SelfJoinedTable is null && i < sources.Length; i++)
        {
            if (sources[i].BackingTable is not { } table)
                continue;
            for (var j = i + 1; j < sources.Length; j++)
            {
                if (ReferenceEquals(sources[j].BackingTable, table))
                {
                    shape.SelfJoinedTable = table;
                    break;
                }
            }
        }

        // SUM over an expression that can produce NULL is Msg 8662. Column
        // nullability comes from the FROM sources, the same source
        // Expression.ResultIsNullable consults for result metadata.
        var operandNullability = new NullabilityContext(
            parseBatch,
            name => ColumnIsNullableAcrossSources(sources, name),
            ColumnTypeResolverFor(sources));
        foreach (var aggregate in aggregates)
        {
            shape.Aggregates.Add(aggregate.Kind);
            if (aggregate.Kind == AggregateKind.Sum
                && aggregate.Operand is { } operand
                && SumOperandIsNullable(operand, operandNullability))
            {
                shape.SumsNullableExpression = true;
            }
        }

        static Expression Unaliased(Expression expression) => expression is NamedExpression named ? named.Inner : expression;
    }

    /// <summary>
    /// Whether a <c>SUM</c>'s operand can be NULL for Msg 8662: arithmetic over
    /// operands none of which can is not, which real accepts (<c>SUM(v * 2)</c>
    /// over a <c>NOT NULL</c> column, probed 2026-10-04 against SQL Server
    /// 2025); anything else answers as its result metadata does.
    /// </summary>
    private static bool SumOperandIsNullable(Expression operand, NullabilityContext nullability)
    {
        if (operand is not TwoSidedExpression)
            return operand.ResultIsNullable(nullability);
        var shape = new NodeShape();
        operand.Describe(shape);
        foreach (var side in shape.ChildNodes)
        {
            if (side is Expression sideExpression && SumOperandIsNullable(sideExpression, nullability))
                return true;
        }
        return false;
    }

    /// <summary>Calls <paramref name="visitor"/> on every expression at or under <paramref name="node"/>.</summary>
    private static void VisitAll(ExpressionNode node, Action<Expression> visitor) =>
        node.Walk(ref visitor, static (visited, _, ref visitor) =>
        {
            if (visited is Expression expression)
                visitor(expression);
            return true;
        });

    /// <summary>
    /// Column-nullability lookup across the FROM sources for
    /// <see cref="RecordIndexedViewShape"/>; an unresolvable name is treated as
    /// nullable, the conservative direction for a gate that rejects.
    /// </summary>
    private static bool ColumnIsNullableAcrossSources(FromSource[] sources, MultiPartName name)
    {
        var (sourceIndex, columnIndex) = FindSourceColumn(sources, name);
        return sourceIndex < 0 || sources[sourceIndex].Columns[columnIndex].Nullable;
    }

    /// <summary>
    /// How a <c>SELECT DISTINCT</c> query's ORDER BY term appears in its select
    /// list: 0 for a bare name the per-row resolver reads off the projection
    /// (an output alias, or the source column behind a projected one), the
    /// 1-based position of the select item an expression term matches, or -1
    /// when it appears nowhere — Msg 145 while compiling.
    /// An expression term matches an item by shape, the structural match a
    /// GROUP BY expression makes (columns by the source column they resolve
    /// to, parentheses transparent, a subquery only itself), never by the
    /// columns it reads: real accepts <c>ORDER BY id + 1</c> over
    /// <c>SELECT DISTINCT p.id + 1</c> and <c>ORDER BY COUNT(*)</c> over a
    /// projected <c>COUNT(*)</c>, and refuses <c>ORDER BY n + 0</c>,
    /// <c>ORDER BY 1 + id</c>, <c>ORDER BY n + 1.0</c>, a <c>CASE</c> or
    /// <c>COLLATE</c> over a projected column and a subquery written twice,
    /// even over projected columns alone (probed 2026-09-30 against SQL Server
    /// 2025).
    /// </summary>
    private static int DistinctOrderTermOrdinal(FromSource[] sources, List<Expression> expressions, string[] outputColumnNames, OrderBySpec term)
    {
        var peeled = term.Expr!;
        while (peeled is Parenthesized paren)
            peeled = paren.Wrapped;

        if (peeled is Reference reference)
        {
            var name = reference.ReferencedName;
            if (term.MayNameAlias && name.ImmediateQualifier is null && Array.Exists(outputColumnNames, output => name.LeafIs(output)))
                return 0;
            if (ProjectionSourceReferences(expressions) is { } projected && Array.Exists(projected, source => source is { } column && SourceReferenceMatches(column, name)))
                return 0;
        }

        var key = GroupingKey(sources, peeled);
        for (var i = 0; i < expressions.Count; i++)
        {
            // A variable's assignment is the value it assigns (probed
            // 2026-12-31 against SQL Server 2025).
            var projection = expressions[i] switch
            {
                AssignmentExpression assignment => assignment.Source,
                NamedExpression named => named.Inner,
                var other => other,
            };
            while (projection is Parenthesized wrapped)
                projection = wrapped.Wrapped;
            if ((projection is not Reference || expressions[i] is AssignmentExpression) && key.Equals(GroupingKey(sources, projection)))
                return i + 1;
        }

        return -1;
    }

    /// <summary>
    /// The predicates and sort terms this query binds beside its projections —
    /// WHERE, each join's ON, HAVING and ORDER BY — kept so an enclosing grouped
    /// query can judge the references they make to its own columns (see
    /// <see cref="VisitCorrelatedReferences"/>). Null on plan shapes that don't
    /// record them, which that check then reads as having none.
    /// </summary>
    internal ExpressionNode[]? ClauseExpressions;

    private static ExpressionNode[] ClauseExpressionsOf(FromClause fromClause, JoinSpec[] joins, List<OrderBySpec> orderBy)
    {
        var clauses = new List<ExpressionNode>(fromClause.Excluders);
        foreach (var join in joins)
        {
            if (join.OnPredicate is { } on)
                clauses.Add(on);
        }
        if (fromClause.Having is { } having)
            clauses.Add(having);
        foreach (var item in orderBy)
        {
            if (item.Expr is { } term)
                clauses.Add(term);
        }
        return [.. clauses];
    }

    /// <summary>
    /// The subqueries a predicate carries at its own level — an <c>EXISTS</c>,
    /// an <c>IN</c> or a quantified comparison — rather than inside one of its
    /// value operands, which a walk of those operands reaches.
    /// </summary>
    private static List<Selection> PredicateSubqueries(BooleanExpression predicate)
    {
        var subqueries = new List<Selection>();
        predicate.Walk((node, shape) =>
        {
            if (node is Expression)
                return false;
            foreach (var local in shape.Locals)
            {
                if (local is Selection inner)
                    subqueries.Add(inner);
            }
            return true;
        });
        return subqueries;
    }

    /// <summary>
    /// Hands <paramref name="onReference"/> every column reference
    /// <paramref name="inner"/> — a subquery, its derived tables and the
    /// subqueries nested in either — makes outside an aggregate to a name none
    /// of those scopes binds, which is a reference to an enclosing query.
    /// A grouped query holds such a reference to the containment rule its own
    /// select list keeps: <c>SELECT p.id, (SELECT COUNT(*) FROM b AS u WHERE
    /// u.pid = b.pid) … GROUP BY p.id</c> is Msg 8120 on <c>b.pid</c>, in the
    /// subquery's select list, WHERE, ON or a derived table alike, and a
    /// subquery in HAVING or ORDER BY reports Msg 8121 / 8127, while an
    /// aggregate over the outer column alone is the outer query's own
    /// (<c>(SELECT MAX(b.v) FROM p)</c> runs) and a grouping expression still
    /// covers its match (<c>(SELECT b.v + 1)</c> under <c>GROUP BY b.v + 1</c>
    /// runs) — probed 2026-09-30 against SQL Server 2025.
    /// <paramref name="covers"/> answers that last match, asked at each node.
    /// </summary>
    private static void VisitCorrelatedReferences(
        Selection inner,
        Func<MultiPartName, bool> boundWithin,
        Func<ExpressionNode, bool> covers,
        Action<ExpressionNode, MultiPartName> onReference)
    {
        if (inner.BranchFromSources is not { } sources)
            return;

        bool Bound(MultiPartName name) => TryResolveSourceColumn(sources, name) is not null || boundWithin(name);

        void Visit(ExpressionNode root) => root.Walk((node, shape) =>
        {
            if (node is AggregateExpression or WindowExpression || covers(node))
                return false;
            foreach (var local in shape.Locals)
            {
                if (local is Selection nested)
                    VisitCorrelatedReferences(nested, Bound, covers, onReference);
            }
            if (shape.Column is { } name && !Bound(name))
                onReference(node, name);
            return true;
        });

        foreach (var projection in inner.ProjectionExpressions ?? [])
            Visit(projection);
        foreach (var clause in inner.ClauseExpressions ?? [])
            Visit(clause);
        foreach (var source in sources)
        {
            if (source.LateralPlan is { } derived)
                VisitCorrelatedReferences(derived, Bound, covers, onReference);
        }
    }

    /// <summary>
    /// Msg 8161 for a <c>GROUPING</c> or <c>GROUPING_ID</c> call a query without
    /// grouping reads, outside its subqueries; one whose argument reads an
    /// enclosing query's column belongs to that query and is left to it.
    /// </summary>
    private static void RejectUngroupedGroupingCalls(FromSource[] sources, List<Expression> expressions, List<OrderBySpec> orderBy)
    {
        foreach (var expression in expressions)
            expression.Walk(ref sources, Refuse);
        foreach (var spec in orderBy)
            spec.Expr?.Walk(ref sources, Refuse);

        static bool Refuse(ExpressionNode node, NodeShape _, ref FromSource[] sources)
        {
            if (node is not (Grouping or GroupingId))
                return true;
            var state = (Sources: sources, Local: true);
            ((Expression)node).VisitColumnReferences(ref state, static (name, ref state) => state.Local &= TryResolveSourceColumn(state.Sources, name) is not null);
            if (!state.Local)
                return false;
            throw node is GroupingId
                ? SimulatedSqlException.GroupingArgumentNotInGroupBy(1, "GROUPING_ID")
                : SimulatedSqlException.GroupingArgumentNotInGroupBy(1);
        }
    }

    /// <summary>
    /// Enforces the GROUP BY containment rule (Msg 8120 / 8121 / 8127): outside
    /// an aggregate, a column reference must resolve to a bare GROUP BY column.
    /// <see cref="Expression.VisitColumnReferences(Action{MultiPartName})"/> already skips
    /// aggregate-internal columns (an <see cref="AggregateExpression"/> doesn't
    /// visit its operand), so it yields exactly the bare, non-aggregated
    /// references. A reference that doesn't resolve against these sources
    /// (correlated / outer) is not this query's grouping concern.
    /// <para>
    /// A GROUP BY <em>expression</em> covers a projection sub-expression that
    /// matches it, not the columns it happens to name: real licenses
    /// <c>SELECT a + 1</c>, <c>SELECT (a + 1) * 2</c> and
    /// <c>SELECT YEAR(d) * 100 + MONTH(d)</c> against the matching clauses and
    /// refuses <c>SELECT a</c>, <c>SELECT a + 0</c> and <c>SELECT 1 + a</c>
    /// against <c>GROUP BY a + 1</c> — the match is structural, not algebraic
    /// (probed 2026-08-05). The walk is stopped at a matching node by
    /// <see cref="ColumnReferenceVisitor.CoversSubtree"/>, so every reference
    /// that reaches <c>Check</c> is one no grouping expression covered.
    /// </para>
    /// <para>
    /// In a grouped query — a <c>GROUP BY</c>, <c>GROUP BY ()</c> included, or a
    /// <c>HAVING</c> — real checks the tree it folded, so
    /// <paramref name="folds"/> is non-null there and a CASE-family arm the
    /// fold removes (<see cref="Expression.AddFoldedAwayOperands"/>) goes
    /// unchecked: <c>SELECT COALESCE(b, 5, a) … GROUP BY b</c> runs. A bare
    /// scalar aggregate folds nothing first, so <c>SELECT COALESCE(5, a),
    /// COUNT(*)</c> is Msg 8120 (probed 2026-09-24 against SQL Server 2025).
    /// </para>
    /// </summary>
    private static void ValidateGroupByReferences(FromSource[] sources, List<Expression> expressions, List<OrderBySpec> orderBy, string[] outputColumnNames, FromClause fromClause, List<WindowExpression> windows, NullabilityContext? folds, BindErrorReport? report)
    {
        var groupedBare = new HashSet<(int Source, int Column)>();
        var groupingKeys = new HashSet<ShapeKey>();
        foreach (var grouping in fromClause.AllGroupingExpressions)
        {
            // Parentheses are not part of the grouping key: `GROUP BY (region)`
            // groups by the column, not by a compound expression.
            var peeled = grouping;
            while (peeled is Parenthesized paren)
                peeled = paren.Wrapped;

            if (peeled is Reference bare)
            {
                if (TryResolveSourceColumn(sources, bare.ReferencedName) is { } id)
                    _ = groupedBare.Add(id);
            }
            else
            {
                _ = groupingKeys.Add(GroupingKey(sources, peeled));
            }
        }

        // A node's folded-away operands are recorded as the walk reaches the
        // node, which is before it reaches them.
        var foldedAway = new HashSet<ExpressionNode>(ReferenceEqualityComparer.Instance);

        // GROUPING() / GROUPING_ID() answer their own mismatch (Msg 8161) as
        // the walk meets them, so their arguments aren't this check's to report.
        bool coversSubtree(ExpressionNode node)
        {
            if (foldedAway.Contains(node))
                return true;
            if (node is not Expression expression)
                return false;
            if (folds is { } context)
                expression.AddFoldedAwayOperands(context, foldedAway);
            return expression switch
            {
                Grouping grouping => grouping.RequireGrouped(fromClause.AllGroupingExpressions, sources),
                GroupingId groupingId => groupingId.RequireGrouped(fromClause.AllGroupingExpressions, sources),
                NullIf { FoldedBeforeGroupingCheck: true } => true,
                Reference => false,
                _ => groupingKeys.Count != 0 && groupingKeys.Contains(GroupingKey(sources, expression)),
            };
        }

        void Check(MultiPartName name, Func<string, SimulatedSqlException> error)
        {
            if (TryResolveSourceColumn(sources, name) is not { } id || groupedBare.Contains(id))
                return;

            // Real names the object the FROM clause wrote — the alias is not
            // it, so `SELECT a FROM g1 AS x GROUP BY b` reports 'g1.a' — and
            // falls back to the alias where the source has no object of its own
            // (a derived table reports 'z.a', a CTE 'c.a'; probed 2026-08-05).
            var source = sources[id.Source];
            var column = source.ColumnNames[id.Column];
            var qualifier = source.WrittenObjectName ?? source.Qualifier;
            throw error(qualifier is null ? column : $"{qualifier}.{column}");
        }

        // Inside a subquery only a grouping expression's match covers: the
        // folds above type their operands against this query's sources alone.
        bool coversCorrelated(ExpressionNode node) => node switch
        {
            Grouping grouping => grouping.RequireGrouped(fromClause.AllGroupingExpressions, sources),
            GroupingId groupingId => groupingId.RequireGrouped(fromClause.AllGroupingExpressions, sources),
            Expression expression => groupingKeys.Count != 0 && groupingKeys.Contains(GroupingKey(sources, expression)),
            _ => false,
        };

        Action<Selection> SubqueryCheck(Func<string, SimulatedSqlException> error) =>
            inner => VisitCorrelatedReferences(inner, static _ => false, coversCorrelated, (_, name) => Check(name, error));

        ColumnReferenceVisitor VisitorFor(Func<string, SimulatedSqlException> error) =>
            new(name => Check(name, error), coversSubtree, SubqueryCheck(error));

        if (report is not null)
        {
            RecordGroupingViolations(report, sources, expressions, orderBy, outputColumnNames, fromClause, windows, groupedBare, coversSubtree, coversCorrelated);
            return;
        }

        var selectVisitor = VisitorFor(SimulatedSqlException.ColumnNotInGroupByForSelect);
        foreach (var expression in expressions)
            expression.VisitColumnReferences(selectVisitor);

        // A window in an aggregate query runs over the *grouped* rows, so its
        // own operand and PARTITION BY / ORDER BY expressions are group-level
        // too: each may name a grouping column or an aggregate, but a bare
        // non-grouped column is Msg 8120 exactly as in the select list
        // (probe-confirmed for an operand, `SUM(amt) OVER ()`, and for a
        // partition key, `PARTITION BY region` — both report the select-list
        // wording). Reaching the window aggregate's operand *directly* is what
        // separates those from the legal nested `SUM(SUM(amt)) OVER ()`, where
        // the operand is itself an aggregate whose own operand stays skipped.
        // Windows are read off the parser's collector rather than walked out of
        // the projection trees, so one buried in an arithmetic expression is
        // covered identically.
        foreach (var window in windows)
        {
            void CheckWindowOperand(Expression? operand) => operand?.VisitColumnReferences(selectVisitor);

            CheckWindowOperand(window.Operand);
            CheckWindowOperand(window.AggregateInfo?.Operand);
            CheckWindowOperand(window.DefaultArg);
            foreach (var partition in window.PartitionBy)
                CheckWindowOperand(partition);
            foreach (var item in window.OrderBy)
                CheckWindowOperand(item.Expr);
        }

        // The surviving walk, not the written one: real runs this pass over the
        // post-fold tree, so a HAVING conjunct it settled while compiling takes
        // its columns out of the check (`HAVING NULL <> b` and
        // `HAVING 1 = 0 AND b > 1` both answer no rows over an ungrouped `b`).
        var havingVisitor = VisitorFor(SimulatedSqlException.ColumnNotInGroupByForHaving);
        fromClause.Having?.VisitSurvivingOperandExpressions(op => op.VisitColumnReferences(havingVisitor));
        if (fromClause.Having is { } having)
        {
            foreach (var inner in PredicateSubqueries(having))
                havingVisitor.OnSubquery!(inner);
        }

        var orderByVisitor = new ColumnReferenceVisitor(
            name =>
            {
                // ORDER BY resolves an unqualified SELECT-output alias before a
                // source column — an alias names an already-validated projection,
                // so it can't be an ungrouped-column violation here.
                if (name.ImmediateQualifier is null)
                {
                    foreach (var outputName in outputColumnNames)
                    {
                        if (name.LeafIs(outputName))
                            return;
                    }
                }

                Check(name, SimulatedSqlException.ColumnNotInGroupByForOrderBy);
            },
            coversSubtree,
            SubqueryCheck(SimulatedSqlException.ColumnNotInGroupByForOrderBy));
        foreach (var item in orderBy)
            item.Expr?.VisitColumnReferences(orderByVisitor);
    }

    /// <summary>
    /// <see cref="ValidateGroupByReferences"/> for a statement re-read for its
    /// whole bind error report: every violation is recorded rather than the
    /// first thrown, judged one expression at a time — the HAVING clause, each
    /// select-list item and window, each ORDER BY item — the way real does.
    /// An expression whose walk meets an unbindable name before any violation
    /// reports none, while one that found its violation first reports every
    /// one it holds, the unbindable names in it notwithstanding (probed
    /// 2026-09-27: <c>HAVING b &gt; 1 AND x1 = 1 AND c = 'x'</c> sends Msg 207
    /// then Msg 8121 for both <c>b</c> and <c>c</c>, <c>HAVING x1 &gt; 1 AND
    /// c = 'x'</c> the Msg 207 alone).
    /// </summary>
    private static void RecordGroupingViolations(
        BindErrorReport report,
        FromSource[] sources,
        List<Expression> expressions,
        List<OrderBySpec> orderBy,
        string[] outputColumnNames,
        FromClause fromClause,
        List<WindowExpression> windows,
        HashSet<(int Source, int Column)> groupedBare,
        Func<ExpressionNode, bool> coversSubtree,
        Func<ExpressionNode, bool> coversCorrelated)
    {
        void Judge(List<Expression> roots, Func<string, SimulatedSqlException> error, bool orderByTerm, List<Selection>? predicateSubqueries = null)
        {
            var references = new List<(Reference? Node, MultiPartName Name)>();
            void AddCorrelated(Selection inner) =>
                VisitCorrelatedReferences(inner, static _ => false, coversCorrelated, (node, name) => references.Add((node as Reference, name)));
            foreach (var root in roots)
            {
                root.Walk((node, shape) =>
                {
                    if (node is AggregateExpression or WindowExpression || coversSubtree(node))
                        return false;
                    foreach (var local in shape.Locals)
                    {
                        if (local is Selection inner)
                            AddCorrelated(inner);
                    }
                    if (shape.Column is { } name)
                        references.Add((node as Reference, name));
                    return true;
                });
            }
            predicateSubqueries?.ForEach(AddCorrelated);

            var start = int.MaxValue;
            var end = -1;
            foreach (var (node, _) in references)
            {
                if (report.Covers(node?.SourceToken))
                {
                    start = Math.Min(start, node!.SourceToken!.StartIndex);
                    end = Math.Max(end, node.SourceToken.StartIndex);
                }
            }
            if (end < 0)
                return;

            var violations = 0;
            foreach (var (node, name) in references)
            {
                var position = report.Covers(node?.SourceToken) ? node!.SourceToken!.StartIndex : -1;
                if (position >= 0 && report.FailedAt(position))
                {
                    if (violations == 0)
                        return;
                    continue;
                }
                if (orderByTerm && name.ImmediateQualifier is null && Array.Exists(outputColumnNames, output => name.LeafIs(output)))
                    continue;
                if (TryResolveSourceColumn(sources, name) is not { } id || groupedBare.Contains(id))
                    continue;
                var source = sources[id.Source];
                var column = source.ColumnNames[id.Column];
                var qualifier = source.WrittenObjectName ?? source.Qualifier;
                violations++;
                report.RecordGroupingViolation(error(qualifier is null ? column : $"{qualifier}.{column}"), position < 0 ? end : position, start, end);
            }
        }

        if (fromClause.Having is { } having)
        {
            var operands = new List<Expression>();
            having.VisitSurvivingOperandExpressions(operands.Add);
            Judge(operands, SimulatedSqlException.ColumnNotInGroupByForHaving, orderByTerm: false, PredicateSubqueries(having));
        }
        foreach (var expression in expressions)
            Judge([expression], SimulatedSqlException.ColumnNotInGroupByForSelect, orderByTerm: false);
        foreach (var window in windows)
        {
            List<Expression> parts = [];
            foreach (var part in (Expression?[])[window.Operand, window.AggregateInfo?.Operand, window.DefaultArg])
            {
                if (part is not null)
                    parts.Add(part);
            }
            parts.AddRange(window.PartitionBy);
            foreach (var item in window.OrderBy)
            {
                if (item.Expr is { } term)
                    parts.Add(term);
            }
            Judge(parts, SimulatedSqlException.ColumnNotInGroupByForSelect, orderByTerm: false);
        }
        foreach (var item in orderBy)
        {
            if (item.Expr is { } term)
                Judge([term], SimulatedSqlException.ColumnNotInGroupByForOrderBy, orderByTerm: true);
        }
    }

    /// <summary>
    /// The structural identity a GROUP BY expression is matched on: its
    /// <see cref="ShapeKey"/>, with each column keyed by the source column it
    /// resolves to rather than by its spelling, so a projection and a grouping
    /// clause that qualify the same column differently still match
    /// (<c>SELECT a + 1 FROM t AS x GROUP BY x.a + 1</c> runs on real) while the
    /// same name read from two sides of a join does not. A name no source
    /// answers (an enclosing query's column) is keyed by its spelling.
    /// Parentheses are transparent to the match, so <c>GROUP BY (a + 1)</c>
    /// covers <c>SELECT a + 1</c> and the reverse.
    /// </summary>
    internal static ShapeKey GroupingKey(FromSource[] sources, Expression expression) =>
        ShapeKey.Of(expression, name => TryResolveSourceColumn(sources, name) is var (source, column) ? (Place(sources, source), column) : name.ToString());

    // Where a source was written, which a key made as the query was parsed and
    // one made as it runs agree on, joins having been dropped in between.
    private static int Place(FromSource[] sources, int source) =>
        sources[source].WrittenPlace is >= 0 and var written ? written : source;

    /// <summary>
    /// Best-effort local resolution for GROUP BY validation: the resolved
    /// (source, column) pair, or null when the name is correlated / outer /
    /// unresolved (or ambiguous — which would already have failed type
    /// resolution). Never raises: recording a diagnostic must not itself throw.
    /// </summary>
    internal static (int Source, int Column)? TryResolveSourceColumn(FromSource[] sources, MultiPartName name)
    {
        try
        {
            var (source, column) = FindSourceColumn(sources, name, reads: false);
            return source < 0 ? null : (source, column);
        }
        catch (SimulatedSqlException)
        {
            return null;
        }
    }

    /// <summary>
    /// A column-type resolver over <paramref name="sources"/> falling back to
    /// <paramref name="outerTypeResolver"/>. Built here rather than as a
    /// closure at the call site so it captures nothing else from there: a
    /// resolver can end up held by a cached plan, which must not reach the
    /// parsing batch.
    /// </summary>
    private static Func<MultiPartName, SqlType> TypeResolverOver(FromSource[] sources, Func<MultiPartName, SqlType>? outerTypeResolver) =>
        name => ResolveColumnTypeAcrossSources(sources, name, outerTypeResolver);

    /// <summary>
    /// Static type-resolution counterpart to <see cref="FindSourceColumn"/>:
    /// returns the column's declared type if it resolves locally across
    /// sources; falls through to <paramref name="outerTypeResolver"/> if
    /// nothing matches; raises Msg 209 on unqualified ambiguity.
    /// <paramref name="forNestedQueries"/> is for the resolver a scope hands
    /// the queries nested in it: a name it answers is a column such a query
    /// reads, noted on its source (<see cref="FromSource.NestedReads"/>).
    /// </summary>
    private static SqlType ResolveColumnTypeAcrossSources(FromSource[] sources, MultiPartName name, Func<MultiPartName, SqlType>? outerTypeResolver, bool forNestedQueries = false)
    {
        // A type is known whether or not the body computes the column.
        var (s, c) = FindSourceColumn(sources, name, reads: false);
        if (s != -1)
        {
            if (forNestedQueries && s >= 0 && c >= 0)
                _ = (sources[s].NestedReads ??= []).Add(c);
            if (probingBinding && s >= 0)
                probedSource ??= sources[s];
            if (sources[s].BackingTable is { RefusesLegacyLobReads: true } && sources[s].Columns[c].Type.IsLegacyLob)
                throw SimulatedSqlException.LegacyLobColumnInPseudoTable();
            // A HeapColumn can carry its MAX-ness in MaxLength while its .Type
            // stays a length-0 "value-width" variant (catalog-view columns
            // like sys.sql_modules.definition are declared this way). Fold that
            // back in so an expression referencing the column (ISNULL /
            // COALESCE / CASE — SMO reads proc bodies as
            // ISNULL(sql_modules.definition, …)) types as MAX and streams as
            // PLP over the wire, rather than losing MAX to the bounded 2-byte
            // length prefix and overflowing on a large value.
            return ColumnTypeWithMaxLength(sources[s].Columns[c]);
        }

        // A placeholder source (skip-mode stand-in for an unresolvable table)
        // means real SQL Server would defer this whole statement's binding, so
        // an unresolved column can't be a compile error — it just belongs to
        // the missing object. Return a placeholder type; the statement is
        // discarded before execution. Without a placeholder in scope, a genuine
        // missing column on a resolvable table stays a Msg 207 even in skip mode
        // (probe-confirmed: real SQL Server errors at compile time here).
        if (AnyPlaceholderSource(sources))
            return SqlType.Int32;
        // A source here that answers to the qualifier settles the name, with no
        // look at an enclosing query whose source of that name has the column:
        // `(SELECT s.a FROM d s) … FROM s` is Msg 207 where only the outer `s`
        // has an `a` (probed 2026-12-30 against SQL Server 2025, in every clause
        // of a subquery, a derived table and an APPLY's body).
        return outerTypeResolver is null || (name.ImmediateQualifier is not null && QualifiesAnySource(sources, name))
            ? throw UnresolvedNameError(sources, name)
            : outerTypeResolver(name);
    }

    /// <summary>
    /// The error for a name no scope could bind. Real splits by <em>what</em>
    /// failed rather than where: a <b>qualified</b> name whose qualifier names
    /// no source in scope is <b>Msg 4104</b> on the whole written identifier
    /// (<c>SELECT zz.id FROM t</c>, and every sibling-scope shape — a derived
    /// table naming a source beside it, a generator's scalar-subquery argument
    /// doing the same), while a known qualifier's missing column
    /// (<c>SELECT t.nosuch FROM t</c>) and any unqualified miss stay
    /// <b>Msg 207</b> on the leaf. Probed against SQL Server 2025 (2026-08-05)
    /// across the select list, WHERE, GROUP BY, ORDER BY, an ON predicate, a
    /// scalar / IN subquery, a derived table, a FROM-less SELECT, a generator's
    /// arguments and an <c>INSERT … SELECT</c>.
    /// </summary>
    /// <remarks>
    /// A source's name followed by an empty part — <c>t..a</c>, <c>t...a</c>
    /// — reads as that source's column named by the empty part with a member
    /// after it, so it is Msg 207 on an empty name (probed 2026-10-21 against
    /// SQL Server 2025, in the select list, WHERE, ON, GROUP BY, ORDER BY and
    /// an UPDATE's WHERE; <c>dbo.t..a</c> and <c>x..a</c> stay Msg 4104).
    /// </remarks>
    private static SimulatedSqlException UnresolvedNameError(FromSource[] sources, MultiPartName name) =>
        IsSourceThenEmptyColumn(sources, name) ? SimulatedSqlException.InvalidColumnName("")
            : name.ImmediateQualifier is not null && !QualifiesAnySource(sources, name)
            ? SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString())
            : SimulatedSqlException.InvalidColumnName(name);

    private static bool IsSourceThenEmptyColumn(FromSource[] sources, MultiPartName name)
    {
        if (name.Count < 3 || name[1].Length != 0)
            return false;
        foreach (var source in sources)
        {
            if (name.PartIs(name[0], source.Qualifier))
                return true;
        }
        return false;
    }

    /// <summary>
    /// A column's declared type with its MAX-ness folded back in: a
    /// <see cref="HeapColumn"/> can carry that in <see cref="HeapColumn.MaxLength"/>
    /// while its <c>Type</c> stays a length-0 "value-width" variant.
    /// </summary>
    private static SqlType ColumnTypeWithMaxLength(HeapColumn column) =>
        column.MaxLength == SqlType.MaxLengthSentinel
            ? SqlType.AsMaxVariant(column.Type)
            : column.Type;

    /// <summary>
    /// <see cref="ResolveColumnTypeAcrossSources"/> as a resolver the DML
    /// paths can hand to <see cref="BooleanExpression.Bind"/> /
    /// <see cref="Expression.GetSqlType"/> — a joined UPDATE / DELETE parses
    /// its own <see cref="FromSource"/> set and needs the same
    /// compile-time column binding a SELECT gets. A query nested in the
    /// statement binds through it too, so what it answers is noted
    /// (<see cref="FromSource.NestedReads"/>).
    /// </summary>
    internal static Func<MultiPartName, SqlType> ColumnTypeResolverFor(FromSource[] sources, Func<MultiPartName, SqlType>? outerTypeResolver = null) =>
        name => ResolveColumnTypeAcrossSources(sources, name, outerTypeResolver, forNestedQueries: true);

    /// <summary>
    /// What the <c>ON</c> of <paramref name="join"/> finds a name through when
    /// its own sources have none: the left sides it is applied to
    /// (<see cref="JoinSpec.AppliedTo"/>), then <paramref name="outer"/>.
    /// </summary>
    internal static Func<MultiPartName, SqlType>? PastOwnScope(JoinSpec join, FromSource[] sources, Func<MultiPartName, SqlType>? outer)
    {
        for (var i = (join.AppliedTo?.Length ?? 0) - 1; i >= 0; i--)
        {
            var (left, past) = (sources[join.AppliedTo![i].Start..join.AppliedTo[i].End], outer);
            outer = name => ResolveColumnTypeAcrossSources(left, name, past);
        }
        return outer;
    }

    /// <summary>
    /// The compile-time resolver for DML written against a view whose body
    /// reads several sources: with no single base table to translate to, the
    /// name binds on its leaf against the view's own output columns and takes
    /// the type declared there. Qualifiers are ignored, matching the per-row
    /// resolver the join-view UPDATE path builds; anything else is Msg 207.
    /// </summary>
    internal static Func<MultiPartName, SqlType> ViewOutputColumnTypeResolver(Database database, Schemas.View view) =>
        name =>
        {
            var collation = database.Collation;
            foreach (var column in view.OutputColumns)
            {
                if (collation.Equals(column.Name, name.Leaf))
                    return ColumnTypeWithMaxLength(column);
            }
            throw SimulatedSqlException.InvalidColumnName(name);
        };

    /// <summary>
    /// Whether <paramref name="name"/>'s qualifier — when it carries one — is
    /// the single-table DML target <em>as written</em>. That is the only
    /// qualifier such a statement admits: <c>UPDATE dbo.t SET id = t.id</c>,
    /// <c>UPDATE t SET id = dbo.t.id</c> and <c>UPDATE v SET id = v.id</c> all
    /// bind — a schema or database part only when it is the target's own —
    /// while <c>UPDATE v SET id = t.id</c> does not — even though
    /// <c>t</c> is the view's base table — and every other qualifier is
    /// Msg 4104 whether or not its leaf names a real column (probed against
    /// SQL Server 2025, 2026-08-05, for the SET list and the WHERE of both
    /// <c>UPDATE</c> and <c>DELETE</c>).
    /// </summary>
    internal static bool QualifierIsDmlTarget(Database database, MultiPartName targetName, MultiPartName name) =>
        name.ImmediateQualifier is not { } qualifier
            || (database.Collation.Equals(qualifier, targetName.Leaf) && FromSource.PrefixNames(FromSource.Resolved(targetName, database), name, name.Count - 1));

    /// <summary>
    /// The single-table DML counterpart: a compile-time resolver mirroring the
    /// per-row resolver an UPDATE / DELETE with no FROM clause builds — the
    /// name binds on its leaf against the target's columns, through the view's
    /// own projection when the statement goes through one, and a leaf that
    /// names nothing is Msg 207. A qualifier that isn't
    /// <paramref name="targetName"/> is Msg 4104 ahead of the leaf lookup, per
    /// <see cref="QualifierIsDmlTarget"/>.
    /// </summary>
    /// <remarks>
    /// The resolver holds the database rather than the batch: a subquery the
    /// statement holds keeps its enclosing resolver, and a cached plan must
    /// reach no batch (see <c>PlanCacheCaptureAudit</c>).
    /// </remarks>
    internal static Func<MultiPartName, SqlType> TargetColumnTypeResolver(Database database, MultiPartName targetName, HeapTable table, Schemas.View? sourceView) =>
        name =>
        {
            var collation = database.Collation;
            if (!QualifierIsDmlTarget(database, targetName, name))
            {
                // The target's name followed by an empty part reads as its
                // column named by the empty part (see UnresolvedNameError).
                throw name.Count >= 3 && name[1].Length == 0 && collation.Equals(name[0], targetName.Leaf)
                    ? SimulatedSqlException.InvalidColumnName("")
                    : SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString());
            }
            if (sourceView is not null)
            {
                var v = sourceView.OrdinalOf(name);
                if (v < 0)
                    throw SimulatedSqlException.InvalidColumnName(name);
                var baseOrdinal = sourceView.BaseColumnOrdinals[v];
                // A derived column reads as the view computes it — a windowed
                // or row-limited view's (a ROW_NUMBER's rn) off the body's own
                // rows.
                return ColumnTypeWithMaxLength(baseOrdinal >= 0 ? table.Columns[baseOrdinal] : sourceView.OutputColumns[v]);
            }
            for (var k = 0; k < table.Columns.Length; k++)
            {
                if (table.Names.Equals(table.Columns[k].Name, name.Leaf))
                    return ColumnTypeWithMaxLength(table.Columns[k]);
            }
            return (GraphColumns.FindPseudoColumn(table.Columns, name) is var pseudo and >= 0) || (pseudo = HeapColumn.FindKeyPseudoColumn(table.Columns, name)) >= 0
                ? ColumnTypeWithMaxLength(table.Columns[pseudo])
                : throw SimulatedSqlException.InvalidColumnName(name);
        };

    /// <summary>
    /// Parses a DML statement's <c>WHERE</c> with
    /// <paramref name="resolveColumnType"/> installed as the enclosing scope —
    /// the same chaining <see cref="ConsumeWhereOrderByWithOuterScope"/> gives
    /// a SELECT, so a subquery inside the predicate resolves the statement's
    /// target columns while typing its own projection — then binds the
    /// predicate itself through <see cref="BooleanExpression.Bind"/>.
    /// </summary>
    internal static BooleanExpression ParseAndBindPredicate(ParserContext context, Func<MultiPartName, SqlType> resolveColumnType, FromSource[]? matchSources = null, JoinSpec[]? matchJoins = null)
    {
        if (context.TargetReads is { } targetReads)
            resolveColumnType = NotingReads(resolveColumnType, targetReads);
        // An aggregate the WHERE registers at its own level — one an enclosing
        // subquery moved here included — has no query to aggregate in: Msg 147.
        var whereAggregates = new List<AggregateExpression>();
        BooleanExpression predicate;
        // A joined UPDATE / DELETE's WHERE takes a MATCH over its FROM sources.
        using (ParserScope.Enter(ref context.MatchScope, matchSources is null ? null : new MatchScope { Sources = matchSources, Joins = matchJoins }))
        // Its FROM sources are the scope a sql:column in an XML method there
        // binds against (probed 2026-10-16 against SQL Server 2025).
        using (ParserScope.Enter(ref context.ScopeSources, matchSources ?? context.ScopeSources))
        using (ParserScope.Enter(ref context.OuterTypeResolver, resolveColumnType))
        // A DML WHERE is one of the eight clauses real's Msg 11720 names, and
        // it says so for an UPDATE / DELETE / MERGE as readily as for a SELECT
        // (probe-confirmed 2026-08-05: `DELETE FROM t WHERE n = NEXT VALUE FOR s`).
        using (context.EnterNextValueForScope(NextValueForScope.Clause))
        using (ParserScope.Enter(ref context.AggregateCollector, whereAggregates))
        {
            predicate = BooleanExpression.Parse(context);
        }
        RefuseClauseAggregates(context.Batch, whereAggregates, static () => SimulatedSqlException.AggregateInWhereClause());
        predicate.BindCarryingTypeChecks(context.Batch, resolveColumnType);
        predicate = BooleanExpression.OrderedForFilter(BooleanExpression.SimplifyForFilter(predicate, context), context.Batch, resolveColumnType);
        if (matchSources is null || matchJoins is null)
            return predicate;
        List<BooleanExpression> filter = [predicate];
        OrderForSeeks(matchSources, matchJoins, filter, binding: true);
        return filter[0];
    }

    /// <summary>
    /// <paramref name="resolveColumnType"/> adding each name it answers to
    /// <paramref name="reads"/>. Built here so it captures nothing else: a
    /// subquery keeps the resolver, and a cached plan must reach no parse.
    /// </summary>
    private static Func<MultiPartName, SqlType> NotingReads(Func<MultiPartName, SqlType> resolveColumnType, List<string> reads) =>
        name =>
        {
            var type = resolveColumnType(name);
            reads.Add(name.Leaf);
            return type;
        };

    /// <summary>
    /// True when any source in the set is a skip-mode placeholder (a stand-in
    /// for an unresolvable table). See <see cref="FromSource.IsPlaceholder"/>.
    /// </summary>
    internal static bool AnyPlaceholderSource(FromSource[] sources)
    {
        foreach (var source in sources)
        {
            if (source.IsPlaceholder)
                return true;
        }
        return false;
    }

    /// <summary>
    /// <paramref name="expressions"/> with each bare reference to a source
    /// column that source re-draws per row (<see cref="FromSource.VolatileRefresh"/>)
    /// replaced by the expression that draws it — a body passing a nested
    /// body's drawn column through draws it too, as real merges the two.
    /// </summary>
    private static List<Expression> PassThroughDrawnColumns(List<Expression> expressions, FromSource[] sources)
    {
        List<Expression>? substituted = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (Unaliased(expressions[i]) is not Reference reference)
                continue;
            var (s, c) = FindSourceColumnOfAnyKind(sources, reference.ReferencedName);
            if (s < 0 || sources[s].VolatileRefresh is not { } drawn)
                continue;
            var at = Array.IndexOf(drawn.Ordinals, c);
            if (at < 0)
                continue;
            substituted ??= [.. expressions];
            substituted[i] = drawn.Expressions[at];
        }
        return substituted ?? expressions;
    }

    /// <summary>
    /// Whether an ORDER BY key reads a per-call-varying projection — written
    /// out, by ordinal, or by the select-list alias of such a column — which is
    /// what makes a <c>TOP</c> / <c>OFFSET</c> body draw the value itself.
    /// </summary>
    private static bool OrderKeysDrawPerCall(List<OrderBySpec> orderBy, List<Expression> expressions, string[] outputColumnNames)
    {
        foreach (var spec in orderBy)
        {
            var key = spec.IsOrdinal
                ? (spec.Ordinal >= 1 && spec.Ordinal <= expressions.Count ? expressions[spec.Ordinal - 1] : null)
                : spec.Expr;
            if (key is not null && VolatileProjection.DrawsPerCall(key))
                return true;
            if (spec is { MayNameAlias: true, Expr: { } written } && Unparenthesized(written) is Reference { ReferencedName: { ImmediateQualifier: null } name })
            {
                for (var i = 0; i < outputColumnNames.Length && i < expressions.Count; i++)
                {
                    if (name.LeafIs(outputColumnNames[i]) && VolatileProjection.DrawsPerCall(expressions[i]))
                        return true;
                }
            }
        }
        return false;

        static Expression Unparenthesized(Expression expression) =>
            expression is Parenthesized { Wrapped: var inner } ? Unparenthesized(inner) : expression;
    }

    /// <summary>
    /// Finds, per catalog-view source, an equality that can narrow it to a seek:
    /// a top-level AND-conjunct <c>&lt;key&gt; = &lt;comparand&gt;</c> (either
    /// operand order), or the equality family of an <c>IN</c> list over one key,
    /// where the key is one of the source's seekable columns
    /// (<see cref="SeekColumnsOf"/>) and every comparand holds one value for the
    /// execution (<see cref="IsConstantForOneExecution"/>). Where several
    /// conjuncts qualify, the best-ranked column wins. Returns each narrowed
    /// source with its column and comparands; the caller rebuilds its plan
    /// through the pushdown-carrying <c>ForCatalogView</c>.
    /// </summary>
    private static List<(int Index, string Column, Expression[] Comparands)> DetectCatalogPushdowns(
        FromSource[] sources,
        JoinSpec[] joins,
        List<BooleanExpression> excluders)
    {
        List<(int, string, Expression[])> found = [];
        if (sources.Length == 0)
            return found;

        // WHERE conjuncts, plus the ON conjuncts of inner joins — for an inner
        // join the two are interchangeable, so an ON equality narrows the
        // generator exactly as safely as a WHERE one. A CROSS / comma level
        // supplies no NULLs either, so a WHERE equality narrows a source it
        // joins (SMO's `master.sys.databases AS dtb, sys.tables AS tbl …
        // WHERE tbl.name = @p`). An outer join's ON is
        // deliberately excluded here: dropping rows from the null-supplying
        // side turns matched rows into null-extended ones, and the residual
        // predicate that makes every other narrowing safe cannot undo that.
        var conjuncts = new List<BooleanExpression>();
        foreach (var excluder in excluders)
            excluder.CollectConjuncts(conjuncts);
        var innerJoined = new bool[sources.Length];
        innerJoined[0] = true;
        for (var i = 0; i < joins.Length && i + 1 < sources.Length; i++)
        {
            if (joins[i].Kind is not (JoinKind.Inner or JoinKind.Cross))
                continue;
            innerJoined[i + 1] = innerJoined[i];
            joins[i].OnPredicate?.CollectConjuncts(conjuncts);
        }

        for (var index = 0; index < sources.Length; index++)
        {
            if (!innerJoined[index] || SeekColumnsOf(sources[index]) is not { } pushColumns)
                continue;
            if (MatchBestConjunct(conjuncts, sources, index, pushColumns) is { } direct)
                found.Add((index, direct.Column, direct.Comparands));
        }

        // A LEFT join's own ON conjunct that reads only its right side and a
        // constant narrows that side exactly: a right row failing it can match
        // no left row, and the join re-checks the whole ON regardless. Taken
        // only where the ON has no equi-join key, since a key lets the join
        // probe the whole view's persisted index, which a narrowed copy loses.
        for (var level = 1; level < sources.Length; level++)
        {
            var join = joins[level - 1];
            if (join is not { Kind: JoinKind.Left, GroupCount: 1, OnPredicate: { } on }
                || innerJoined[level]
                || SeekColumnsOf(sources[level]) is not { } pushColumns)
            {
                continue;
            }
            var onConjuncts = new List<BooleanExpression>();
            on.CollectConjuncts(onConjuncts);
            if (onConjuncts.Exists(conjunct => TryExtractEquiKey(conjunct, sources, level, out _)))
                continue;
            if (MatchBestConjunct(onConjuncts, sources, level, pushColumns) is { } own)
                found.Add((level, own.Column, own.Comparands));
        }

        // Transitive closure, one hop, which is the shape real derives: given
        // `ic.object_id = t.object_id` in WHERE and `ic.object_id =
        // col.object_id` in an inner join's ON, real seeks BOTH catalog tables
        // by the outer value rather than seeking one and scanning the other.
        // Without this the joined side stays a full scan and dominates
        // everything the direct pushdown saved.
        foreach (var (index, column, comparands) in found.ToArray())
        {
            if (!innerJoined[index])
                continue;
            for (var other = 0; other < sources.Length; other++)
            {
                if (other == index || !innerJoined[other]
                    || found.Exists(f => f.Item1 == other)
                    || SeekColumnsOf(sources[other]) is not { } otherColumns)
                {
                    continue;
                }
                if (LinksSameColumn(conjuncts, sources, index, column, other, otherColumns) is { } linked)
                    found.Add((other, linked, comparands));
            }
        }
        return found;
    }

    /// <summary>
    /// The columns a pushed-down equality may narrow <paramref name="source"/>
    /// on, best first: every ranked seek column of a cacheable catalog view,
    /// else the columns a view's filtered generator keys; null for a source
    /// that isn't a catalog view or offers neither.
    /// </summary>
    private static string[]? SeekColumnsOf(FromSource source) => source.BackingCatalogView switch
    {
        { SeekColumns: { } ranked } => ranked,
        { PushdownColumns: { } keyed, FilteredRowGenerator: not null } => keyed,
        _ => null,
    };

    /// <summary>
    /// The conjunct keying <c>sources[index]</c> on its best-ranked column of
    /// <paramref name="pushColumns"/> against execution constants — an equality
    /// in either operand order, or an <c>IN</c> list / OR-of-equalities whose
    /// every member equates that one column. Ties go to the earlier conjunct.
    /// </summary>
    private static (string Column, Expression[] Comparands)? MatchBestConjunct(
        List<BooleanExpression> conjuncts,
        FromSource[] sources,
        int index,
        string[] pushColumns)
    {
        (string Column, Expression[] Comparands)? best = null;
        var bestRank = int.MaxValue;
        foreach (var conjunct in conjuncts)
        {
            (string Column, Expression[] Comparands)? match = null;
            if (conjunct.TryGetEqualityOperands(out var left, out var right))
            {
                if ((MatchPushdownKey(left, right, sources, index, pushColumns)
                    ?? MatchPushdownKey(right, left, sources, index, pushColumns)) is { } single)
                {
                    match = (single.Column, [single.Comparand]);
                }
            }
            else if (conjunct.TryGetEqualityFamily(out var pairs))
            {
                match = MatchPushdownFamily(pairs, sources, index, pushColumns);
            }
            if (match is not { } found)
                continue;
            var rank = Array.IndexOf(pushColumns, found.Column);
            if (rank < bestRank)
            {
                best = found;
                bestRank = rank;
            }
        }
        return best;
    }

    // Every member of an IN list / OR-of-equalities equating the same push
    // column of sources[index] with an execution constant: that column and the
    // constants, in written order; else null.
    private static (string Column, Expression[] Comparands)? MatchPushdownFamily(
        List<(Expression Left, Expression Right)> pairs,
        FromSource[] sources,
        int index,
        string[] pushColumns)
    {
        string? column = null;
        var comparands = new Expression[pairs.Count];
        for (var i = 0; i < pairs.Count; i++)
        {
            var (left, right) = pairs[i];
            if ((MatchPushdownKey(left, right, sources, index, pushColumns)
                ?? MatchPushdownKey(right, left, sources, index, pushColumns)) is not { } member
                || (column is not null && !ReferenceEquals(column, member.Column)))
            {
                return null;
            }
            column = member.Column;
            comparands[i] = member.Comparand;
        }
        return column is null ? null : (column, comparands);
    }

    /// <summary>
    /// Whether some conjunct equates <c>sources[index].&lt;column&gt;</c> with a
    /// pushdown column of <c>sources[other]</c>, and if so which of the other
    /// source's columns it is — the link that carries an already-known
    /// comparand across an inner join.
    /// </summary>
    private static string? LinksSameColumn(
        List<BooleanExpression> conjuncts,
        FromSource[] sources,
        int index,
        string column,
        int other,
        string[] otherColumns)
    {
        foreach (var conjunct in conjuncts)
        {
            if (!conjunct.TryGetEqualityOperands(out var left, out var right))
                continue;
            if (NamesSourceColumn(left, sources, index, column) && ResolvePushColumn(right, sources, other, otherColumns) is { } forward)
                return forward;
            if (NamesSourceColumn(right, sources, index, column) && ResolvePushColumn(left, sources, other, otherColumns) is { } reversed)
                return reversed;
        }
        return null;
    }

    private static bool NamesSourceColumn(Expression expression, FromSource[] sources, int index, string column) =>
        ColumnNamedOf(expression, sources, index) is { } named && BuiltInToken.Equals(column, named);

    private static string? ResolvePushColumn(Expression expression, FromSource[] sources, int index, string[] pushColumns) =>
        ColumnNamedOf(expression, sources, index) is { } named ? Array.Find(pushColumns, pushColumn => BuiltInToken.Equals(pushColumn, named)) : null;

    // The column of sources[index] the expression is a bare reference to,
    // qualified or not, else null.
    private static string? ColumnNamedOf(Expression expression, FromSource[] sources, int index)
    {
        if (expression is not Reference reference)
            return null;
        var (source, column) = FindSourceColumn(sources, reference.ReferencedName, reads: false);
        return source == index ? sources[index].ColumnNames[column] : null;
    }

    // When `keySide` is a column reference to the catalog source naming one of
    // `pushColumns`, and `valueSide` holds one value for the whole execution,
    // returns the canonical column name (from `pushColumns`) paired with the
    // comparand; else null.
    private static (string Column, Expression Comparand)? MatchPushdownKey(
        Expression keySide,
        Expression valueSide,
        FromSource[] sources,
        int index,
        string[] pushColumns)
    {
        return IsConstantForOneExecution(valueSide, sources) && ResolvePushColumn(keySide, sources, index, pushColumns) is { } column
            ? (column, valueSide)
            : null;
    }

    /// <summary>
    /// Whether the comparand holds a single value across one execution of this
    /// plan, which is what lets the seek run once instead of per row.
    /// </summary>
    /// <remarks>
    /// A row-independent expression (literal, variable, parameter) obviously
    /// qualifies. So does a reference no source of <em>this</em> query answers:
    /// it can only be an enclosing query's column, and a correlated body
    /// re-executes once per outer row, so it is fixed for the duration of each
    /// execution. That second case is what a correlated
    /// catalog read looks like — <c>WHERE ic.object_id = t.object_id</c>
    /// inside a <c>CROSS APPLY</c> — and admitting it is the difference
    /// between regenerating the whole view per outer row and seeking one
    /// object, which is how real plans the same query (an index seek carrying
    /// OUTER REFERENCES). One beside a source whose object is missing is never
    /// taken, since what that would have answered isn't known.
    /// </remarks>
    private static bool IsConstantForOneExecution(Expression valueSide, FromSource[] sources)
    {
        if (valueSide.IsRowIndependent)
            return true;
        return valueSide is Reference reference && !AnyPlaceholderSource(sources)
            && FindSourceColumn(sources, reference.ReferencedName, reads: false).SourceIndex < 0;
    }

    /// <summary>
    /// Moves each aggregate whose operand reads only an <em>enclosing</em>
    /// query's columns, such as <c>(SELECT MAX(t.col) FROM u)</c> inside a
    /// query over <c>t</c>, to that query's collector: real binds it there,
    /// which makes the enclosing query an aggregate query collapsing to one row
    /// per group. The same instance moves, so the nested expression tree keeps
    /// referencing it and reads the value the owning query binds.
    /// </summary>
    /// <remarks>
    /// An aggregate reading no column at all (<c>COUNT(*)</c>, <c>MAX(1)</c>)
    /// stays, and one reading an enclosing query's column beside a column of
    /// its own is real's Msg 8124; an operand reading two enclosing scopes is
    /// judged again once it has moved one level out, where one of them is
    /// local.
    /// <para>A name that resolves in <em>no</em> scope isn't that case at all:
    /// it is real's Msg 207, which real reports at compile time (probe-confirmed
    /// — <c>HAVING MAX(nosuchcol) = 1</c> refuses a <c>CREATE VIEW</c> outright,
    /// while the genuinely-outer <c>(SELECT MAX(t.a) FROM u)</c> creates). The
    /// enclosing type resolver is what tells the two apart; it raises Msg 207
    /// itself once the scope chain runs out.</para>
    /// </remarks>
    internal static void RehomeAggregatesOverOuterScope(
        BatchContext parseBatch,
        FromSource[] sources,
        List<AggregateExpression> aggregates,
        Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        // A placeholder source means the statement's whole binding defers to
        // the missing object, so an unresolved name says nothing about scope.
        if (AnyPlaceholderSource(sources))
            return;

        List<AggregateExpression>? rehomed = null;
        foreach (var aggregate in aggregates)
        {
            // Walk the operand, not the aggregate: VisitColumnReferences on an
            // AggregateExpression deliberately skips its own operand so the
            // GROUP BY containment rule sees only bare references.
            if (aggregate.Operand is not { } operand)
                continue;

            var referenced = 0;
            var resolvedHere = 0;
            List<MultiPartName>? unresolved = null;
            try
            {
                void Visit(MultiPartName name)
                {
                    referenced++;
                    if (FindSourceColumn(sources, name).SourceIndex >= 0)
                        resolvedHere++;
                    else
                        (unresolved ??= []).Add(name);
                }
                operand.VisitColumnReferences(Visit);

                // An approximate percentile's fraction is part of what it
                // aggregates: an enclosing query's column there beside a column
                // of this scope is Msg 8124, and a column of the scope that owns
                // the call Msg 8726 — unless its source is one constant row,
                // which real folds to a constant first (probed 2026-09-29
                // against SQL Server 2025).
                var fractionVaries = false;
                if (aggregate.Kind is AggregateKind.ApproxPercentileCont or AggregateKind.ApproxPercentileDisc)
                {
                    aggregate.Separator?.VisitColumnReferences(name =>
                    {
                        Visit(name);
                        var sourceIndex = FindSourceColumn(sources, name).SourceIndex;
                        if (sourceIndex >= 0 && sources[sourceIndex].LateralPlan is not { IsSingleConstantRow: true })
                            fractionVaries = true;
                    });
                }

                if (unresolved is null)
                {
                    // Real settles it after the rest of the statement has
                    // bound, so any other binder error outranks it.
                    if (fractionVaries)
                    {
                        var notConstant = SimulatedSqlException.PercentileInputNotConstant(aggregate.Kind == AggregateKind.ApproxPercentileCont ? "APPROX_PERCENTILE_CONT" : "APPROX_PERCENTILE_DISC");
                        if (parseBatch.Parser.SecurableSink is null)
                            throw notConstant;
                        parseBatch.Parser.PendingBindError ??= notConstant;
                    }
                    continue;
                }

                // Resolve the outer scope chain before concluding anything: with no
                // enclosing scope at all, or with one that doesn't know the name,
                // this is a bad column reference rather than an outer-bound
                // aggregate.
                foreach (var name in unresolved)
                {
                    if (outerTypeResolver is null)
                        throw UnresolvedNameError(sources, name);
                    _ = outerTypeResolver(name);
                }
            }
            catch (SimulatedSqlException) when (parseBatch.BindErrors is not null)
            {
                // Typing the operand records each unbindable name where it
                // sits — COUNT never types its operand otherwise.
                _ = operand.GetSqlType(parseBatch, name => ResolveColumnTypeAcrossSources(sources, name, outerTypeResolver));
                continue;
            }

            // A refused aggregate leaves this scope's list too, so no later
            // placement check refuses it a second time.
            if (resolvedHere > 0)
                RefuseAggregatePlacement(parseBatch, aggregate, SimulatedSqlException.OuterReferenceMixedInAggregate());
            else if (!MoveToEnclosingQuery(parseBatch, aggregate, parseBatch.Parser.EnclosingAggregateCollector))
                throw new NotSupportedException("An aggregate over an enclosing query's columns, with no enclosing query collecting aggregates, isn't modeled.");
            (rehomed ??= []).Add(aggregate);
        }

        if (rehomed is not null)
            _ = aggregates.RemoveAll(rehomed.Contains);
    }

    /// <summary>
    /// Hands <paramref name="aggregate"/>, which reads only columns from outside
    /// the scope it was written in, to <paramref name="enclosing"/>, walking
    /// through any <c>APPLY</c> boundary on the way — one whose left side it
    /// reads is Msg 4101. False when there is no enclosing collector at all.
    /// </summary>
    internal static bool MoveToEnclosingQuery(BatchContext parseBatch, AggregateExpression aggregate, List<AggregateExpression>? enclosing)
    {
        while (enclosing is ApplyAggregateBoundary boundary)
        {
            var readsLeft = false;
            aggregate.Operand?.VisitColumnReferences(name => readsLeft |= FindSourceColumn(boundary.LeftSources, name).SourceIndex >= 0);
            if (readsLeft)
            {
                RefuseAggregatePlacement(parseBatch, aggregate, SimulatedSqlException.AggregateOverApplyLeftSide());
                return true;
            }
            enclosing = boundary.Enclosing;
        }
        if (enclosing is null)
            return false;
        aggregate.ReadsEnclosingGroup = true;
        enclosing.Add(aggregate);
        return true;
    }

    /// <summary>
    /// Raises <paramref name="error"/>, an aggregate standing where real
    /// refuses one, or records it in the statement's binder report when one is
    /// being gathered.
    /// </summary>
    internal static void RefuseAggregatePlacement(BatchContext parseBatch, AggregateExpression aggregate, SimulatedSqlException error)
    {
        if (parseBatch.BindErrors?.RecordAggregatePlacement(error, aggregate) != true)
            throw error;
    }

    /// <summary>
    /// Refuses with <paramref name="error"/> the first aggregate a clause that
    /// can own none collected — an <c>UPDATE</c>'s <c>SET</c> list, a
    /// <c>MERGE</c>'s <c>ON</c>, <c>WHEN</c> condition or action — whether
    /// written there or moved there from a subquery reading only the
    /// statement's columns.
    /// </summary>
    internal static void RefuseClauseAggregates(BatchContext parseBatch, List<AggregateExpression> collected, Func<SimulatedSqlException> error)
    {
        if (collected.Count > 0)
            RefuseAggregatePlacement(parseBatch, collected[0], error());
    }

    /// <summary>
    /// The securable a FROM source's columns carry grants on — its backing table
    /// or view. Null when the source has none (derived table, catalog view,
    /// temp table), or when the source was reached through a synonym: a synonym
    /// takes no column grants at all, so such a reference is checked
    /// object-grain against the synonym itself.
    /// </summary>
    private static Schemas.SchemaObject? ColumnGrantableSecurable(FromSource source) =>
        source.ViaSynonym is not null ? null
            : source.BackingTable is { } table ? (table.Name.StartsWith('#') || table.IsTableVariable ? null : table)
            : source.BackingView;

    /// <summary>
    /// What a query's reads of <paramref name="source"/>'s columns are filed
    /// under: its securable, or the synonym it was written by, whose columns
    /// are those of the object behind, apart from what the query reads of that
    /// object by name. Null for a source that is none.
    /// </summary>
    private static Schemas.SchemaObject? ReadsFiledUnder(FromSource source) =>
        source.ViaSynonym is { } synonym ? source.BackingTable is not null || source.BackingView is not null ? synonym : null
            : ColumnGrantableSecurable(source);

    private static ColumnReadTarget NewReadTarget(FromSource source) =>
        source.BackingTable is { } table ? new ColumnReadTarget(table) : new ColumnReadTarget(source.BackingView!);

    /// <summary>
    /// The sorting / grouping rejection for a type <see cref="SqlType.IsIncomparable"/>
    /// marks, dispatched to the number real gives that family: <b>Msg 306</b>
    /// for the legacy <c>text</c> / <c>ntext</c> / <c>image</c> trio,
    /// <b>Msg 305</b> for <c>xml</c>, <b>Msg 42213</b> for <c>vector</c>,
    /// <b>Msg 13636</b> (state 2) for <c>json</c>, and
    /// <b>Msg 249</b> — the only one that names <paramref name="clause"/> — for
    /// the two spatial types. An encrypted value, whose key is
    /// <paramref name="key"/>, is <b>Msg 33277</b>. DISTINCT and the deduping set operators make no such split; they
    /// report one message across all three families.
    /// </summary>
    internal static SimulatedSqlException NotComparableInClause(SqlType type, string clause, Expression? key) =>
        type.IsLegacyLob ? SimulatedSqlException.LobTypesCannotBeComparedOrSorted()
        : type is XmlSqlType ? SimulatedSqlException.XmlCannotBeComparedOrSorted()
        : type is VectorSqlType ? SimulatedSqlException.VectorCannotBeComparedOrSorted()
        : type is JsonSqlType ? SimulatedSqlException.JsonCannotBeComparedOrSorted(2)
        : type is EncryptedSqlType encrypted ? SimulatedSqlException.EncryptionSchemeMismatch(
            [SqlType.NameRead(key) ?? "?"], encrypted.SchemeText, clause == "ORDER BY" ? SimulatedSqlException.OrderingEncryption : SimulatedSqlException.EqualityEncryption)
        : SimulatedSqlException.TypeNotComparableInClause(type, clause);

    /// <summary>
    /// Raises <b>Msg 451</b> when <paramref name="type"/> reached an output
    /// slot still carrying an unresolved collation. The tail names the clause
    /// and the slot's 1-based ordinal — <c>SELECT</c> and <c>ORDER BY</c> count
    /// from their own first term, <c>GROUP BY</c> from 2 because the grouped
    /// projection real builds carries one column ahead of the keys (all
    /// probe-confirmed against SQL Server 2025).
    /// </summary>
    private static void RequireSettledOutputCollation(SqlType type, string clause, int ordinal)
    {
        if (UnresolvedCollation.On(type) is { } conflict)
        {
            throw SimulatedSqlException.UnresolvedCollationInOutputColumn(
                conflict.RightName, conflict.LeftName, conflict.OperatorName, clause, ordinal);
        }
    }

    /// <summary>
    /// Builds the plan for a SELECT whose FROM clause has at least one
    /// source (and possibly JOINs). Static work — output schema, validation
    /// of ordinal ORDER BY items, LOB-in-DISTINCT/ORDER-BY checks — happens
    /// here. The deferred closure runs per <see cref="Execute"/> call,
    /// accepting the outer-row resolver and dispatching to the aggregate or
    /// simple projection path; each row tuple (one byte[] per source, null
    /// in unmatched LEFT-JOIN slots) is decoded column-by-column on demand
    /// and projected through <see cref="Expression.Run(RuntimeContext)"/>.
    /// </summary>
    private static Selection BuildSqlProjection(
        BatchContext parseBatch,
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        FromClause fromClause,
        bool distinct,
        Expression? topExpression,
        bool topPercent,
        bool topWithTies,
        List<AggregateExpression> aggregates,
        List<WindowExpression> windows,
        QueryScope scope,
        bool isAssignmentOnly,
        MultiPartName? intoTarget,
        Dictionary<Schemas.SchemaObject, ColumnReadTarget>? readColumnSink,
        bool notesDemand = true)
    {
        using var bindingMemo = SourceBindingMemo.Enter(sources);
        RecordIndexedViewShape(parseBatch, sources, joins, fromClause, distinct, topExpression, aggregates, windows, expressions);

        RehomeAggregatesOverOuterScope(parseBatch, sources, aggregates, parseBatch.Parser.OuterTypeResolver ?? scope.OuterTypeResolver);

        // What WHERE aggregated is only legal once it has moved to the query
        // whose columns it reads.
        if (fromClause.WhereAggregates is { } whereAggregates && whereAggregates.Find(aggregates.Contains) is { } whereAggregate)
            RefuseAggregatePlacement(parseBatch, whereAggregate, SimulatedSqlException.AggregateInWhereClause());

        // Convert a comma-join / CROSS JOIN carrying an equi-join predicate in
        // WHERE into an INNER JOIN, so it rides the equi-join seek / hash path
        // instead of the O(L×R) nested loop. Value-independent, so it's done
        // once here and the rewritten array is captured in the cached plan.
        // A parenthesized join group's connecting join spans multiple slots;
        // the comma→equi rewrite assumes a single-source right operand, so skip
        // it when a group is present (the group folds via the nested-loop path).
        if (!ContainsJoinGroup(joins))
            joins = RewriteCommaJoinsToEquiJoins(sources, joins, fromClause.Excluders);

        // Catalog-view predicate pushdown: when the leftmost source is a
        // pushdown-aware catalog view (sys.columns etc.) and WHERE carries a
        // top-level `<key> = <row-independent comparand>` conjunct, rebuild the
        // source's generator plan so it enumerates only matching objects instead
        // of materializing every row. Value-independent decision (compiled into
        // the shared plan); the comparand's value is resolved per execution. The
        // full WHERE still runs as a residual filter, so this can only narrow the
        // generator output, never change the result.
        foreach (var (pushIndex, pushColumn, pushComparands) in DetectCatalogPushdowns(sources, joins, fromClause.Excluders))
        {
            var pushSource = sources[pushIndex];
            sources[pushIndex] = new FromSource(
                qualifier: pushSource.Qualifier,
                columnNames: pushSource.ColumnNames,
                columns: pushSource.Columns,
                storedSchema: pushSource.StoredSchema,
                storageOrdinals: pushSource.StorageOrdinals,
                lobStore: pushSource.LobStore,
                rows: pushSource.Rows,
                lateralPlan: ForCatalogView(pushSource.BackingCatalogView!, pushSource.BackingCatalogDatabase!, pushColumn, pushComparands, pushSource.LateralPlan?.ReadsCatalogDirty == true),
                materializeOnce: true,
                backingCatalogView: pushSource.BackingCatalogView,
                backingCatalogDatabase: pushSource.BackingCatalogDatabase,
                writtenObjectName: pushSource.WrittenObjectName,
                unaliasedName: pushSource.UnaliasedName,
                catalogSeek: true)
                .Named(pushSource.ColumnNaming);
            bindingMemo.Memo.Rekey(sources);
        }

        var orderBy = fromClause.OrderBy;
        if (topWithTies && orderBy.Count == 0)
            throw SimulatedSqlException.TopWithTiesRequiresOrderBy();
        FoldOuterFilterIntoConstantUnions(parseBatch, sources, [
            .. fromClause.Excluders,
            .. joins.Where(static join => join.Kind == JoinKind.Inner && join.OnPredicate is not null).Select(static join => join.OnPredicate!),
        ]);
        var browse = TakeBrowseStatement(parseBatch, scope, intoTarget, isAssignmentOnly);
        var browseFlattened = !browse && FlattensForBrowse(parseBatch.Parser, intoTarget, isAssignmentOnly);
        var browsePassesRows = !distinct && aggregates.Count == 0 && fromClause.GroupingSets.Count == 0 && fromClause.Having is null;
        var browseHidden = (browse || browseFlattened) && browsePassesRows
            ? AppendBrowseHiddenColumns(sources, expressions)
            : 0;
        HeapTable? graphIdentityTable = null;
        var graphIdentityHidden = !browse && !browseFlattened && browsePassesRows && parseBatch.Parser.GraphIdentityPassthrough
            && scope.Position is QueryPosition.Derived or QueryPosition.Inlined
            && topExpression is null && fromClause.OffsetExpression is null && intoTarget is null && !isAssignmentOnly
            && !parseBatch.Parser.LaterSetOperationBranch && !parseBatch.Parser.InParenthesizedBranch
            && parseBatch.Parser.Token is not Tokens.ReservedKeyword { Keyword: Keyword.Union or Keyword.Except or Keyword.Intersect }
            ? AppendGraphIdentityColumns(sources, expressions, out graphIdentityTable)
            : 0;
        var carrierHidden = !browse && !browseFlattened && graphIdentityHidden == 0 && browsePassesRows && parseBatch.Parser.CarriesDeferredReads
            && intoTarget is null && !isAssignmentOnly && !parseBatch.Parser.LaterSetOperationBranch && !parseBatch.Parser.InParenthesizedBranch
            && (scope.Position, parseBatch.Parser.Token) is (QueryPosition.Derived, Tokens.Operator { Character: ')' }) or (QueryPosition.Inlined, null)
            ? AppendCarrierColumns(sources, expressions)
            : 0;
        var outputSchema = new SqlType[expressions.Count];
        var hiddenFrom = expressions.Count - browseHidden - graphIdentityHidden - carrierHidden;
        var outputColumnNames = new string[expressions.Count];

        // One delegate for every pass below: each conversion of a local
        // function to a delegate allocates one.
        var resolveColumnType = TypeResolverOver(sources, scope.OuterTypeResolver);

        // Column-level read tracking (parse-time, principal-independent): record
        // every table / view column this query reads into the shared sink so the
        // execution-time column-level SELECT check (Msg 230 / 229) can run
        // against the current principal. Pre-seed each such source with an
        // empty ordinal set — a read that names no column (COUNT(*) /
        // SELECT 1) then routes through the column path as "all columns". The
        // projection funnels through RecordingResolver (recording is free — the
        // schema resolution already visits these references); WHERE / JOIN ON /
        // GROUP BY / HAVING / ORDER BY / aggregate operands are walked
        // structurally below. The runtime row closure keeps the non-recording
        // resolveColumnType, so this adds nothing to execution.
        // Only a table or view source records anything, which a catalog
        // query's sources hold none of.
        var recordsReads = readColumnSink is not null && Array.Exists(sources, static source => ReadsFiledUnder(source) is not null);
        void RecordReadColumn(MultiPartName name)
        {
            if (!recordsReads || readColumnSink is null)
                return;
            // Best-effort, non-throwing resolution: unlike FindSourceColumn this
            // silently skips an unresolved (correlated / outer) or ambiguous name
            // rather than raising Msg 207 / 209 — recording must never alter query
            // semantics. A qualified name binds to its one qualifier-matching
            // source; an unqualified name binds only on a single match.
            var matchSource = -1;
            var matchColumn = -1;
            var matches = 0;
            var qualifier = name.ImmediateQualifier;
            var leafOrdinal = BuiltInToken.IsOrdinalComparable(name.Leaf);
            var pseudoColumn = name.IsPseudoColumn;
            for (var s = 0; s < sources.Length; s++)
            {
                if (qualifier is not null && !sources[s].IsNamedBy(name))
                    continue;
                var ordinal = leafOrdinal && sources[s].ColumnNamesAreOrdinalComparable();
                for (var c = pseudoColumn ? -1 : sources[s].NextColumn(name.Leaf, ordinal, name.IsExact); c >= 0; c = sources[s].NextColumn(name.Leaf, ordinal, name.IsExact, c + 1))
                {
                    matchSource = s;
                    matchColumn = c;
                    matches++;
                }
                // A graph pseudo-column is read as itself, the column real asks
                // SELECT on, rather than the hidden ones it renders from
                // (probed 2026-10-11 against SQL Server 2025).
                for (var c = 0; c < sources[s].ColumnNames.Length && !name.LeafDelimited && name.Leaf.StartsWith('$'); c++)
                {
                    if (GraphColumns.IsPseudoColumnFor(sources[s].ColumnNames[c], name.Leaf))
                    {
                        matchSource = s;
                        matchColumn = c;
                        matches++;
                    }
                }
                if (qualifier is not null)
                    break;
            }
            if (matches != 1 || ReadsFiledUnder(sources[matchSource]) is not { } read)
                return;
            if (!readColumnSink.TryGetValue(read, out var target))
                readColumnSink[read] = target = NewReadTarget(sources[matchSource]);
            _ = target.Ordinals.Add(matchColumn + 1);
        }
        SqlType RecordingResolver(MultiPartName name)
        {
            RecordReadColumn(name);
            return resolveColumnType(name);
        }
        if (readColumnSink is not null)
        {
            foreach (var source in sources)
            {
                if (ReadsFiledUnder(source) is not { } read)
                    continue;
                if (!readColumnSink.TryGetValue(read, out var seeded))
                    readColumnSink[read] = seeded = NewReadTarget(source);
                foreach (var column in source.NestedReads ?? [])
                    _ = seeded.Ordinals.Add(column + 1);
            }
        }

        // A statement's own projection, which reaches the client or
        // materializes a column (SELECT … INTO, a view's output), has to name
        // one collation itself and reports Msg 451 when the term it built
        // carries an unresolved one. An assignment target supplies the
        // collation instead — so an INSERT … SELECT source and a
        // `SELECT @v = …` list never demand one — and a nested query hands the
        // unresolved collation on to whatever reads its column.
        var projectionFeedsAnAssignment = isAssignmentOnly || scope.FeedsInsert;
        var projectionNamesOwnCollation = !projectionFeedsAnAssignment && scope.NamesOutputCollation;
        // A .nodes() row column holds a node reference, which only the xml
        // methods and IS [NOT] NULL may read: selecting it is Msg 493, ahead of
        // any type rule its xml type would break.
        // Every other clause is held to the same rule (probed 2026-09-28): a
        // WHERE, GROUP BY, HAVING, ORDER BY or ON reading the column is Msg 493
        // (525 for a conversion) too.
        // Only a scope holding a .nodes() row source can read one, which
        // nearly none does, so the rest skip the walks.
        if (NodesColumnInScope(sources, parseBatch.Parser.EnclosingScopes))
        {
            foreach (var expression in expressions)
                RejectDirectNodesColumnRead(expression, sources, parseBatch.Parser.EnclosingScopes);
            foreach (var excluder in fromClause.Excluders)
                RejectDirectNodesColumnRead(excluder, sources, parseBatch.Parser.EnclosingScopes);
            foreach (var groupingExpression in fromClause.AllGroupingExpressions)
                RejectDirectNodesColumnRead(groupingExpression, sources, parseBatch.Parser.EnclosingScopes);
            if (fromClause.Having is { } nodesHaving)
                RejectDirectNodesColumnRead(nodesHaving, sources, parseBatch.Parser.EnclosingScopes);
            foreach (var orderSpec in fromClause.OrderBy)
            {
                if (orderSpec.Expr is { } orderExpression)
                    RejectDirectNodesColumnRead(orderExpression, sources, parseBatch.Parser.EnclosingScopes);
            }
            foreach (var join in joins)
            {
                if (join.OnPredicate is { } on)
                    RejectDirectNodesColumnRead(on, sources, parseBatch.Parser.EnclosingScopes);
            }
        }
        // A reference to a numeric-spelled column names what reads it
        // numeric, so each is marked against the column it binds to — ahead
        // of typing, whose refusals name the operand's type the same way
        // (`CHECKSUM_AGG(<numeric column>)` is Msg 8117 naming numeric).
        foreach (var expression in expressions)
            Reference.MarkBoundColumns(expression, sources, parseBatch);

        var projectionResolver = recordsReads ? RecordingResolver : resolveColumnType;
        for (var i = 0; i < expressions.Count; i++)
        {
            outputSchema[i] = expressions[i].TypeCarryingTypeChecks(parseBatch, projectionResolver);
            outputColumnNames[i] = expressions[i] is Reference { ReferencedName.Leaf: ['$', ..] } pseudo && FindSourceColumn(sources, pseudo.ReferencedName) is ( >= 0, var pseudoColumn) and var (pseudoSource, _)
                // A graph pseudo-column names its result after the internal
                // column it reads (probed 2026-09-27 against SQL Server 2025).
                ? sources[pseudoSource].ColumnNames[pseudoColumn]
                : i < hiddenFrom ? expressions[i].Name : HiddenColumnName(i - hiddenFrom);
        }

        if (orderBy.Exists(static term => term.OutputName is not null))
            SettleNamedOrderTerms(parseBatch, orderBy, [.. expressions.Take(hiddenFrom).Select((expression, i) => expression is AssignmentExpression ? "" : outputColumnNames[i])]);

        // Where case tells names apart, a reference to a column whose name it
        // doesn't, a temporary table's, may differ from another to the same
        // one, and the clauses below match them by name.
        if (parseBatch.CurrentDatabase.Naming is not null && Array.Exists(sources, static source => source.ColumnNaming is null))
        {
            foreach (var expression in expressions)
                Reference.SpellAsBound(expression, sources);
            foreach (var grouping in fromClause.AllGroupingExpressions)
                Reference.SpellAsBound(grouping, sources);
            foreach (var term in fromClause.OrderBy)
            {
                if (term.Expr is { } sorted && !(term.MayNameAlias && UnwrapParentheses(sorted) is Reference { ReferencedName: { Count: 1 } named } && Array.Exists(outputColumnNames, output => named.LeafIs(output))))
                    Reference.SpellAsBound(sorted, sources);
            }
        }

        // A column a derived source filled only with bare NULLs has no type
        // either, so an aggregate or offset window over it is refused as over
        // the bare NULL itself (probed 2026-09-25 against SQL Server 2025).
        foreach (var aggregate in aggregates)
        {
            if (ReadsUntypedNullColumn(sources, aggregate.Operand))
                throw AggregateExpression.UntypedNullOperand(aggregate.Kind);
            // A WITHIN GROUP ordering binds as the rows are read; a statement
            // read for its whole bind error report binds it here, after the
            // aggregate's operand as real does.
            if (parseBatch.BindErrors is not null && aggregate.OrderBy is { } withinGroup)
            {
                foreach (var item in withinGroup)
                    _ = item.Expr?.GetSqlType(parseBatch, resolveColumnType);
            }
        }
        foreach (var window in windows)
        {
            if (ReadsUntypedNullColumn(sources, window.Kind == WindowKind.Aggregate ? window.AggregateInfo!.Operand : window.Operand)
                && window.UntypedNullOperand() is { } refusal)
            {
                throw refusal;
            }
        }

        // Nor does an EXISTS body's aggregate report a NULL it skipped
        // (probed 2026-09-23), nor one over groups that each hold one row.
        if (scope.ProjectionUnread || (aggregates.Count > 0 && GroupsHoldOneRow(sources, joins, fromClause, parseBatch, resolveColumnType, forWarning: true)))
        {
            foreach (var aggregate in aggregates)
                aggregate.WarnsOnNullInput = false;
        }

        // The select list is the *last* slot real settles: a WHERE / JOIN
        // predicate's Msg 4191, a GROUP BY term's Msg 451 and an ORDER BY
        // term's all report ahead of it, and an ORDER BY naming the conflicted
        // projection — by ordinal or by alias — reports as `ORDER BY statement
        // column <n>` rather than the select list's own slot (all
        // probe-confirmed against SQL Server 2025). So the select-list slot is
        // recorded here and raised only once every other clause has bound.
        var unsettledProjection = -1;
        for (var i = 0; i < outputSchema.Length && unsettledProjection < 0; i++)
        {
            if (UnresolvedCollation.On(outputSchema[i]) is null)
                continue;
            if (projectionNamesOwnCollation)
                unsettledProjection = i;
            else if (projectionFeedsAnAssignment)
                // A discarded projection converts nothing, so it settles
                // whatever the family; an assignment target settles only the
                // Unicode one.
                UnresolvedCollation.RequireAssignable(outputSchema[i]);
        }

        // Compile-time bind of the predicates and grouping terms. Real SQL
        // Server binds these while compiling — probe-confirmed that a
        // cross-collation comparison (Msg 468), a legacy-LOB string-scalar
        // argument (Msg 8116) and an unknown column (Msg 207) each report on
        // an empty rowset, in a never-taken branch, and at CREATE of a module
        // whose body carries them. Without this the only path to those errors
        // is the per-row resolver, so a row-less result passed silently.
        // Placed after the projection so a select-list error keeps reporting
        // first, and driven off the non-recording resolver because the
        // read-column sink walks these clauses structurally just below.
        for (var i = 0; i < fromClause.Excluders.Count; i++)
        {
            var excluder = fromClause.Excluders[i];
            Reference.MarkBoundColumns(excluder, sources, parseBatch);
            excluder.BindCarryingTypeChecks(parseBatch, resolveColumnType);
            fromClause.Excluders[i] = sources is [{ LateralPlan.HasTopOrOffsetOrFetch: true }]
                ? BooleanExpression.OrderedOverResult(excluder, having: false, parseBatch, resolveColumnType)
                : BooleanExpression.OrderedForFilter(excluder, parseBatch, resolveColumnType, sources.Length > 1 ? test => ReadsSeveral(test, sources) : null);
        }
        foreach (var join in joins)
        {
            if (join.OnPredicate is not { } on)
                continue;
            if (join.ScopeEnd < 0)
            {
                Reference.MarkBoundColumns(on, sources, parseBatch);
                on.BindCarryingTypeChecks(parseBatch, resolveColumnType);
                if (join.Kind == JoinKind.Inner)
                    join.OnPredicate = BooleanExpression.OrderedForFilter(on, parseBatch, resolveColumnType);
                else
                    BooleanExpression.WeighTests(on, parseBatch, resolveColumnType);
                continue;
            }
            var onScope = sources[join.ScopeStart..join.ScopeEnd];
            var pastOn = PastOwnScope(join, sources, scope.OuterTypeResolver);
            SqlType resolveOnType(MultiPartName name) => ResolveColumnTypeAcrossSources(onScope, name, pastOn);
            var enclosing = parseBatch.Parser.EnclosingScopes;
            var enclosed = enclosing.Count;
            for (var i = (join.AppliedTo?.Length ?? 0) - 1; i >= 0; i--)
                enclosing.Add(sources[join.AppliedTo![i].Start..join.AppliedTo[i].End]);
            Reference.MarkBoundColumns(on, onScope, parseBatch);
            enclosing.RemoveRange(enclosed, enclosing.Count - enclosed);
            on.BindCarryingTypeChecks(parseBatch, resolveOnType);
            if (join.Kind == JoinKind.Inner)
                join.OnPredicate = BooleanExpression.OrderedForFilter(on, parseBatch, resolveOnType);
            else
                BooleanExpression.WeighTests(on, parseBatch, resolveOnType);
        }
        OrderForSeeks(sources, joins, fromClause.Excluders, binding: true);
        // A grouping term names a collation too, and real numbers those slots
        // from 2 — the grouped projection it builds carries one column ahead of
        // the keys (probe-confirmed: a lone `GROUP BY concat(a, b)` reports
        // column 2, and a second key reports column 3).
        var groupingOrdinal = 2;
        foreach (var grouping in fromClause.AllGroupingExpressions)
        {
            Reference.MarkBoundColumns(grouping, sources, parseBatch);
            RequireSettledOutputCollation(grouping.TypeCarryingTypeChecks(parseBatch, resolveColumnType), "GROUP BY", groupingOrdinal++);
        }
        if (fromClause.Having is { } havingPredicate)
        {
            Reference.MarkBoundColumns(havingPredicate, sources, parseBatch);
            havingPredicate.BindCarryingTypeChecks(parseBatch, resolveColumnType);
            fromClause.Having = BooleanExpression.OrderedOverResult(havingPredicate, having: true, parseBatch, resolveColumnType);
        }

        if (recordsReads)
        {
            // One delegate each: every conversion of a local function or
            // capturing lambda to a delegate allocates one.
            Action<MultiPartName> recordRead = RecordReadColumn;
            void RecordOperandReads(Expression operand) => operand.VisitColumnReferences(recordRead);
            Action<Expression> recordOperandReads = RecordOperandReads;
            foreach (var aggregate in aggregates)
                aggregate.Operand?.VisitColumnReferences(recordRead);
            foreach (var window in windows)
                window.AggregateInfo?.Operand?.VisitColumnReferences(recordRead);
            foreach (var excluder in fromClause.Excluders)
                excluder.VisitOperandExpressions(recordOperandReads);
            fromClause.Having?.VisitOperandExpressions(recordOperandReads);
            foreach (var grouping in fromClause.AllGroupingExpressions)
                grouping.VisitColumnReferences(recordRead);
            foreach (var orderItem in orderBy)
            {
                // A term naming an output column sorts by it, whatever column
                // of a source shares the name.
                if (orderItem is { MayNameAlias: true, Expr: { } written } && UnwrapParentheses(written) is Reference { ReferencedName: { Count: 1 } term } && Array.Exists(outputColumnNames, output => term.LeafIs(output)))
                    continue;
                orderItem.Expr?.VisitColumnReferences(recordRead);
            }
            foreach (var join in joins)
                join.OnPredicate?.VisitOperandExpressions(recordOperandReads);
        }

        // Validate ordinal ORDER BY items now that the projection count is
        // known. SQL Server fires Msg 108 at parse time, before any rows are
        // touched, so do the same.
        for (var i = 0; i < orderBy.Count; i++)
        {
            if (orderBy[i].IsOrdinal && (orderBy[i].Ordinal < 1 || orderBy[i].Ordinal > hiddenFrom))
                throw SimulatedSqlException.OrderByPositionOutOfRange(orderBy[i].Ordinal);
        }

        // Msg 421: a non-comparable type can't appear in a DISTINCT projection.
        // Unlike the sorting and grouping slots below, DISTINCT reports one
        // message for the legacy LOB trio, xml and the spatial pair alike,
        // naming the type — probe-confirmed against SQL Server 2025.
        // DISTINCT also has to compare the values it dedups, so an unresolved
        // collation reports here — as Msg 446 State 11, which names the
        // producing operator and DISTINCT together rather than taking either
        // the output-column or the consuming-operation wording.
        // Every non-comparable column reports, in select-list order (probed
        // 2026-10-02 against SQL Server 2025: two json columns, two Msg 421).
        if (distinct)
        {
            List<SimulatedSqlException>? incomparable = null;
            foreach (var type in outputSchema)
            {
                if (type.IsIncomparable)
                    (incomparable ??= []).Add(SimulatedSqlException.TypeCannotBeSelectedAsDistinct(type));
            }
            if (incomparable is not null)
                throw SimulatedSqlException.Aggregate(incomparable);
            for (var i = 0; i < outputSchema.Length; i++)
            {
                if (UnresolvedCollation.On(outputSchema[i]) is { } conflict)
                {
                    throw SimulatedSqlException.UnresolvedCollationInOperation(
                        conflict.RightName, conflict.LeftName, conflict.OperatorName, "DISTINCT", 11);
                }
            }
        }
        // ORDER BY items resolve output-column aliases first (then fall back to
        // source columns), matching SQL Server and the runtime ComputeOrderKeys
        // — so `ORDER BY <select-alias>` and `ORDER BY <aggregate/expression>`
        // type-check here instead of failing as an unknown source column.
        // Only a bare, unqualified term may name an alias
        // (OrderBySpec.MayNameAlias) — `ORDER BY x.a` never matches an output
        // column `a`, whatever x is (probed 2026-09-26 against SQL Server
        // 2025: an unknown x is Msg 4104 over an empty table too).
        var orderTermMayNameAlias = false;
        var orderTermAmbiguous = false;
        SqlType ResolveOrderByType(MultiPartName name)
        {
            if (orderTermMayNameAlias && name.ImmediateQualifier is null)
            {
                for (var j = 0; j < outputColumnNames.Length; j++)
                {
                    if (!name.LeafIs(outputColumnNames[j]))
                        continue;
                    // A name two select items share is ambiguous, even when
                    // both read the same column (probed 2026-09-28 against
                    // SQL Server 2025: SELECT a, a … ORDER BY a is Msg 209).
                    for (var k = j + 1; k < outputColumnNames.Length; k++)
                    {
                        if (!name.LeafIs(outputColumnNames[k]))
                            continue;
                        orderTermAmbiguous = true;
                        throw SimulatedSqlException.AmbiguousColumnName(name.Leaf);
                    }
                    return outputSchema[j];
                }
            }

            return resolveColumnType(name);
        }

        // A nested query's unbounded ORDER BY is refused once the query has
        // parsed (Msg 1033), ahead of any of its terms' bind errors; a FOR XML
        // one, which that check lets through, binds its terms per row instead.
        var orderByBinds = !scope.RefusesUnboundedOrderBy || topExpression is not null || fromClause.OffsetExpression is not null;
        Func<MultiPartName, SqlType>? orderByResolver = null;
        for (var i = 0; orderByBinds && i < orderBy.Count; i++)
        {
            // A written constant reaching here is one whose fold raised (the
            // rest are Msg 408 while parsing) — under DISTINCT it is simply
            // not in the select list, which real reports while compiling.
            if (distinct && orderBy[i].Expr is { IsWrittenConstant: true })
                throw SimulatedSqlException.OrderByItemNotInSelectListWithDistinct();
            orderTermMayNameAlias = orderBy[i].MayNameAlias;
            if (orderBy[i].Expr is { } orderTerm)
                Reference.MarkBoundColumns(orderTerm, sources, parseBatch);
            SqlType keyType;
            var recorded = parseBatch.BindErrors?.Count ?? 0;
            try
            {
                keyType = orderBy[i].IsOrdinal
                    ? outputSchema[orderBy[i].Ordinal - 1]
                    : orderBy[i].Expr!.TypeCarryingTypeChecks(parseBatch, orderByResolver ??= ResolveOrderByType);
                // Real follows an unknown name under DISTINCT with DISTINCT's
                // own complaint, the same as the throwing path below.
                // An ambiguous name is its own complaint, DISTINCT or not.
                if (distinct && !orderTermAmbiguous && parseBatch.BindErrors is { } report && report.Count > recorded && report.SpanOf(orderBy[i].Expr) is { } term)
                    report.Record(SimulatedSqlException.OrderByItemNotInSelectListWithDistinct(), term.End);
            }
            catch (SimulatedSqlException unknown) when (distinct && unknown.Number is 207 or 4104)
            {
                // Real follows the unknown name with DISTINCT's own complaint.
                throw SimulatedSqlException.Aggregate([unknown, SimulatedSqlException.OrderByItemNotInSelectListWithDistinct()]);
            }

            // A term whose binding recorded an error has had DISTINCT's own
            // complaint recorded after it above; a statement read again for
            // its binder report records this one where the term sits.
            if (distinct && !orderBy[i].IsOrdinal && (parseBatch.BindErrors?.Count ?? 0) == recorded)
            {
                var ordinal = DistinctOrderTermOrdinal(sources, expressions, outputColumnNames, orderBy[i]);
                if (ordinal < 0)
                {
                    if (parseBatch.BindErrors is not { } report || report.SpanOf(orderBy[i].Expr) is not { } term)
                        throw SimulatedSqlException.OrderByItemNotInSelectListWithDistinct();
                    report.Record(SimulatedSqlException.OrderByItemNotInSelectListWithDistinct(), term.End);
                }
                else if (ordinal > 0)
                {
                    orderBy[i] = OrderBySpec.FromOrdinal(ordinal, orderBy[i].Descending);
                }
            }

            if (keyType.IsUnorderable)
                throw NotComparableInClause(keyType, "ORDER BY", orderBy[i].IsOrdinal ? expressions[orderBy[i].Ordinal - 1] : orderBy[i].Expr);
            RequireSettledOutputCollation(keyType, "ORDER BY", i + 1);
        }

        AssignmentExpression?[]? assignedAtEnd = null;
        AssigningSort? sortDecides = null;
        if (isAssignmentOnly && (distinct || orderBy.Count > 0) && parseBatch.BindErrors is null)
        {
            var limited = fromClause.OffsetExpression is not null
                || (topExpression is not null && !(topPercent && Peel(topExpression) is Value { Constant: { IsNull: false } percent } && percent.CoerceTo(SqlType.Float).AsDouble == 100));
            assignedAtEnd = SettleAssignments(parseBatch, sources, joins, fromClause, expressions, orderBy, aggregates.Count > 0, windows, limited, resolveColumnType, ref distinct, out sortDecides);
        }

        // A grouping key is compared the same way a sort key is, and reports
        // the same per-family error — probe-confirmed that real raises it over
        // an empty rowset, so it binds here rather than at execution. Walking
        // the deduplicated union rather than the sets themselves keeps a
        // ROLLUP / CUBE expansion from re-typing one key per set it lands in.
        foreach (var groupingKey in fromClause.AllGroupingExpressions)
        {
            var groupingKeyType = groupingKey.GetSqlType(parseBatch, resolveColumnType);
            if (groupingKeyType.IsIncomparable)
                throw NotComparableInClause(groupingKeyType, "GROUP BY", groupingKey);
        }

        // Every other clause has bound, so a select-list slot that couldn't
        // settle its collation reports now.
        if (unsettledProjection >= 0)
            RequireSettledOutputCollation(outputSchema[unsettledProjection], "SELECT", unsettledProjection + 1);

        // Msg 8120 / 8121 / 8127: in an aggregate query (any aggregate, GROUP
        // BY, or HAVING present) every column referenced outside an aggregate
        // must be a GROUP BY column. SQL Server is strict — no
        // functional-dependency relaxation, a PK-grouped table doesn't license
        // its other columns — and binds this at parse time, before any row is
        // read, so it runs here on the cached plan build.
        if (aggregates.Count > 0 || fromClause.GroupingSets.Count > 0 || fromClause.Having is not null)
        {
            // Real binds the GROUP BY items before judging the select list
            // against them, so an item's own held Msg 144 / 164 — raised once
            // the statement has parsed — outranks this check's (`SELECT a …
            // GROUP BY 1` is Msg 164; probed 2026-09-26).
            if (parseBatch.Parser.PendingBindError is null)
            {
                var grouped = fromClause.GroupingSets.Count > 0 || fromClause.Having is not null;
                ValidateGroupByReferences(
                    sources, expressions, orderBy, outputColumnNames, fromClause, windows,
                    grouped ? new NullabilityContext(parseBatch, static _ => true, resolveColumnType) : null,
                    parseBatch.BindErrors);
            }
        }
        else if (parseBatch.Parser.GroupingCallsParsed > 0)
        {
            // A query with no grouping refuses a GROUPING call while compiling,
            // over an empty table too (probed 2026-10-19 against SQL Server 2025).
            RejectUngroupedGroupingCalls(sources, expressions, orderBy);
        }

        if (fromClause.GroupingSetsWritten)
            fromClause.ReadGroupingKeys = GroupingKeysReadWithin(sources, expressions, fromClause, orderBy, windows, outputColumnNames, distinct, out fromClause.OrderGroupingKeys);

        // An EXISTS body only counts rows, so real never evaluates its select
        // list — `EXISTS (SELECT 1/0 FROM t)` is true over a non-empty t
        // (probe-confirmed 2026-09-23). Once the list is bound and judged against
        // any grouping (`EXISTS (SELECT b FROM t GROUP BY a)` is Msg 8120), each term
        // becomes a typed NULL under its own name; a grouped or windowed body
        // keeps its terms, which its aggregation machinery reads.
        if (scope.ProjectionUnread && aggregates.Count == 0 && windows.Count == 0)
        {
            for (var i = 0; i < expressions.Count; i++)
                expressions[i] = new NamedExpression(new Value(SqlValue.Null(outputSchema[i])), outputColumnNames[i]);
        }

        // Real refuses these while optimizing, once the aggregates no reader
        // reads are gone: a nested query's are judged as it runs.
        NoteAggregatesWrittenTwice(aggregates, expressions, orderBy, fromClause.Having);
        var refusesAggregates = AggregatesRefused(aggregates, sources, fromClause.GroupingSets.Count, parseBatch, resolveColumnType) is not null && !(scope.ProjectionUnread && fromClause.Having is null);
        if (refusesAggregates && scope.Position is not (QueryPosition.Derived or QueryPosition.Inlined or QueryPosition.Exists))
            throw AggregatesRefused(aggregates, sources, fromClause.GroupingSets.Count, parseBatch, resolveColumnType)!;

        var offsetExpression = fromClause.OffsetExpression;
        var fetchExpression = fromClause.FetchExpression;

        // Pre-resolve the windows' operand types, and the aggregates' result
        // types, so the runtime path doesn't need a column-type resolver: an
        // operand may read an enclosing query's row. One without an operand
        // leaves both null.
        var windowOperandTypes = new SqlType[windows.Count];
        var windowResultTypes = new SqlType[windows.Count];
        for (var i = 0; i < windows.Count; i++)
        {
            // A percentile's fraction reading this query's own columns is
            // real's Msg 8726, as for the approximate pair — an enclosing
            // query's column or a variable is one value for the statement
            // (probed 2026-10-01 against SQL Server 2025).
            if (windows[i] is { Kind: WindowKind.PercentileCont or WindowKind.PercentileDisc, PercentileArg: { } fraction } percentile)
            {
                fraction.VisitColumnReferences(name =>
                {
                    var sourceIndex = FindSourceColumn(sources, name).SourceIndex;
                    if (sourceIndex >= 0 && sources[sourceIndex].LateralPlan is not { IsSingleConstantRow: true })
                        throw SimulatedSqlException.PercentileInputNotConstant(percentile.Kind == WindowKind.PercentileCont ? "PERCENTILE_CONT" : "PERCENTILE_DISC");
                });
            }
            switch (windows[i].Kind)
            {
                case WindowKind.Aggregate:
                    windowOperandTypes[i] = windows[i].AggregateInfo!.Operand?.GetSqlType(parseBatch, resolveColumnType) ?? SqlType.Int32;
                    windowResultTypes[i] = windows[i].GetSqlType(parseBatch, resolveColumnType);
                    break;
                case WindowKind.Lag or WindowKind.Lead or WindowKind.FirstValue or WindowKind.LastValue:
                    windowOperandTypes[i] = windows[i].Operand!.GetSqlType(parseBatch, resolveColumnType);
                    break;
                case WindowKind.PercentileCont or WindowKind.PercentileDisc:
                    windowOperandTypes[i] = windows[i].OrderBy[0].Expr!.GetSqlType(parseBatch, resolveColumnType);
                    break;
            }
        }

        // SELECT INTO schema inference: when an INTO clause was captured,
        // derive the destination HeapColumn[] now (parse-time) so the
        // dispatch handler can CREATE TABLE before executing. The inference
        // walk also enforces the SELECT-INTO-specific validations
        // (Msg 1038 unnamed projection, Msg 2705 duplicate name).
        var destColumnSchema = intoTarget is { } target
            ? ComputeIntoDestSchema(target, expressions, outputSchema, outputColumnNames, sources, joins, parseBatch, resolveColumnType, fromClause.GroupingSetsWritten)
            : null;

        // Updatable-view shape capture: single source, no JOINs, no DISTINCT,
        // no aggregates / GROUP BY / HAVING. A window function or a TOP /
        // OFFSET / FETCH row limit keeps the profile — the window's columns are
        // derived, and the view records either shape (View.IsWindowed /
        // View.IsRowLimited) for the write path, since real writes only to the
        // rows such a body yields. ORDER BY alone only affects reads. View.cs
        // consumes this to derive Msg 4403 / 4405 / 4406 metadata at CREATE VIEW.
        var (updatabilityProfile, updatabilityRejection) = ComputeViewUpdatabilityProfile(
            sources, joins, expressions, fromClause, distinct, aggregates);

        var nullability = ColumnNullabilityContext(sources, joins, fromClause.GroupingSetsWritten, parseBatch, resolveColumnType);
        var columnNullability = ComputeColumnNullability(expressions, nullability);

        ReduceConstantCounts(aggregates, fromClause);

        // A HAVING real can see is never TRUE keeps no group, so the statement
        // answers nothing whatever the rest of it would have done — and real
        // then runs none of it, which is what makes
        // `SELECT a FROM t WHERE a / 0 IS NOT NULL GROUP BY a HAVING NULL IS
        // NOT NULL` answer no rows there rather than Msg 8134. Every binding
        // check above still ran, so Msg 207 / 8120 / 8121 report as they do on
        // real; only the row work is skipped.
        var resultIsProvablyEmpty = fromClause.Having?.IsNeverTrue == true;

        // A WHERE settled never-true while compiling leaves real a constant
        // scan: an ungrouped statement then runs none of its sources, so a
        // derived table's `1/0` under `WHERE 1 = 0` doesn't raise there.
        var isGrouped = aggregates.Count > 0 || fromClause.GroupingSets.Count > 0 || fromClause.Having is not null;
        var whereIsNeverTrue = fromClause.Excluders.Exists(static excluder => excluder.IsNeverTrue);
        if (whereIsNeverTrue && !isGrouped)
            resultIsProvablyEmpty = true;

        // Without GROUP BY an aggregate answers one row at most, whose sort
        // real never runs: `SELECT COUNT(*) FROM t ORDER BY MAX(a) / 0`
        // returns its row there (probed 2026-09-26), so no key is evaluated.
        var aggregateOrderBy = fromClause.GroupingSets.Count == 0 ? [] : orderBy;
        var scalarAggregate = aggregates.Count > 0 && fromClause.GroupingSets.Count == 0 && fromClause.Having is null;

        // What real evaluates once as its plan starts, raising before any row
        // is read (see ConstantFolding.CollectStartupConstants). A scalar
        // aggregate's ORDER BY keys are never evaluated at all.
        var readsStorage = sources.Any(static source =>
            source.BackingTable is not null || source.BackingView is not null || source.BackingCatalogView is not null
            || source.LateralPlan?.ReadsStorage == true);
        var startupFilter = StartupFilter.Of(sources, fromClause.Excluders);
        var startupConstants = new List<Expression>();
        // The join whose ON holds each of them, which a query going without
        // the join leaves out too; shorter than the list, or null, for none.
        var startupJoins = new List<JoinSpec?>();
        var projectionStartupConstants = new List<Expression>();
        // The select-list column each projection constant sits in, which a
        // reader that never reads the column leaves unevaluated.
        var projectionStartupOwners = new List<int>();
        var startsConstants = readsStorage && !whereIsNeverTrue && !ContradictsItself(sources, joins, fromClause.Excluders) && !parseBatch.Parser.LeavesConstantsToRows && parseBatch.Parser.ConditionDepth == 0;
        if (startsConstants && sources is [{ BackingTable: { } onlyTable } onlySource] && PinsUniqueKey(onlyTable, onlySource, fromClause.Excluders, out var keyEqualities, byOuterRow: true))
        {
            startsConstants = false;
            foreach (var equality in keyEqualities)
                ConstantFolding.CollectStartupConstants(equality, parseBatch.Parser, startupConstants, nullability);
        }
        if (startsConstants)
        {
            for (var i = 0; i < expressions.Count; i++)
            {
                ConstantFolding.CollectStartupConstants(expressions[i], parseBatch.Parser, projectionStartupConstants, nullability, grouped: fromClause.GroupingSets.Count != 0);
                while (projectionStartupOwners.Count < projectionStartupConstants.Count)
                    projectionStartupOwners.Add(i);
            }
            List<BooleanExpression> conjuncts = [];
            foreach (var excluder in fromClause.Excluders)
                excluder.CollectConjuncts(conjuncts);
            foreach (var conjunct in conjuncts)
            {
                if (startupFilter?.Raises(conjunct) != true)
                    ConstantFolding.CollectStartupConstants(conjunct, parseBatch.Parser, startupConstants, nullability);
            }
            var beforeJoins = startupConstants.Count;
            for (var i = 0; i < joins.Length; i++)
            {
                if (joins[i].OnPredicate is { } on)
                    ConstantFolding.CollectStartupConstants(on, parseBatch.Parser, startupConstants, nullability);
                while (startupJoins.Count < startupConstants.Count)
                    startupJoins.Add(startupJoins.Count < beforeJoins ? null : joins[i]);
            }
            if (!(isGrouped && fromClause.GroupingSets.Count == 0))
            {
                foreach (var term in orderBy)
                {
                    if (term.Expr is { } sortKey)
                        ConstantFolding.CollectStartupConstants(sortKey, parseBatch.Parser, startupConstants, nullability);
                }
            }
        }

        // A four-part read leaves out the columns the query never names.
        NoteUnreadRemoteColumns(sources, joins, expressions, fromClause);

        // The plan the closure below belongs to, for recognizing an emptiness
        // probe of it (see HasAnyRow) or a row-address run (see
        // ExecuteWithRowAddresses); assigned once the plan exists.
        Selection? self = null;
        var installsRowAddresses = parseBatch.Parser.ReadsRowLocators;
        var constantLimits = LimitsAreConstant(topExpression, offsetExpression, fetchExpression);
        // Browse mode's columns go to the client by their own names.
        var resultColumnNames = !browse || browseHidden == 0 ? outputColumnNames
            : [.. outputColumnNames.AsSpan(0, hiddenFrom), .. expressions.Skip(hiddenFrom).Select(static expression => expression.Name)];
        var selection = new Selection(outputSchema, resultColumnNames,
            hasOrderBy: orderBy.Count > 0,
            hasTopOrOffsetOrFetch: topExpression is not null || offsetExpression is not null || fetchExpression is not null,
            (batch, outerResolver) =>
            {
                if (resultIsProvablyEmpty)
                    return [];
                var (readSources, readJoins) = WithoutUnreadJoins(sources, joins);
                // A query reading a row locator has its sources' producers
                // record each row's address from here on (see RowLocator).
                if (installsRowAddresses)
                    batch.CurrentStatement.RowAddresses ??= new();
                // Per-execution count resolution: the expressions may carry
                // parameters, and this closure replays across executions of a
                // plan-cached SELECT (EF's Skip/Take shape), so the values
                // must come from the EXECUTING batch, not the parse.
                // An INSERT TOP (n) PERCENT hands its source plan the
                // percentage, which real applies beneath the select list as the
                // plan's own would be.
                var top = topExpression is null
                    ? batch.SourceTopPercent is { Plan: var percentPlan, Limit: var sourceLimit } && ReferenceEquals(percentPlan, self) && offsetExpression is null
                        ? TakeSourceTopPercent(batch, sourceLimit)
                        : new TopSpec(null, null, withTies: false, constantLimits || batch.CurrentStatement.Recompiles)
                    : topPercent
                        ? new TopSpec(null, new TopPercent(() => ResolveTopPercentValue(topExpression, batch, outerResolver)), topWithTies)
                        : new TopSpec(ResolveTopCount(topExpression, batch, outerResolver), null, topWithTies, constantLimits || batch.CurrentStatement.Recompiles);
                var (offsetCount, fetchCount) = new PageLimit(offsetExpression, fetchExpression).Resolve(batch, outerResolver);
                // TOP 0 is a plan with nothing to start, and an emptiness
                // probe of an EXISTS reads no projection.
                if (top.Count != 0)
                {
                    RowSecurity.NoteReads(readSources, batch);
                    RunStartupConstants(StartingConstants(startupConstants, startupJoins), batch);
                    if (!ReferenceEquals(batch.ExistenceProbe, self))
                    {
                        try
                        {
                            RunStartupConstants(self!.ComputedColumnConstants(projectionStartupConstants, projectionStartupOwners), batch);
                        }
                        catch (SimulatedSqlException startupError) when (scalarAggregate)
                        {
                            // A scalar aggregate's one row reaches an INSERT, which
                            // draws for it, ahead of its select list's constants
                            // (probed 2026-10-17 against SQL Server 2025:
                            // `SELECT MAX(k) + 1/0` uses up one value, with
                            // GROUP BY none).
                            startupError.RaisedInRowProjection = true;
                            throw;
                        }
                    }
                }
                // Push the WHERE conjuncts a deferred source's own body can
                // apply into that body first, so the filter reaches its base
                // scan (and the index seek there) instead of running only after
                // the body produced every row. Before the materialization
                // below, so a source that materializes materializes the
                // narrowed rowset. Every pushed conjunct stays here as well.
                var (begun, asked) = StartupFilter.Begin(startupFilter, readSources, fromClause.Excluders, batch, outerResolver);
                var read = fromClause.WithExcluders(asked);
                var execSources = PushWhereIntoDeferredSources(begun, read.Excluders, batch, nested: outerResolver is not null);
                // Hand a ROW_NUMBER()-only body the row-number window the WHERE
                // above it leaves surviving, so it keeps a bounded per-partition
                // selection instead of sorting every partition in full and
                // projecting every row for the filter here to discard.
                execSources = BoundRowNumberBodies(execSources, read.Excluders, batch);
                // Reduce a joined GROUP BY body to the key set its equi-join
                // partner actually carries, so the body aggregates the groups
                // the join can use instead of every group in the table. After
                // the push (a body already filtered on its own output takes the
                // reduction on top) and before the materialization below.
                execSources = ReduceBodiesByJoinKeys(execSources, readJoins, read.Excluders, batch, outerResolver);
                // Materialize the deferred sources whose rows can't change
                // across this enumeration once per execution (before the
                // projection paths build their resolver closures over the
                // array), so a nested-loop join stops re-generating them per
                // outer row and the equi-join hash path can key them.
                // Correlated sources are left untouched.
                (execSources, var execJoins) = MaterializeAndJoin(execSources, readJoins, read.Excluders, batch, outerResolver, leftmostAsParsed: readSources.Length != 0 && ReferenceEquals(execSources[0], readSources[0]));
                // An emptiness probe of this plan (HasAnyRow) needs its rows,
                // not their values, so it projects nothing — unless an ORDER BY
                // reads the projection.
                var projection = orderBy.Count == 0 && ReferenceEquals(batch.ExistenceProbe, self) ? []
                    : ReferenceEquals(batch.RowAddressProbe, self) ? [.. expressions, AddressOfWritten(sources, batch)]
                    : expressions;
                // The windows a reader reads; one whose column nothing reads
                // isn't computed.
                var (liveWindows, liveOperandTypes, liveResultTypes) = self!.ComputedWindows(windows, windowOperandTypes, windowResultTypes);
                if (refusesAggregates && AggregatesRefused(aggregates, sources, fromClause.GroupingSets.Count, batch, resolveColumnType) is { } refused)
                    throw refused;
                return aggregates.Count > 0 || fromClause.GroupingSets.Count > 0 || fromClause.Having is not null
                    ? AheadOfRowProjection(BuildAggregateProjectionRows(execSources, execJoins, resolveColumnType, projection, read, outputColumnNames, aggregateOrderBy, aggregates, liveWindows, liveOperandTypes, liveResultTypes, top, offsetCount, fetchCount, distinct, batch, outerResolver))
                    : liveWindows.Count > 0
                        ? ProjectWindowedRows(execSources, execJoins, projection, read.Excluders, outputColumnNames, orderBy, distinct, top, offsetCount, fetchCount, liveWindows, liveOperandTypes, liveResultTypes, writesRows: intoTarget is not null || scope.FeedsInsert, batch, outerResolver)
                        : ProjectSqlRows(execSources, execJoins, projection, read.Excluders, outputColumnNames, orderBy, distinct, top, offsetCount, fetchCount, batch, outerResolver);
            },
            isAssignmentOnly,
            intoTarget,
            destColumnSchema,
            updatabilityProfile,
            updatabilityRejection);
        // Capture the cursor-navigable FROM shape plus its ORDER BY, so a
        // KEYSET / DYNAMIC cursor can re-fold the live base heaps per FETCH
        // and order rows the same way a read would. A row limit rides along
        // unresolved — its operands re-evaluate against the batch that OPENs.
        selection.CursorShape = ComputeCursorShape(
            sources, joins, expressions, fromClause, distinct, aggregates, windows,
            selection.HasTopOrOffsetOrFetch
                ? new CursorRowLimit(topExpression, topPercent, topWithTies, offsetExpression, fetchExpression)
                : null,
            parseBatch, resolveColumnType);
        if (selection.CursorShape is not null)
        {
            selection.CursorOrderBy = orderBy;
            if (startupFilter is not null || startupConstants.Count != 0 || projectionStartupConstants.Count != 0)
                selection.cursorStartup = (startupFilter, startupConstants, projectionStartupConstants);
        }
        selection.AssignedAtEnd = assignedAtEnd;
        selection.SortDecidesAssignments = sortDecides;
        self = selection;
        // Only a source's plan is asked for its keys (a derived table, a view's
        // body), so a statement's own query skips deriving them where that
        // can't drop an error: outside a bind-error report, which records
        // rather than raises, the derivation resolves only names typing, the
        // WHERE and each ON resolved against these same sources — an ON's
        // names bound against part of them are pinned to their binders (see
        // PartialScopeBinding), so reading them across all of them agrees.
        if (scope.Position is not (QueryPosition.Statement or QueryPosition.ParenthesizedModuleBody)
            || parseBatch.BindErrors is not null)
        {
            selection.OutputKeys = DeriveOutputKeys(sources, joins, fromClause, expressions, distinct, aggregates.Count > 0, parseBatch, resolveColumnType);
            if (!distinct && !selection.HasTopOrOffsetOrFetch)
                selection.OutputForms = OutputFormsOf(parseBatch, sources, fromClause, aggregates.Count > 0, expressions, resolveColumnType);
            selection.SortedOutputs = distinct ? null : SortedOutputsOf(sources, orderBy, expressions);
            selection.FiltersRows = !distinct && aggregates.Count == 0 && fromClause.GroupingSets.Count == 0
                && ((topExpression is not null && !topPercent) || FiltersBeneath(sources, fromClause, grouped: false));
        }
        selection.YieldsOneRow = scalarAggregate && !selection.HasTopOrOffsetOrFetch;
        selection.YieldsOneRowAtMost = (fromClause.GroupingSets.Count == 0 && (aggregates.Count > 0 || fromClause.Having is not null))
            || ((topExpression ?? fetchExpression) is Value { IsLiteral: true, Constant: { IsNull: false } limit } && limit.Type == SqlType.Int32 && limit.AsInt32 == 1 && !topPercent && !topWithTies)
            || (sources is [{ BackingTable: { } loneTable, HeapPlan: not null } loneSource] && PinsUniqueKey(loneTable, loneSource, fromClause.Excluders, out _, byOuterRow: true, (parseBatch, resolveColumnType)));
        selection.InstallsRowAddresses = installsRowAddresses;
        selection.CarriesRowAddresses = updatabilityProfile is { Sources.Length: 1 };
        selection.JoinedSources = updatabilityProfile is { Sources: { Length: > 1 } joined } ? joined : null;
        if (updatabilityProfile is not null && windows.Count > 0)
            selection.WindowsOver = OverRowsOf(updatabilityProfile, outputColumnNames, windows, windowOperandTypes, windowResultTypes);
        selection.ColumnNullability = columnNullability;
        selection.ProjectionExpressions = [.. expressions];
        var drawnProjection = PassThroughDrawnColumns(expressions, sources);
        selection.VolatileColumns = VolatileProjection.Of(drawnProjection, distinct || OrderKeysDrawPerCall(orderBy, drawnProjection, outputColumnNames));
        selection.ColumnIntegerLiteralDigits = LiteralDigitsOf(expressions);
        selection.ColumnIsUntypedNull = UntypedNullsOf(expressions, sources);
        selection.ColumnReportsNumeric = ColumnReportsNumericOf(expressions, outputSchema);
        selection.ColumnAliasTypes = ColumnAliasTypesOf(expressions);
        selection.ColumnXmlTypings = ColumnXmlTypingsOf(expressions);
        var outerMask = parseBatch.Parser.OuterMaskResolver;
        selection.ColumnMasks = ProjectionMasks(parseBatch, expressions, sources, outerMask, resolveColumnType);
        selection.ColumnIdentitySources = ColumnIdentitySourcesOf(expressions, sources);
        selection.ColumnsPassingRowGuid = ColumnsPassingRowGuidOf(expressions, sources);
        selection.BranchFromSources = sources;
        selection.ClauseExpressions = ClauseExpressionsOf(fromClause, joins, orderBy);
        selection.AutoSourceNames = AutoSourceNamesOf(sources);
        selection.AutoNonTables = Array.ConvertAll(sources, static source => source.NotAutoTable);
        (selection.AutoColumnSource, selection.AutoColumnOrdinal) = AutoColumnBindingOf(expressions, sources);
        selection.ColumnWireFlags = WireFlagsOf(expressions, sources, fromClause.AllGroupingExpressions, ColumnNullabilityContext(sources, joins, fromClause.GroupingSetsWritten, parseBatch, resolveColumnType), out selection.ColumnDerivedWireFlags, out selection.DescribedProjections);
        // Browse mode's hidden columns are their tables', whatever they pass.
        for (var i = expressions.Count - browseHidden; i < expressions.Count; i++)
        {
            if (BrowseBaseColumn(sources, expressions[i]) is { Table: { BackingTable: not null } hiddenOf, Ordinal: var hiddenOrdinal })
                selection.ColumnWireFlags[i] = SourceColumnWireFlags(hiddenOf, hiddenOrdinal, catalog: false);
        }
        selection.LegacyLobTables = LegacyLobTablesOf(selection.DescribedProjections, sources, outputSchema);
        selection.IsGrouped = isGrouped;
        selection.ReadsStorage = readsStorage;
        if (browse)
        {
            selection.Browse = BrowseInfoFor(sources, [.. selection.DescribedProjections], resultColumnNames, browseHidden);
            selection.HiddenColumnCount = browseHidden;
        }
        else if (browseFlattened)
        {
            selection.BrowseFlattened = true;
            selection.BrowsePassesRows = browsePassesRows;
            selection.HiddenColumnCount = browseHidden;
        }
        else if (graphIdentityHidden > 0)
        {
            selection.GraphIdentityColumnCount = graphIdentityHidden;
            selection.GraphIdentityTable = graphIdentityTable;
        }
        else
        {
            selection.CarrierColumnCount = carrierHidden;
        }
        selection.OrderColumns = SettleOrderTerms(sources, orderBy, expressions, outputColumnNames, scope.Position == QueryPosition.Statement);
        if (parseBatch.Parser.CursorStatement && scope.Position == QueryPosition.Statement)
        {
            parseBatch.Parser.CursorStatement = false;
            selection.CursorBrowse = CursorBrowseInfoFor(sources, [.. selection.DescribedProjections], outputColumnNames);
        }
        if (parseBatch.Connection.DescribesCursor && scope.Position == QueryPosition.Statement)
            selection.Browse = CursorBrowseInfoFor(sources, [.. selection.DescribedProjections], outputColumnNames, described: true);
        selection.StartsConstants = startsConstants;
        selection.HasWindows = windows.Count > 0;
        foreach (var window in windows)
            window.OrdersByConstants = Array.TrueForAll(window.OrderBy, term => term.Expr is { } key && IsConstantOver(key, sources, joins));
        if (sources.Length != 0 && aggregates.Count == 0 && fromClause.GroupingSets.Count == 0)
        {
            selection.ConstantColumns = ConstantColumnsOf(expressions, sources, joins);
            // A variable isn't one here: the statement may assign it between
            // two reads.
            selection.IsConstantProduct = expressions.TrueForAll(static expression => Peel(expression).IsWrittenConstant)
                && Array.TrueForAll(sources, static source => source.LateralPlan is { IsConstantRows: true })
                && Array.TrueForAll(joins, static join => join.Kind == JoinKind.Cross)
                && fromClause.Excluders.Count == 0 && orderBy.Count == 0 && windows.Count == 0 && !distinct && !selection.HasTopOrOffsetOrFetch
                && intoTarget is null && !isAssignmentOnly;
        }
        if (windows.Count > 0 && aggregates.Count == 0 && fromClause.GroupingSets.Count == 0 && fromClause.Having is null
            && !distinct && !topPercent && !topWithTies
            && NumbersInArrivalOrder(windows) && ArrivalOrderSatisfies(orderBy, expressions, outputColumnNames, windows))
        {
            var numbered = windows.ConvertAll(window => ProjectedWindowOrdinal(expressions, window)).FindAll(static ordinal => ordinal >= 0);
            if (numbered.Count > 0)
                selection.ArrivalNumberedColumns = [.. numbered];
        }
        selection.SimplyParameterizable = sources.Length == 1 && joins.Length == 0 && IsParameterizableSource(sources[0])
            && !distinct && windows.Count == 0 && !selection.HasTopOrOffsetOrFetch && fromClause.GroupingSets.Count == 0
            && fromClause.Having is null && intoTarget is null && !isAssignmentOnly;
        // A STRING_AGG whose separator casts a variable answers only as a
        // scalar aggregate (probed 2026-10-04 against SQL Server 2025).
        if (fromClause.GroupingSets.Count > 0 && aggregates.Find(static aggregate => aggregate.SeparatorCastsVariable) is not null)
            throw SimulatedSqlException.StringAggSeparatorNotLiteralOrVariable();
        // A plain SELECT-project-filter body can carry an enclosing statement's
        // WHERE conjunct: it applies its projection and its own WHERE to every
        // row and nothing else, so an extra filter there is the same filter one
        // level up. A DISTINCT one can too, since a filter on its columns keeps
        // or drops every duplicate of a row together. Anything else that reads
        // the row set as a whole — a row limit, a grouping, a window, an ORDER
        // BY the limit would pair with — would see a different row set and
        // declines.
        if (windows.Count == 0 && orderBy.Count == 0 && !selection.HasTopOrOffsetOrFetch
            && intoTarget is null && !isAssignmentOnly && sources.Length > 0)
        {
            if (aggregates.Count == 0 && fromClause.GroupingSets.Count == 0 && fromClause.Having is null)
            {
                var pushdownShape = new ProjectionPushdown(
                    outputSchema, outputColumnNames, sources, joins, expressions, fromClause.Excluders, orderBy, distinct);
                selection.PredicatePushdown = templates => BuildPushedProjection(pushdownShape, templates);
                selection.plainShape = pushdownShape;
                if (!distinct)
                    selection.LimitPushdown = limit => BuildLimitedProjection(pushdownShape, [], limit);
                selection.PushdownReadsWholeRows = distinct;
                selection.projectedSources = sources;
            }
            // A GROUP BY body takes a conjunct on a column it groups by: such a
            // filter removes whole groups, and a group the enclosing statement
            // discards anyway feeds no other group's aggregate or HAVING. The
            // slots that qualify are computed once here; a body grouped only by
            // expressions offers none and carries no delegate at all.
            else if (!distinct && fromClause.GroupingSets.Count > 0 && !resultIsProvablyEmpty
                && GroupingColumnProjections(expressions, sources, fromClause) is { } groupingColumns)
            {
                var groupedShape = new AggregatePushdown(
                    outputSchema, outputColumnNames, sources, joins, resolveColumnType, expressions, fromClause,
                    orderBy, aggregates, windows, windowOperandTypes, windowResultTypes, groupingColumns);
                selection.PredicatePushdown = templates => BuildPushedAggregate(groupedShape, templates);
                selection.PushdownIsGrouped = true;
            }
        }
        // One with windows takes a conjunct on a column all of them partition by,
        // which keeps or drops whole partitions, as real's plan filters ahead of
        // its windows.
        if (windows.Count != 0 && orderBy.Count == 0 && !selection.HasTopOrOffsetOrFetch && !distinct
            && intoTarget is null && !isAssignmentOnly && sources.Length > 0
            && aggregates.Count == 0 && fromClause.GroupingSets.Count == 0 && fromClause.Having is null
            && PartitioningColumnProjections(expressions, sources, windows) is { } partitioningColumns)
        {
            var windowedShape = new WindowPushdown(
                selection, outputSchema, outputColumnNames, sources, joins, expressions, fromClause.Excluders, windows, windowOperandTypes, windowResultTypes, partitioningColumns);
            selection.PredicatePushdown = templates => BuildPushedWindows(windowedShape, templates);
            selection.PushdownReadsWholeRows = true;
        }
        selection.SortsDistinct = distinct && orderBy.Count == 0 && !selection.HasTopOrOffsetOrFetch && aggregates.Count == 0 && windows.Count == 0 && fromClause.GroupingSets.Count == 0
            && !IsDistinctAlready(sources, joins, expressions);
        // A body whose only window function is a bare ROW_NUMBER() projection
        // can answer an enclosing WHERE's constant bound on that row number from
        // the top rows of each partition alone — see RowNumberWindowShape for
        // why the one-window rule is what makes that legal. Every other shape
        // gate is the pushdown block's: anything reading the row set as a whole
        // would see a different one once the bound drops rows.
        if (!distinct && orderBy.Count == 0 && !selection.HasTopOrOffsetOrFetch
            && intoTarget is null && !isAssignmentOnly && sources.Length > 0
            && aggregates.Count == 0 && fromClause.GroupingSets.Count == 0 && fromClause.Having is null
            && windows is [{ Kind: WindowKind.RowNumber, Frame: null } rowNumberWindow]
            && ProjectedWindowOrdinal(expressions, rowNumberWindow) is >= 0 and var rowNumberOrdinal)
        {
            var boundedShape = new RowNumberWindowShape(
                outputSchema, outputColumnNames, sources, joins, expressions, fromClause.Excluders,
                rowNumberWindow, rowNumberOrdinal);
            selection.RowNumberBoundPushdown = bound => BuildBoundedRowNumberPlan(boundedShape, bound);
        }

        // Last, once nothing else here resolves a name against the sources:
        // what the query reads of each, which a deferred source's body then
        // leaves the rest of uncomputed — unless another plan built over the
        // same sources has said so already (notesDemand: false).
        if (notesDemand)
        {
            NoteProjectionDemand(selection, sources, joins, expressions, fromClause, orderBy, aggregates, windows, windowOperandTypes, windowResultTypes, distinct, topExpression, outputColumnNames, projectionStartupOwners,
                OneRowAggregatesOf(sources, joins, fromClause, aggregates, parseBatch, resolveColumnType), installsRowAddresses, asksOnlyForARow: scope.ProjectionUnread, parseBatch, resolveColumnType);
        }
        return selection;
    }

    /// <summary>
    /// The aggregates of a query each of whose groups holds one row
    /// (<see cref="GroupsHoldOneRow"/>) that reduce to that row's value (see
    /// <see cref="OneRowAggregate"/>); null for any other query.
    /// </summary>
    private static OneRowAggregate[]? OneRowAggregatesOf(FromSource[] sources, JoinSpec[] joins, FromClause fromClause, List<AggregateExpression> aggregates, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (aggregates.Count == 0 || !GroupsHoldOneRow(sources, joins, fromClause, batch, resolveColumnType))
            return null;
        var reduced = new List<OneRowAggregate>(aggregates.Count);
        foreach (var aggregate in aggregates)
        {
            var operandType = aggregate.Operand?.GetSqlType(batch, resolveColumnType) ?? SqlType.Int32;
            if (OneRowAggregate.For(aggregate, operandType, aggregate.GetSqlType(batch, resolveColumnType)) is { } one)
                reduced.Add(one);
        }
        return reduced.Count > 0 ? [.. reduced] : null;
    }

    /// <summary>
    /// <paramref name="constants"/> without those of a join the query goes
    /// without; <paramref name="joins"/> names the join each one is of, null
    /// or nothing for the others.
    /// </summary>
    private static List<Expression> StartingConstants(List<Expression> constants, List<JoinSpec?> joins) =>
        joins.Exists(static join => join?.IsUnread == true)
            ? [.. constants.Where((_, index) => index >= joins.Count || joins[index]?.IsUnread != true)]
            : constants;

    /// <summary>
    /// Evaluates the expressions real runs once as its plan starts, for the
    /// error one of them raises; see
    /// <see cref="ConstantFolding.CollectStartupConstants"/>.
    /// </summary>
    internal static void RunStartupConstants(List<Expression> constants, BatchContext batch)
    {
        if (constants.Count == 0)
            return;
        var runtime = new RuntimeContext(static _ => throw new InvalidOperationException("A startup constant reads no column."), batch);
        foreach (var constant in constants)
        {
            try
            {
                _ = constant.Run(runtime);
            }
            catch (SimulatedSqlException failure) when (ConstantFolding.FoldsClrParseFailure(failure, constant, batch))
            {
                throw SimulatedSqlException.ClrTypeParseFoldedAtCompile(failure);
            }
        }
    }

    /// <summary>
    /// The output ordinal at which <paramref name="window"/> is projected on its
    /// own (through an alias, unchanged), or -1 when the projection wraps it in
    /// an expression — where the enclosing statement's filter names a value the
    /// row number isn't, so no bound on that column bounds the window.
    /// </summary>
    private static int ProjectedWindowOrdinal(List<Expression> expressions, WindowExpression window)
    {
        for (var i = 0; i < expressions.Count; i++)
        {
            var projected = expressions[i];
            while (projected is NamedExpression named)
                projected = named.Inner;
            while (projected is Parenthesized parenthesized)
                projected = parenthesized.Wrapped;
            if (ReferenceEquals(projected, window))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Applies real's <c>COUNT(&lt;expression it types NOT NULL&gt;)</c> →
    /// <c>COUNT(*)</c> reduction, which drops the argument without evaluating
    /// it: <c>SELECT COUNT(61 / 0)</c> and <c>SELECT COUNT(2000000000 * 3)</c>
    /// answer a count on real where the argument alone raises, while
    /// <c>COUNT(&lt;nullable column&gt; / 0)</c> and
    /// <c>COUNT(DISTINCT 61 / 0)</c> — and <c>SUM</c> / <c>MAX</c> of the same
    /// — raise on both (all probe-confirmed).
    /// <para>
    /// Two fences. The argument has to be a computation over non-NULL literals
    /// (<see cref="Expression.IsNonNullConstantComputation"/>), which is the
    /// nullability real's own reduction reads — narrower than the folded value,
    /// since a fold that raises has no value, and narrower than the projection
    /// metadata's, where arithmetic claims nullable even over two literals. And
    /// the query must carry no <em>grouping expression</em>: real evaluates the
    /// argument once a GROUP BY names one (<c>SELECT COUNT(61 / 0) FROM t GROUP
    /// BY a</c> is Msg 8134 there, while the same statement without the GROUP
    /// BY — and with <c>GROUP BY ()</c> — answers).
    /// </para>
    /// </summary>
    private static void ReduceConstantCounts(List<AggregateExpression> aggregates, FromClause fromClause)
    {
        if (fromClause.AllGroupingExpressions.Count > 0)
            return;
        foreach (var aggregate in aggregates)
        {
            if (aggregate.Kind is AggregateKind.Count or AggregateKind.CountBig
                && !aggregate.Distinct
                && aggregate.Operand?.IsNonNullConstantComputation == true)
            {
                aggregate.CountsRowsOnly = true;
            }
        }
    }

    /// <summary>
    /// Per-projection-column nullability for result-set metadata (the TDS
    /// COLMETADATA fNullable flag), following
    /// <see cref="Expression.ResultIsNullable"/>'s rules (direct refs preserve
    /// base-column nullability, literals NOT NULL, other expressions nullable)
    /// over a per-source NULL-fill map, so a column on the preserved side of
    /// an outer join keeps its base nullability while one on the NULL-filled
    /// side reads nullable whatever the base column says. The
    /// zero-source (FROM-less) case is included so a bare literal projection
    /// reports NOT NULL like real (<c>select 1</c> → <c>Int</c>, not
    /// <c>IntN</c>); a column reference can't appear without a source, so the
    /// resolver is never consulted there. Load-bearing for DacFx bacpac
    /// export: its BCP data-file layout drops the per-value length prefix
    /// on fixed-width columns whose wire metadata says NOT NULL, and the
    /// bacpac loader reads the file per the model.xml declaration — the two
    /// must agree. Under written grouping sets
    /// (<see cref="FromClause.GroupingSetsWritten"/>) every column reference
    /// reads nullable, since a set that groups the column away emits it NULL;
    /// claiming NOT NULL there and then sending a NULL kills the TDS session.
    /// </summary>
    private static bool[]? ComputeColumnNullability(List<Expression> expressions, NullabilityContext context)
    {
        var nullability = new bool[expressions.Count];
        for (var i = 0; i < expressions.Count; i++)
            nullability[i] = expressions[i].ResultIsNullable(context);
        return nullability;
    }

    /// <summary>
    /// The <see cref="NullabilityContext"/> a projection over
    /// <paramref name="sources"/> reads its columns' nullability through: a
    /// column on an outer join's NULL-filled side, every column under written
    /// grouping sets and an unresolved name read nullable.
    /// </summary>
    internal static NullabilityContext ColumnNullabilityContext(FromSource[] sources, JoinSpec[] joins, bool groupingSetsWritten, BatchContext parseBatch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var nullFilled = NullFilledSources(sources, joins);

        bool ResolveNullable(MultiPartName name)
        {
            if (groupingSetsWritten)
                return true;
            var (s, c) = FindSourceColumn(sources, name);
            return s == -1 ? parseBatch.Parser.AppliedColumnIsNullable?.Invoke(name) ?? true : nullFilled[s] || sources[s].Columns[c].ReadsNullable;
        }

        return new NullabilityContext(parseBatch, ResolveNullable, resolveColumnType);
    }

    /// <summary>
    /// Per-source flags: true where an outer join can emit the source's slot
    /// NULL-filled, so every column it offers reads nullable regardless of the
    /// base column's own declaration.
    /// </summary>
    /// <remarks>
    /// Mirrors the fold the executor runs: <c>joins[level - 1]</c> attaches
    /// the operand spanning <c>[level, level + GroupCount)</c> to the
    /// accumulated left spine <c>[start, level)</c>. LEFT and OUTER APPLY
    /// NULL-fill the right operand, RIGHT the left spine, and FULL both; a
    /// parenthesized join group recurses so its interior structure is read the
    /// same way. Flags only ever turn on — a slot NULL-filled by any join in
    /// the chain stays nullable downstream.
    /// </remarks>
    internal static bool[] NullFilledSources(FromSource[] sources, JoinSpec[] joins)
    {
        var nullFilled = new bool[sources.Length];
        if (joins.Length > 0)
            MarkNullFilled(joins, start: 0, count: sources.Length, nullFilled);
        return nullFilled;
    }

    private static void MarkNullFilled(JoinSpec[] joins, int start, int count, bool[] nullFilled)
    {
        var level = start + 1;
        var end = start + count;
        while (level < end && level - 1 < joins.Length)
        {
            var join = joins[level - 1];
            var span = Math.Min(join.GroupCount, end - level);
            switch (join.Kind)
            {
                case JoinKind.Left or JoinKind.OuterApply:
                    for (var i = level; i < level + span; i++)
                        nullFilled[i] = true;
                    break;
                case JoinKind.Right:
                    for (var i = start; i < level; i++)
                        nullFilled[i] = true;
                    break;
                case JoinKind.Full:
                    for (var i = start; i < level + span; i++)
                        nullFilled[i] = true;
                    break;
                default:
                    break;
            }
            if (span > 1)
                MarkNullFilled(joins, level, span, nullFilled);
            level += span;
        }
    }

    /// <summary>
    /// The FOR XML AUTO / FOR JSON AUTO element name of each FROM source: the
    /// written alias-or-object-name when the source carries one, else its
    /// column-resolution qualifier.
    /// </summary>
    private static string?[] AutoSourceNamesOf(FromSource[] sources)
    {
        var names = new string?[sources.Length];
        for (var i = 0; i < sources.Length; i++)
            names[i] = sources[i].AutoElementName ?? sources[i].Qualifier ?? sources[i].RowsetFunctionName;
        return names;
    }

    /// <summary>
    /// Binds each projection column to the FROM source and source column it
    /// reads, for the AUTO serializers' nesting levels (and FOR XML AUTO's
    /// binary <c>dbobject</c> addressing, which needs the base column). Only a
    /// bare column reference (through any number of <c>AS alias</c> wrappers)
    /// binds; every other expression — including a CAST or function call over a
    /// column — is SQL Server's "computed column" and reports -1 in both slots.
    /// </summary>
    private static (int[] Source, int[] Ordinal) AutoColumnBindingOf(List<Expression> expressions, FromSource[] sources)
    {
        var source = new int[expressions.Count];
        var ordinal = new int[expressions.Count];
        for (var i = 0; i < expressions.Count; i++)
        {
            if (UnwrapDirectRef(expressions[i]) is Reference reference)
            {
                (source[i], ordinal[i]) = FindSourceColumn(sources, reference.ReferencedName);
            }
            else
            {
                source[i] = -1;
                ordinal[i] = -1;
            }
        }
        return (source, ordinal);
    }

    /// <summary>
    /// Per projection column, whether it is a scalar expression — neither a
    /// column reference nor an aggregate or window function, which real
    /// doesn't count as computed (probed 2026-09-24).
    /// </summary>
    internal static bool[]? ComputedColumnsOf(Selection selection)
    {
        if (selection.ProjectionExpressions is not { } expressions)
            return null;
        var computed = new bool[expressions.Length];
        for (var i = 0; i < expressions.Length; i++)
        {
            var expression = expressions[i];
            while (expression is Expressions.NamedExpression named)
                expression = named.Inner;
            computed[i] = expression is not (Expressions.Reference or Expressions.AggregateExpression or Expressions.WindowExpression or Expressions.NextValueFor);
        }
        return computed;
    }

    /// <summary>
    /// Per projection column, the character
    /// <see cref="SimulatedQueryResult.ColumnWireFlags"/> describes, and in
    /// <paramref name="derived"/> the character an enclosing query reads it
    /// with when this query is its derived table, CTE or <c>APPLY</c> body
    /// (<see cref="ColumnDerivedWireFlags"/>). A column read — through the
    /// parentheses, no-op conversions and settled CASE arms
    /// <see cref="Expression.DescribedOperand"/> sees through — takes its
    /// source's character in both, and <paramref name="described"/> holds
    /// what each column describes. Otherwise an aggregate, a window function,
    /// a sequence draw and a grouping expression the grouping doesn't settle
    /// from grouped columns are <see cref="ColumnCharacter.Derived"/>, any other
    /// expression <see cref="ColumnCharacter.Computed"/>, and every expression
    /// is <see cref="ColumnCharacter.Derived"/> to an enclosing query (probed
    /// 2026-10-17 against SQL Server 2025: <c>a + 1 … GROUP BY a + 1</c> is
    /// derived, <c>a + 1 … GROUP BY a + 1, a</c> computed).
    /// </summary>
    internal static byte[] WireFlagsOf(List<Expression> expressions, FromSource[] sources, List<Expression>? groupingExpressions, NullabilityContext context, out byte[] derived, out Expression[] described)
    {
        var flags = new byte[expressions.Count];
        derived = new byte[expressions.Count];
        described = new Expression[expressions.Count];
        HashSet<ShapeKey>? groupingKeys = null;
        if (groupingExpressions is { Count: > 0 })
        {
            groupingKeys = [];
            foreach (var grouping in groupingExpressions)
                _ = groupingKeys.Add(GroupingKey(sources, Unparenthesized(grouping)));
        }

        for (var i = 0; i < flags.Length; i++)
        {
            var expression = expressions[i];
            while (expression is Expressions.NamedExpression named)
                expression = named.Inner;
            described[i] = expression.DescribedOperand(context);
            if (described[i] is Reference reference)
            {
                if (TryResolveSourceColumn(sources, reference.ReferencedName) is { } at)
                {
                    flags[i] = SourceColumnWireFlags(sources[at.Source], at.Column, catalog: false);
                    derived[i] = SourceColumnWireFlags(sources[at.Source], at.Column, catalog: true);
                }
                else
                {
                    flags[i] = derived[i] = ColumnCharacter.UpdatableUnknown;
                }
                continue;
            }

            derived[i] = ColumnCharacter.Derived;
            flags[i] = expression is Expressions.AggregateExpression or Expressions.WindowExpression or Expressions.NextValueFor
                || (groupingKeys is not null && IsUnsettledGroupingTerm(sources, Unparenthesized(expression), groupingKeys))
                ? ColumnCharacter.Derived
                : ColumnCharacter.Computed;
        }
        return flags;

        static Expression Unparenthesized(Expression expression)
        {
            while (expression is Expressions.Parenthesized parenthesized)
                expression = parenthesized.Wrapped;
            return expression;
        }
    }

    /// <summary><paramref name="count"/> columns of <see cref="ColumnCharacter.Derived"/> character.</summary>
    internal static byte[] DerivedColumns(int count)
    {
        var flags = new byte[count];
        Array.Fill(flags, ColumnCharacter.Derived);
        return flags;
    }

    /// <summary>
    /// The base-table column behind a view reference's column at
    /// <paramref name="ordinal"/>, or -1 — for a derived column, and for a
    /// hidden one the body carries past the view's own.
    /// </summary>
    private static int BaseOrdinalOf(Schemas.View view, int ordinal) =>
        ordinal < view.BaseColumnOrdinals.Length ? view.BaseColumnOrdinals[ordinal] : -1;

    /// <summary>
    /// Whether <paramref name="expression"/> is one of the query's grouping
    /// expressions that some column it reads isn't grouped by on its own, so
    /// the grouping produces its value rather than the select list computing it
    /// from grouped columns.
    /// </summary>
    private static bool IsUnsettledGroupingTerm(FromSource[] sources, Expression expression, HashSet<ShapeKey> groupingKeys)
    {
        if (!groupingKeys.Contains(GroupingKey(sources, expression)))
            return false;
        var unsettled = false;
        expression.Walk((node, _) =>
        {
            if (node is Reference column && !groupingKeys.Contains(GroupingKey(sources, column)))
                unsettled = true;
            return !unsettled;
        });
        return unsettled;
    }

    /// <summary>
    /// The character a column of <paramref name="from"/> passes to a query
    /// reading it: a table's column its own, a derived table's or CTE's what
    /// its body passes through, and a view's or inline function's what its
    /// body describes when the reading query expands it — or, when
    /// <paramref name="catalog"/> (the reading query is itself a derived
    /// table, CTE or <c>APPLY</c> body), what its catalog entry describes
    /// (<see cref="ColumnCharacter.AsCatalogColumn"/>).
    /// </summary>
    internal static byte SourceColumnWireFlags(FromSource from, int ordinal, bool catalog)
    {
        // A FOR SYSTEM_TIME source is read-only, as is a period column
        // (probed 2026-10-04 against SQL Server 2025).
        if (from.Rows is TemporalRowSource)
            return ColumnCharacter.ReadOnly;
        // A catalog view's or system function's column is updatable unless
        // real's definition computes it.
        if (from.ComputedCatalogColumns() is { } catalogColumns)
        {
            return ordinal < catalogColumns.Length && catalogColumns[ordinal]
                ? catalog ? ColumnCharacter.UpdatableUnknown : ColumnCharacter.Computed
                : ColumnCharacter.UpdatableUnknown;
        }
        if (from.LateralPlan is { } plan && from.LateralIsQueryBody)
        {
            if (plan.ColumnDerivedWireFlags is { } passed && ordinal < passed.Length)
                return passed[ordinal];
            return plan.ColumnWireFlags is { } inner && ordinal < inner.Length && inner[ordinal] != ColumnCharacter.Computed ? inner[ordinal] : ColumnCharacter.Derived;
        }
        // A view's hidden browse column reads as the base column it carries.
        if (from is { BackingView: not null, BrowseBody: { BranchFromSources: { } bodySources, ProjectionExpressions: { } projections } } && from.Columns[ordinal].IsHidden)
        {
            return ordinal < projections.Length
                && BrowseBaseColumn(bodySources, projections[ordinal]) is { Table: { } baseSource, Ordinal: var baseColumn }
                ? SourceColumnWireFlags(baseSource, baseColumn, catalog: false)
                : ColumnCharacter.ReadOnly;
        }
        if (from.ViewColumnWireFlags is { } viewFlags && ordinal < viewFlags.Length)
        {
            // A view of more than one source passes no identity on, its column
            // a plain one (probed 2026-12-30 against SQL Server 2025).
            var held = viewFlags[ordinal] == ColumnCharacter.Identity && from.Columns[ordinal].IdentitySource is null ? ColumnCharacter.UpdatableUnknown : viewFlags[ordinal];
            return catalog ? ColumnCharacter.AsCatalogColumn(held) : ColumnCharacter.ThroughView(held);
        }
        if (from.LateralPlan is { ColumnWireFlags: { } lateral } && ordinal < lateral.Length)
        {
            return from.InlineCall is null ? lateral[ordinal]
                : catalog ? ColumnCharacter.AsCatalogColumn(lateral[ordinal])
                : ColumnCharacter.ThroughView(lateral[ordinal]);
        }
        // A VALUES constructor's or rowset function's column is derived.
        if (from.ConstructsRows)
            return ColumnCharacter.Derived;
        // An updatable view's column traces to the base column behind it, and
        // one of its expressions is computed.
        if (from.BackingView is { BaseTable: not null } expressionView && BaseOrdinalOf(expressionView, ordinal) < 0)
            return catalog ? ColumnCharacter.UpdatableUnknown : ColumnCharacter.Computed;
        var column = from.BackingView is { BaseTable: { } baseTable } view && BaseOrdinalOf(view, ordinal) is >= 0 and var baseOrdinal
            ? baseTable.Columns[baseOrdinal]
            : from.Columns[ordinal];
        return catalog && from.BackingView is not null ? ColumnCharacter.AsCatalogColumn(CharacterOf(column)) : CharacterOf(column);
    }

    /// <summary>The character of a table's own column.</summary>
    internal static byte CharacterOf(HeapColumn column) => column switch
    {
        { Identity: not null } => ColumnCharacter.Identity,
        // A column set computes its value from the sparse columns but reads
        // as updatable (captured 2026-10-17 against SQL Server 2025).
        { IsColumnSet: true } => ColumnCharacter.ColumnSet | ColumnCharacter.UpdatableUnknown,
        // A graph pseudo-column reads as updatable, not computed (probed
        // 2026-09-27 against SQL Server 2025).
        { Computed: not null, GraphKind: GraphColumnKind.None } => ColumnCharacter.Computed,
        { Type: RowVersionSqlType } or { GeneratedAs: not GeneratedAlwaysAsRow.None } => ColumnCharacter.ReadOnly,
        _ => ColumnCharacter.UpdatableUnknown,
    };

    /// <summary>
    /// Per projection column, the base-table column it reads directly, or null
    /// for an expression or a column of any other source; null when no column
    /// reads a base table.
    /// </summary>
    internal static HeapColumn?[]? BaseColumnOrigins(Selection selection)
    {
        if (selection.AutoColumnSource is not { } source || selection.AutoColumnOrdinal is not { } ordinal || selection.BranchFromSources is not { } sources)
            return null;
        HeapColumn?[]? origins = null;
        for (var i = 0; i < source.Length; i++)
        {
            if (source[i] < 0)
                continue;
            var from = sources[source[i]];
            // A view column traces through to the base column behind it.
            var column = from.BackingTable is not null ? from.Columns[ordinal[i]]
                : from.BackingView is { BaseTable: { } baseTable } view && BaseOrdinalOf(view, ordinal[i]) is >= 0 and var baseOrdinal ? baseTable.Columns[baseOrdinal]
                : null;
            if (column is not null)
                (origins ??= new HeapColumn?[source.Length])[i] = column;
        }
        return origins;
    }

    /// <summary>
    /// The AUTO column binding of a projection with no FROM sources to bind to:
    /// every column reports SQL Server's "computed column" sentinel.
    /// </summary>
    internal static int[] NoSourceColumnBinding(int columnCount)
    {
        var map = new int[columnCount];
        Array.Fill(map, -1);
        return map;
    }

    /// <summary>
    /// Raises Msg 493 for a <c>.nodes()</c> column <paramref name="expression"/>
    /// reads outside an xml method's receiver or an <c>IS [NOT] NULL</c> test —
    /// one of <paramref name="sources"/>, or an enclosing query's or an
    /// <c>APPLY</c>'s left side's that the reference correlates to, which real
    /// refuses the same way (probed 2026-10-06 against SQL Server 2025:
    /// <c>(SELECT c FOR XML PATH)</c>, <c>CROSS APPLY (SELECT c AS z)</c>,
    /// <c>EXISTS (SELECT c)</c>).
    /// </summary>
    private static void RejectDirectNodesColumnRead(ExpressionNode expression, FromSource[] sources, List<FromSource[]> enclosingScopes) =>
        expression.Walk((node, shape) => node switch
        {
            Reference reference when ReadsNodesColumn(sources, enclosingScopes, reference)
                => throw SimulatedSqlException.NodesColumnUsedDirectly(reference.ReferencedName.Leaf),
            // A conversion of the column is Msg 525 naming the target type
            // (probed 2026-09-25) — its shape reports the type, then the source.
            Cast or ConvertExpression when shape.ChildNodes[0] is Reference converted && ReadsNodesColumn(sources, enclosingScopes, converted)
                => throw SimulatedSqlException.NodesColumnCannotConvert((SqlType)shape.Locals[1]!),
            // IS [NOT] NULL may test the column itself, not a conversion of it.
            BooleanExpression.IsNullExpression when shape.ChildNodes[0] is Reference => false,
            XmlMethodCall or Reference => false,
            _ => true,
        });

    /// <summary>
    /// Whether <paramref name="sources"/> or an enclosing scope holds a
    /// <c>.nodes()</c> row source, the only column
    /// <see cref="RejectDirectNodesColumnRead"/> refuses.
    /// </summary>
    private static bool NodesColumnInScope(FromSource[] sources, List<FromSource[]> enclosingScopes)
    {
        if (Array.Exists(sources, static source => source.XmlReceiverName is not null))
            return true;
        foreach (var scope in enclosingScopes)
        {
            if (Array.Exists(scope, static source => source.XmlReceiverName is not null))
                return true;
        }
        return false;
    }

    private static bool ReadsNodesColumn(FromSource[] sources, List<FromSource[]> enclosingScopes, Reference reference)
    {
        if (TryResolveSourceColumn(sources, reference.ReferencedName) is { } id)
            return sources[id.Source].XmlReceiverName is not null;
        for (var level = enclosingScopes.Count - 1; level >= 0; level--)
        {
            var scope = enclosingScopes[level];
            if (TryResolveSourceColumn(scope, reference.ReferencedName) is { } outer)
                return scope[outer.Source].XmlReceiverName is not null;
        }
        return false;
    }

    /// <summary>Whether <paramref name="operand"/> is a bare reference to a source column with no type.</summary>
    private static bool ReadsUntypedNullColumn(FromSource[] sources, Expression? operand)
    {
        return operand is Reference reference
            && TryResolveSourceColumn(sources, reference.ReferencedName) is { } id
            && sources[id.Source].Columns[id.Column].IsUntypedNull;
    }

    /// <summary>
    /// The Dynamic Data Masking mask a reference to <paramref name="name"/>
    /// reads through: a table column's own, or the one a derived source's
    /// column passes on; null for an unmasked or outer-scope column.
    /// </summary>
    internal static DataMask? SourceColumnMask(FromSource[] sources, MultiPartName name)
    {
        var (s, c) = FindSourceColumn(sources, name);
        if (s < 0)
            return null;
        return ColumnMaskOf(sources[s], c);
    }

    private static DataMask? ColumnMaskOf(FromSource source, int c)
    {
        var column = source.Columns[c];
        if (column.DerivedMask is { } derived)
            return derived;
        if (source.BackingTable is not { } table)
            return null;
        var index = ReferenceEquals(source.Columns, table.Columns) ? c : Array.IndexOf(table.Columns, column);
        return index < 0 ? null : DataMask.ForTableColumn(table, index);
    }

    /// <summary>The masks of every column of <paramref name="sources"/> in turn; null where the server declares none.</summary>
    internal static DataMask?[]? SourceMasks(ParserContext context, FromSource[] sources) =>
        context.Batch.Connection.Simulation.TracksColumnReads
            ? [.. sources.SelectMany(static source => source.Columns.Take(source.ColumnNames.Length).Select((_, column) => ColumnMaskOf(source, column)))]
            : null;

    // The projection's column masks. A static method of its own so the lambdas
    // capture only these parameters: written inline in BuildSqlProjection, the
    // one reading parseBatch hoisted it into the closure the plan's row source
    // shares, and every cached plan then held its parsing batch.
    private static DataMask?[]? ProjectionMasks(BatchContext parseBatch, List<Expression> expressions, FromSource[] sources, Func<MultiPartName, DataMask?>? outerMask, Func<MultiPartName, SqlType> resolveColumnType) =>
        DataMask.OfProjection(parseBatch, expressions, name => ScopedColumnMask(sources, name, outerMask), expression => expression.GetSqlType(parseBatch, resolveColumnType));

    /// <summary>
    /// <see cref="SourceColumnMask"/> for a name this scope's sources bind,
    /// else the enclosing scope's answer through <paramref name="outer"/>.
    /// </summary>
    internal static DataMask? ScopedColumnMask(FromSource[] sources, MultiPartName name, Func<MultiPartName, DataMask?>? outer) =>
        FindSourceColumn(sources, name).SourceIndex >= 0 ? SourceColumnMask(sources, name) : outer?.Invoke(name);

    private static XmlTyping[]? ColumnXmlTypingsOf(List<Expression> expressions)
    {
        XmlTyping[]? typings = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (expressions[i].ResultXmlTyping is { IsTyped: true } typing)
                (typings ??= new XmlTyping[expressions.Count])[i] = typing;
        }
        return typings;
    }

    private static Schemas.AliasType?[]? ColumnAliasTypesOf(List<Expression> expressions)
    {
        Schemas.AliasType?[]? aliases = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (expressions[i].ResultAliasType is { } alias)
                (aliases ??= new Schemas.AliasType?[expressions.Count])[i] = alias;
        }
        return aliases;
    }

    /// <summary>Computes <see cref="ColumnIdentitySources"/>.</summary>
    private static IdentityState?[]? ColumnIdentitySourcesOf(List<Expression> expressions, FromSource[] sources)
    {
        if (!PassesIdentity(sources))
            return null;
        IdentityState?[]? identity = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (UnwrapDirectRef(expressions[i]) is not { } reference)
                continue;
            var (s, c) = FindSourceColumn(sources, reference.ReferencedName);
            if (s < 0 || (sources[s].Columns[c].Identity ?? sources[s].Columns[c].IdentitySource) is not { } source)
                continue;
            // Selected twice it is neither's (probed 2026-12-30 against SQL
            // Server 2025).
            if (identity is not null)
                return null;
            (identity = new IdentityState?[expressions.Count])[i] = source;
        }
        return identity;
    }

    /// <summary>Computes <see cref="ColumnsPassingRowGuid"/>, over a join too.</summary>
    private static bool[]? ColumnsPassingRowGuidOf(List<Expression> expressions, FromSource[] sources)
    {
        if (!Array.Exists(sources, static source => Array.Exists(source.Columns, static column => column.IsRowGuidCol || column.PassesRowGuid)))
            return null;
        bool[]? passes = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (UnwrapDirectRef(expressions[i]) is { } reference && FindSourceColumn(sources, reference.ReferencedName) is ( >= 0, _) and var (s, c)
                && sources[s].Columns[c] is { } column && (column.IsRowGuidCol || column.PassesRowGuid))
            {
                (passes ??= new bool[expressions.Count])[i] = true;
            }
        }
        return passes;
    }

    /// <summary>
    /// Per-projection-column decimal-vs-numeric reported type name for
    /// result-set metadata. A column reports <c>numeric</c> only when its
    /// result is <c>decimal</c>-family AND the expression carries a
    /// numeric-named source (see <see cref="Expression.ResultReportsNumeric"/>);
    /// returns null when no column qualifies (the common case), so most plans
    /// carry no extra array. The two names share one <see cref="SqlType"/>, so
    /// this stays projection-time metadata and never influences storage.
    /// </summary>
    private static bool[]? ColumnReportsNumericOf(List<Expression> expressions, SqlType[] schema)
    {
        bool[]? reportsNumeric = null;
        for (var i = 0; i < expressions.Count; i++)
        {
            if (schema[i] is DecimalSqlType && expressions[i].ResultReportsNumeric)
                (reportsNumeric ??= new bool[expressions.Count])[i] = true;
        }
        return reportsNumeric;
    }

    /// <summary>
    /// Decides whether the FROM-bearing SELECT's shape is eligible to back
    /// view DML and, if so, captures the source / projection / WHERE state.
    /// Eligible shapes — see <see cref="ViewUpdatabilityProfile"/> — also
    /// accept <c>TOP</c> / <c>OFFSET</c> / <c>FETCH</c> / <c>ORDER BY</c>
    /// (these only affect reads) and a multi-source FROM, which
    /// <see cref="Simulation.AnalyzeViewUpdatability"/> then splits off as
    /// the join-updatable shape. Set-op chains are caught one level up in
    /// <see cref="CombineSetOps"/> which discards the profile by
    /// constructing a fresh Selection without one.
    /// </summary>
    private static (ViewUpdatabilityProfile?, ViewUpdatabilityRejection) ComputeViewUpdatabilityProfile(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        FromClause fromClause,
        bool distinct,
        List<AggregateExpression> aggregates)
    {
        if (distinct)
            return (null, ViewUpdatabilityRejection.Distinct);
        if (aggregates.Count > 0)
            return (null, ViewUpdatabilityRejection.Aggregate);
        if (fromClause.GroupingSets.Count > 0 || fromClause.Having is not null)
            return (null, ViewUpdatabilityRejection.GroupBy);

        var profile = new ViewUpdatabilityProfile(
            sources: sources,
            joins: joins,
            projections: [.. expressions],
            excluders: [.. fromClause.Excluders]);
        return (profile, ViewUpdatabilityRejection.None);
    }

    /// <summary>
    /// Captures the FROM shape a KEYSET / DYNAMIC cursor may navigate, or null
    /// when the SELECT must fall back to a STATIC snapshot. Probe-confirmed
    /// against SQL Server 2025: a JOIN (any arity / kind), a comma FROM, a
    /// self-join, a derived table, a CTE, a view and an APPLY all stay DYNAMIC
    /// there, while DISTINCT / GROUP BY / aggregates / set ops convert to a
    /// read-only snapshot, so the statement-level gates below mirror that
    /// split. A <c>TOP</c> / <c>OFFSET</c> / <c>FETCH</c> row limit stays
    /// navigable and rides along as <see cref="CursorShape.RowLimit"/>: real
    /// converts such a cursor to KEYSET, whose membership the limit picks at
    /// OPEN. Whether each individual source bottoms out in base tables — the
    /// stable <c>(page, slot)</c> addresses cursor identity rides on — is
    /// settled later by <see cref="TryBuildCursorPlan"/>, which is where a view
    /// body gets parsed; this pass only rejects the shapes no source set can
    /// rescue.
    /// A <c>DISTINCT</c> projecting a key that determines every source, and a
    /// <c>GROUP BY</c> with no aggregate whose groups each hold one row, leave
    /// a shape only a <c>FAST_FORWARD</c> cursor follows
    /// (<see cref="CursorShape.FastForwardOnly"/>): real's optimizer drops
    /// the redundant operator and the cursor reads live rows, while a DYNAMIC
    /// or KEYSET request over it is still a snapshot (probed 2026-10-17
    /// against SQL Server 2025).
    /// </summary>
    private static CursorShape? ComputeCursorShape(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        FromClause fromClause,
        bool distinct,
        List<AggregateExpression> aggregates,
        List<WindowExpression> windows,
        CursorRowLimit? rowLimit,
        BatchContext batch,
        Func<MultiPartName, SqlType> resolveColumnType)
    {
        var grouped = fromClause.GroupingSets.Count > 0;
        if (aggregates.Count > 0 || windows.Count > 0 || fromClause.Having is not null
            || sources.Length == 0
            || (grouped && !GroupsHoldOneRow(sources, joins, fromClause, batch, resolveColumnType))
            || (distinct && DeriveOutputKeys(sources, joins, fromClause, expressions, distinct: false, aggregates: false, batch, resolveColumnType) is null))
        {
            return null;
        }

        // A parenthesized join group spans several slots per level, which the
        // flat left-deep cursor fold doesn't model.
        foreach (var join in joins)
        {
            if (join.GroupCount != 1
                || join.Kind is not (JoinKind.Inner or JoinKind.Cross or JoinKind.Left or JoinKind.Right
                    or JoinKind.Full or JoinKind.CrossApply or JoinKind.OuterApply))
            {
                return null;
            }
        }

        return new CursorShape(sources, joins, [.. expressions], [.. fromClause.Excluders], rowLimit, fastForwardOnly: distinct || grouped);
    }

    // Apart, so that a query without such a source puts nothing on the heap for the lambda.
    private static ReplayedRows Replaying(Selection plan, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver) =>
        new(() => plan.Execute(batch, outerResolver).RowBytes);

    /// <summary>
    /// Replaces every deferred source whose rows are fixed for the duration of
    /// this enumeration with a copy whose rows are already materialized into a
    /// re-enumerable list, executing each such plan exactly once per query
    /// execution instead of once per left-side row. After materialization the
    /// source carries a plain <see cref="FromSource.Rows"/> list, so
    /// <c>TryPlanEquiJoin</c> keys it into the O(L + R) hash path and any
    /// residual nested loop re-scans the list instead of re-executing.
    /// Returns the input array unchanged (no copy) when no source qualifies.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two kinds of source qualify, both decided by
    /// <see cref="MaterializesOncePerEnumeration"/>. A
    /// <see cref="FromSource.MaterializeOnce"/> catalog view is uncorrelated by
    /// construction — its generator ignores the outer resolver — and qualifies
    /// wherever it sits. Every other qualifying source is a
    /// <em>non-leftmost, non-APPLY</em> source whose plan is a query body with
    /// its own name scope: a derived table, a CTE reference or a view. SQL
    /// Server requires <c>APPLY</c> for laterality, so such a body cannot read
    /// a sibling FROM source (the simulator's parser reports Msg 207 where real
    /// reports Msg 4104); it can read an <em>enclosing</em> statement's row, but
    /// that row is fixed for one execution of this Selection — the enclosing
    /// query re-executes the whole plan per enclosing row — so every
    /// re-execution within one enumeration would return identical rows.
    /// </para>
    /// <para>
    /// The leftmost source is left deferred: a fold range's leftmost slot
    /// already executes its plan exactly once and streams, so materializing it
    /// buys nothing and costs the buffer. The leftmost slot of a parenthesized
    /// join group is skipped for the same reason. A query run once per
    /// enclosing row (<paramref name="leftmostAsParsed"/>, its slot as parsed)
    /// runs its leftmost plan again for every such row, though: the first run
    /// streams, as its reader may stop early — an <c>EXISTS</c> at its first
    /// row — and the second runs it whole under the probe, keeping its rows on
    /// the statement for every later run when it read nothing of the
    /// enclosing row, and marking the plan to stream per row otherwise, so a
    /// correlated body runs whole once at most. Inside a recursive member's
    /// iteration nothing is kept, since a body over the member's own reference
    /// reads rows each iteration changes without reading the enclosing row.
    /// </para>
    /// <para>
    /// A source whose rows a <em>generator</em> produces — a TVF, VALUES,
    /// OPENJSON / OPENXML, STRING_SPLIT, PIVOT, a linked-server query — never
    /// qualifies: its arguments are parsed in the enclosing FROM's scope, so
    /// they can read a sibling source's column per row. Real rejects that shape
    /// outright (Msg 4104 for <c>FROM t JOIN STRING_SPLIT(t.csv, ',') s ON …</c>,
    /// probe-confirmed) while the simulator answers it, and materializing would
    /// silently freeze the first row's argument values instead.
    /// </para>
    /// <para>
    /// A per-call-varying built-in inside the plan keeps the reuse only where
    /// the plan says how its draws reach this reader
    /// (<see cref="VolatileColumns"/>): a body that reads the value itself
    /// (DISTINCT, an ORDER BY key under TOP) draws once per body row on real
    /// too, and a body whose every drawing column is re-drawn per output row
    /// (<see cref="FromSource.VolatileRefresh"/>) reads the same however often
    /// it runs. Any other plan that drew — its body unknown here, or a draw
    /// reading a body column — declines through the same
    /// <see cref="SimulatedDbConnection.VolatileEvaluations"/> gate the
    /// uncorrelated-subquery memo applies (see
    /// <see cref="UncorrelatedSubqueryCache"/>), keeping its per-row execution;
    /// the probing execution's rows are discarded — <c>NEXT VALUE FOR</c>, the
    /// other counter-bumping built-in, is Msg 11719 on real inside any of these
    /// bodies, so the discarded execution's only reachable side effect is an
    /// unobservable extra <c>NEWID()</c> draw.
    /// </para>
    /// </remarks>
    private static FromSource[] MaterializeUncorrelatedDeferredSources(
        FromSource[] sources, JoinSpec[] joins, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, bool leftmostAsParsed = false)
    {
        FromSource[]? rewritten = null;
        for (var i = 0; i < sources.Length; i++)
        {
            // A recursive member's own level, whose few rows then drive the join
            // to the next wherever the FROM names them.
            if (sources[i].SelfReference is { CurrentIterationRows: { } level })
            {
                rewritten ??= (FromSource[])sources.Clone();
                rewritten[i] = sources[i].WithMaterializedRows(level);
                continue;
            }
            if (sources[i].LateralPlan is not { } plan)
                continue;
            // The statement's memo when the slot is a leftmost one run again.
            Dictionary<object, object>? leftmostMarks = null;
            if (!MaterializesOncePerEnumeration(sources, joins, i))
            {
                if (i != 0 || !leftmostAsParsed || outerResolver is null || batch.RecursiveIterations != 0)
                    continue;
                leftmostMarks = batch.CurrentStatement.SubqueryResults ??= new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
                if (!leftmostMarks.TryGetValue(plan, out var mark))
                {
                    leftmostMarks[plan] = LeftmostStreamedOnce;
                    continue;
                }
                if (ReferenceEquals(mark, LeftmostStreamsPerRow))
                    continue;
            }
            if (plan.IsConstantProduct && i > 0 && joins[i - 1].Kind == JoinKind.Cross)
            {
                rewritten ??= (FromSource[])sources.Clone();
                rewritten[i] = sources[i].WithReplayedRows(Replaying(plan, batch, outerResolver));
                continue;
            }
            // A whole cacheable catalog view is its cached rowset, handed over
            // as is so a hash join can probe the rowset's persisted index.
            if (sources[i] is { BackingCatalogView: { Cacheable: true } view, BackingCatalogDatabase: { } catalogDatabase, CatalogSeek: false })
            {
                if (!plan.ReadsCatalogDirty)
                    batch.AwaitCatalogDefinitions(view, catalogDatabase, seekColumn: null, seekValues: null);
                PermissionEnforcement.CheckCatalogViewRead(batch, view, catalogDatabase);
                if (CachedCatalogRows(view, batch, catalogDatabase) is { } set)
                {
                    rewritten ??= (FromSource[])sources.Clone();
                    rewritten[i] = sources[i].WithMaterializedRows(set.Rows, set);
                    continue;
                }
            }
            if (StatementMaterializedRows(batch, plan) is not { } materialized)
            {
                var volatileEvaluationsAtStart = batch.Connection.VolatileEvaluations;
                // Inside an enclosing query the execution is watched, as a
                // subquery's is, for whether its rows can serve the statement.
                OuterRowProbe? probe = null;
                var enclosing = default(RuntimeContext);
                if (outerResolver is not null)
                {
                    enclosing = new RuntimeContext(outerResolver, batch);
                    probe = new OuterRowProbe(enclosing);
                }
                materialized = [.. plan.Execute(batch, probe?.Resolver ?? outerResolver).RowBytes];
                // A body that draws its values once, or whose every drawing column
                // the reader re-draws per output row, reads the same whatever
                // re-runs it; only an unknown or partly re-drawable body keeps its
                // per-row execution.
                if (batch.Connection.VolatileEvaluations != volatileEvaluationsAtStart
                    && plan.VolatileColumns is not ({ FixesValues: true } or { Complete: true }))
                {
                    _ = leftmostMarks?[plan] = LeftmostStreamsPerRow;
                    continue;
                }
                if (probe is not null && probe.CanReplay(enclosing))
                    (batch.CurrentStatement.SubqueryResults ??= new Dictionary<object, object>(ReferenceEqualityComparer.Instance))[plan] = materialized;
                else
                    _ = leftmostMarks?[plan] = LeftmostStreamsPerRow;
            }
            rewritten ??= (FromSource[])sources.Clone();
            rewritten[i] = sources[i].WithMaterializedRows(materialized);
        }
        return rewritten ?? sources;
    }

    // The marks the leftmost slot of a query run once per enclosing row leaves
    // on the statement under its plan (MaterializeUncorrelatedDeferredSources):
    // run once, streaming; or found to read the enclosing row or to draw per
    // call, streaming per row from then on.
    private static readonly object LeftmostStreamedOnce = new(), LeftmostStreamsPerRow = new();

    /// <summary>
    /// <see cref="MaterializeUncorrelatedDeferredSources"/>, with a comma
    /// list's derived table whose rows are then in hand joined by the
    /// equalities <paramref name="excluders"/> compares them by, which the
    /// compiled plan could only leave a cross product
    /// (<see cref="RewriteCommaJoinsToEquiJoins"/>):
    /// <c>FROM o, (SELECT …) d WHERE d.k = o.id</c>.
    /// </summary>
    private static (FromSource[] Sources, JoinSpec[] Joins) MaterializeAndJoin(
        FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, bool leftmostAsParsed = false)
    {
        var inHand = MaterializeUncorrelatedDeferredSources(sources, joins, batch, outerResolver, leftmostAsParsed);
        return (inHand, ReferenceEquals(inHand, sources) || ContainsJoinGroup(joins) ? joins : RewriteCommaJoinsToEquiJoins(inHand, joins, excluders));
    }

    /// <summary>
    /// The rows an earlier enumeration in this statement materialized for
    /// <paramref name="plan"/>, or null when it has to run. An enumeration
    /// that runs inside an enclosing query re-runs per enclosing row — the
    /// body of a correlated <c>EXISTS</c> once per outer row — so a body that
    /// read neither that row nor a per-call-varying built-in is stored on the
    /// statement under its plan, as <see cref="UncorrelatedSubqueryCache"/>
    /// stores a subquery's result, and every later enumeration reuses its
    /// rows: the statement is the scope over which the data it read is fixed.
    /// </summary>
    private static List<byte[]>? StatementMaterializedRows(BatchContext batch, Selection plan) =>
        batch.CurrentStatement.SubqueryResults is { } memo && memo.TryGetValue(plan, out var rows) ? rows as List<byte[]> : null;

    /// <summary>
    /// The row-source passes a <b>joined UPDATE / DELETE</b> takes before it
    /// enumerates its join tuples: the once-per-enumeration materialization of a
    /// deferred source, then the WHERE narrowing of every source the write's
    /// lock plan lets narrow — its target among them — and, when
    /// <paramref name="reorder"/> is set, the narrowed-source-first reorder.
    /// Returns <paramref name="sources"/> unchanged (no copy) when nothing
    /// applies; a reorder rewrites <paramref name="joins"/> and moves
    /// <paramref name="targetIndex"/> to the target's new slot.
    /// <paramref name="narrowing"/> holds predicates every tuple the write keeps
    /// satisfies — its WHERE, or a join view's filters rebound onto the join's
    /// own sources — which the passes may only narrow by, never filter by.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A joined mutation reads its whole row set through
    /// <see cref="EnumerateJoinedRows"/> and writes nothing until that
    /// enumeration is over — the loop only collects <c>(page, slot)</c>
    /// addresses and computed values, and the commit phase applies them. A
    /// source reading the mutation target therefore sees the pre-statement rows
    /// however many times it runs, which is what makes running it once instead
    /// of once per target row a pure cost reduction rather than a change of
    /// answer, and is the direction real works anyway: probe-confirmed against
    /// SQL Server 2025, <c>UPDATE t SET v = d.m FROM #t t JOIN (SELECT MAX(v) AS
    /// m FROM #t) d ON 1 = 1</c> over <c>(10, 20, 30)</c> leaves every row at
    /// <c>30</c> there, and the <c>NEWID()</c> gate the materialization already
    /// carries is what keeps the shape real re-draws per row (five distinct
    /// values over five target rows, probe-confirmed) re-executing.
    /// </para>
    /// <para>
    /// The <b>target</b> is read under <see cref="DataLockPlan.ForWriteTarget"/>
    /// (<see cref="FromSource.AsWriteTarget"/>), whose scan and seeks record each
    /// row's address for the write and take no lock, so it seeks, prefilters and
    /// joins like any base table: the write still waits in U and locks in X only
    /// the rows it judges qualifying, whichever access path reached them.
    /// </para>
    /// <para>
    /// The reorder moves which tuple reaches a target row matched by several
    /// partners first, and so which partner a SET reading one writes — real's
    /// choice there is its plan's, an <c>ANY</c> over whatever order its join
    /// and sort produced. Probed 2026-10-07 against SQL Server 2025, the
    /// partner-filtered shapes wrote the same rows and the same
    /// <c>@@ROWCOUNT</c> whichever source the FROM named first. A row-limited
    /// write keeps its written order, so a <c>TOP</c> or <c>SET ROWCOUNT</c>
    /// keeps the rows it kept.
    /// </para>
    /// </remarks>
    internal static FromSource[] PrepareMutationJoinSources(
        FromSource[] sources, ref JoinSpec[] joins, List<BooleanExpression> narrowing, ref int targetIndex, bool reorder, BatchContext batch)
    {
        // Skip mode commits nothing, so every pass is pure cost there — and
        // the materializing execution would run a deferred body on behalf of a
        // statement that never runs, which can raise where the per-outer-row
        // execution never reached one (an empty target drives no rows). The
        // join-view write path declines its whole enumeration for the same
        // reason.
        if (batch.IsSkipping)
            return sources;
        var written = sources[targetIndex];
        (sources, joins) = WithoutUnreadJoins(sources, joins);
        targetIndex = Array.IndexOf(sources, written);
        var filter = StartupFilter.Of(sources, narrowing);
        narrowing = EmbedVariables(narrowing, batch);
        if (filter?.Passes(batch, outerResolver: null) == false || narrowing.Exists(static predicate => predicate.IsNeverTrue))
            return Array.ConvertAll(sources, static source => source.Emptied());
        // The read path's grouped-body reduction, reached with the mutation's
        // own WHERE: the pass only ever rewrites a deferred GROUP BY body's
        // slot, which the target — a base table the write pipeline addresses
        // row by row — can never be. It reads the partner side (which the
        // target may well be) ahead of the enumeration, where the pre-statement
        // rows are what a joined mutation reads however many times it runs.
        sources = ReduceBodiesByJoinKeys(sources, joins, narrowing, batch, outerResolver: null);
        sources = MaterializeUncorrelatedDeferredSources(sources, joins, batch, outerResolver: null);
        // A comma list's equalities join its sources, as a SELECT's do:
        // `UPDATE o SET … FROM s WHERE s.k = o.id`, whose target the
        // FROM leaves out, otherwise read the whole of `o` per row of `s`.
        if (!ContainsJoinGroup(joins))
            joins = RewriteCommaJoinsToEquiJoins(sources, joins, narrowing);
        var target = sources[targetIndex];
        (var narrowed, var narrowedJoins, target) = NarrowMutationJoinSources(sources, joins, narrowing, target, reorder, batch);
        if (!ReferenceEquals(narrowedJoins, joins))
            targetIndex = Array.IndexOf(narrowed, target);
        (joins, _) = TestAheadOfJoins(narrowed, JoinCrossesByComparisons(narrowed, narrowedJoins, narrowing, batch), narrowing);
        return narrowed;
    }

    /// <summary>
    /// <see cref="PrepareMutationJoinSources(FromSource[], ref JoinSpec[], List{BooleanExpression}, ref int, bool, BatchContext)"/>
    /// in the written join order, narrowing by <paramref name="where"/>.
    /// </summary>
    internal static FromSource[] PrepareMutationJoinSources(
        FromSource[] sources, JoinSpec[] joins, BooleanExpression? where, int targetIndex, BatchContext batch) =>
        PrepareMutationJoinSources(sources, ref joins, where is null ? [] : [where], ref targetIndex, reorder: false, batch);

    /// <summary>
    /// Whether the deferred source at <paramref name="index"/> produces the same
    /// rows on every execution within one enumeration of
    /// <paramref name="sources"/>, so its plan can run once instead of once per
    /// left-side row. See <see cref="MaterializeUncorrelatedDeferredSources"/>
    /// for the reasoning behind each clause.
    /// </summary>
    private static bool MaterializesOncePerEnumeration(FromSource[] sources, JoinSpec[] joins, int index)
    {
        var source = sources[index];
        if (source.MaterializeOnce)
            return true;
        if (index == 0)
            return false;
        var join = joins[index - 1];
        return join.Kind is not (JoinKind.CrossApply or JoinKind.OuterApply)
            && join.GroupCount == 1
            && source.SeesFrom < 0;
    }

    private static IEnumerable<SqlValue[]> ProjectSqlRows(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        string[] outputColumnNames,
        List<OrderBySpec> orderBy,
        bool distinct,
        TopSpec top,
        int? offsetCount,
        int? fetchCount,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver, bool sorts = false)
    {
        // ORDER BY elimination: when the sort matches a NOT-NULL leading-key
        // column, enumerate the source in key order and stream (no buffer + sort).
        // Residual WHERE and projection preserve order; OFFSET / FETCH / TOP then
        // read only the rows they need. TOP PERCENT / WITH TIES need the full
        // buffered rowcount / ORDER BY keys, so they skip the streaming paths.
        var hasJoinGroup = ContainsJoinGroup(joins);
        var single = sources.Length == 1 && joins.Length == 0 ? sources[0] : null;
        if (!distinct && !top.RequiresBuffering && orderBy.Count > 0
            && OrderArrivesFromSources(sources, joins, orderBy, expressions, outputColumnNames))
        {
            if (!hasJoinGroup)
                sources = MaybeApplyIndexSeek(sources, joins, excluders, batch, outerResolver, where: true);
            (sources, joins, excluders) = NarrowJoinSources(sources, joins, excluders, batch, outerResolver);
            return ProjectStreaming(sources, joins, expressions, excluders, top.Count, offsetCount, fetchCount, batch, outerResolver);
        }
        // An index is asked for the order of what a term sorts by, which an
        // alias or an ordinal takes from the select list.
        var sortedBy = SortedExpressions(orderBy, expressions, outputColumnNames);
        var rowsWanted = (top.Count ?? fetchCount) is { } wanted ? (long)(offsetCount ?? 0) + wanted : long.MaxValue;
        if (single is not null && !distinct && !top.RequiresBuffering && orderBy.Count > 0
            && LimitedToPage(single, sortedBy, excluders, rowsWanted, batch) is var (page, limit))
        {
            // What the body yields says whether it took the limit, and then
            // comes sorted, ties as its own sort leaves them.
            List<byte[]> read = [.. page.LateralPlan!.Execute(batch, outerResolver).RowBytes];
            sources = [page.WithMaterializedRows(read)];
            if (limit.Taken)
                return ProjectStreaming(sources, joins, expressions, excluders, top.Count, offsetCount, fetchCount, batch, outerResolver);
        }
        if (!hasJoinGroup && !distinct && !top.RequiresBuffering && orderBy.Count > 0
            && (TryScanIndexInOrder(sources, joins, sortedBy, excluders, offsetCount ?? 0, excluders.Count == 0 ? rowsWanted : long.MaxValue, batch, outerResolver, out var orderedSources, out var skipped)
                || TryApplyOrderedScan(sources, joins, sortedBy, excluders, offsetCount ?? 0, batch, outerResolver, out orderedSources, out skipped, rowsWanted: rowsWanted)))
        {
            (joins, excluders) = TestAheadOfJoins(orderedSources, joins, excluders);
            return ProjectStreaming(orderedSources, joins, expressions, excluders, top.Count, offsetCount - skipped, fetchCount, batch, outerResolver);
        }
        if (!hasJoinGroup && !distinct && !top.RequiresBuffering && orderBy.Count > 0
            && !sorts && TryDriveInOrder(sources, joins, expressions, sortedBy, excluders, rowsWanted, batch, outerResolver) is var (driven, drivenJoins, tentative)
            && !(tentative && rowsWanted > SeekOuterBufferCap))
        {
            var (testing, tested) = TestAheadOfJoins(driven, drivenJoins, excluders);
            IEnumerable<SqlValue[]> Page(FromSource[] read) => ProjectStreaming(read, testing, expressions, tested, top.Count, offsetCount, fetchCount, batch, outerResolver);
            return !tentative ? Page(driven)
                : PageOrElse(driven, rowsWanted, batch, Page, () => ProjectSqlRows(sources, joins, expressions, excluders, outputColumnNames, orderBy, distinct, top, offsetCount, fetchCount, batch, outerResolver, sorts: true));
        }
        if (!hasJoinGroup && !distinct && !top.RequiresBuffering && orderBy.Count > 0
            && TrySortLeftmostSource(sources, joins, expressions, sortedBy, excluders, batch, outerResolver) is { } leftmostSorted)
        {
            (joins, excluders) = TestAheadOfJoins(leftmostSorted, joins, excluders);
            return ProjectStreaming(leftmostSorted, joins, expressions, excluders, top.Count, offsetCount, fetchCount, batch, outerResolver);
        }

        if (!hasJoinGroup)
            sources = MaybeApplyIndexSeek(sources, joins, excluders, batch, outerResolver, where: true);
        // An emptiness probe projects nothing and has no use for an order.
        if (single is not null && expressions.Count != 0 && ReferenceEquals(sources[0], single))
        {
            sources = [InScannedIndexOrder(single, excluders, batch, outerResolver,
                orderBy.Count == 0 ? null : IndexInOrder(sources, sortedBy, excluders.Count == 0 ? rowsWanted : long.MaxValue).Index)];
        }
        sources = ChargedToFilteredIndex(sources, excluders, batch);
        (sources, joins, excluders) = NarrowJoinSources(sources, joins, excluders, batch, outerResolver);
        return !distinct && orderBy.Count == 0 && !top.RequiresBuffering
            ? ProjectStreaming(sources, joins, expressions, excluders, top.Count, offsetCount, fetchCount, batch, outerResolver)
            : !distinct && orderBy.Count == 0 && top.Percent is { } percent && (percent.InsertSource || (joins.Length == 0 && excluders.TrueForAll(excluder => FoldsTrue(excluder, batch))))
            ? ProjectPercentOfRows(sources, joins, expressions, excluders, percent, batch, outerResolver)
            : !distinct && orderBy.Count > 0
            ? ProjectSorted(sources, joins, expressions, excluders, outputColumnNames, orderBy, top, offsetCount, fetchCount, batch, outerResolver)
            : ProjectBuffered(sources, joins, expressions, excluders, outputColumnNames, orderBy, distinct, top, offsetCount, fetchCount, batch, outerResolver);
    }

    /// <summary>
    /// Applies OFFSET (skip) and the row cap (take) to a row sequence in
    /// that order. The cap is whichever of TOP / FETCH is in play —
    /// they're mutually exclusive at parse time (Msg 10741), so callers
    /// pass <c>topCount ?? fetchCount</c> here.
    /// </summary>
    private static IEnumerable<T> ApplyOffsetTake<T>(IEnumerable<T> rows, int? offsetCount, int? topOrFetch)
    {
        if (offsetCount is { } offset && offset > 0)
            rows = rows.Skip(offset);
        if (topOrFetch is { } limit)
            rows = rows.Take(limit);
        return rows;
    }

    /// <summary>
    /// A FROM source simple parameterization reads as one table: a permanent
    /// table, a view or a catalog view, where a <c>#temp</c> table, a table
    /// variable, a derived table, a CTE or a function's rows decline it.
    /// </summary>
    private static bool IsParameterizableSource(FromSource source) =>
        source.DerivedTable is null
        && (source.BackingCatalogView is not null
            || source.BackingView is not null
            || (source.BackingTable is { IsTableVariable: false } table && !table.Name.StartsWith('#')));

    /// <summary>
    /// <paramref name="rows"/> from an operator real runs to completion ahead
    /// of any row it passes on — an aggregate, a constant scan — so an error it
    /// raises is never one an <c>INSERT</c> draws an identity value for (see
    /// <see cref="SimulatedSqlException.RaisedInRowProjection"/>).
    /// </summary>
    internal static IEnumerable<T> AheadOfRowProjection<T>(IEnumerable<T> rows)
    {
        using var enumerator = rows.GetEnumerator();
        while (true)
        {
            bool moved;
            try
            {
                moved = enumerator.MoveNext();
            }
            catch (SimulatedSqlException error)
            {
                error.RaisedInRowProjection = false;
                throw;
            }
            if (!moved)
                yield break;
            yield return enumerator.Current;
        }
    }

    private static IEnumerable<SqlValue[]> ProjectStreaming(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        int? topCount,
        int? offsetCount,
        int? fetchCount,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        return ApplyOffsetTake(InnerStream(), offsetCount: null, topCount ?? fetchCount);

        IEnumerable<SqlValue[]> InnerStream()
        {
            // The OFFSET's rows pass the WHERE but are never projected: real
            // evaluates the select list above its Top, so an expression that
            // would raise on a skipped row doesn't (probed 2026-09-30 against
            // SQL Server 2025), and a deep page skips the projection's cost.
            var skip = offsetCount ?? 0;
            // Hoisted per-row resolution scaffolding: one mutable-capture
            // tuple slot, one cached self-referencing resolver lambda, one
            // RuntimeContext — instead of a fresh closure + several delegates
            // per row (the allocation profile's dominant entry).
            var memo = new SourceColumnMemo();
            var currentTuple = default(byte[]?[])!;
            Func<MultiPartName, SqlValue> resolveColumn = null!;
            resolveColumn = name => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
            var rowRuntime = new RuntimeContext(resolveColumn, batch);
            BooleanExpression[] tests = [.. excluders];
            foreach (var tuple in EnumerateJoinedRows(sources, joins, batch, outerResolver))
            {
                currentTuple = tuple;
                var include = true;
                try
                {
                    foreach (var excluder in tests)
                    {
                        if (excluder.Run(rowRuntime) != true)
                        {
                            include = false;
                            break;
                        }
                    }
                }
                catch (SimulatedSqlException filterError)
                {
                    filterError.RaisedInRowProjection = false;
                    throw;
                }
                if (!include)
                    continue;
                if (skip > 0)
                {
                    skip--;
                    continue;
                }

                // Per-row stamp bump so NEXT VALUE FOR in the projection
                // advances per output row (and dedupes across same-row
                // instances). Bump only on rows that pass WHERE — excluded
                // rows shouldn't burn sequence values.
                batch.BumpRowStamp();
                var projected = new SqlValue[expressions.Count];
                try
                {
                    for (var i = 0; i < expressions.Count; i++)
                        projected[i] = expressions[i].Run(rowRuntime);
                }
                catch (SimulatedSqlException projectionError)
                {
                    projectionError.RaisedInRowProjection = true;
                    batch.FailingRowIdentity?.Read(expressions, rowRuntime);
                    throw;
                }

                yield return projected;
            }
        }
    }

    /// <summary>
    /// Whether a WHERE conjunct is a written constant that is TRUE, which
    /// real's plan folds away, so <c>WHERE 1 = 1</c> leaves a read unfiltered.
    /// </summary>
    private static bool FoldsTrue(BooleanExpression excluder, BatchContext batch)
    {
        if (!excluder.IsWrittenConstant)
            return false;
        try
        {
            return excluder.Run(new RuntimeContext(static _ => throw new NotSupportedException(), batch)) == true;
        }
        catch (Exception e) when (e is SimulatedSqlException or NotSupportedException)
        {
            // It raises again as the rows are read.
            return false;
        }
    }

    /// <summary>
    /// An unordered <c>TOP (n) PERCENT</c> without <c>DISTINCT</c> whose select
    /// list real computes past its count (see <see cref="TopPercent"/>): counts
    /// the rows the WHERE keeps, then projects only the first
    /// <c>ceil(count × n / 100)</c>, so an expression that would raise on a row
    /// past the cap never runs.
    /// </summary>
    private static IEnumerable<SqlValue[]> ProjectPercentOfRows(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        TopPercent percent,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        // Hoisted per-row resolution scaffolding — see ProjectStreaming.
        var memo = new SourceColumnMemo();
        var currentTuple = default(byte[]?[])!;
        Func<MultiPartName, SqlValue> resolveSource = null!;
        resolveSource = name => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
        var rowRuntime = new RuntimeContext(resolveSource, batch);

        var counted = new List<byte[]?[]>();
        // The count reads every row before the first leaves it, so an error
        // the WHERE raises on any row precedes every INSERT identity draw.
        try
        {
            BooleanExpression[] tests = [.. excluders];
            foreach (var tuple in EnumerateJoinedRows(sources, joins, batch, outerResolver))
            {
                currentTuple = tuple;
                var include = true;
                foreach (var excluder in tests)
                {
                    if (excluder.Run(rowRuntime) != true)
                    {
                        include = false;
                        break;
                    }
                }
                if (include)
                    counted.Add([.. tuple]);
            }
        }
        catch (SimulatedSqlException countError)
        {
            countError.RaisedInRowProjection = false;
            throw;
        }

        var cap = (int)Math.Ceiling(counted.Count * percent.Value / 100.0);
        for (var r = 0; r < cap; r++)
        {
            currentTuple = counted[r];
            batch.BumpRowStamp();
            var projected = new SqlValue[expressions.Count];
            try
            {
                for (var i = 0; i < projected.Length; i++)
                    projected[i] = expressions[i].Run(rowRuntime);
            }
            catch (SimulatedSqlException projectionError)
            {
                // Above the spool, as real's projection is.
                projectionError.RaisedInRowProjection = true;
                batch.FailingRowIdentity?.Read(expressions, rowRuntime);
                throw;
            }
            yield return projected;
        }
    }

    private static IEnumerable<SqlValue[]> ProjectBuffered(
        FromSource[] sources,
        JoinSpec[] joins,
        List<Expression> expressions,
        List<BooleanExpression> excluders,
        string[] outputColumnNames,
        List<OrderBySpec> orderBy,
        bool distinct,
        TopSpec top,
        int? offsetCount,
        int? fetchCount,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var buffer = new List<(SqlValue[] Projected, SqlValue[] Keys)>();

        // Hoisted per-row resolution scaffolding — see InnerStream above.
        var memo = new SourceColumnMemo();
        var currentTuple = default(byte[]?[])!;
        Func<MultiPartName, SqlValue> resolveSource = null!;
        resolveSource = name => ResolveAcrossTuple(sources, currentTuple, name, batch, outerResolver, memo);
        var rowRuntime = new RuntimeContext(resolveSource, batch);

        // Computed once: the column each projection reads, for the DISTINCT
        // ORDER BY check (a term may name the source column behind an alias).
        var projectionSources = ProjectionSourceReferences(expressions);
        // Everything here is read ahead of the first row out, so an error any
        // row raises precedes every INSERT identity draw.
        try
        {
            BooleanExpression[] tests = [.. excluders];
            foreach (var tuple in EnumerateJoinedRows(sources, joins, batch, outerResolver))
            {
                currentTuple = tuple;
                var include = true;
                foreach (var excluder in tests)
                {
                    if (excluder.Run(rowRuntime) != true)
                    {
                        include = false;
                        break;
                    }
                }
                if (!include)
                    continue;

                // Per-row stamp bump — same rule as the streaming path: only
                // for rows that pass WHERE.
                batch.BumpRowStamp();
                var projected = new SqlValue[expressions.Count];
                for (var i = 0; i < expressions.Count; i++)
                    projected[i] = expressions[i].Run(rowRuntime);

                var keys = orderBy.Count == 0 ? [] : ComputeOrderKeys(orderBy, projected, outputColumnNames, projectionSources, distinct, batch, resolveSource);
                buffer.Add((projected, keys));
            }
        }
        catch (SimulatedSqlException bufferedError)
        {
            bufferedError.RaisedInRowProjection = false;
            throw;
        }

        IEnumerable<(SqlValue[] Projected, SqlValue[] Keys)> filtered = buffer;
        if (distinct)
        {
            var seen = new HashSet<SqlValue[]>(RowEqualityComparer.Instance);
            filtered = buffer.Where(item => seen.Add(item.Projected));
            NoteGroupingWorktable(batch, sources, expressions);
        }

        var materialized = filtered.ToList();

        if (orderBy.Count > 0)
        {
            var sortsDistinct = distinct && !IsDistinctAlready(sources, joins, expressions);
            if (sortsDistinct)
                materialized.Sort((a, b) => CompareDistinctRows(a.Projected, a.Keys, b.Projected, b.Keys, orderBy));
            var ranked = RankingFor<SqlValue[]>(orderBy, top, offsetCount, fetchCount, arrivalTies: sortsDistinct);
            ranked.AddAll(materialized);
            NoteSortWorktable(batch, sources, orderBy, expressions);
            foreach (var entry in ranked.Rank(offsetCount ?? 0, RankWindowEnd(top, offsetCount, fetchCount, ranked.Count)))
                yield return entry.Payload;
            yield break;
        }

        if (distinct)
            SortDistinctRows(materialized, static item => item.Projected, sources, joins, expressions);

        var cap = ComputeTopCap(materialized, item => item.Keys, orderBy, top, fetchCount);

        IEnumerable<(SqlValue[] Projected, SqlValue[] Keys)> windowed = materialized;
        if (offsetCount is { } offset && offset > 0)
            windowed = windowed.Skip(offset);
        if (cap is { } limit)
            windowed = windowed.Take(limit);

        foreach (var (projected, _) in windowed)
            yield return projected;
    }
}
