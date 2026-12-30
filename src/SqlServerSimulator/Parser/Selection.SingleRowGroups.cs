using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

// What real's optimizer knows of a query's uniqueness from the keys of what it
// reads: a GROUP BY whose groups each hold one row reduces its aggregates to
// the row's own values, so they skip no NULL and send no Msg 8153 (probed
// 2026-10-06 against SQL Server 2025).
partial class Selection
{
    /// <summary>
    /// Sets of output-column ordinals each of which no two rows of this query
    /// share — the key a reader's own GROUP BY can lean on — or null when none
    /// is known: an updatable single-source projection passes its source's
    /// keys through, a <c>DISTINCT</c> projection is keyed on all its columns,
    /// and a grouped one on its grouping columns. Only a source's plan is
    /// asked, so a statement's own query may leave it null.
    /// </summary>
    public int[][]? OutputKeys;

    /// <summary>
    /// Whether each group a single plain grouping set forms provably holds one
    /// row: the grouping columns, with the columns equalities in the
    /// <c>ON</c> and <c>WHERE</c> clauses tie to them or to constants,
    /// determine a key of every source (probed 2026-10-06 against SQL Server
    /// 2025: a table's primary key, unique constraint or unfiltered unique
    /// index, through inner and left joins, a <c>WHERE</c>, a view or derived
    /// table, and a <c>VALUES</c> list of distinct constants — where a
    /// filtered unique index, a grouping expression, <c>ROLLUP</c> or a join
    /// to a non-unique column leave the warning standing).
    /// <paramref name="forWarning"/> asks as real decides that Msg 8153, which
    /// a key equated across an outer join in either direction leaves unsent
    /// though its groups may hold several rows.
    /// </summary>
    private static bool GroupsHoldOneRow(FromSource[] sources, JoinSpec[] joins, FromClause fromClause, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, bool forWarning = false)
    {
        if (fromClause is not { GroupingSets: [{ Length: > 0 } groupingSet], GroupingSetsWritten: false, GroupByAll: false })
            return false;
        var given = new List<(int Source, int Column)>();
        foreach (var expression in groupingSet)
        {
            if (Unwrapped(expression) is Reference reference && FindSourceColumnOfAnyKind(sources, reference.ReferencedName) is ( >= 0, >= 0) column)
                given.Add(column);
        }
        return DeterminesEverySource(sources, joins, fromClause.Excluders, given, batch, resolveColumnType, forWarning);
    }

    /// <summary>
    /// <see cref="OutputKeys"/> for a projection over <paramref name="sources"/>.
    /// </summary>
    private static int[][]? DeriveOutputKeys(FromSource[] sources, JoinSpec[] joins, FromClause fromClause, List<Expression> expressions, bool distinct, bool aggregates, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var projected = new (int Source, int Column)[expressions.Count];
        for (var i = 0; i < projected.Length; i++)
        {
            projected[i] = Unwrapped(expressions[i]) is Reference reference
                ? FindSourceColumnOfAnyKind(sources, reference.ReferencedName)
                : (-1, -1);
        }

        List<int[]>? keys = null;
        if (aggregates || fromClause.GroupingSets.Count > 0)
        {
            // Grouped: the grouping columns, when every one is projected bare.
            if (fromClause is not { GroupingSets: [{ Length: > 0 } groupingSet], GroupingSetsWritten: false, GroupByAll: false })
                return null;
            var key = new int[groupingSet.Length];
            for (var g = 0; g < groupingSet.Length; g++)
            {
                if (Unwrapped(groupingSet[g]) is not Reference reference
                    || FindSourceColumnOfAnyKind(sources, reference.ReferencedName) is not ( >= 0, >= 0) column
                    || Array.IndexOf(projected, column) is not (var ordinal and >= 0))
                {
                    return null;
                }
                key[g] = ordinal;
            }
            return [key];
        }

        if (distinct)
            keys = [[.. Enumerable.Range(0, expressions.Count)]];

        // Each source's own key, projected bare, that determines every source;
        // one an outer join fills with NULL tells the rows it fills apart from
        // no other.
        var nullFilled = NullFilledSources(sources, joins);
        for (var s = 0; s < sources.Length; s++)
        {
            if (nullFilled[s])
                continue;
            foreach (var sourceKey in SourceKeys(sources[s]))
            {
                var key = new int[sourceKey.Length];
                var given = new List<(int Source, int Column)>(sourceKey.Length);
                for (var k = 0; k < sourceKey.Length && key is not null; k++)
                {
                    var ordinal = Array.IndexOf(projected, (s, sourceKey[k]));
                    if (ordinal < 0)
                    {
                        key = null;
                    }
                    else
                    {
                        key[k] = ordinal;
                        given.Add((s, sourceKey[k]));
                    }
                }
                if (key is not null && DeterminesEverySource(sources, joins, fromClause.Excluders, given, batch, resolveColumnType))
                    (keys ??= []).Add(key);
            }
        }
        return keys is null ? null : [.. keys];
    }

