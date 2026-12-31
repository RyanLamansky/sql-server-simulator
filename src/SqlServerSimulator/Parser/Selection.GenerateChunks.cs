using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser;

/// <summary>
/// <c>AI_GENERATE_CHUNKS(source = text, chunk_type = FIXED, chunk_size = n
/// [, overlap = percent] [, enable_chunk_set_id = 0 | 1])</c>: a text cut into
/// pieces of a size, each but the first opening with the last of the piece
/// before it.
/// </summary>
/// <remarks>
/// Probed 2026-12-31 against SQL Server 2025 CU11, which has it without
/// <c>PREVIEW_FEATURES</c>:
/// <list type="bullet">
/// <item><description>The arguments are written by name and in that order, and
/// <c>FIXED</c> as a bare word; the database is at compatibility level 170, a
/// lower one leaving the name an ordinary object's.</description></item>
/// <item><description><c>chunk</c> is <c>varchar(n)</c> or <c>nvarchar(n)</c>
/// of the source's length, <c>chunk_order</c> and <c>chunk_offset</c> (from 1)
/// <c>bigint</c>, <c>chunk_length</c> <c>int</c>, all nullable, with
/// <c>chunk_set_id</c>, a <c>bigint</c> numbering the sources an <c>APPLY</c>
/// hands over, empty ones and not NULLs, where asked for.</description></item>
/// <item><description>Characters are counted as <c>LEN</c> does, a pair of
/// surrogates one under a supplementary-character-aware collation and two
/// under another, which a piece may then part.</description></item>
/// <item><description>A NULL or empty source gives no rows, a NULL overlap is
/// 0, and a NULL size the 0 that is refused.</description></item>
/// </list>
/// </remarks>
internal sealed partial class Selection
{
    private const string GenerateChunksName = "AI_GENERATE_CHUNKS";

