using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>Which of the four fuzzy string functions a <see cref="FuzzyStringMatch"/> is.</summary>
internal enum FuzzyStringMatchKind
{
    EditDistance,
    EditDistanceSimilarity,
    JaroWinklerDistance,
    JaroWinklerSimilarity,
}

/// <summary>
/// SQL <c>EDIT_DISTANCE(a, b [, maximum])</c>, <c>EDIT_DISTANCE_SIMILARITY(a, b)</c>,
/// <c>JARO_WINKLER_DISTANCE(a, b)</c> and <c>JARO_WINKLER_SIMILARITY(a, b)</c>,
/// which left preview in SQL Server 2025 CU11 (probed there 2026-12-31): how far
/// two strings are apart, counted in the letters of the arguments' collation, so
/// <c>ß</c> is two, a Czech <c>ch</c> one, a space at the end none, and a letter
/// in another case the same under a case-insensitive one. The similarities are
/// whole percentages.
/// </summary>
/// <remarks>Reference: https://learn.microsoft.com/en-us/sql/t-sql/functions/edit-distance-transact-sql</remarks>
internal sealed class FuzzyStringMatch : Expression
{
    private readonly FuzzyStringMatchKind kind;
    private readonly Expression left;
    private readonly Expression right;
    private readonly Expression? maximum;