    /// <summary>
    /// Whether <paramref name="given"/> columns, closed over the equalities the
    /// <c>ON</c> and <c>WHERE</c> conjuncts state and over the keys they come
    /// to cover, determine a key of every source — so they pick at most one
    /// row of the joined rowset. An equality ties a column only where it
    /// <see cref="ComparesAsKeyed"/>, and an outer join's only the columns of the
    /// side it fills with NULL: a row it preserves needn't meet the <c>ON</c>,
    /// so that <c>a RIGHT JOIN b ON b.q = a.id AND b.q = 1</c> says nothing of
    /// <c>b.q</c>. <paramref name="forWarning"/> is
    /// <see cref="GroupsHoldOneRow"/>'s.
    /// </summary>
    private static bool DeterminesEverySource(FromSource[] sources, JoinSpec[] joins, List<BooleanExpression> excluders, List<(int Source, int Column)> given, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType, bool forWarning = false)
    {
        foreach (var join in joins)
        {
            // An APPLY ties nothing a key can carry.
            if (join.Kind is JoinKind.CrossApply or JoinKind.OuterApply)
                return false;
        }

        var determined = new bool[sources.Length][];
        for (var s = 0; s < sources.Length; s++)
            determined[s] = new bool[sources[s].Columns.Length];
        foreach (var (source, column) in given)
            determined[source][column] = true;

        // Each says that one row of what it reads determines the column.
        var ties = new List<((int Source, int Column) Column, (int Source, int Column)? By)>();
        List<BooleanExpression> conjuncts = [];
        // The WHERE's come after every join's, which none preserves a row from.
        for (var level = 0; level <= joins.Length; level++)
        {
            conjuncts.Clear();
            if (level < joins.Length)
            {
                joins[level].OnPredicate?.CollectConjuncts(conjuncts);
            }
            else
            {
                foreach (var excluder in excluders)
                    excluder.CollectConjuncts(conjuncts);
            }
            foreach (var conjunct in conjuncts)
            {
                if (!conjunct.TryGetEqualityOperands(out var left, out var right))
                    continue;
                var leftColumn = ColumnOf(sources, left);
                var rightColumn = ColumnOf(sources, right);
                if (Ties(level, leftColumn.Source) && (rightColumn.Source >= 0 || !right.ReadsAnyColumn()) && ComparesAsKeyed(TypeOf(leftColumn), right, batch, resolveColumnType))
                    ties.Add((leftColumn, rightColumn.Source >= 0 ? rightColumn : null));
                if (Ties(level, rightColumn.Source) && (leftColumn.Source >= 0 || !left.ReadsAnyColumn()) && ComparesAsKeyed(TypeOf(rightColumn), left, batch, resolveColumnType))
                    ties.Add((rightColumn, leftColumn.Source >= 0 ? leftColumn : null));
            }
        }

        var covered = new bool[sources.Length];
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var ((source, column), by) in ties)
            {
                if (determined[source][column] || (by is var (bySource, byColumn) && !determined[bySource][byColumn]))
                    continue;
                determined[source][column] = changed = true;
            }
            for (var s = 0; s < sources.Length; s++)
            {
                if (covered[s])
                    continue;
                foreach (var key in SourceKeys(sources[s]))
                {
                    if (AllDetermined(determined[s], key))
                    {
                        covered[s] = changed = true;
                        Array.Fill(determined[s], true);
                        break;
                    }
                }
            }
        }
        return Array.TrueForAll(covered, static isCovered => isCovered);

        // The sources a join adds are those past its index.
        bool Ties(int level, int source) => source >= 0 && (forWarning || level == joins.Length || joins[level].Kind switch
        {
            JoinKind.Left => source > level,
            JoinKind.Right => source <= level,
            JoinKind.Full => false,
            _ => true,
        });

        SqlType TypeOf((int Source, int Column) column) => sources[column.Source].Columns[column.Column].Type;

        static bool AllDetermined(bool[] determined, int[] key)
        {
            foreach (var column in key)
            {
                if (!determined[column])
                    return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Whether an equality of a <paramref name="key"/> column with
    /// <paramref name="value"/> compares it as its index tells its rows apart,
    /// so a value meets one of them at most: in the column's own type or one
    /// of its kind that keeps its values distinct, and under its own collation.
    /// A <c>varchar</c> read as a number or as <c>nvarchar</c>, an <c>int</c>
    /// read as <c>float</c> and a <c>COLLATE</c> over either side don't
    /// (probed 2026-12-30 against SQL Server 2025, 13 types of key against 18
    /// of value, by which left joins it leaves out).
    /// </summary>
    private static bool ComparesAsKeyed(SqlType key, Expression value, BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        SqlType common;
        // What the value has to refuse, its own clause has said.
        using var quiet = ParserScope.Enter(ref batch.BindErrors, null);
        try
        {
            var type = value.GetSqlType(batch, resolveColumnType);
            if (type == key)
                return true;
            common = BooleanExpression.ComparisonType(key, type);
        }
        catch (Exception ex) when (ex is NotSupportedException or SimulatedSqlException)
        {
            return false;
        }
        return key.Category == SqlTypeCategory.String
            ? common.PairClass == key.PairClass && ReferenceEquals(common.Collation, key.Collation)
            : SqlType.KeepsKeyOrder(key, common) && (common.Category == key.Category || common.Category is not (SqlTypeCategory.Approximate or SqlTypeCategory.DateTime));
    }

    private static (int Source, int Column) ColumnOf(FromSource[] sources, Expression expression) =>
        Unwrapped(expression) is Reference reference ? FindSourceColumnOfAnyKind(sources, reference.ReferencedName) : (-1, -1);

    private static Expression Unwrapped(Expression expression) =>
        expression is NamedExpression named ? Unwrapped(named.Inner) : expression;

    /// <summary>
    /// The column-ordinal sets no two rows of <paramref name="source"/> share:
    /// a table's primary key and unique constraints and its enabled,
    /// unfiltered unique indexes, or what a derived source's plan knows of its
    /// own output (<see cref="OutputKeys"/>). A table's history repeats its
    /// keys, so a <c>FOR SYSTEM_TIME</c> read has none.
    /// </summary>
    private static IEnumerable<int[]> SourceKeys(FromSource source)
    {
        if (source.BackingTable is { } table)
        {
            // The source must read the table's columns in place.
            if (!ReferenceEquals(source.Columns, table.Columns) || source.Rows is TemporalRowSource)
                yield break;
            foreach (var key in table.KeyConstraints)
            {
                if (!key.IsDisabled)
                    yield return key.FullOrdinals;
            }
            foreach (var index in table.Indexes)
            {
                if (index is { IsUnique: true, Filter: null, IsDisabled: false, IsHypothetical: false, IsColumnstore: false })
                    yield return index.KeyFullOrdinals;
            }
        }
        else if (source.LateralPlan?.OutputKeys is { } keys)
        {
            foreach (var key in keys)
                yield return key;
        }
    }

    /// <summary>
    /// <see cref="OutputKeys"/> for a <c>VALUES</c> list: each column whose
    /// cells are written constants of one type, at most one of them NULL, no
    /// two equal, under their collation and for strings case- and
    /// trailing-space-blind besides.
    /// </summary>
    internal static int[][]? ConstantRowKeys(List<Expression[]> tuples, int arity, BatchContext? batch)
    {
        List<int[]>? keys = null;
        for (var c = 0; c < arity; c++)
        {
            var strings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var others = new HashSet<SqlValue>();
            Type? type = null;
            var nulls = 0;
            var unique = true;
            foreach (var tuple in tuples)
            {
                if (ConstantOf(tuple[c], batch) is not { } constant)
                {
                    unique = false;
                }
                else if (constant.IsNull)
                {
                    unique = ++nulls <= 1;
                }
                else if ((type ??= constant.Type.GetType()) != constant.Type.GetType())
                {
                    unique = false;
                }
                else
                {
                    unique = constant.Type.Category == SqlTypeCategory.String
                        ? strings.Add(constant.AsString.TrimEnd(' ')) && (constant.Type.Collation is null || others.Add(constant))
                        : others.Add(constant);
                }
                if (!unique)
                    break;
            }
            if (unique)
                (keys ??= []).Add([c]);
        }
        return keys is null ? null : [.. keys];
    }

    /// <summary>
    /// The value of a written constant — one folded over constants (<c>-1</c>)
    /// only given a <paramref name="batch"/> to run it in — or null when the
    /// cell isn't one or raises.
    /// </summary>
    private static SqlValue? ConstantOf(Expression cell, BatchContext? batch)
    {
        if (cell is Value { Constant: var constant })
            return constant;
        if (batch is null || !cell.IsWrittenConstant || cell.ReadsAnyColumn())
            return null;
        try
        {
            return cell.Run(new RuntimeContext(static name => throw SimulatedSqlException.InvalidColumnName(name), batch));
        }
        catch (SimulatedSqlException)
        {
            return null;
        }
    }
}
