using System.Numerics;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>MIN_ACTIVE_ROWVERSION()</c>: returns the smallest active
/// rowversion value as <c>binary(8)</c>. The simulator doesn't track
/// per-transaction reservation of rowversion values, so this returns
/// the current next-to-be-allocated rowversion — a safe-over-approximation
/// of "the lowest value that any uncommitted transaction might still
/// commit at".
/// </summary>
internal sealed class MinActiveRowVersion : Expression
{
    private static readonly SqlType Binary8 = SqlType.GetBinary(8);

    public MinActiveRowVersion(ParserContext context)
    {
        BuiltInArity.RequireNoArguments(context, "min_active_rowversion");
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        // The next value to be allocated, read without allocating it: two
        // calls answer alike (probed 2026-09-24 against SQL Server 2025).
        var current = runtime.Batch.CurrentDatabase.LastRowVersion + 1;
        var bytes = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            bytes[i] = (byte)(current & 0xff);
            current >>= 8;
        }
        return SqlValue.FromBinary(Binary8, bytes);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => Binary8;

    internal override bool ResultIsNullable(NullabilityContext context) => false;

    internal override string DebugDisplay() => "MIN_ACTIVE_ROWVERSION()";

    internal override void Describe(NodeShape shape) { }
}

/// <summary>
/// SQL <c>CHECKSUM(arg1, arg2, ...)</c> and <c>BINARY_CHECKSUM</c>: an
/// <c>int</c> hash over the arguments, reproducing real's algorithm (probed
/// 2026-09-25 against SQL Server 2025). Each argument reduces to a 32-bit
/// value hash, and the result folds them in order as
/// <c>h = rotl(h, 4) ^ v</c> from zero; a string or binary value folds its own
/// units the same way. See <see cref="ValueHash"/> for the per-type
/// reductions, and <c>docs/scalars.md</c> for the two families whose
/// bits don't match real.
/// </summary>
internal sealed class Checksum : Expression
{
    private readonly bool isBinary;
    private readonly Expression[] args;