    public FuzzyStringMatch(ParserContext context, FuzzyStringMatchKind kind)
    {
        this.kind = kind;
        this.left = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.right = Parse(context.MoveNextRequiredReturnSelf());
        if (kind == FuzzyStringMatchKind.EditDistance && context.Token is Tokens.Operator { Character: ',' })
            this.maximum = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    private string LowerName => this.kind switch
    {
        FuzzyStringMatchKind.EditDistance => "edit_distance",
        FuzzyStringMatchKind.EditDistanceSimilarity => "edit_distance_similarity",
        FuzzyStringMatchKind.JaroWinklerDistance => "jaro_winkler_distance",
        _ => "jaro_winkler_similarity",
    };

    private SqlType ResultType => this.kind == FuzzyStringMatchKind.JaroWinklerDistance ? SqlType.Float : SqlType.Int32;

    public override SqlValue Run(RuntimeContext runtime)
    {
        var l = this.left.Run(runtime);
        var r = this.right.Run(runtime);
        var most = this.maximum?.Run(runtime);
        if (l.IsNull || r.IsNull || most is { IsNull: true })
            return SqlValue.Null(this.ResultType);
        var collation = StringScalars.CollationFor(runtime.Batch, l.Type, r.Type);
        if (collation.Name.StartsWith("SQL_", StringComparison.OrdinalIgnoreCase))
            throw SimulatedSqlException.FuzzyMatchUnderSqlCollation();
        var (a, b) = (collation.ElementsOf(l.AsString), collation.ElementsOf(r.AsString));
        // Two holding nothing the collation weighs are alike, but not an empty
        // one and one that isn't.
        var empty = a.Length + b.Length == 0 && string.IsNullOrEmpty(l.AsString.TrimEnd(' ')) == string.IsNullOrEmpty(r.AsString.TrimEnd(' '));
        return this.kind switch
        {
            // One past the maximum stands for anything further (a negative one
            // is none).
            FuzzyStringMatchKind.EditDistance =>
                SqlValue.FromInt32(EditDistance(a, b, most is { } given && ScalarArguments.CoerceToInt(given) is >= 0 and var cap ? cap : int.MaxValue, runtime.Batch)),
            FuzzyStringMatchKind.EditDistanceSimilarity =>
                SqlValue.FromInt32(a.Length + b.Length == 0 ? 100 : Percent(1 - ((double)EditDistance(a, b, int.MaxValue, runtime.Batch) / Math.Max(a.Length, b.Length)))),
            FuzzyStringMatchKind.JaroWinklerDistance => SqlValue.FromDouble(empty ? 0 : 1 - JaroWinkler(a, b, runtime.Batch)),
            _ => SqlValue.FromInt32(empty ? 100 : Percent(JaroWinkler(a, b, runtime.Batch))),
        };
    }

    private static int Percent(double share) => (int)Math.Floor((share * 100) + 0.5);

    /// <summary>
    /// The insertions, deletions, substitutions and swaps of neighbors between
    /// the two, no part of either edited twice, so <c>ca</c> and <c>abc</c> are
    /// three apart; one past <paramref name="most"/> where they are further
    /// than that.
    /// </summary>
    private static int EditDistance(ulong[] a, ulong[] b, int most, BatchContext batch)
    {
        var (before, previous, current) = (new int[b.Length + 1], new int[b.Length + 1], new int[b.Length + 1]);
        for (var j = 0; j <= b.Length; j++)
            previous[j] = j;
        var nearest = 0;
        for (var i = 1; i <= a.Length; i++)
        {
            batch.PollCancellation();
            var nearestBefore = nearest;
            nearest = current[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var least = Math.Min(Math.Min(previous[j], current[j - 1]) + 1, previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    least = Math.Min(least, before[j - 2] + 1);
                current[j] = least;
                nearest = Math.Min(nearest, least);
            }
            // A swap reads two rows back, so both have to be past it.
            if (nearest > most && nearestBefore > most)
                return most + 1;
            (before, previous, current) = (previous, current, before);
        }
        return previous[b.Length] > most ? most + 1 : previous[b.Length];
    }

    /// <summary>Jaro's share of matching characters, raised a tenth of what is missing for each of up to four the two open with.</summary>
    private static double JaroWinkler(ulong[] a, ulong[] b, BatchContext batch)
    {
        var window = Math.Max(0, (Math.Max(a.Length, b.Length) / 2) - 1);
        var matched = new bool[b.Length];
        var partners = new List<int>(Math.Min(a.Length, b.Length));
        for (var i = 0; i < a.Length; i++)
        {
            batch.PollCancellation();
            for (var j = Math.Max(0, i - window); j < Math.Min(b.Length, i + window + 1); j++)
            {
                if (matched[j] || a[i] != b[j])
                    continue;
                matched[j] = true;
                partners.Add(j);
                break;
            }
        }
        var matches = partners.Count;
        if (matches == 0)
            return 0;
        // A letter has moved where its own partner isn't the next matched one,
        // though that is the same letter.
        var moved = 0;
        for (int k = 0, j = 0; k < matches; k++, j++)
        {
            while (!matched[j])
                j++;
            if (partners[k] != j)
                moved++;
        }
        var jaro = (((double)matches / a.Length) + ((double)matches / b.Length) + ((matches - (moved / 2.0)) / matches)) / 3;
        var opening = 0;
        while (opening < 4 && opening < a.Length && opening < b.Length && a[opening] == b[opening])
            opening++;
        return jaro + (opening * 0.1 * (1 - jaro));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        var leftType = this.left.GetSqlType(batch, resolveColumnType);
        var rightType = this.right.GetSqlType(batch, resolveColumnType);
        var name = this.LowerName;
        RegexpArguments.BindText(this.left, leftType, name, 1, typeState: 1, maxState: 10);
        // The second is of the first's kind, varchar or nvarchar.
        if (!IsUntypedNullLiteral(this.left) && !IsUntypedNullLiteral(this.right) && SqlType.IsStringCategory(rightType)
            && SqlType.IsNationalStringCategory(leftType) != SqlType.IsNationalStringCategory(rightType))
        {
            throw SimulatedSqlException.InvalidArgumentDataType(SqlType.OperandName(rightType, this.right), 2, name);
        }
        RegexpArguments.BindText(this.right, rightType, name, 2, typeState: 1, maxState: 11);
        if (this.maximum is { } most && !IsUntypedNullLiteral(most) && most.GetSqlType(batch, resolveColumnType) is var mostType
            && mostType is not (Int32SqlType or SmallIntSqlType or TinyIntSqlType or BigIntSqlType))
        {
            throw SimulatedSqlException.InvalidArgumentDataType(SqlType.OperandName(mostType, most), 3, name);
        }
        StringScalars.RequireResolvableCollations(name, leftType, rightType);
        return this.ResultType;
    }

    internal override string DebugDisplay() => $"{this.LowerName.ToUpperInvariant()}({this.left.DebugDisplay()}, {this.right.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Local(this.kind).Child(this.left).Child(this.right).Child(this.maximum);
}
