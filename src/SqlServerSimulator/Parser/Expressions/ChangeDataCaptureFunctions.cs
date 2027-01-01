using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// The <c>sys.fn_cdc_…</c> functions of change data capture, which read the
/// <c>cdc</c> schema of the database they run in and refuse one without it as
/// an object that isn't there (Msg 208). All probed 2027-01-01 against SQL
/// Server 2025.
/// </summary>
internal sealed class ChangeDataCaptureFunction : Expression
{
    private readonly string name;
    private readonly Expression[] arguments;

    private ChangeDataCaptureFunction(string name, Expression[] arguments)
    {
        this.name = name;
        this.arguments = arguments;
    }

    private static readonly SqlType Lsn = SqlType.GetBinary(10);

    /// <summary>
    /// The function <paramref name="name"/> calls, its arguments read from the
    /// cursor behind the opening parenthesis on; null for any other name.
    /// </summary>
    public static ChangeDataCaptureFunction? TryResolve(MultiPartName name, ParserContext context)
    {
        if (name.Count is not (2 or 3) || !BuiltInToken.Equals(name.ImmediateQualifier, "sys") || Parameters(name.Leaf) is not { } parameters)
            return null;
        var arguments = new List<Expression>(parameters.Length);
        if (context.Token is not Tokens.Operator { Character: ')' })
        {
            arguments.Add(Parse(context));
            while (context.Token is Tokens.Operator { Character: ',' })
            {
                context.MoveNextRequired();
                arguments.Add(Parse(context));
            }
        }
        if (arguments.Count != parameters.Length)
        {
            var written = name.ToString();
            throw arguments.Count < parameters.Length ? SimulatedSqlException.InsufficientArgumentsToFunction(written) : SimulatedSqlException.TooManyArgumentsToFunction(written);
        }
        return new(Canonical(name.Leaf), [.. arguments]);
    }

    private static string Canonical(string leaf)
    {
        foreach (var known in Names)
        {
            if (BuiltInToken.Equals(leaf, known))
                return known;
        }
        return leaf;
    }

    private static readonly string[] Names =
    [
        "fn_cdc_check_parameters", "fn_cdc_decrement_lsn", "fn_cdc_get_column_ordinal", "fn_cdc_get_max_lsn", "fn_cdc_get_min_lsn",
        "fn_cdc_has_column_changed", "fn_cdc_increment_lsn", "fn_cdc_is_bit_set", "fn_cdc_map_lsn_to_time", "fn_cdc_map_time_to_lsn",
    ];