    private static bool IsGenerateChunksName(string name, ParserContext context) =>
        context.CurrentDatabase.CompatibilityLevel >= CompatibilityLevel.Sql170 && string.Equals(name, GenerateChunksName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Parses the call from its name on, leaving the cursor on the first token
    /// past its closing <c>)</c>.
    /// </summary>
    private static Selection ParseGenerateChunks(ParserContext context, Func<MultiPartName, SqlType>? outerTypeResolver)
    {
        if (context.GetNextRequired() is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        ExpectArgument("source");
        var source = Expression.Parse(context);
        ExpectComma();
        ExpectArgument("chunk_type");
        if (context.Token is not UnquotedString { Value: var chunkType } || !string.Equals(chunkType, "fixed", StringComparison.OrdinalIgnoreCase))
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextRequired();
        ExpectComma();
        ExpectArgument("chunk_size");
        var size = Expression.Parse(context);
        Expression? overlap = null;
        var numbersSets = false;
        if (context.Token is Operator { Character: ',' } && NamesNext("overlap"))
        {
            ExpectArgument("overlap");
            overlap = Expression.Parse(context);
        }
        if (context.Token is Operator { Character: ',' })
        {
            ExpectArgument("enable_chunk_set_id");
            // Its value settles the columns, so it is written out.
            switch (context.Token)
            {
                case ReservedKeyword { Keyword: Keyword.Null }:
                    break;
                case Numeric { Value: var written } when written.Type == SqlType.Int32:
                    numbersSets = written.AsInt32 switch
                    {
                        0 => false,
                        1 => true,
                        var other => throw SimulatedSqlException.GenerateChunksInvalidSetId(other),
                    };
                    break;
                default:
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            context.MoveNextRequired();
        }
        if (context.Token is not Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();

        var typeResolver = outerTypeResolver ?? (_ => SqlType.NVarchar);
        var sourceType = source.GetSqlType(context.Batch, typeResolver);
        var chunk = Expression.IsUntypedNullLiteral(source) ? VarcharSqlType.Get(1, context.Batch.CurrentDatabase.Collation, Coercibility.CoercibleDefault)
            : sourceType is CharSqlType or NCharSqlType or VarcharSqlType or NVarcharSqlType or SystemNameSqlType ? StringScalars.ResolveRewrittenType(sourceType, context.Batch)
            : throw SimulatedSqlException.InvalidArgumentDataType(SqlType.OperandName(sourceType, source), 1, GenerateChunksName, state: 12);
        RequireInteger(size, argument: 3, state: 14);
        if (overlap is not null && !Expression.IsUntypedNullLiteral(overlap))
            RequireInteger(overlap, argument: 4, state: 15);
        var (collation, coercibility) = GeneratedTextCollation(chunk, context.CurrentDatabase);
        chunk = chunk.WithCollation(collation, coercibility);

        return OverArguments(context, FromChunks(source, size, overlap, chunk, numbersSets), source, size, overlap);

        void ExpectComma()
        {
            if (context.Token is not Operator { Character: ',' })
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }

        // Steps from the parenthesis or comma at the cursor past `name =`.
        void ExpectArgument(string name)
        {
            if (context.GetNextRequired() is not Name { Value: var written } || !string.Equals(written, name, StringComparison.OrdinalIgnoreCase)
                || context.GetNextRequired() is not Operator { Character: '=' })
            {
                throw SimulatedSqlException.SyntaxErrorNear(context);
            }
            context.MoveNextRequired();
        }

        bool NamesNext(string name)
        {
            var comma = context.SaveCheckpoint();
            var named = context.GetNextOptional() is Name { Value: var written } && string.Equals(written, name, StringComparison.OrdinalIgnoreCase);
            context.RestoreCheckpoint(comma);
            return named;
        }

        void RequireInteger(Expression value, int argument, byte state)
        {
            var type = value.GetSqlType(context.Batch, typeResolver);
            if (Expression.IsUntypedNullLiteral(value))
                throw SimulatedSqlException.InvalidArgumentDataType("NULL", argument, GenerateChunksName, state);
            if (type.Category != SqlTypeCategory.Integer || type == SqlType.Bit)
                throw SimulatedSqlException.InvalidArgumentDataType(SqlType.OperandName(type, value), argument, GenerateChunksName, state);
        }
    }

    // Apart from the parse, whose locals the plan's delegate would hold.
    private static Selection FromChunks(Expression source, Expression size, Expression? overlap, SqlType chunk, bool numbersSets)
    {
        SqlType[] schema = numbersSets ? [chunk, SqlType.BigInt, SqlType.BigInt, SqlType.Int32, SqlType.BigInt] : [chunk, SqlType.BigInt, SqlType.BigInt, SqlType.Int32];
        string[] names = numbersSets ? ["chunk", "chunk_order", "chunk_offset", "chunk_length", "chunk_set_id"] : ["chunk", "chunk_order", "chunk_offset", "chunk_length"];
        return new Selection(schema, names,
            hasOrderBy: false,
            hasTopOrOffsetOrFetch: false,
            (batch, outerResolver) => EnumerateChunks(source, size, overlap, schema, batch, outerResolver));
    }

    private static IEnumerable<byte[]> EnumerateChunks(
        Expression source, Expression size, Expression? overlap, SqlType[] schema, BatchContext batch, Func<MultiPartName, SqlValue>? outerResolver)
    {
        var runtime = new RuntimeContext(outerResolver ?? (static name => throw SimulatedSqlException.InvalidColumnName(name)), batch);
        var text = source.Run(runtime);
        var each = size.Run(runtime) is { IsNull: false } written ? written.CoerceTo(SqlType.BigInt).AsInt64 : 0;
        if (each <= 0)
            throw SimulatedSqlException.GenerateChunksInvalidSize(each);
        var percent = overlap?.Run(runtime) is { IsNull: false } share ? share.CoerceTo(SqlType.BigInt).AsInt64 : 0;
        if (percent is < 0 or > 50)
            throw SimulatedSqlException.GenerateChunksInvalidOverlap(percent);
        if (text.IsNull)
            yield break;
        var set = schema.Length == 5 ? batch.CurrentStatement.NextChunkSet(source) : 0;
        var content = text.Type is CharSqlType or NCharSqlType ? text.AsString.TrimEnd(' ') : text.AsString;
        var pairs = text.Type.Collation?.IsSupplementaryCharacterAware == true;
        var length = pairs ? LengthInCharacters(content) : content.Length;
        var step = each - (each * percent / 100);
        var start = 0;
        for (long order = 1, offset = 0; offset < length; order++, offset += step)
        {
            batch.PollCancellation();
            var taken = (int)Math.Min(each, length - offset);
            var end = pairs ? Advance(content, start, taken) : start + taken;
            var row = new SqlValue[schema.Length];
            row[0] = (SqlType.IsNationalStringCategory(schema[0]) ? SqlValue.FromNVarchar(content[start..end]) : SqlValue.FromVarchar(content[start..end])).CoerceTo(schema[0]);
            row[1] = SqlValue.FromInt64(order);
            row[2] = SqlValue.FromInt64(offset + 1);
            row[3] = SqlValue.FromInt32(taken);
            if (row.Length == 5)
                row[4] = SqlValue.FromInt64(set);
            yield return RowEncoder.EncodeRow(schema, row);
            if (offset + taken >= length)
                yield break;
            start = pairs ? Advance(content, start, (int)step) : start + (int)step;
        }

        static int LengthInCharacters(string content)
        {
            var count = 0;
            for (var i = 0; i < content.Length; i = Advance(content, i, 1))
                count++;
            return count;
        }

        static int Advance(string content, int from, int characters)
        {
            for (; characters > 0; characters--)
                from += char.IsHighSurrogate(content[from]) && from + 1 < content.Length && char.IsLowSurrogate(content[from + 1]) ? 2 : 1;
            return from;
        }
    }
}