    public Checksum(ParserContext context, bool isBinary)
    {
        this.isBinary = isBinary;
        if (context.Token is Tokens.Operator { Character: '*' })
        {
            // `CHECKSUM(*)` hashes every column of the FROM clause, in order,
            // and needs one (probed 2026-09-25 against SQL Server 2025).
            var sources = context.ScopeSources ?? throw SimulatedSqlException.MustSpecifyTableToSelectFrom();
            _ = context.IndexedViewShapeCollector?.UsesStarOperator = true;
            context.MoveNextRequired();
            if (context.Token is not Tokens.Operator { Character: ')' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
            List<Expression> columns = [];
            foreach (var source in sources)
            {
                foreach (var column in source.ColumnNames)
                    columns.Add(new Reference(source.Qualifier, column));
            }
            this.args = [.. columns];
            // The expanded columns never parse as arguments, so the fold
            // bookkeeping has to hear from them here: a row hash is no constant.
            context.FoldableArguments = false;
            return;
        }
        var list = new List<Expression> { Parse(context) };
        while (context.Token is Tokens.Operator { Character: ',' })
            list.Add(Parse(context.MoveNextRequiredReturnSelf()));
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.args = [.. list];
    }

    /// <summary>
    /// Real refuses a bare <c>NULL</c> argument while compiling:
    /// <c>CHECKSUM</c> names each one (Msg 8116 state 4, all reported
    /// together), while <c>BINARY_CHECKSUM</c> skips them and refuses only a
    /// call left with nothing to hash (Msg 8184). Probed against SQL Server 2025.
    /// </summary>
    private void RejectBareNulls()
    {
        if (this.isBinary)
        {
            if (Array.TrueForAll(this.args, IsUntypedNullLiteral))
                throw SimulatedSqlException.NoComparableBinaryChecksumColumns();
            return;
        }

        List<SimulatedSqlException>? errors = null;
        for (var i = 0; i < this.args.Length; i++)
        {
            if (IsUntypedNullLiteral(this.args[i]))
                (errors ??= []).Add(SimulatedSqlException.InvalidArgumentDataType("NULL", i + 1, "checksum", 4));
        }
        if (errors is not null)
            throw SimulatedSqlException.Aggregate(errors);
    }

    /// <summary>
    /// The types neither function can hash — the legacy LOBs, <c>xml</c>, the
    /// spatial pair and <c>vector</c>. <c>CHECKSUM</c> refuses each while
    /// compiling (Msg 8116 state 4, a spatial type spelled
    /// <c>sys.geography</c> and a vector with its dimensions, <c>vector(2)</c>);
    /// <c>BINARY_CHECKSUM</c> passes over them and refuses only a call left
    /// with nothing to hash (Msg 8184). Probed 2026-09-25 against SQL Server
    /// 2025.
    /// </summary>
    private static bool IsUnhashable(SqlType type) => type.IsIncomparable;

    private static string UnhashableName(SqlType type) => type switch
    {
        SpatialSqlType => $"sys.{type.SqlServerName}",
        VectorSqlType => type.ToString()!,
        _ => type.SqlServerName,
    };

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        RejectBareNulls();
        List<SimulatedSqlException>? errors = null;
        var hashable = false;
        for (var i = 0; i < this.args.Length; i++)
        {
            var type = this.args[i].GetSqlType(batch, resolveColumnType);
            if (!IsUnhashable(type))
            {
                hashable |= !IsUntypedNullLiteral(this.args[i]);
                continue;
            }
            if (!this.isBinary)
                (errors ??= []).Add(SimulatedSqlException.InvalidArgumentDataType(UnhashableName(type), i + 1, "checksum", 4));
        }
        if (errors is not null)
            throw SimulatedSqlException.Aggregate(errors);
        return hashable || !this.isBinary ? SqlType.Int32 : throw SimulatedSqlException.NoComparableBinaryChecksumColumns();
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var hash = 0u;
        foreach (var argument in this.args)
        {
            if (IsUntypedNullLiteral(argument))
                continue;
            var value = argument.Run(runtime);
            if (!IsUnhashable(value.Type))
                hash = BitOperations.RotateLeft(hash, 4) ^ ValueHash(value, this.isBinary);
        }
        return SqlValue.FromInt32((int)hash);
    }

    /// <summary>
    /// One argument's 32-bit hash, as real reduces each type (every rule
    /// probed 2026-09-25 against SQL Server 2025). A NULL of any type is
    /// <c>0x7FFFFFFF</c>. An integer is its own value (<c>smallint</c>
    /// unsigned), and every 8-byte value folds its two halves with XOR: a
    /// <c>bigint</c>, a <c>float</c>'s bits, <c>money</c>'s scaled units, a
    /// <c>time</c>'s 100-ns ticks. The dates count days from 1900-01-01:
    /// <c>date</c> alone, <c>datetime</c> XOR its 1/300-second units,
    /// <c>smalldatetime</c> in the high half over its minutes, <c>datetime2</c>
    /// XOR its time's hash, and <c>datetimeoffset</c> the same at its UTC
    /// instant. A <c>uniqueidentifier</c> folds its sixteen stored bytes, a
    /// binary its bytes up to the trailing zeros, and a string its characters
    /// up to the trailing spaces — a <c>varchar</c>'s as signed code-page
    /// bytes, an <c>nvarchar</c>'s as UTF-16 units — or, by <c>CHECKSUM</c>,
    /// its collation's sort weights. A <c>sql_variant</c> hashes its base value
    /// (an exact number as a <c>decimal</c>, an approximate one as a
    /// <c>float</c>, a string as <c>nvarchar</c>, a <c>smalldatetime</c> as a
    /// <c>datetime</c>) XOR its family: 1 <c>uniqueidentifier</c>, 2 binary, 3
    /// string, 4 exact, 5 approximate, 6 <c>time</c>, 7 date and time (probed
    /// 2026-12-31 against SQL Server 2025; a <c>datetime2</c>'s and a
    /// <c>datetimeoffset</c>'s there are something else again).
    /// </summary>
    private static uint ValueHash(SqlValue value, bool isBinary)
    {
        if (value.IsNull)
            return 0x7FFFFFFF;
        var type = value.Type;
        return type switch
        {
            BitSqlType => value.AsBoolean ? 1u : 0u,
            TinyIntSqlType => value.AsByte,
            SmallIntSqlType => (ushort)value.AsInt16,
            Int32SqlType => (uint)value.AsInt32,
            BigIntSqlType => Fold(value.AsInt64),
            RealSqlType => BitConverter.SingleToUInt32Bits(value.AsSingle),
            FloatSqlType => Fold(BitConverter.DoubleToInt64Bits(value.AsDouble)),
            SmallMoneySqlType => (uint)(int)value.AsMoneyScaledUnits,
            MoneySqlType => Fold(value.AsMoneyScaledUnits),
            DecimalSqlType => DecimalHash(value.AsDecimal38),
            DateSqlType => (uint)DaysFrom1900(value.AsDate),
            DateTimeSqlType => DateTimeHash(value.AsDateTime),
            SmallDateTimeSqlType => ((uint)DaysFrom1900(DateOnly.FromDateTime(value.AsSmallDateTime)) << 16) | (uint)(value.AsSmallDateTime.TimeOfDay.Ticks / TimeSpan.TicksPerMinute),
            TimeSqlType => Fold(value.AsTime.Ticks),
            DateTime2SqlType => (uint)DaysFrom1900(DateOnly.FromDateTime(value.AsDateTime2)) ^ Fold(value.AsDateTime2.TimeOfDay.Ticks),
            DateTimeOffsetSqlType => (uint)DaysFrom1900(DateOnly.FromDateTime(value.AsDateTimeOffset.UtcDateTime)) ^ Fold(value.AsDateTimeOffset.UtcDateTime.TimeOfDay.Ticks),
            UniqueIdentifierSqlType => FoldBytes(value.AsGuid.ToByteArray()),
            BinarySqlType or VarbinarySqlType or RowVersionSqlType => FoldBytes(WithoutTrailingZeros(value.AsBytes)),
            HierarchyIdSqlType => FoldBytes(WithoutTrailingZeros(value.AsHierarchyIdBytes)),
            SqlVariantSqlType => VariantHash(value.AsVariantInner, isBinary),
            _ => StringHash(value, isBinary, SqlType.IsNationalStringCategory(type)),
        };
    }

    private static uint VariantHash(SqlValue inner, bool isBinary) => inner.Type.Category switch
    {
        SqlTypeCategory.Integer => DecimalHash(Decimal38.FromParts((UInt128)(ulong)Math.Abs(MathScalars.AsLong(inner)), false, 0)) ^ 4,
        SqlTypeCategory.Decimal => DecimalHash(inner.AsDecimal38) ^ 4,
        SqlTypeCategory.Money => DecimalHash(inner.AsMoneyDecimal38) ^ 4,
        SqlTypeCategory.Approximate => Fold(BitConverter.DoubleToInt64Bits(inner.Type == SqlType.Real ? inner.AsSingle : inner.AsDouble)) ^ 5,
        SqlTypeCategory.DateTime when inner.Type is TimeSqlType => ValueHash(inner, isBinary) ^ 6,
        SqlTypeCategory.DateTime when inner.Type is SmallDateTimeSqlType => DateTimeHash(inner.AsSmallDateTime) ^ 7,
        SqlTypeCategory.DateTime => ValueHash(inner, isBinary) ^ 7,
        SqlTypeCategory.UniqueIdentifier => ValueHash(inner, isBinary) ^ 1,
        SqlTypeCategory.String => StringHash(inner, isBinary, national: true) ^ 3,
        _ => ValueHash(inner, isBinary) ^ 2,
    };

    /// <summary>
    /// Real's <c>decimal</c> hash: the magnitude rescaled to the widest scale
    /// that keeps its integer digits (38 less the integer digit count, 38 below
    /// one), its significant 32-bit words folded from the lowest. The sign, the
    /// declared precision and scale and every trailing zero drop out, so
    /// <c>1</c>, <c>10</c>, <c>0.1</c> and <c>-1</c> hash alike, while a value
    /// below one keeps its leading zeros (<c>0.25</c> hashes as <c>25</c>,
    /// <c>0.025</c> doesn't), and a rescaled magnitude a word narrower folds a
    /// word fewer, which is why <c>1E-10</c> hashes as <c>4294967296</c>
    /// (fitted to 400 random values and every integer to 300, probed
    /// 2026-10-18 against SQL Server 2025).
    /// </summary>
    private static uint DecimalHash(Decimal38 value)
    {
        var digits = 0;
        while (digits < 38 && value.Magnitude >= Decimal38.Pow10[digits])
            digits++;
        var rescaled = value.Magnitude * Decimal38.Pow10[38 - Math.Max(digits, value.Scale)];
        var hash = 0u;
        for (; rescaled != UInt128.Zero; rescaled >>= 32)
            hash = BitOperations.RotateLeft(hash, 4) ^ (uint)rescaled;
        return hash;
    }

    private static uint StringHash(SqlValue value, bool isBinary, bool national)
    {
        var text = value.AsString.TrimEnd(' ');
        var collation = value.Type.Collation ?? Collation.Baseline;
        if (national)
            collation = collation.ForUnicodeStorage();
        var hash = 0u;
        // The bytes of varchar data fold as signed ones where nothing weighs
        // them, under BINARY_CHECKSUM or a binary name (probed 2026-12-31
        // against SQL Server 2025), and else its letters do.
        if (!isBinary && collation is Collation.SortOrderCollation sortOrder)
            return sortOrder.Checksum(text);
        if (!isBinary && collation is Collation.WindowsCollation windows)
            return ChecksumWeights.Fold(windows, value.AsString);
        if (!national)
        {
            foreach (var b in collation.StorageEncoding.GetBytes(text))
                hash = BitOperations.RotateLeft(hash, 4) ^ (uint)(sbyte)b;
            return hash;
        }
        foreach (var unit in text)
            hash = BitOperations.RotateLeft(hash, 4) ^ unit;
        return hash;
    }

    private static uint Fold(long value) => (uint)(value >> 32) ^ (uint)value;

    private static int DaysFrom1900(DateOnly date) => date.DayNumber - Epoch1900.DayNumber;

    private static readonly DateOnly Epoch1900 = new(1900, 1, 1);

    private static uint DateTimeHash(DateTime value) =>
        (uint)DaysFrom1900(DateOnly.FromDateTime(value)) ^ (uint)DateTimeSqlType.UnitsFromTicks(value.TimeOfDay.Ticks);

    private static uint FoldBytes(ReadOnlySpan<byte> bytes)
    {
        var hash = 0u;
        foreach (var b in bytes)
            hash = BitOperations.RotateLeft(hash, 4) ^ b;
        return hash;
    }

    private static ReadOnlySpan<byte> WithoutTrailingZeros(byte[] bytes)
    {
        var length = bytes.Length;
        while (length > 0 && bytes[length - 1] == 0)
            length--;
        return bytes.AsSpan(0, length);
    }

    internal override string DebugDisplay() => $"{(this.isBinary ? "BINARY_CHECKSUM" : "CHECKSUM")}(...{this.args.Length} args)";

    internal override void Describe(NodeShape shape) => shape.Local(this.isBinary).Children(this.args);
}