    private static SqlType[]? Parameters(string leaf) => Canonical(leaf) switch
    {
        "fn_cdc_check_parameters" => [SqlType.SystemName, Lsn, Lsn, SqlType.NVarchar, SqlType.Bit],
        "fn_cdc_decrement_lsn" or "fn_cdc_increment_lsn" or "fn_cdc_map_lsn_to_time" => [Lsn],
        "fn_cdc_get_column_ordinal" => [SqlType.SystemName, SqlType.SystemName],
        "fn_cdc_get_max_lsn" => [],
        "fn_cdc_get_min_lsn" => [SqlType.SystemName],
        "fn_cdc_has_column_changed" => [SqlType.SystemName, SqlType.SystemName, SqlType.Varbinary],
        "fn_cdc_is_bit_set" => [SqlType.Int32, SqlType.Varbinary],
        "fn_cdc_map_time_to_lsn" => [SqlType.NVarchar, SqlType.DateTime],
        _ => null,
    };

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        foreach (var argument in this.arguments)
            _ = argument.GetSqlType(batch, resolveColumnType);
        return this.name switch
        {
            "fn_cdc_get_column_ordinal" => SqlType.Int32,
            "fn_cdc_check_parameters" or "fn_cdc_has_column_changed" or "fn_cdc_is_bit_set" => SqlType.Bit,
            "fn_cdc_map_lsn_to_time" => SqlType.DateTime,
            _ => Lsn,
        };
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var parameters = Parameters(this.name)!;
        var values = new SqlValue[this.arguments.Length];
        for (var i = 0; i < values.Length; i++)
        {
            var value = this.arguments[i].Run(runtime);
            values[i] = value.IsNull ? SqlValue.Null(parameters[i]) : value.CoerceTo(parameters[i]);
        }
        var batch = runtime.Batch;
        return this.name switch
        {
            "fn_cdc_check_parameters" => CheckParameters(batch, values),
            "fn_cdc_decrement_lsn" => Step(values[0], up: false),
            "fn_cdc_get_column_ordinal" => OrdinalOf(batch, values[0], values[1]) is { } ordinal ? SqlValue.FromInt32(ordinal) : SqlValue.Null(SqlType.Int32),
            "fn_cdc_get_max_lsn" => MaximumLsn(batch),
            "fn_cdc_get_min_lsn" => MinimumLsn(batch, values[0]),
            "fn_cdc_has_column_changed" => OrdinalOf(batch, values[0], values[1]) is { } changed ? SqlValue.FromBoolean(HasBit(changed, values[2])) : SqlValue.Null(SqlType.Bit),
            "fn_cdc_increment_lsn" => Step(values[0], up: true),
            "fn_cdc_is_bit_set" => SqlValue.FromBoolean(!values[0].IsNull && HasBit(values[0].AsInt32, values[1])),
            "fn_cdc_map_lsn_to_time" => TimeOf(batch, values[0]),
            _ => LsnAt(batch, values[0], values[1]),
        };
    }

    private static HeapTable CaptureTable(BatchContext batch, string table) =>
        batch.CurrentDatabase.Schemas.TryGetValue(Simulation.CaptureSchemaName, out var schema) && schema.HeapTables.TryGetValue(table, out var found)
            ? found
            : throw SimulatedSqlException.InvalidObjectName(new MultiPartName(Simulation.CaptureSchemaName).WithAddedPart(table));

    private static IEnumerable<SqlValue[]> RowsOf(HeapTable table)
    {
        foreach (var bytes in table.Heap.EnumerateRows())
        {
            var row = new SqlValue[table.StoredColumns.Length];
            for (var i = 0; i < row.Length; i++)
                row[i] = RowDecoder.DecodeColumn(table.StoredColumns, bytes, i, table.Heap);
            yield return row;
        }
    }

    private static int Compare(SqlValue a, SqlValue b) => a.AsBytes.AsSpan().SequenceCompareTo(b.AsBytes);

    /// <summary>The last transaction captured, and with it whatever a change table held by another session left behind.</summary>
    private static SqlValue MaximumLsn(BatchContext batch)
    {
        var mapping = CaptureTable(batch, "lsn_time_mapping");
        batch.Connection.Simulation.CaptureQueued();
        var last = SqlValue.Null(Lsn);
        foreach (var row in RowsOf(mapping))
        {
            if (last.IsNull || Compare(row[0], last) > 0)
                last = row[0];
        }
        return last;
    }

    /// <summary>The first number an instance has changes from; all zeros for one that isn't there.</summary>
    private static SqlValue MinimumLsn(BatchContext batch, SqlValue instance)
    {
        var tables = CaptureTable(batch, "change_tables");
        if (!instance.IsNull)
        {
            foreach (var row in RowsOf(tables))
            {
                if (batch.CurrentDatabase.Collation.Equals(row[3].AsString, instance.AsString))
                    return row[4];
            }
        }
        return SqlValue.FromBinary(Lsn, new byte[10]);
    }

    private static int? OrdinalOf(BatchContext batch, SqlValue instance, SqlValue column)
    {
        var tables = CaptureTable(batch, "change_tables");
        if (instance.IsNull || column.IsNull)
            return null;
        var collation = batch.CurrentDatabase.Collation;
        foreach (var table in RowsOf(tables))
        {
            if (!collation.Equals(table[3].AsString, instance.AsString))
                continue;
            foreach (var captured in RowsOf(CaptureTable(batch, "captured_columns")))
            {
                if (captured[0].AsInt32 == table[0].AsInt32 && collation.Equals(captured[1].AsString, column.AsString))
                    return captured[4].AsInt32;
            }
        }
        return null;
    }

    private static bool HasBit(int position, SqlValue mask)
    {
        if (mask.IsNull || position < 1)
            return false;
        var bytes = mask.AsBytes;
        var at = (position - 1) / 8;
        return at < bytes.Length && (bytes[^(at + 1)] & (1 << ((position - 1) % 8))) != 0;
    }

    private static SqlValue Step(SqlValue lsn, bool up)
    {
        if (lsn.IsNull)
            return lsn;
        var bytes = (byte[])lsn.AsBytes.Clone();
        for (var i = bytes.Length - 1; i >= 0; i--)
        {
            if (up ? ++bytes[i] != 0 : bytes[i]-- != 0)
                break;
        }
        return SqlValue.FromBinary(Lsn, bytes);
    }

    private static SqlValue TimeOf(BatchContext batch, SqlValue lsn)
    {
        var mapping = CaptureTable(batch, "lsn_time_mapping");
        if (!lsn.IsNull)
        {
            foreach (var row in RowsOf(mapping))
            {
                if (Compare(row[0], lsn) == 0)
                    return row[2];
            }
        }
        return SqlValue.Null(SqlType.DateTime);
    }

    private static SqlValue LsnAt(BatchContext batch, SqlValue relation, SqlValue time)
    {
        var mapping = CaptureTable(batch, "lsn_time_mapping");
        var found = SqlValue.Null(Lsn);
        if (relation.IsNull || time.IsNull)
            return found;
        var sought = relation.AsString.Trim();
        var (largest, above, equal) = (false, false, false);
        if (BuiltInToken.Equals(sought, "largest less than"))
            largest = true;
        else if (BuiltInToken.Equals(sought, "largest less than or equal"))
            largest = equal = true;
        else if (BuiltInToken.Equals(sought, "smallest greater than"))
            above = true;
        else if (BuiltInToken.Equals(sought, "smallest greater than or equal"))
            above = equal = true;
        else
            return found;
        foreach (var row in RowsOf(mapping))
        {
            var compared = row[2].CompareTo(time);
            var within = compared == 0 ? equal : above == (compared > 0);
            var nearer = found.IsNull || largest == (Compare(row[0], found) > 0);
            if (!within || !nearer)
                continue;
            found = row[0];
        }
        return found;
    }

    /// <summary>
    /// 1 where a range lies within what an instance has, the option is one the
    /// function of changes knows, and neither end is NULL. Anything else is
    /// Msg 313, real's function of changes reading one that takes no
    /// arguments then.
    /// </summary>
    private static SqlValue CheckParameters(BatchContext batch, SqlValue[] values)
    {
        var net = !values[4].IsNull && values[4].AsBoolean;
        var option = values[3].IsNull ? "" : values[3].AsString;
        var known = net ? BuiltInToken.EqualsAny(option, "all", "all with mask", "all with merge") : BuiltInToken.EqualsAny(option, "all", "all update old");
        var (first, last) = (MinimumLsn(batch, values[0]), MaximumLsn(batch));
        if (!known || values[1].IsNull || values[2].IsNull || first.IsNull || last.IsNull || Compare(values[1], values[2]) > 0
            || Compare(values[1], first) < 0 || Compare(values[2], last) > 0)
        {
            throw SimulatedSqlException.InsufficientArgumentsToFunction(net ? "cdc.fn_cdc_get_net_changes_ ... " : "cdc.fn_cdc_get_all_changes_ ... ", state: 3);
        }
        return SqlValue.FromBoolean(true);
    }

    internal override void Describe(NodeShape shape) => shape.Local(this.name).Children(this.arguments);

    internal override string DebugDisplay() => $"{this.name}({string.Join(", ", this.arguments.Select(static argument => argument.DebugDisplay()))})";
}
