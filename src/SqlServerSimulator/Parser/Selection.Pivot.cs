using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// PIVOT / UNPIVOT table operators. Both attach as a postfix to a parsed
/// FROM source (<see cref="ApplyOptionalPivotUnpivot"/>) and produce a new
/// <see cref="FromSource"/> whose deferred <see cref="FromSource.LateralPlan"/>
/// computes the rotated rowset — so the enclosing query, JOIN driver, and
/// correlation plumbing treat a pivoted source exactly like a derived table.
/// </summary>
/// <remarks>
/// <para>
/// PIVOT desugars to grouped conditional aggregation: the grouping key is
/// every column of the inner source except the FOR column and the
/// aggregate's argument column (SQL Server's implicit-grouping rule — stray
/// columns split the groups), and each <c>IN</c> value becomes a projection
/// of <c>&lt;agg&gt;(CASE forCol WHEN value THEN argCol END)</c>. The plan is
/// built through <see cref="BuildSqlProjection"/>, so decimal promotion,
/// empty-group semantics (SUM→NULL, COUNT→0), and three-valued handling all
/// come from the shared aggregate path.
/// </para>
/// <para>
/// UNPIVOT is an unfold, not an aggregation: each inner row emits one output
/// row per <c>IN</c> column whose value is non-NULL, carrying the
/// passthrough columns, the value, and the source column's name. It's built
/// as a <see cref="Selection"/> with a custom row producer so it rides the
/// same <see cref="FromSource.LateralPlan"/> seam as PIVOT.
/// </para>
/// </remarks>
internal sealed partial class Selection
{
    /// <summary>
    /// If the cursor sits on a <c>PIVOT</c> / <c>UNPIVOT</c> keyword, parses
    /// the operator (and its required alias) and returns the rotated source;
    /// otherwise returns <paramref name="source"/> unchanged. Loops so a
    /// chain (<c>... PIVOT (...) p UNPIVOT (...) u</c>) composes left to right.
    /// </summary>
    private static FromSource ApplyOptionalPivotUnpivot(
        ParserContext context, FromSource source, Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        while (true)
        {
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.Pivot }:
                    _ = context.IndexedViewShapeCollector?.HasPivot = true;
                    source = ParsePivot(context, source, outerTypeResolver);
                    break;
                case ReservedKeyword { Keyword: Keyword.Unpivot }:
                    _ = context.IndexedViewShapeCollector?.HasPivot = true;
                    source = ParseUnpivot(context, source);
                    break;
                default:
                    return source;
            }
        }
    }

    /// <summary>
    /// Parses <c>PIVOT ( agg(argCol) FOR forCol IN ([v1], [v2], ...) ) AS alias</c>
    /// entered with the cursor on the <c>PIVOT</c> keyword, and returns the
    /// desugared grouped-aggregation source. Leaves the cursor on the first
    /// token after the alias.
    /// </summary>
    private static FromSource ParsePivot(
        ParserContext context, FromSource source, Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        context.RecursiveBranchConstructs.Pivot = true;
        ExpectOperator(context.GetNextRequired(), '(');

        context.MoveNextRequired();
        var aggregateToken = context.Token;
        var aggregateName = (aggregateToken as Name)?.Value ?? throw SimulatedSqlException.SyntaxErrorNear(context);

        ExpectOperator(context.GetNextRequired(), '(');
        context.MoveNextRequired();
        // COUNT(*) reaches here with `*` (an Operator), so the Name cast fails
        // → Msg 102, matching SQL Server's rejection of COUNT(*) in PIVOT.
        // The call's shape is read before its name, so STRING_AGG's separator
        // is Msg 102 at its comma (probed 2026-10-01 against SQL Server 2025).
        var argToken = context.Token;
        var argColName = (argToken as Name)?.Value ?? throw SimulatedSqlException.SyntaxErrorNear(context);
        ExpectOperator(context.GetNextRequired(), ')');
        var kind = MapPivotAggregate(aggregateName) ?? throw SimulatedSqlException.SyntaxErrorNear(aggregateToken);
        // An aggregate that answers for a group of NULLs — CHECKSUM_AGG — can't
        // tell an empty cell from one whose values were NULL (Msg 406).
        if (kind == AggregateKind.ChecksumAgg)
            throw SimulatedSqlException.PivotAggregateNotNullInvariant("checksum_agg");

        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.For })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        var forToken = context.Token;
        var forColName = (forToken as Name)?.Value ?? throw SimulatedSqlException.SyntaxErrorNear(context);

        var pivotValues = ParseInValueIdentifiers(context);

        ExpectOperator(context.GetNextRequired(), ')');
        var alias = ConsumeOptionalAlias(context)
            ?? throw SimulatedSqlException.SyntaxErrorNear(context);

        // Resolve the argument and FOR columns against the inner source, in
        // that order, then the grouping columns — real's binding order (probed
        // 2026-09-28 against SQL Server 2025: `PIVOT (SUM(x1) FOR x2 IN …)`
        // reports x1, x2, then any grouping column Msg 488 refuses). The CASE
        // input (FOR column) isn't type-resolved by BuildSqlProjection, so an
        // unknown name would otherwise escape to a runtime failure. A
        // statement read for its whole bind error report records each and,
        // with a name missing, binds nothing more against the rotated source.
        var report = context.Batch.BindErrors;
        var namesMissing = false;
        if (FindSourceColumn([source], new MultiPartName(argColName)).SourceIndex == -1)
        {
            if (report?.Covers(argToken) != true)
                throw SimulatedSqlException.InvalidColumnName(argColName);
            report.Record(SimulatedSqlException.InvalidColumnName(argColName), argToken!.StartIndex);
            namesMissing = true;
        }
        var (forSource, forCol) = FindSourceColumn([source], new MultiPartName(forColName));
        if (forSource == -1)
        {
            if (report?.Covers(forToken) != true)
                throw SimulatedSqlException.InvalidColumnName(forColName);
            report.Record(SimulatedSqlException.InvalidColumnName(forColName), forToken!.StartIndex);
            namesMissing = true;
        }

        // Grouping key = every inner column except the FOR column and the
        // aggregate argument column — and the hidden ones a body carries
        // behind its own. Each has to be comparable (Msg 488).
        var groupingRefs = new List<Expression>();
        var groupingNames = new List<string>();
        for (var i = 0; i < source.ColumnNames.Length; i++)
        {
            var colName = source.ColumnNames[i];
            if (source.Columns[i].IsHidden || source.IsColumn(i, forColName) || source.IsColumn(i, argColName))
                continue;
            if (source.Columns[i].Type.IsIncomparable)
            {
                var refusal = SimulatedSqlException.PivotGroupingColumnNotComparable(colName, source.Columns[i].Type);
                if (report?.Covers(forToken) != true)
                    throw refusal;
                report.Record(refusal, forToken!.StartIndex);
                namesMissing = true;
            }
            groupingRefs.Add(new Reference(null, colName));
            groupingNames.Add(colName);
        }
        if (namesMissing)
            return FromSource.DeferredPlaceholder(alias);
        var forColType = source.Columns[forCol].Type;

        var projection = new List<Expression>(groupingRefs);
        var aggregates = new List<AggregateExpression>();
        RejectRotatedColumnConflicts(context.CurrentDatabase.CaseSensitiveNames, source, groupingNames, [.. pivotValues], alias, "PIVOT");
        foreach (var pivotValue in pivotValues)
        {
            SqlValue pivotKey;
            try
            {
                pivotKey = SqlValue.FromNVarchar(pivotValue).CoerceTo(forColType);
            }
            catch (SimulatedSqlException)
            {
                throw SimulatedSqlException.Aggregate([
                    SimulatedSqlException.ConvertingDataTypeError("nvarchar", SimulatedSqlException.FamilyRootName(forColType), 1),
                    SimulatedSqlException.PivotValueNotConvertible(pivotValue)]);
            }
            var literal = new Value(pivotKey);
            var when = CaseExpression.CreateSimple(
                new Reference(forColName), [literal], [new Reference(argColName)], elseBranch: null);
            var aggregate = AggregateExpression.CreatePivotAggregate(kind, when);
            aggregates.Add(aggregate);
            projection.Add(new NamedExpression(aggregate, pivotValue));
        }

        var fromClause = new FromClause();
        if (groupingRefs.Count > 0)
        {
            fromClause.GroupingSets.Add([.. groupingRefs]);
            fromClause.AllGroupingExpressions.AddRange(groupingRefs);
        }

        var plan = BuildSqlProjection(
            context.Batch, [source], joins: [], projection, fromClause,
            distinct: false, topExpression: null, topPercent: false, topWithTies: false, aggregates, windows: [],
            QueryScope.Nested(QueryPosition.Derived, outerTypeResolver), isAssignmentOnly: false, intoTarget: null, context.ReadColumnSink);

        return WrapRotatedPlan(alias, plan).Named(context.CurrentDatabase.CaseSensitiveNames);
    }

    /// <summary>
    /// Parses <c>UNPIVOT ( valueCol FOR nameCol IN (col1, col2, ...) ) AS alias</c>
    /// entered with the cursor on the <c>UNPIVOT</c> keyword, and returns the
    /// unfold source. Leaves the cursor on the first token after the alias.
    /// </summary>
    private static FromSource ParseUnpivot(ParserContext context, FromSource source)
    {
        ExpectOperator(context.GetNextRequired(), '(');
        context.MoveNextRequired();
        var valueColName = (context.Token as Name)?.Value ?? throw SimulatedSqlException.SyntaxErrorNear(context);

        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.For })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        var nameColName = (context.Token as Name)?.Value ?? throw SimulatedSqlException.SyntaxErrorNear(context);

        var unpivotTokens = new List<Token>();
        var unpivotColumns = ParseInValueIdentifiers(context, unpivotTokens);

        ExpectOperator(context.GetNextRequired(), ')');
        var alias = ConsumeOptionalAlias(context)
            ?? throw SimulatedSqlException.SyntaxErrorNear(context);

        // The unpivoted columns fold into one value column, so they must all
        // share a type (Msg 8167 otherwise — SQL Server doesn't promote, e.g.
        // int + bigint conflicts). The first column's type is the value type.
        // An untyped NULL column (`SELECT NULL AS x`) has no type to share, so
        // it conflicts with every typed one (probed 2026-09-26).
        // A statement read for its whole bind error report records every
        // listed column that doesn't bind, each where it is written (probed
        // 2026-09-28 against SQL Server 2025), and binds nothing more against
        // the rotated source.
        SqlType? valueType = null;
        var valueIsUntypedNull = false;
        var valueSpelledNumeric = false;
        var report = context.Batch.BindErrors;
        var namesMissing = false;
        var bound = new int[unpivotColumns.Count];
        for (var i = 0; i < unpivotColumns.Count; i++)
        {
            var col = unpivotColumns[i];
            var (s, c) = FindSourceColumn([source], new MultiPartName(col));
            bound[i] = s == -1 ? -1 : c;
            if (s == -1)
            {
                if (report?.Covers(unpivotTokens[i]) != true)
                    throw SimulatedSqlException.InvalidColumnName(col);
                report.Record(SimulatedSqlException.InvalidColumnName(col), unpivotTokens[i].StartIndex);
                namesMissing = true;
                continue;
            }
            if (namesMissing)
                continue;
            var column = source.Columns[c];
            if (valueType is null)
            {
                valueType = column.Type;
                valueIsUntypedNull = column.IsUntypedNull;
                valueSpelledNumeric = column.SpelledNumeric;
            }
            // Strings of one length and collation are of one type however each
            // came by the collation — a column's, a cast number's — and numeric
            // isn't decimal's (probed 2026-12-28 against SQL Server 2025).
            else if (valueIsUntypedNull != column.IsUntypedNull || valueSpelledNumeric != column.SpelledNumeric
                || !(valueType.Equals(column.Type) || (ReferenceEquals(valueType.Collation, column.Type.Collation) && DataMask.SameDeclaredType(valueType, column.Type))))
            {
                throw SimulatedSqlException.UnpivotColumnTypeConflict(col);
            }
            else if (!valueType.Equals(column.Type) && valueType.Collation is { } collation)
            {
                valueType = valueType.WithCollation(collation, Coercibility.Implicit);
            }
        }
        // A column the list names twice is Msg 277, after the list's other
        // refusals (probed 2026-10-26 against SQL Server 2025).
        for (var i = 1; i < bound.Length; i++)
        {
            var first = bound[i] < 0 ? -1 : Array.IndexOf(bound, bound[i], 0, i);
            if (first < 0)
                continue;
            var repeated = SimulatedSqlException.UnpivotColumnRepeated(unpivotColumns[first]);
            if (report?.Covers(unpivotTokens[i]) != true)
                throw repeated;
            report.Record(repeated, unpivotTokens[i].StartIndex);
            namesMissing = true;
            break;
        }
        if (namesMissing)
            return FromSource.DeferredPlaceholder(alias);

        // Passthrough columns = inner columns not folded by the IN list, the
        // hidden ones aside.
        var passthroughNames = new List<string>();
        for (var c = 0; c < source.ColumnNames.Length; c++)
        {
            var colName = source.ColumnNames[c];
            if (source.Columns[c].IsHidden)
                continue;
            var folded = false;
            foreach (var col in unpivotColumns)
            {
                if (source.IsColumn(c, col))
                {
                    folded = true;
                    break;
                }
            }
            if (!folded)
                passthroughNames.Add(colName);
        }

        RejectRotatedColumnConflicts(context.CurrentDatabase.CaseSensitiveNames, source, passthroughNames, [valueColName, nameColName], alias, "UNPIVOT");

        // Output shape: passthrough columns, then the value column, then the
        // name column (SQL Server's SELECT * order for UNPIVOT). The name
        // column carries source column names — nvarchar(128), like sysname.
        var nameColType = NVarcharSqlType.Get(128, Collation.Baseline, Coercibility.CoercibleDefault);
        var columnNames = new string[passthroughNames.Count + 2];
        var schema = new SqlType[columnNames.Length];
        var passthroughTypes = new SqlType[passthroughNames.Count];
        for (var i = 0; i < passthroughNames.Count; i++)
        {
            var (s, c) = FindSourceColumn([source], MultiPartName.Exact(null, passthroughNames[i]));
            passthroughTypes[i] = source.Columns[c].Type;
            columnNames[i] = passthroughNames[i];
            schema[i] = passthroughTypes[i];
        }
        columnNames[^2] = valueColName;
        schema[^2] = valueType!;
        columnNames[^1] = nameColName;
        schema[^1] = nameColType;

        var capturedPassthrough = passthroughNames.ToArray();
        var capturedUnpivot = unpivotColumns.ToArray();
        var capturedValueType = valueType!;
        var plan = new Selection(schema, columnNames, hasOrderBy: false, hasTopOrOffsetOrFetch: false,
            (batch, outerResolver) => UnpivotRows(
                source, capturedPassthrough, capturedUnpivot, schema, capturedValueType, nameColType, batch, outerResolver));

        // A passthrough column keeps its own nullability, and the value column
        // is NOT NULL when every column it folds is (probed 2026-10-01 against
        // SQL Server 2025).
        var nullability = new bool[schema.Length];
        for (var i = 0; i < capturedPassthrough.Length; i++)
            nullability[i] = source.Columns[FindSourceColumn([source], MultiPartName.Exact(null, capturedPassthrough[i])).ColumnIndex].Nullable;
        foreach (var col in capturedUnpivot)
            nullability[^2] |= source.Columns[FindSourceColumn([source], new MultiPartName(col)).ColumnIndex].Nullable;
        nullability[^1] = true;
        plan.ColumnNullability = nullability;

        // A passthrough column masks as it reads. Folding a masked column
        // masks both the value and the name column as default() — even the
        // unmasked columns' rows (probed 2026-09-27 against SQL Server 2025).
        DataMask?[]? masks = null;
        for (var i = 0; i < capturedPassthrough.Length; i++)
        {
            if (SourceColumnMask([source], MultiPartName.Exact(null, capturedPassthrough[i])) is { } passthroughMask)
                (masks ??= new DataMask?[schema.Length])[i] = passthroughMask;
        }
        DataMask? foldedMask = null;
        foreach (var col in capturedUnpivot)
            foldedMask = DataMask.Merge(foldedMask, SourceColumnMask([source], new MultiPartName(col)));
        if (foldedMask is not null)
        {
            masks ??= new DataMask?[schema.Length];
            masks[^2] = masks[^1] = foldedMask.AsDefault();
        }
        plan.ColumnMasks = masks;

        return WrapRotatedPlan(alias, plan).Named(context.CurrentDatabase.CaseSensitiveNames);
    }

    /// <summary>
    /// Streams the UNPIVOT unfold: one output row per (inner row × non-NULL
    /// IN column), carrying the passthrough values, the column value coerced
    /// to the shared value type, and the source column's name.
    /// </summary>
    private static IEnumerable<byte[]> UnpivotRows(
        FromSource source, string[] passthroughNames, string[] unpivotColumns,
        SqlType[] schema, SqlType valueType, NVarcharSqlType nameColType,
        BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        FromSource[] sources = [source];
        var memo = new SourceColumnMemo();
        foreach (var tuple in EnumerateJoinedRows(sources, [], batch, outerResolver))
        {
            var localTuple = tuple;
            SqlValue Resolve(MultiPartName name) => ResolveAcrossTuple(sources, localTuple, name, batch, outerResolver, memo);

            foreach (var col in unpivotColumns)
            {
                var value = Resolve(new MultiPartName(col));
                if (value.IsNull)
                    continue;

                var values = new SqlValue[schema.Length];
                for (var i = 0; i < passthroughNames.Length; i++)
                    values[i] = Resolve(new MultiPartName(passthroughNames[i]));
                values[^2] = value.CoerceTo(valueType);
                values[^1] = SqlValue.FromNVarchar(nameColType, col);
                yield return RowEncoder.EncodeRow(schema, values);
            }
        }
    }

    /// <summary>
    /// Parses the <c>IN ( id [, id]... )</c> identifier list shared by PIVOT
    /// and UNPIVOT. Entered with the cursor before the <c>IN</c> keyword;
    /// leaves it on the closing <c>)</c> of the list. Entries must be
    /// identifiers (<c>[2020]</c> / bare names) — string / numeric literals
    /// raise Msg 102, matching SQL Server.
    /// </summary>
    private static List<string> ParseInValueIdentifiers(ParserContext context, List<Token>? tokens = null)
    {
        if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.In })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        ExpectOperator(context.GetNextRequired(), '(');

        var values = new List<string>();
        while (true)
        {
            context.MoveNextRequired();
            var name = context.Token as Name ?? throw SimulatedSqlException.SyntaxErrorNear(context);
            values.Add(name.Value);
            tokens?.Add(name);
            switch (context.GetNextRequired())
            {
                case Operator { Character: ',' }:
                    continue;
                case Operator { Character: ')' }:
                    return values;
                default:
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
        }
    }

    /// <summary>
    /// Wraps a rotated <see cref="Selection"/> as a deferred FROM source,
    /// mirroring the derived-table construction (schema-only HeapColumns, no
    /// LOB store, rows deferred to <see cref="FromSource.LateralPlan"/>).
    /// </summary>
    private static FromSource WrapRotatedPlan(string alias, Selection plan)
    {
        var columns = new HeapColumn[plan.Schema.Length];
        for (var i = 0; i < columns.Length; i++)
            columns[i] = new HeapColumn(string.Empty, plan.Schema[i], maxLength: null, nullable: plan.ColumnNullability?[i] ?? true) { DerivedMask = plan.ColumnMasks?[i] };

        return new FromSource(
            qualifier: alias,
            columnNames: plan.ColumnNames,
            columns: columns,
            storedSchema: columns,
            storageOrdinals: null,
            lobStore: null,
            rows: [],
            lateralPlan: plan);
    }

    /// <summary>
    /// Whether two output column names collide: as the database's names
    /// compare, trailing spaces aside (<c>[x]</c> and <c>[x ]</c> repeat one,
    /// probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    private static bool SameColumnName(Collation? names, string left, string right) =>
        MultiPartName.Same(names, left.TrimEnd(' '), right.TrimEnd(' '));

    /// <summary>
    /// Reports each column the operator adds that has the name of one of its
    /// source's, those it takes up included (Msg 265), then the first name its
    /// output has twice (Msg 8156), which <paramref name="kept"/> columns count
    /// toward (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    private static void RejectRotatedColumnConflicts(Collation? names, FromSource source, List<string> kept, string[] added, string alias, string operatorName)
    {
        var errors = new List<SimulatedSqlException>();
        foreach (var name in added)
        {
            for (var i = 0; i < source.ColumnNames.Length; i++)
            {
                if (source.Columns[i].IsHidden || !SameColumnName(names, source.ColumnNames[i], name))
                    continue;
                errors.Add(SimulatedSqlException.RotatedColumnNameConflict(name, operatorName));
                break;
            }
        }
        for (var i = 0; i < added.Length; i++)
        {
            var name = added[i];
            if (!kept.Exists(other => SameColumnName(names, other, name)) && !Array.Exists(added[..i], other => SameColumnName(names, other, name)))
                continue;
            errors.Add(SimulatedSqlException.ColumnSpecifiedMultipleTimes(name, alias));
            break;
        }
        if (errors.Count > 0)
            throw SimulatedSqlException.Aggregate([.. errors]);
    }

    private static void ExpectOperator(Token? token, char character)
    {
        if (token is not Operator op || op.Character != character)
            throw token is ReservedKeyword keyword ? SimulatedSqlException.SyntaxErrorNearKeyword(keyword) : SimulatedSqlException.SyntaxErrorNear(token);
    }

    /// <summary>
    /// Maps a PIVOT aggregate function name to its <see cref="AggregateKind"/>,
    /// or null when the name isn't a single-argument aggregate the simulator
    /// models (STRING_AGG needs a separator, so it has no PIVOT form).
    /// </summary>
    private static AggregateKind? MapPivotAggregate(string name)
    {
        Span<char> upper = stackalloc char[name.Length];
        var length = name.AsSpan().ToUpperInvariant(upper);
        return upper[..length] switch
        {
            "APPROX_COUNT_DISTINCT" => AggregateKind.ApproxCountDistinct,
            "AVG" => AggregateKind.Avg,
            "CHECKSUM_AGG" => AggregateKind.ChecksumAgg,
            "COUNT" => AggregateKind.Count,
            "COUNT_BIG" => AggregateKind.CountBig,
            "MAX" => AggregateKind.Max,
            "MIN" => AggregateKind.Min,
            "STDEV" => AggregateKind.Stdev,
            "STDEVP" => AggregateKind.StdevP,
            "SUM" => AggregateKind.Sum,
            "VAR" => AggregateKind.Var,
            "VARP" => AggregateKind.VarP,
            _ => null,
        };
    }
}
