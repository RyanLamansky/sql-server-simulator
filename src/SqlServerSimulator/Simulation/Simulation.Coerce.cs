using System.Globalization;
using System.Text;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;
using StoredIndex = SqlServerSimulator.Storage.Index;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Draws <paramref name="identityColumn"/>'s next identity value, raising
    /// Msg 8115 when it would pass the column type's range.
    /// </summary>
    internal static Int128 GenerateIdentity(HeapColumn identityColumn)
    {
        try
        {
            return identityColumn.Identity!.GenerateNext(identityColumn.Type);
        }
        catch (OverflowException)
        {
            throw SimulatedSqlException.IdentityOverflow(identityColumn.SpelledNumeric ? "numeric" : identityColumn.Type.SqlServerName);
        }
    }

    /// <summary>
    /// Carries an identity value as <paramref name="identityColumn"/>'s
    /// declared type, raising the IDENTITY-specific Msg 8115 if it won't fit.
    /// </summary>
    internal static SqlValue CoerceForIdentity(Int128 value, HeapColumn identityColumn)
    {
        try
        {
            return IdentityState.Fits(value, identityColumn.Type)
                ? IdentityState.ToSqlValue(value, identityColumn.Type)
                : throw new OverflowException();
        }
        catch (OverflowException)
        {
            throw SimulatedSqlException.IdentityOverflow(identityColumn.SpelledNumeric ? "numeric" : identityColumn.Type.SqlServerName);
        }
    }

    /// <summary>
    /// Raises a truncation error when the SOURCE value's natural length would
    /// exceed <paramref name="column"/>'s declared maximum — or, under
    /// <c>SET ANSI_WARNINGS OFF</c>, returns it cut to fit; otherwise returns
    /// it unchanged. The check fires
    /// pre-coerce so that <c>char(N)</c> / <c>nchar(N)</c> / <c>binary(N)</c>
    /// columns — whose CoerceTo silently truncates to match SQL Server's CAST
    /// semantics — still raise the bind-time truncation error. NULL values
    /// and columns without a declared max are no-ops. Selects between the
    /// verbose Msg 2628 (with table/column/value) and the legacy Msg 8152 via
    /// <see cref="SimulatedDbConnection.IsVerboseTruncationActive"/>.
    /// </summary>
    /// <remarks>
    /// Length unit follows the column's storage encoding: CP1252 byte count
    /// for <c>varchar</c> / <c>char(N)</c>, raw byte count for <c>varbinary</c>
    /// / <c>binary(N)</c>, UCS-2 code units (<see cref="string.Length"/>) for
    /// <c>nvarchar</c> / <c>nchar(N)</c> / <c>sysname</c>.
    /// <para>
    /// A value whose excess is only trailing spaces (a string) or trailing
    /// zero bytes (a binary, into a string column too) is cut to fit without an
    /// error, and a number, date, <c>uniqueidentifier</c> or <c>rowversion</c>
    /// written to a string or binary column converts as a <c>CAST</c> to the
    /// column's declared length would — an <c>int</c> too wide for a
    /// <c>varchar(2)</c> stores <c>'*'</c>, a <c>bigint</c> is Msg 8115, a
    /// <c>date</c> or a <c>varbinary(4)</c>'s decimal is cut short (probed
    /// 2026-10-01 and 2026-12-30 against SQL Server 2025).
    /// </para>
    /// </remarks>
    private static SqlValue EnforceMaxLength(SqlValue source, HeapColumn column, HeapTable table, BatchContext batch, bool reportsValue = true) =>
        EnforceMaxLength(source, column, column.MaxLength, table, batch, reportsValue);

    /// <summary>
    /// <paramref name="source"/>, no string or binary, cast to a column's
    /// declared width: NULL where it doesn't fit and the session lets it
    /// overflow (<see cref="BatchContext.AbsorbsArithmeticFault"/>; probed
    /// 2026-12-30 against SQL Server 2025).
    /// </summary>
    private static SqlValue ConvertedToWidth(SqlValue source, SqlType type, int width, BatchContext batch)
    {
        try
        {
            return Parser.Expressions.Cast.ApplyCoercion(source, type, width, type.Collation);
        }
        catch (SimulatedSqlException error) when (batch.AbsorbsArithmeticFault(error))
        {
            return Parser.Expressions.Cast.AbsorbedOverflow(type);
        }
    }

    /// <summary>The declared width of a view's string or binary column, which its type alone carries; null for one without.</summary>
    private static int? ViewColumnWidth(HeapColumn column) => column.Type switch
    {
        CharSqlType fixedLength => fixedLength.length,
        NCharSqlType fixedLength => fixedLength.length,
        BinarySqlType fixedLength => fixedLength.length,
        var type => Selection.IntoColumnMaxLength(type),
    };

    /// <summary><see cref="EnforceMaxLength(SqlValue, HeapColumn, HeapTable, BatchContext, bool)"/> for a view's column too, which an <c>INSTEAD OF</c> trigger's row is of.</summary>
    private static SqlValue EnforceMaxLength(SqlValue source, HeapColumn column, int? maxLength, SchemaObject target, BatchContext batch, bool reportsValue)
    {
        if (source.IsNull || maxLength is not int max || max == SqlType.MaxLengthSentinel)
            return source;

        int actual;
        var isBinary = source.Type is VarbinarySqlType or BinarySqlType;
        var isCast = source.Type is RowVersionSqlType || source.Type.Category is SqlTypeCategory.Integer or SqlTypeCategory.Decimal or SqlTypeCategory.Money
            or SqlTypeCategory.Approximate or SqlTypeCategory.DateTime or SqlTypeCategory.UniqueIdentifier;
        if (column.Type is VarbinarySqlType or BinarySqlType)
        {
            if (!isBinary)
                return isCast ? ConvertedToWidth(source, column.Type, max, batch) : source;
            actual = source.AsBytes.Length;
            // The unpadded empty binary(N) CONVERT's style 2 makes is padded
            // by the column of its own type it is written to, so an OUTPUT
            // or a trigger reads the stored width (probed 2026-10-17 against
            // SQL Server 2025).
            if (column.Type is BinarySqlType && source.Type == column.Type && actual < max)
                return SqlValue.FromBinary(column.Type, source.AsBytes);
        }
        else if (column.Type is VarcharSqlType or CharSqlType or NVarcharSqlType or NCharSqlType or SystemNameSqlType)
        {
            if (isCast)
                return ConvertedToWidth(source, column.Type, max, batch);
            if (isBinary)
            {
                // The bytes are the text's own, two to a national character.
                if (column.Type is not (VarcharSqlType or CharSqlType))
                    max *= 2;
                actual = source.AsBytes.Length;
            }
            else if (source.Type.Category != SqlTypeCategory.String)
            {
                return source;
            }
            else
            {
                // Route through the column collation's storage encoding so the
                // byte budget reflects what the column will actually store:
                // CP1252 for default / Latin1 / BIN / BIN2, UTF-8 for the three
                // *_UTF8 collations.
                actual = column.Type is VarcharSqlType or CharSqlType
                    ? column.Type.Collation!.StorageEncoding.GetByteCount(source.AsString)
                    : source.AsString.Length;
            }
        }
        else
        {
            // A hierarchyid carries a byte budget of its own that a string
            // source's text length says nothing about.
            return source;
        }

        if (actual <= max)
            return source;

        // Under SET ANSI_WARNINGS OFF the write truncates silently, as a CAST
        // does (probed 2026-09-24 against SQL Server 2025).
        var truncated = TruncatedToColumn(source, column, max);
        if (!batch.Connection.AnsiWarnings || OnlyPaddingCut(source, truncated))
            return truncated;

        // A column write reports the legacy message at state 30, for INSERT and
        // UPDATE alike (probed 2026-09-27 against SQL Server 2025).
        if (!batch.Connection.IsVerboseTruncationActive())
            throw SimulatedSqlException.StringOrBinaryWouldBeTruncatedLegacy(30);

        // A binary's truncated value reports empty (probed 2026-10-01), as
        // does every one an ALTER COLUMN cuts (probed 2026-09-23).
        throw SimulatedSqlException.StringOrBinaryWouldBeTruncated(
            target is View view ? $"{view.Schema.Database.Name}.{view.Schema.Name}.{view.Name}" : QualifyForTruncationMessage((HeapTable)target),
            column.Name,
            isBinary || !reportsValue ? string.Empty : source.AsString,
            max,
            column.Type is VarcharSqlType or CharSqlType ? column.Type.Collation!.StorageEncoding : null);
    }

    /// <summary>
    /// Whether what <paramref name="truncated"/> dropped from
    /// <paramref name="source"/> is only trailing spaces, or trailing zero
    /// bytes of a binary — the cut a column write makes without Msg 2628.
    /// </summary>
    private static bool OnlyPaddingCut(SqlValue source, SqlValue truncated)
    {
        if (source.Type is VarbinarySqlType or BinarySqlType)
            return !source.AsBytes.AsSpan(truncated.AsBytes.Length).ContainsAnyExcept((byte)0);
        return !source.AsString.AsSpan(truncated.AsString.Length).ContainsAnyExcept(' ');
    }

    /// <summary>
    /// <paramref name="source"/> cut to <paramref name="column"/>'s declared
    /// <paramref name="max"/> — bytes for a binary source, bytes of the column's code
    /// page for <c>varchar</c> / <c>char</c>, UTF-16 units otherwise.
    /// </summary>
    private static SqlValue TruncatedToColumn(SqlValue source, HeapColumn column, int max)
    {
        if (source.Type is VarbinarySqlType or BinarySqlType)
            return SqlValue.FromVarbinary(source.AsBytes[..max]);
        var text = source.AsString;
        return SqlValue.FromString(source.Type, column.Type is VarcharSqlType or CharSqlType
            ? Collation.ClipToByteBudget(text, max, column.Type.Collation!.StorageEncoding)
            : text[..Math.Min(text.Length, max)]);
    }

    /// <summary>
    /// <paramref name="columns"/> as a table created under the session's
    /// <c>ANSI_PADDING</c> holds them: with it off, every column reports
    /// <c>is_ansi_padded</c> 0 and a nullable <c>char</c> or <c>binary</c>
    /// takes its trimming form. A column whose type already is that form — a
    /// <c>SELECT … INTO</c> copying such a column — keeps it, and is reported
    /// unpadded, whatever the session says (probed 2026-10-06 against SQL
    /// Server 2025). Returns the array itself when nothing changes. Columns a
    /// statement built for itself are marked in place; <paramref name="shared"/>
    /// columns — a cached plan's — are copied first.
    /// </summary>
    internal static HeapColumn[] UnderSessionAnsiPadding(HeapColumn[] columns, SimulatedDbConnection connection, bool shared = false)
    {
        var padding = connection.AnsiPadding;
        HeapColumn[]? adjusted = null;
        for (var i = 0; i < columns.Length; i++)
        {
            var column = columns[i];
            var type = column.Type switch
            {
                CharSqlType c when !padding && column.Nullable => c.PaddingOffForm(),
                BinarySqlType b when !padding && column.Nullable => b.PaddingOffForm(),
                _ => column.Type,
            };
            var trimming = type is CharSqlType { trimsTrailingSpaces: true } or BinarySqlType { trimsTrailingZeros: true };
            if (padding && !trimming)
                continue;
            var replaced = type == column.Type && !shared ? column : column.WithType(type);
            replaced.IsAnsiPaddingOff = true;
            (adjusted ??= [.. columns])[i] = replaced;
        }
        return adjusted ?? columns;
    }

    /// <summary>
    /// <see cref="CoerceForInsert(SqlValue, HeapColumn)"/> for a value an
    /// INSERT, UPDATE or MERGE writes, where a conversion the session lets
    /// overflow (<see cref="BatchContext.AbsorbsArithmeticFault"/>) stores
    /// what a CAST would answer.
    /// </summary>
    private static SqlValue CoerceForWrite(SqlValue source, HeapColumn column, BatchContext batch)
    {
        try
        {
            Parser.Expressions.Cast.RejectRoundingUnderRoundAbort(source, column.Type, batch);
            return CoerceForInsert(source, column);
        }
        catch (SimulatedSqlException error) when (batch.AbsorbsArithmeticFault(error))
        {
            return Parser.Expressions.Cast.AbsorbedOverflow(column.Type);
        }
    }

    /// <summary>
    /// <see cref="CoerceForInsert(SqlValue, SqlType)"/> plus the typed-xml
    /// contract: a value landing in an <c>xml(&lt;collection&gt;)</c> column is
    /// validated against that collection and stored in <b>canonical form</b>,
    /// so <c>&lt;c&gt;1.500&lt;/c&gt;</c> stores — and a trigger's
    /// <c>INSERTED</c> reads — as <c>&lt;c&gt;1.5&lt;/c&gt;</c>
    /// (probe-confirmed against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// Hung on the coercion each write performs <em>per assigned column</em>
    /// rather than on a whole-row pass, because that is real's own rule and
    /// the cheap one: an <c>UPDATE</c> that never names the xml column must
    /// neither re-read its schema nor re-validate a value it isn't touching.
    /// </remarks>
    private static SqlValue CoerceForInsert(SqlValue source, HeapColumn column)
    {
        var coerced = CoerceForInsert(source, column.Type);
        if (column.IsAnsiPaddingOff && !column.IsLob)
            coerced = WithoutPadding(coerced);
        return Parser.Expressions.Cast.ValidateTypedXml(coerced, column.XmlSchemaCollection, column.XmlDocument);
    }

    /// <summary><paramref name="value"/>, where a <c>varchar</c> or <c>varbinary</c>, without its trailing spaces or zero bytes, down to one.</summary>
    private static SqlValue WithoutPadding(SqlValue value) => value.IsNull ? value : value.Type switch
    {
        VarcharSqlType type when SqlValue.TrimmedForPaddingOff(value.AsString) is var trimmed && trimmed.Length != value.AsString.Length => SqlValue.FromVarchar(type, trimmed),
        VarbinarySqlType type when SqlValue.TrimmedForPaddingOff(value.AsBytes) is var trimmed && trimmed.Length != value.AsBytes.Length => SqlValue.FromVarbinary(type, trimmed),
        _ => value,
    };

    /// <summary>
    /// Coerces an INSERT source value to the destination column's type,
    /// converting any overflow into the SQL Server-shaped error — the
    /// source-type-keyed Msg 220 / 232 / 237 family via
    /// <see cref="SimulatedSqlException.TryConversionOverflow"/>, or the
    /// generic Msg 8115 where the chooser declines. Truncation of
    /// strings/bytes is handled separately by <see cref="EnforceMaxLength(SqlValue, HeapColumn, HeapTable, BatchContext, bool)"/>
    /// before this method runs.
    /// </summary>
    private static SqlValue CoerceForInsert(SqlValue source, SqlType targetType)
    {
        try
        {
            return source.CoerceTo(targetType);
        }
        catch (OverflowException)
        {
            throw SimulatedSqlException.TryConversionOverflow(source, targetType)
                ?? SimulatedSqlException.ArithmeticOverflow(targetType.ToString()!);
        }
    }

    /// <summary><paramref name="source"/> as a row of the table-valued parameter <paramref name="table"/> takes it in <paramref name="column"/>, too long a value being Msg 2628.</summary>
    internal static SqlValue CoerceForParameterRow(SqlValue source, HeapColumn column, HeapTable table, BatchContext batch) =>
        source.IsNull ? SqlValue.Null(column.Type) : CoerceForWrite(EnforceMaxLength(source, column, table, batch), column, batch);

    /// <summary>
    /// Materializes one row into a table-valued-parameter / structured-parameter
    /// clone: evaluates computed columns, enforces NOT NULL (Msg 515), CHECK
    /// (Msg 547), PRIMARY KEY / UNIQUE constraints (Msg 2627) and UNIQUE indexes
    /// (Msg 2601) against the rows inserted so far, then writes the row through
    /// the heap encoder. Shared by the in-process ADO.NET Structured parameter
    /// path and the TDS-wire TVP decode so both give the constraint-violation
    /// fidelity real SQL Server does ("The data for table-valued parameter … SQL
    /// Server error is: N"). The clone is a table variable, so the insert is not
    /// transaction-logged; it exists only to seed the parameter binding.
    /// </summary>
    internal static void InsertTableValuedParameterRow(HeapTable destination, SqlValue[] fullRowValues, BatchContext batch)
    {
        EvaluateComputedColumns(destination, fullRowValues, batch);
        EnforceNotNull(destination, fullRowValues);
        EnforceCheckConstraints(destination, fullRowValues, batch);
        var storedValues = ProjectStoredValues(destination, fullRowValues);
        // The table-variable grammar exposes no constraint WITH clause, so no
        // key here can carry IGNORE_DUP_KEY and the check can't ask to skip.
        _ = EnforceRowKeys(destination, fullRowValues, storedValues, batch);
        NoteComputedKeys(batch, destination, fullRowValues, destination.Heap.Insert(RowEncoder.EncodeRow(destination.StoredColumns, storedValues, destination.Heap)));
    }

    /// <summary>
    /// Walks the table's computed columns and fills their slots in
    /// <paramref name="rowValues"/> by evaluating each expression against the
    /// current row's stored-column values. Computed-of-computed references
    /// are rejected at CREATE TABLE (Msg 1759), so every reference inside a
    /// computed expression resolves to a regular column already present in
    /// <paramref name="rowValues"/>. Both persisted and non-persisted slots
    /// are filled — persisted slots feed <see cref="ProjectStoredValues"/>
    /// for encoding, non-persisted slots feed any <c>OUTPUT INSERTED.&lt;col&gt;</c>
    /// projection.
    /// </summary>
    internal static void EvaluateComputedColumns(HeapTable destinationTable, SqlValue[] rowValues, BatchContext batch)
    {
        for (var i = 0; i < destinationTable.Columns.Length; i++)
        {
            var column = destinationTable.Columns[i];
            if (column.Computed is null)
                continue;

            // A non-persisted column no key or index covers isn't evaluated by
            // real's write at all — `b AS 1 / a` takes a zero `a` and fails
            // only the query that reads `b` (probed 2026-09-24) — so its error
            // doesn't reach the write, and the slot reads NULL.
            if (!column.IsPersisted && !IsKeyedColumn(destinationTable, i))
            {
                try
                {
                    rowValues[i] = EvaluateComputedColumn(destinationTable, rowValues, i, batch);
                }
                catch (SimulatedSqlException)
                {
                    rowValues[i] = SqlValue.Null(column.Type);
                }
                continue;
            }

            rowValues[i] = EvaluateComputedColumn(destinationTable, rowValues, i, batch);
        }
    }

    /// <summary>
    /// Evaluates the computed column at <paramref name="ordinal"/> against a
    /// row's other values — what OUTPUT reads for a non-persisted one, so an
    /// erroring expression raises there as it does on real.
    /// </summary>
    internal static SqlValue EvaluateComputedColumn(HeapTable table, SqlValue[] rowValues, int ordinal, BatchContext batch)
    {
        SqlValue ResolveByName(MultiPartName reference)
        {
            for (var k = 0; k < table.Columns.Length; k++)
            {
                if (table.Names.Equals(table.Columns[k].Name, reference.Leaf))
                    return rowValues[k];
            }
            throw SimulatedSqlException.InvalidColumnName(reference);
        }

        var column = table.Columns[ordinal];

        // The expression reads its own table's database, as a module body does
        // (probed 2026-09-28: `c AS DB_NAME()` reads the target of a
        // cross-database statement).
        var scope = table.OwningDatabase is { } owner ? ModuleDatabaseScope.Enter(batch.Connection, owner, bindsIdentity: false) : default;
        try
        {
            return CoerceForInsert(column.Computed!.Run(new RuntimeContext(ResolveByName, batch)), column.Type);
        }
        finally
        {
            scope.Exit();
        }
    }

    /// <summary>Whether a key constraint or an index keys or includes the column at <paramref name="ordinal"/>.</summary>
    private static bool IsKeyedColumn(HeapTable table, int ordinal)
    {
        foreach (var key in table.KeyConstraints)
        {
            if (Array.IndexOf(key.FullOrdinals, ordinal) >= 0)
                return true;
        }
        foreach (var index in table.Indexes)
        {
            if (Array.IndexOf(index.KeyFullOrdinals, ordinal) >= 0 || Array.IndexOf(index.IncludedColumnOrdinals, ordinal) >= 0)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Subsets the row's full-column SqlValue array down to just the values
    /// that participate in row storage, in storage-ordinal order — the shape
    /// <see cref="RowEncoder.EncodeRow(ReadOnlySpan{HeapColumn}, ReadOnlySpan{SqlValue}, Heap?)"/>
    /// expects when handed
    /// <see cref="HeapTable.StoredColumns"/>. Non-persisted computed columns
    /// have no storage slot and are dropped here.
    /// </summary>
    internal static SqlValue[] ProjectStoredValues(HeapTable destinationTable, SqlValue[] rowValues)
    {
        if (destinationTable.StoredColumns.Length == destinationTable.Columns.Length)
            return rowValues;

        var stored = new SqlValue[destinationTable.StoredColumns.Length];
        for (var i = 0; i < destinationTable.Columns.Length; i++)
        {
            var ordinal = destinationTable.StorageOrdinals[i];
            if (ordinal >= 0)
                stored[ordinal] = rowValues[i];
        }
        return stored;
    }

    /// <summary>
    /// Per-column NULL check on the final row, run after defaults have filled
    /// and computed columns have evaluated. A NULL in a NOT-NULL column raises
    /// Msg 515 naming that column. Mirrors SQL Server's order: any inserted
    /// value (or computed result) of NULL in a non-nullable column fails the
    /// statement; identity columns can't be nullable so they're a no-op here.
    /// Non-persisted computed columns participate even though they're not
    /// stored — SQL Server considers their evaluated value when checking
    /// nullability.
    /// </summary>
    internal static void EnforceNotNull(HeapTable destinationTable, SqlValue[] rowValues, string verb = "INSERT")
    {
        for (var i = 0; i < destinationTable.Columns.Length; i++)
        {
            var column = destinationTable.Columns[i];
            if (!column.Nullable && rowValues[i].IsNull)
                throw SimulatedSqlException.CannotInsertNull(column.Name, QualifyForNullMessage(destinationTable), verb);
        }
    }

    /// <summary>
    /// The table name as Msg 515 spells it, which differs by table kind
    /// (probe-confirmed against SQL Server 2025): a permanent table is named
    /// <c>database.schema.table</c>, a temp table is qualified into
    /// <c>tempdb.dbo</c>, and a table variable is named bare.
    /// </summary>
    /// <remarks>
    /// A local temp table is named by its padded internal name
    /// (<see cref="HeapTable.InternalName"/>).
    /// </remarks>
    private static string QualifyForNullMessage(HeapTable table)
    {
        if (table.IsTableVariable)
            return table.Name;
        if (table.OwningDatabase is { } owner)
            return QualifyTableName(table, owner);
        return $"{TempdbDatabaseName}.{Database.DefaultSchemaName}.{table.InternalName ?? table.Name}";
    }

    /// <summary>
    /// The table name as Msg 2628 spells it: <c>database.schema.table</c>, a
    /// temp table qualified into <c>tempdb.dbo</c> by its padded internal name
    /// as for <see cref="QualifyForNullMessage"/>, and a table variable
    /// likewise by its own, <c>#</c> and the eight hex digits of its negative
    /// object id (<c>tempdb.dbo.#B9CBEB0A</c>; probed 2026-09-28) — save a
    /// multi-statement function's return table, named for the function.
    /// </summary>
    internal static string QualifyForTruncationMessage(HeapTable table) =>
        table.ReturnTableOf is { } function ? $"{function.Schema.Database.Name}.{function.Schema.Name}.{function.Name}"
            : table.OwningDatabase is { } owner ? QualifyTableName(table, owner)
            : $"{TempdbDatabaseName}.{Database.DefaultSchemaName}.{table.InternalName ?? table.Name}";

    /// <summary>
    /// The database name the constraint-violation messages (the Msg 547
    /// family) put in their <c>in database "…"</c> slot: the table's own
    /// owning database, or <c>tempdb</c> for a temp table or table variable,
    /// which is where real serves those from — save a multi-statement
    /// function's return table, in the function's database.
    /// </summary>
    internal static string DatabaseNameFor(HeapTable table) =>
        table.ReturnTableOf?.Schema.Database.Name ?? table.OwningDatabase?.Name ?? TempdbDatabaseName;

    /// <summary>
    /// The <c>schema.table</c> half of the same messages; a local <c>#temp</c>
    /// table and a table variable go by their bare written names, where a
    /// <c>##</c> table is <c>dbo</c>-qualified (probed 2026-09-28 against SQL
    /// Server 2025).
    /// </summary>
    internal static string SchemaQualifiedName(HeapTable table, Database? database) =>
        database is null
            ? table.IsTableVariable || table.InternalName is not null ? table.Name : $"{Database.DefaultSchemaName}.{table.Name}"
            : QualifyTableName(table, database)[(database.Name.Length + 1)..];

    /// <summary>
    /// Judges the bound rules (an INSERT's) and CHECK constraints of a row
    /// <paramref name="verb"/> writes; <paramref name="reportedVerb"/> is the
    /// statement Msg 547 names where it isn't that verb — a MERGE's actions
    /// report <c>MERGE</c> (probed 2026-10-01 against SQL Server 2025).
    /// A writer that judges the CHECKs calling a user function after the row
    /// lands (<see cref="EnforceLandedRowChecks"/>) passes
    /// <paramref name="deferFunctionChecks"/> so they're left for then. An
    /// UPDATE passes the columns it sets, <paramref name="assigned"/>, which
    /// choose the constraints it is judged by
    /// (<see cref="CheckConstraint.IsJudgedBy"/>).
    /// </summary>
    private static void EnforceCheckConstraints(HeapTable destinationTable, SqlValue[] rowValues, BatchContext batch, string verb = "INSERT", string? reportedVerb = null, bool deferFunctionChecks = false, AssignedColumns assigned = default)
    {
        // An INSERT writes every column, so every bound rule judges its value;
        // an UPDATE's rules judge only the columns it sets, at the assignment.
        if (verb == "INSERT")
        {
            for (var ordinal = 0; ordinal < destinationTable.Columns.Length; ordinal++)
                EnforceRule(destinationTable, rowValues, ordinal, batch);
        }
        if (!destinationTable.CheckConstraints.IsEmpty)
            JudgeCheckConstraints(destinationTable, rowValues, batch, reportedVerb ?? verb, deferFunctionChecks ? CheckTiming.BeforeWrite : CheckTiming.All, assigned);
    }

    /// <summary>
    /// Judges the CHECK constraints calling a user function against a row
    /// just written, which the function can now read (see
    /// <see cref="CheckConstraint.CallsUserFunction"/>); the statement's undo
    /// takes the row back out when one refuses it.
    /// </summary>
    private static void EnforceLandedRowChecks(HeapTable destinationTable, SqlValue[] rowValues, BatchContext batch, string verb, AssignedColumns assigned = default)
    {
        if (!destinationTable.CheckConstraints.IsEmpty && !batch.IsSkipping)
            JudgeCheckConstraints(destinationTable, rowValues, batch, verb, CheckTiming.AfterWrite, assigned);
    }

    /// <summary>Which of a table's CHECK constraints one judgment covers.</summary>
    private enum CheckTiming
    {
        All,
        BeforeWrite,
        AfterWrite,
    }

    // Apart from EnforceCheckConstraints so the closure the resolver captures
    // is allocated only for a table with CHECK constraints, not per row of
    // every insert.
    /// <summary>
    /// Evaluates each declared CHECK constraint against the new row. A
    /// predicate that evaluates to <c>false</c> (definitely-false in SQL
    /// Server's three-valued logic) raises Msg 547 naming the constraint;
    /// <c>true</c> and <c>null</c> (UNKNOWN) both pass — the latter matches
    /// SQL Server's documented "NULL → row passes CHECK" rule. Resolver
    /// matches the row's column ordinals via case-insensitive name compare,
    /// the same shape <see cref="EvaluateComputedColumns"/> uses.
    /// </summary>
    private static void JudgeCheckConstraints(HeapTable destinationTable, SqlValue[] rowValues, BatchContext batch, string verb, CheckTiming timing, AssignedColumns assigned)
    {
        SqlValue ResolveByName(MultiPartName reference)
        {
            for (var k = 0; k < destinationTable.Columns.Length; k++)
            {
                if (destinationTable.Names.Equals(destinationTable.Columns[k].Name, reference.Leaf))
                    return rowValues[k];
            }
            throw SimulatedSqlException.InvalidColumnName(reference);
        }

        var runtime = new RuntimeContext(ResolveByName, batch);
        foreach (var check in destinationTable.CheckConstraints)
        {
            if (check.IsDisabled || (timing != CheckTiming.All && check.CallsUserFunction != (timing == CheckTiming.AfterWrite))
                || !check.IsJudgedBy(destinationTable, assigned))
            {
                continue;
            }
            if (check.Predicate.Run(runtime) == false)
            {
                // Real leaves a table variable's column out (probed
                // 2026-09-28 against SQL Server 2025).
                throw SimulatedSqlException.CheckConstraintViolation(
                    check.Name,
                    DatabaseNameFor(destinationTable),
                    SchemaQualifiedName(destinationTable, destinationTable.OwningDatabase),
                    destinationTable is { IsTableVariable: true, InternalName: not null } ? null : check.InlineColumn,
                    verb);
            }
        }
    }

    /// <summary>The name of <paramref name="table"/>'s clustered index when it is disabled, else null.</summary>
    internal static string? DisabledClusteredIndexName(HeapTable table) =>
        table.KeyConstraints.Find(static key => key is { IsDisabled: true, IsClustered: true })?.Name
        ?? table.Indexes.Find(static index => index is { IsDisabled: true, IsClustered: true })?.Name;

    /// <summary>
    /// Raises Msg 8655 when <paramref name="table"/> carries a <i>disabled
    /// clustered</i> index. On real the clustered index <b>is</b> the table's
    /// storage, so disabling it makes the data unreachable: every query and every
    /// DML against the table fails, naming the offending index
    /// (probe-confirmed for SELECT and INSERT alike). A disabled
    /// <i>nonclustered</i> index only stops being enforced and searched — the
    /// table stays fully usable — so it isn't grounds for this.
    /// <para>
    /// DDL is deliberately not gated: <c>ALTER INDEX … REBUILD</c> and
    /// <c>DROP INDEX</c> keep working on a locked table, which is how real
    /// recovers it, so this is called from the query row-source and the DML target
    /// paths rather than from table resolution.
    /// </para>
    /// </summary>
    internal static void RejectDisabledClusteredIndex(HeapTable table)
    {
        foreach (var constraint in table.KeyConstraints)
        {
            if (constraint.IsDisabled && constraint.IsClustered)
                throw SimulatedSqlException.QueryProcessorDisabledIndex(constraint.Name, table.Name);
        }

        foreach (var index in table.Indexes)
        {
            if (index.IsDisabled && index.IsClustered)
                throw SimulatedSqlException.QueryProcessorDisabledIndex(index.Name, table.Name);
        }
    }

    /// <summary>
    /// The <c>QUOTED_IDENTIFIER</c> option name as Msg 1934 / 1935 spell it.
    /// </summary>
    internal const string QuotedIdentifierOptionName = "QUOTED_IDENTIFIER";

    /// <summary>
    /// The option list Msg 1934 names for the session at
    /// <paramref name="context"/>'s parse position, or <see langword="null"/>
    /// when every option real's gate requires is set the way it wants.
    /// <para>
    /// Real requires <c>QUOTED_IDENTIFIER</c> / <c>ANSI_NULLS</c> /
    /// <c>CONCAT_NULL_YIELDS_NULL</c> / <c>ANSI_WARNINGS</c> /
    /// <c>ANSI_PADDING</c> ON and <c>NUMERIC_ROUNDABORT</c> OFF, and names
    /// every offending one comma-separated in that fixed order — not the
    /// order the session set them (probe-confirmed against SQL Server 2025
    /// with three and five options wrong at once). <c>QUOTED_IDENTIFIER</c>
    /// is reported <i>alone</i> when it is off, whatever the other five say.
    /// </para>
    /// <para>
    /// <c>ARITHABORT</c> is documented as part of the required set but never
    /// appears: real's gate accepts a session whose <c>ARITHABORT</c> bit is
    /// 0 as long as <c>ANSI_WARNINGS</c> is on (probe-confirmed by reading
    /// <c>@@OPTIONS &amp; 64</c> in the failing batch), which is the
    /// ANSI_WARNINGS-implies-ARITHABORT rule standing in for it.
    /// </para>
    /// </summary>
    internal static string? IncorrectSetOptionNames(ParserContext context, bool exemptAnsiNulls = false)
    {
        // The parse-position setting, so a module body answers from its own
        // creation-time capture rather than the caller's session.
        if (!context.QuotedIdentifiers)
            return QuotedIdentifierOptionName;
        var connection = context.Connection;
        if (connection is { ConcatNullYieldsNull: true, AnsiWarnings: true, AnsiPadding: true, NumericRoundabort: false } && (connection.AnsiNulls || exemptAnsiNulls))
            return null;
        var offenders = new List<string>(5);
        if (!connection.AnsiNulls && !exemptAnsiNulls)
            offenders.Add("ANSI_NULLS");
        if (!connection.ConcatNullYieldsNull)
            offenders.Add("CONCAT_NULL_YIELDS_NULL");
        if (!connection.AnsiWarnings)
            offenders.Add("ANSI_WARNINGS");
        if (!connection.AnsiPadding)
            offenders.Add("ANSI_PADDING");
        if (connection.NumericRoundabort)
            offenders.Add("NUMERIC_ROUNDABORT");
        return string.Join(", ", offenders);
    }

    /// <summary>
    /// Raises Msg 1934 when a write to <paramref name="table"/> runs under a
    /// SET-option setting real's gate refuses and the table carries one of the
    /// features whose stored expressions real re-evaluates at write time — a
    /// <c>PERSISTED</c> computed column, an enabled index over a computed
    /// column, an enabled filtered index, an XML or spatial index, or an
    /// indexed view built on it. Those expressions were parsed under the
    /// creating session's setting, so real refuses to maintain them from a
    /// session that would read them differently.
    /// <para>
    /// Probe-confirmed boundaries (SQL Server 2025): reads are never gated —
    /// <c>SELECT</c> from such a table succeeds; a non-persisted computed
    /// column with no index over it doesn't gate; a <i>disabled</i> filtered
    /// index doesn't gate; and dropping the computed column's index lifts the
    /// gate again. The check reads the parse-position setting, so a module
    /// body runs it against the module's captured
    /// <see cref="Schemas.SchemaObject.UsesQuotedIdentifier"/>, not the
    /// caller's.
    /// </para>
    /// <para>
    /// Create-time body binding is exempt — real accepts
    /// <c>CREATE PROCEDURE … AS INSERT …</c> under OFF and raises only when
    /// the body runs. Ordinary skip mode is <b>not</b> exempt: a never-taken
    /// <c>IF 1 = 0 INSERT …</c> still raises, real gating the batch rather
    /// than the executed path (both probe-confirmed). It's the options the
    /// batch compiles under that count: a <c>SET</c> of its own ahead of the
    /// write comes too late to allow it, and one that turns an option off
    /// refuses the write as it runs, no <c>TRY</c> in its scope catching it
    /// (probed 2026-12-29).
    /// </para>
    /// </summary>
    /// <param name="table">The DML target.</param>
    /// <param name="batch">Supplies the effective SET-option settings.</param>
    /// <param name="verb">The statement name real echoes (<c>INSERT</c> / <c>UPDATE</c> / <c>DELETE</c> / <c>MERGE</c>).</param>
    /// <remarks>
    /// A <c>DELETE</c> is refused for a table its cascades would reach too
    /// (probed 2026-12-29 against SQL Server 2025); an <c>UPDATE</c> or
    /// <c>MERGE</c> setting them off, once what it sets is known, is
    /// <see cref="RejectSetListUnderOptions"/>'s.
    /// </remarks>
    internal static void RejectIncorrectSetOptionsForWrite(HeapTable table, BatchContext batch, string verb)
    {
        // Option reads first: the table walk below is per-write work, and a
        // session with the options real wants — the overwhelmingly common
        // case — never reaches it.
        if ((batch.CreateTimeBinding && !batch.CompilingForRun) || IncorrectSetOptionNames(batch.Parser) is not { } options || !(RequiresCorrectSetOptions(table) || (verb == "DELETE" && CascadesDeleteToOne(table, 0))))
            return;
        throw SimulatedSqlException.IncorrectSetOptionsForWrite(verb, options);
    }

    /// <summary>
    /// Refuses what a SET list would do under the session's options: fill a
    /// column from a default drawing from a sequence under <c>SET ROWCOUNT</c>
    /// (Msg 11739), or set off a cascade to a table that needs the options
    /// real's gate does (Msg 1934; both probed 2026-12-29 against SQL Server
    /// 2025).
    /// </summary>
    private static void RejectSetListUnderOptions(BatchContext batch, HeapTable table, List<(int Ordinal, Expression Expr)> assignments, string verb)
    {
        if (batch.Connection.RowCountLimit > 0)
        {
            foreach (var (ordinal, value) in assignments)
            {
                if (ordinal >= 0 && value is Parser.Expressions.ColumnDefaultValue && table.Columns[ordinal].Default is { } defaultValue && DefaultSequenceOf(defaultValue) is not null)
                    throw SimulatedSqlException.NextValueForNotAllowedWithRowLimit();
            }
        }
        if ((!batch.CreateTimeBinding || batch.CompilingForRun) && !table.IncomingForeignKeys.IsEmpty
            && IncorrectSetOptionNames(batch.Parser) is { } options && CascadesUpdateToOne(table, [.. SetColumnOrdinals(assignments)], 0))
        {
            throw SimulatedSqlException.IncorrectSetOptionsForWrite(verb, options);
        }
    }

    /// <summary><see cref="RejectSetListUnderOptions"/> for each action of a <c>MERGE</c>.</summary>
    private static void RejectMergeUnderOptions(ParserContext context, HeapTable table, List<WhenClause> whenClauses)
    {
        foreach (var clause in whenClauses)
        {
            if (clause.Assignments is { } assignments)
                RejectSetListUnderOptions(context.Batch, table, assignments, "MERGE");
            else if (clause.Action == MergeActionKind.Insert)
                RejectSequenceDefaultUnderRowCount(context, table, clause.InsertColumns ?? [], clause.InsertValues is { } values ? [values] : null);
        }
        if ((!context.Batch.CreateTimeBinding || context.Batch.CompilingForRun) && HasMergeAction(whenClauses, MergeActionKind.Delete)
            && IncorrectSetOptionNames(context) is { } options && CascadesDeleteToOne(table, 0))
        {
            throw SimulatedSqlException.IncorrectSetOptionsForWrite("MERGE", options);
        }
    }

    private static bool CascadesUpdateToOne(HeapTable table, int[] set, int depth)
    {
        foreach (var key in table.IncomingForeignKeys)
        {
            if (key.UpdateAction != ReferentialAction.NoAction && !key.IsDisabled && depth < MaxCascadeDepth
                && key.ReferencedColumnOrdinals.AsSpan().ContainsAny(set)
                && (RequiresCorrectSetOptions(key.ChildTable) || CascadesUpdateToOne(key.ChildTable, key.ChildColumnOrdinals, depth + 1)))
            {
                return true;
            }
        }
        return false;
    }

    private static bool CascadesDeleteToOne(HeapTable table, int depth)
    {
        foreach (var key in table.IncomingForeignKeys)
        {
            if (key.DeleteAction != ReferentialAction.NoAction && !key.IsDisabled && depth < MaxCascadeDepth
                && (RequiresCorrectSetOptions(key.ChildTable) || (key.DeleteAction == ReferentialAction.Cascade && CascadesDeleteToOne(key.ChildTable, depth + 1))))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Whether writing to <paramref name="table"/> re-evaluates an expression
    /// captured under a creating session's SET options — the condition behind
    /// <see cref="RejectIncorrectSetOptionsForWrite"/>.
    /// </summary>
    private static bool RequiresCorrectSetOptions(HeapTable table)
    {
        if (!table.XmlIndexes.IsEmpty || !table.SpatialIndexes.IsEmpty || !table.DependentIndexedViews.IsEmpty)
            return true;

        foreach (var column in table.Columns)
        {
            if (column is { Computed: not null, IsPersisted: true })
                return true;
        }

        foreach (var index in table.Indexes)
        {
            if (index.IsDisabled)
                continue;
            if (index.Filter is not null || IndexCoversComputedColumn(table, index))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Evaluates every non-persisted computed column <paramref name="index"/>
    /// stores over every existing row, as building the index does on real, so
    /// an expression failing on some row — an overflow, malformed JSON — ends
    /// the <c>CREATE INDEX</c> with that row's error (probed 2026-10-05 against
    /// SQL Server 2025).
    /// </summary>
    private static void EvaluateIndexedComputedColumns(HeapTable table, StoredIndex index, BatchContext batch)
    {
        List<int> ordinals = [];
        foreach (var key in index.KeyColumns)
        {
            if (table.Columns[key.ColumnOrdinal] is { Computed: not null, IsPersisted: false })
                ordinals.Add(key.ColumnOrdinal);
        }
        foreach (var ordinal in index.IncludedColumnOrdinals)
        {
            if (table.Columns[ordinal] is { Computed: not null, IsPersisted: false })
                ordinals.Add(ordinal);
        }
        if (ordinals.Count == 0)
            return;
        EvaluateComputedColumnsOverRows(table, ordinals, batch, endsColumnRewrite: true);
    }

    /// <summary>
    /// Evaluates the computed columns at <paramref name="ordinals"/> over every
    /// row, raising the first row's error — marked as ending a column rewrite
    /// when <paramref name="endsColumnRewrite"/>, which an index build's error
    /// is (Msg 3621 follows it at line 1) and a statistic's isn't.
    /// </summary>
    internal static void EvaluateComputedColumnsOverRows(HeapTable table, List<int> ordinals, BatchContext batch, bool endsColumnRewrite, BooleanExpression? filter = null)
    {
        SqlValue[]? buffer = null;
        foreach (var rowBytes in table.Heap.EnumerateRows())
        {
            var full = DecodeFullRow(table, rowBytes, ref buffer);
            // A filter reads no computed column, so it settles the row first.
            if (filter is not null && EvaluateIndexFilter(filter, table, full, batch) != true)
                continue;
            foreach (var ordinal in ordinals)
            {
                try
                {
                    full[ordinal] = EvaluateComputedColumn(table, full, ordinal, batch);
                }
                catch (SimulatedSqlException evaluation) when (endsColumnRewrite)
                {
                    evaluation.EndedColumnRewrite = true;
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="index"/> keys or includes a computed column of
    /// <paramref name="table"/>. An index over a computed column gates writes
    /// even when the column itself isn't persisted (probe-confirmed): the
    /// index stores the computed value, so maintaining it re-evaluates the
    /// expression.
    /// </summary>
    private static bool IndexCoversComputedColumn(HeapTable table, StoredIndex index)
    {
        foreach (var key in index.KeyColumns)
        {
            if ((uint)key.ColumnOrdinal < (uint)table.Columns.Length && table.Columns[key.ColumnOrdinal].Computed is not null)
                return true;
        }

        foreach (var ordinal in index.IncludedColumnOrdinals)
        {
            if ((uint)ordinal < (uint)table.Columns.Length && table.Columns[ordinal].Computed is not null)
                return true;
        }
        return false;
    }

    /// <summary>
    /// What key-uniqueness enforcement decided about a candidate row.
    /// </summary>
    private enum RowKeyVerdict
    {
        /// <summary>No duplicate — the caller writes the row.</summary>
        Unique,

        /// <summary>
        /// The row duplicates a key whose index or constraint declares
        /// <c>IGNORE_DUP_KEY</c>, so the caller drops it and carries on with the
        /// rest of the statement. Only the plain INSERT paths act on this; the
        /// UPDATE / MERGE enforcers never return it, because real keeps raising
        /// Msg 2601 / 2627 there (probe-confirmed, including MERGE's
        /// <c>WHEN NOT MATCHED THEN INSERT</c>).
        /// </summary>
        SkipDuplicate,
    }

    /// <summary>
    /// Records that a duplicate was dropped, queueing the severity-0 Msg 3604
    /// the first time it happens in this statement. Real emits it once however
    /// many rows were skipped, and not at all when none were (probe-confirmed).
    /// </summary>
    private static RowKeyVerdict ReportIgnoredDuplicate(BatchContext batch)
    {
        if (!batch.CurrentStatement.ReportedIgnoredDuplicate)
        {
            batch.CurrentStatement.ReportedIgnoredDuplicate = true;
            batch.AppendInfoError(@class: 0, state: 0, number: 3604, message: "Duplicate key was ignored.");
        }

        return RowKeyVerdict.SkipDuplicate;
    }

    /// <summary>
    /// Checks a row an INSERT writes against every PRIMARY KEY / UNIQUE
    /// constraint and unique index of <paramref name="table"/>, reporting what
    /// real reports for a row breaking several: a duplicate on any
    /// <c>IGNORE_DUP_KEY</c> key drops the row with Msg 3604 whatever else it
    /// breaks, and otherwise the key with the lowest <c>index_id</c> raises —
    /// the clustered one first, then the rest as <c>sys.indexes</c> numbers
    /// them, which is not declaration order (probed 2026-10-06 against SQL
    /// Server 2025). Nonclustered <c>IGNORE_DUP_KEY</c> keys come first, so a row
    /// they drop waits for no lock on another key (probed 2026-12-25 against SQL
    /// Server 2025).
    /// </summary>
    private static RowKeyVerdict EnforceRowKeys(HeapTable table, SqlValue[] rowValues, SqlValue[] storedValues, BatchContext batch)
    {
        var checks = new RowKeyChecks();
        if (DropsAnyDuplicate(table))
        {
            EnforceKeyConstraints(table, rowValues, storedValues, batch, ref checks, dropping: true);
            EnforceUniqueIndexes(table, rowValues, storedValues, batch, ref checks, dropping: true);
        }
        EnforceKeyConstraints(table, rowValues, storedValues, batch, ref checks, dropping: false);
        EnforceUniqueIndexes(table, rowValues, storedValues, batch, ref checks, dropping: false);
        return checks.Ignored ? ReportIgnoredDuplicate(batch)
            : checks.Hard is { } error ? throw error
            : RowKeyVerdict.Unique;
    }

    /// <summary>
    /// Whether a nonclustered <c>IGNORE_DUP_KEY</c> key drops the row, asked
    /// alone for one something else is about to refuse.
    /// </summary>
    private static bool IsDroppedAsDuplicate(HeapTable table, SqlValue[] rowValues, BatchContext batch)
    {
        if (!DropsAnyDuplicate(table))
            return false;
        var checks = new RowKeyChecks();
        var storedValues = ProjectStoredValues(table, rowValues);
        EnforceKeyConstraints(table, rowValues, storedValues, batch, ref checks, dropping: true);
        EnforceUniqueIndexes(table, rowValues, storedValues, batch, ref checks, dropping: true);
        return checks.Ignored && ReportIgnoredDuplicate(batch) == RowKeyVerdict.SkipDuplicate;
    }

    private static bool DropsAnyDuplicate(HeapTable table) => table.KeyConstraints.Exists(DropsDuplicates) || table.Indexes.Exists(DropsDuplicates);

    // Whether an insert reads the key's index under U for a duplicate to drop
    // (BatchContext.LockIgnoreDupKeyProbe).
    private static bool DropsDuplicates(KeyConstraint key) => key is { IgnoreDupKey: true, IsClustered: false };

    private static bool DropsDuplicates(Storage.Index index) => index is { IgnoreDupKey: true, IsClustered: false, IsUnique: true };

    /// <summary>
    /// The duplicates <see cref="EnforceRowKeys"/> has found so far for one
    /// row: whether one was on an <c>IGNORE_DUP_KEY</c> key, and the error of
    /// the lowest-<c>index_id</c> key that raises. Index ids are settled only
    /// once a duplicate is found, keeping the check of a unique row free of it.
    /// </summary>
    private struct RowKeyChecks
    {
        public bool Ignored;
        public SimulatedSqlException? Hard;
        private int hardIndexId;

        /// <summary>
        /// Whether the row's outcome no longer depends on the key numbered
        /// <paramref name="indexId"/>: it is dropped already, or a key
        /// outranking this one raises and this one can't drop it.
        /// </summary>
        public readonly bool Settles(int indexId, bool ignoreDupKey) =>
            this.Ignored || (this.Hard is not null && !ignoreDupKey && indexId > this.hardIndexId);

        /// <summary>
        /// Records a duplicate on <paramref name="key"/>: <paramref name="error"/>
        /// is null for an <c>IGNORE_DUP_KEY</c> one.
        /// </summary>
        public void Note(HeapTable table, KeyConstraint key, SimulatedSqlException? error)
        {
            if (this.SettlesIdsFor(table, error))
                this.Rank(key.IndexId, error!);
        }

        /// <inheritdoc cref="Note(HeapTable, KeyConstraint, SimulatedSqlException?)"/>
        public void Note(HeapTable table, Storage.Index key, SimulatedSqlException? error)
        {
            if (this.SettlesIdsFor(table, error))
                this.Rank(key.IndexId, error!);
        }

        // An ignored duplicate needs no rank; the first raising one settles
        // the table's index ids so its own can be read.
        private bool SettlesIdsFor(HeapTable table, SimulatedSqlException? error)
        {
            if (error is null)
            {
                this.Ignored = true;
                return false;
            }
            if (this.Hard is null)
                table.SettleIndexIds();
            return true;
        }

        private void Rank(int indexId, SimulatedSqlException error)
        {
            if (this.Hard is null || indexId < this.hardIndexId)
            {
                this.Hard = error;
                this.hardIndexId = indexId;
            }
        }
    }

    /// <summary>
    /// Prepares a key-uniqueness seek of <paramref name="table"/>'s heap for the
    /// key tuple <paramref name="storageOrdinals"/> names in
    /// <paramref name="storedRowValues"/>: resolves the per-component promoted
    /// types the seek entry keys on (each key column's own stored type, matching
    /// the foreign-key path's convention) and builds the probe.
    /// <see langword="false"/> means the caller has to fall back to the full
    /// scan — a key column has no storage slot, or a key component is NULL,
    /// which the seek's NULL-free buckets can't answer for a rule under which
    /// two NULLs collide.
    /// <para>
    /// Every other heap seeks, small ones included: a minimum-size gate was
    /// measured and dropped. It won nowhere — 500 keyed tables seeded 1 / 3 / 10
    /// / 50 rows each came out within noise either way — because building a
    /// bucket entry over a heap that small is nearly free, and it cost 26% at
    /// 200 rows per table and up to 1.9× per insert on a few-hundred-row narrow
    /// table, whose rows all still fit the page it exempted. It saved no memory
    /// either: a table big enough for its index to matter is past any such
    /// threshold by definition, so the gate only ever exempted indexes that were
    /// trivially small, while making enforcement allocate <i>more</i> (every
    /// scan comparison decodes a value).
    /// </para>
    /// </summary>
    private static bool TryPrepareKeySeek(
        HeapTable table, int[] storageOrdinals, SqlValue[] storedRowValues, out SqlType[] commons, out SqlValueKey probe)
    {
        (commons, probe) = ([], default);
        var types = new SqlType[storageOrdinals.Length];
        for (var i = 0; i < storageOrdinals.Length; i++)
        {
            if (storageOrdinals[i] < 0)
                return false;
            types[i] = table.StoredColumns[storageOrdinals[i]].Type;
        }

        if (!TryBuildSeekProbe(storedRowValues, storageOrdinals, types, out probe))
            return false;

        commons = types;
        return true;
    }

    /// <summary>
    /// Decodes a whole existing row image into full-ordinal order — the shape a
    /// filtered index's WHERE predicate evaluates against. Reuses
    /// <paramref name="buffer"/> across rows (allocated on first call), since
    /// the predicate reads each row's values before the next decode overwrites
    /// them. Columns with no storage slot (non-persisted computed) surface as
    /// typed NULLs.
    /// </summary>
    private static SqlValue[] DecodeFullRow(HeapTable table, ReadOnlySpan<byte> rowBytes, ref SqlValue[]? buffer)
    {
        buffer ??= new SqlValue[table.Columns.Length];
        for (var c = 0; c < table.Columns.Length; c++)
        {
            var storageOrdinal = table.StorageOrdinals[c];
            buffer[c] = storageOrdinal >= 0
                ? RowDecoder.DecodeColumn(table.StoredColumns, rowBytes, storageOrdinal, table.Heap)
                : SqlValue.Null(table.Columns[c].Type);
        }
        return buffer;
    }

    /// <summary>
    /// The full row with its <b>computed columns evaluated</b> — what a key or
    /// filter naming a non-persisted computed column has to be read from, since
    /// such a column occupies no storage slot and the plain decode leaves it
    /// NULL.
    /// </summary>
    private static SqlValue[] DecodeFullRowWithComputed(HeapTable table, ReadOnlySpan<byte> rowBytes, BatchContext batch, ref SqlValue[]? buffer)
    {
        var full = DecodeFullRow(table, rowBytes, ref buffer);
        EvaluateComputedColumns(table, full, batch);
        return full;
    }

    /// <summary>One key tuple, read by full ordinal off an evaluated full row.</summary>
    private static SqlValue[] ReadKeyByFullOrdinals(int[] fullOrdinals, SqlValue[] fullRow)
    {
        var key = new SqlValue[fullOrdinals.Length];
        for (var i = 0; i < fullOrdinals.Length; i++)
            key[i] = fullRow[fullOrdinals[i]];
        return key;
    }

    /// <summary>
    /// Every key tuple the table's live rows carry over <paramref name="fullOrdinals"/>,
    /// with the computed components evaluated — the existing-row side of a
    /// uniqueness check whose key no seek can reach.
    /// </summary>
    /// <remarks>
    /// Built once and probed per row rather than re-scanned per row: a key with
    /// a non-persisted computed component can't use the per-<c>Heap</c> seek
    /// cache (which indexes stored bytes), so without this a K-row statement
    /// would scan the whole table K times. <paramref name="excludedAddresses"/>
    /// drops the rows the statement is itself rewriting, whose new keys the
    /// caller compares among themselves.
    /// </remarks>
    private static ComputedKeySet BuildComputedKeySet(
        HeapTable table,
        int[] fullOrdinals,
        BooleanExpression? filter,
        BatchContext batch,
        HashSet<(int Page, int Slot)>? excludedAddresses)
    {
        var keys = new ComputedKeySet(Volatile.Read(ref table.KeysPutBack));
        SqlValue[]? buffer = null;
        foreach (var (page, slot, rowBytes) in table.Heap.EnumerateRowsWithAddress())
        {
            if (excludedAddresses is not null && excludedAddresses.Contains((page, slot)))
                continue;
            var full = DecodeFullRowWithComputed(table, rowBytes, batch, ref buffer);
            if (filter is not null && EvaluateIndexFilter(filter, table, full, batch) != true)
                continue;
            _ = keys.Keys.TryAdd(new SqlValueKey(ReadKeyByFullOrdinals(fullOrdinals, full)), (page, slot));
        }

        return keys;
    }

    /// <summary>
    /// Msg 3960 for a unique key no row carries that one did when a
    /// <c>SNAPSHOT</c> transaction's snapshot was taken, or since: the
    /// transaction still sees that row there, so the key isn't free to it
    /// (probed 2026-12-26 against SQL Server 2025). What has left its row is
    /// gathered once for the transaction and again as others' changes commit,
    /// by the key's own column array, <paramref name="key"/>.
    /// </summary>
    private static void RefuseKeyLeftSinceSnapshot(
        BatchContext batch, HeapTable table, int[] key, int[] storageOrdinals, SqlType[] commons, SqlValueKey probe, Func<byte[], BatchContext, SqlValueKey?>? readKey)
    {
        if (table.Heap.RowVersions.IsEmptyLockFree() || VersionStore.WriterSnapshotXid(batch, table) is null || batch.Connection.CurrentTransaction is not { } transaction)
            return;
        var checks = transaction.SnapshotKeyChecks ??= [];
        if (!checks.TryGetValue((table, key), out var check))
            checks[(table, key)] = check = SnapshotKeyCheck.For(batch, table, storageOrdinals, commons, readKey);
        check?.MeetDeparted(probe, batch, takesKey: true);
    }

    /// <summary>
    /// Whether a committed row — other than <paramref name="excluded"/>'s, and
    /// passing <paramref name="filter"/> — carries <paramref name="key"/> in
    /// the columns at <paramref name="fullOrdinals"/>, one of them computed and
    /// not stored: <see cref="KeyIsCarried"/> for a key no seek finds, by
    /// <paramref name="set"/>, which is built when null and again once another
    /// session's uncommitted write of the key has been waited out (probed
    /// 2026-12-26 against SQL Server 2025, which waits on it in X as on any).
    /// </summary>
    private static bool ComputedKeyIsCarried(
        BatchContext batch, HeapTable table, ref ComputedKeySet? set, int[] fullOrdinals, BooleanExpression? filter, HashSet<(int Page, int Slot)>? excluded, SqlValueKey key)
    {
        SqlValue[]? buffer = null;
        for (var reads = 1; ; reads++)
        {
            if ((!table.SupersededKeyImages.IsEmptyLockFree() && batch.AwaitSupersededRows(table, Carries, LockMode.Exclusive))
                || (set is not null && Volatile.Read(ref table.KeysPutBack) != set.KeysPutBack))
            {
                set = null;
            }
            set ??= BuildComputedKeySet(table, fullOrdinals, filter, batch, excluded);
            if (!set.Keys.TryGetValue(key, out var row))
            {
                // Taken away as the set was built, it would be missing there.
                if (reads == MaxTargetWalks || NothingTakenAway(table, set.KeysPutBack, Carries, batch))
                {
                    RefuseKeyLeftSinceSnapshot(batch, table, fullOrdinals, [], [], key, (image, by) =>
                    {
                        var full = DecodeFullRowWithComputed(table, image, by, ref buffer);
                        return filter is null || EvaluateIndexFilter(filter, table, full, by) == true ? new SqlValueKey(ReadKeyByFullOrdinals(fullOrdinals, full)) : null;
                    });
                    return false;
                }
            }
            else if (reads == MaxTargetWalks || Stands(row.Page, row.Slot))
            {
                return true;
            }
            set = null;
        }

        bool Carries(byte[] image)
        {
            var full = DecodeFullRowWithComputed(table, image, batch, ref buffer);
            return (filter is null || EvaluateIndexFilter(filter, table, full, batch) == true) && new SqlValueKey(ReadKeyByFullOrdinals(fullOrdinals, full)).Equals(key);
        }

        // Whether the row still carries the key and nobody is writing it; false
        // once its writer was waited out, or when it doesn't.
        bool Stands(int page, int slot) =>
            !batch.AwaitKeyHolderAt(table, page, slot) && table.Heap.ReadLiveRow(page, slot) is { } image && Carries(image);
    }

    /// <summary>
    /// Whether the statement may add a row carrying <paramref name="key"/> in
    /// one unique key, <paramref name="unique"/>, whose columns include a
    /// non-persisted computed column. Asked of a statement-scoped set, built on
    /// first use and then extended with each row the statement puts in
    /// (<see cref="NoteComputedKeys"/>), so the rows a multi-row INSERT adds
    /// collide with each other exactly as they would with rows already on disk.
    /// </summary>
    private static bool AdmitsComputedKey(HeapTable table, object unique, int[] fullOrdinals, BooleanExpression? filter, BatchContext batch, SqlValueKey key)
    {
        var cache = batch.CurrentStatement.ComputedUniqueKeys ??= new Dictionary<object, ComputedKeySet>(ReferenceEqualityComparer.Instance);
        _ = cache.TryGetValue(unique, out var set);
        var carried = ComputedKeyIsCarried(batch, table, ref set, fullOrdinals, filter, excluded: null, key);
        cache[unique] = set!;
        return !carried;
    }

    /// <summary>
    /// Adds the row put in at <paramref name="address"/> to the sets
    /// <see cref="AdmitsComputedKey"/> asks. Not sooner: a row one key admits
    /// another may drop, its key then free for the next.
    /// </summary>
    private static void NoteComputedKeys(BatchContext batch, HeapTable table, SqlValue[] rowValues, (int Page, int Slot) address)
    {
        if (batch.CurrentStatement.ComputedUniqueKeys is not { Count: not 0 } cache)
            return;
        foreach (var constraint in table.KeyConstraints)
        {
            if (cache.TryGetValue(constraint, out var set))
                set.Keys[new SqlValueKey(ReadKeyByFullOrdinals(constraint.FullOrdinals, rowValues))] = address;
        }
        foreach (var index in table.Indexes)
        {
            if (cache.TryGetValue(index, out var set) && (index.Filter is null || EvaluateIndexFilter(index.Filter, table, rowValues, batch) == true))
                set.Keys[new SqlValueKey(ReadKeyByFullOrdinals(index.KeyFullOrdinals, rowValues))] = address;
        }
    }

    /// <summary>
    /// The key-constraint half of <see cref="EnforceRowKeys"/>: finds a row
    /// whose key tuple equals the new row's, noting Msg 2627 with the
    /// offending constraint's name in <paramref name="checks"/>. Skips when
    /// the table has no PK/UNIQUE constraints. Each constraint either seeks the shared per-<c>Heap</c>
    /// cache — whose candidates come back verified against live bytes, so a hit
    /// <i>is</i> the duplicate — or, when <see cref="TryPrepareKeySeek"/>
    /// declines, joins the scan pass below.
    /// SqlValue equality handles SQL Server's NULLs-equal-for-UNIQUE
    /// rule (two NULLs collide; one NULL and one non-NULL don't), and the seek's
    /// key equality is the same comparison per component — including the
    /// collation-aware, ANSI-padded string path of
    /// <see cref="SqlValue.Equals(SqlValue)"/>, which
    /// <see cref="SqlValue.GetHashCode"/> is built to agree with so a
    /// case-insensitive duplicate lands in the bucket its collision needs.
    /// <paramref name="storedRowValues"/> is the row's values in
    /// storage-ordinal order (the output of <see cref="ProjectStoredValues"/>);
    /// the scan decodes existing rows one key column at a time so we don't pay
    /// the cost of materializing whole rows for tables that have just a small
    /// composite key. <paramref name="dropping"/> picks the keys whose duplicates
    /// are dropped (<see cref="DropsDuplicates(KeyConstraint)"/>), or the others.
    /// </summary>
    private static void EnforceKeyConstraints(HeapTable destinationTable, SqlValue[] rowValues, SqlValue[] storedRowValues, BatchContext batch, ref RowKeyChecks checks, bool dropping)
    {
        if (destinationTable.KeysMayExceedLimit)
            EnforceIndexKeyLength(destinationTable, rowValues);
        if (destinationTable.KeyConstraints.IsEmpty)
            return;

        List<KeyConstraint>? scanned = null;
        foreach (var constraint in destinationTable.KeyConstraints)
        {
            // ALTER INDEX … DISABLE takes the backing index out of service, and
            // while it's out the constraint isn't enforced (probe-confirmed).
            if (constraint.IsDisabled || DropsDuplicates(constraint) != dropping || checks.Settles(constraint.IndexId, constraint.IgnoreDupKey))
                continue;
            // A UNIQUE constraint over a non-persisted computed column probes
            // the statement's key set — see the unique-index path for why.
            if (!constraint.KeysAreStored)
            {
                if (!AdmitsComputedKey(destinationTable, constraint, constraint.FullOrdinals, filter: null, batch, new SqlValueKey(ReadKeyByFullOrdinals(constraint.FullOrdinals, rowValues))))
                    checks.Note(destinationTable, constraint, constraint.IgnoreDupKey ? null : KeyConstraintViolationOnComputedKey(destinationTable, constraint, rowValues));
                continue;
            }
            if (!TryPrepareKeySeek(destinationTable, constraint.StorageOrdinals, storedRowValues, out var commons, out var probe))
            {
                (scanned ??= []).Add(constraint);
                continue;
            }
            if (dropping)
                batch.LockIgnoreDupKeyProbe(destinationTable, constraint, probe);
            if (KeyIsCarried(batch, destinationTable, constraint.StorageOrdinals, commons, probe, dropping ? LockMode.Update : LockMode.Exclusive))
            {
                checks.Note(destinationTable, constraint, constraint.IgnoreDupKey ? null : KeyConstraintViolation(destinationTable, constraint, storedRowValues));
            }
        }

        // The scan reports the first constraint it meets a duplicate for; each
        // one it reports is set aside and the scan repeats for the rest, since
        // a later one may outrank it.
        while (scanned is { Count: > 0 })
        {
            for (var i = scanned.Count - 1; i >= 0; i--)
            {
                if (checks.Settles(scanned[i].IndexId, scanned[i].IgnoreDupKey))
                    scanned.RemoveAt(i);
            }
            if (scanned.Count == 0 || ScanForDuplicateKey(destinationTable, scanned, storedRowValues, batch) is not { } violated)
                break;
            checks.Note(destinationTable, violated, violated.IgnoreDupKey ? null : KeyConstraintViolation(destinationTable, violated, storedRowValues));
            _ = scanned.Remove(violated);
        }
    }

    /// <summary>
    /// The scan a key-constraint check falls back to when its key can't be
    /// seeked (see <see cref="TryPrepareKeySeek"/>): the first of
    /// <paramref name="constraints"/> a live row already carries
    /// <paramref name="storedRowValues"/>'s key for, in one pass over the
    /// heap. A row carrying it under another session's uncommitted write is
    /// waited out as the seek path waits, one it was taken from as much, and
    /// the scan starts over.
    /// </summary>
    private static KeyConstraint? ScanForDuplicateKey(HeapTable table, List<KeyConstraint> constraints, SqlValue[] storedRowValues, BatchContext batch)
    {
        for (var reads = 1; ; reads++)
        {
            var putBack = Volatile.Read(ref table.KeysPutBack);
            var waited = false;
            foreach (var (page, slot, rowBytes) in table.Heap.EnumerateRowsWithAddress())
            {
                foreach (var constraint in constraints)
                {
                    if (!RowCarriesKey(table, rowBytes, constraint.StorageOrdinals, storedRowValues))
                        continue;
                    if (!batch.AwaitKeyHolderAt(table, page, slot))
                        return constraint;
                    waited = true;
                    break;
                }
                if (waited)
                    break;
            }
            if (!waited && (reads == MaxTargetWalks || NothingTakenAway(table, putBack, image => constraints.Exists(constraint => RowCarriesKey(table, image, constraint.StorageOrdinals, storedRowValues)), batch)))
                return null;
        }
    }

    /// <summary>
    /// <see cref="ScanForDuplicateKey"/> for one key: whether a live row
    /// other than <paramref name="excluded"/> carries it and passes
    /// <paramref name="filter"/>.
    /// </summary>
    private static bool ScanFindsKey(HeapTable table, int[] storageOrdinals, SqlValue[] storedRowValues, BooleanExpression? filter, HashSet<(int, int)>? excluded, BatchContext batch)
    {
        SqlValue[]? existingRowValues = null;
        for (var reads = 1; ; reads++)
        {
            var putBack = Volatile.Read(ref table.KeysPutBack);
            var waited = false;
            foreach (var (page, slot, rowBytes) in table.Heap.EnumerateRowsWithAddress())
            {
                if (excluded?.Contains((page, slot)) == true
                    || (filter is not null && EvaluateIndexFilter(filter, table, DecodeFullRow(table, rowBytes, ref existingRowValues), batch) != true)
                    || !RowCarriesKey(table, rowBytes, storageOrdinals, storedRowValues))
                {
                    continue;
                }
                if (!batch.AwaitKeyHolderAt(table, page, slot))
                    return true;
                waited = true;
                break;
            }
            if (!waited && (reads == MaxTargetWalks || NothingTakenAway(table, putBack, Carried, batch)))
                return false;
        }

        bool Carried(byte[] image) =>
            RowCarriesKey(table, image, storageOrdinals, storedRowValues)
            && (filter is null || EvaluateIndexFilter(filter, table, DecodeFullRow(table, image, ref existingRowValues), batch) == true);
    }

    // KeyIsGone for a key the scan looked for, its writers waited out in X.
    private static bool NothingTakenAway(HeapTable table, long putBack, Func<byte[], bool> carried, BatchContext batch) =>
        (table.SupersededKeyImages.IsEmptyLockFree() || !batch.AwaitSupersededRows(table, carried, LockMode.Exclusive))
        && Volatile.Read(ref table.KeysPutBack) == putBack;

    // The scan's comparison: SqlValue equality per key column, two NULLs equal.
    private static bool RowCarriesKey(HeapTable table, byte[] rowBytes, int[] storageOrdinals, SqlValue[] storedRowValues)
    {
        foreach (var ordinal in storageOrdinals)
        {
            if (!RowDecoder.DecodeColumn(table.StoredColumns, rowBytes, ordinal, table.Heap).Equals(storedRowValues[ordinal]))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Inserts a row an INSERT or bulk load checked, checking its keys again
    /// whenever <paramref name="guard"/> finds another session wrote one of
    /// them since (see <see cref="UniqueKeyWriteGuard"/>); false when that
    /// second check drops the row under <c>IGNORE_DUP_KEY</c>.
    /// </summary>
    private static bool InsertCheckedRow(BatchContext batch, HeapTable table, SqlValue[] rowValues, SqlValue[] storedValues, ReadOnlySpan<byte> image, UndoLog? undoLog, UniqueKeyWriteGuard? guard)
    {
        (int PageIndex, int SlotIndex) address;
        while ((address = InsertRow(batch, table, image, undoLog, guard: guard, storedValues: storedValues)).PageIndex < 0)
        {
            _ = guard!.Restart();
            ForgetComputedKeySets(batch, table);
            RowKeyVerdict verdict;
            try
            {
                verdict = EnforceRowKeys(table, rowValues, storedValues, batch);
            }
            catch
            {
                table.Heap.FreeUnwritten(image);
                throw;
            }
            if (verdict == RowKeyVerdict.SkipDuplicate)
            {
                table.Heap.FreeUnwritten(image);
                return false;
            }
        }
        NoteComputedKeys(batch, table, rowValues, address);
        return true;
    }

    /// <summary>
    /// Drops the key sets this statement built for <paramref name="table"/>'s
    /// non-persisted computed keys (<see cref="AdmitsComputedKey"/>): they miss
    /// rows another session wrote since, and a row checked again is already
    /// in them.
    /// </summary>
    private static void ForgetComputedKeySets(BatchContext batch, HeapTable table)
    {
        if (batch.CurrentStatement.ComputedUniqueKeys is not { } cache)
            return;
        foreach (var constraint in table.KeyConstraints)
            _ = cache.Remove(constraint);
        foreach (var index in table.Indexes)
            _ = cache.Remove(index);
    }

    /// <summary>
    /// Before a uniqueness check decides, waits out every other session's
    /// uncommitted write that decides it: a live row carrying the key that
    /// another transaction inserted or rewrote, and a row carrying it that
    /// another transaction deleted or re-keyed. Real waits on the key's lock
    /// in both cases, so a duplicate is only reported against a committed row
    /// and a key freed by an uncommitted delete isn't reused before that
    /// delete settles (probed 2026-09-26 against SQL Server 2025). A
    /// uniqueness check waits in X, as real's second writer of a key requests
    /// X on it, and a foreign key's check in S (probed 2026-10-01).
    /// </summary>
    private static void AwaitUncommittedKeyWriters(BatchContext batch, HeapTable table, int[] storageOrdinals, SqlType[] commons, SqlValueKey probe, LockMode mode = LockMode.Exclusive)
    {
        if (batch.IsSkipping)
            return;
        // Real waits on the key's lock in the unique index that holds it,
        // which is where the lock DMVs report the wait.
        var reportedKey = IsUniqueKeyTuple(table, storageOrdinals);
        try
        {
            _ = batch.AwaitSupersededKeyHolders(table, storageOrdinals, commons, probe, mode, reportedKey);
            _ = batch.AwaitLiveKeyHolders(table, storageOrdinals, commons, probe, mode, reportedKey);
        }
        catch (SimulatedSqlException timeout) when (timeout.Number == 1222 && mode == LockMode.Exclusive)
        {
            // Real's uniqueness check reports its timeout at state 47
            // (probed 2026-10-03 against SQL Server 2025).
            throw SimulatedSqlException.LockRequestTimeOutExceeded(47);
        }
    }

    /// <summary>
    /// Whether a committed row — other than <paramref name="excluded"/>'s, and
    /// passing <paramref name="filter"/> — carries <paramref name="probe"/>.
    /// </summary>
    private static bool KeyIsCarried(
        BatchContext batch, HeapTable table, int[] storageOrdinals, SqlType[] commons, SqlValueKey probe, LockMode mode = LockMode.Exclusive,
        BooleanExpression? filter = null, HashSet<(int, int)>? excluded = null)
    {
        if (FindCarrier(batch, table, storageOrdinals, commons, probe, mode, filter, excluded) is not null)
            return true;
        RefuseKeyLeftSinceSnapshot(batch, table, storageOrdinals, storageOrdinals, commons, probe, filter is null ? null : (image, by) =>
            EvaluateIndexFilter(filter, table, image, by) == true
                && HeapSeekCache.TryComputeKey(image, storageOrdinals, commons, table.StoredColumns, table.Heap, out var key) ? key : null);
        return false;
    }

    /// <summary>
    /// <see cref="KeyIsCarried"/>, answering the row. One another session wrote
    /// there since the check waited (<see cref="AwaitUncommittedKeyWriters"/>)
    /// is found too, and may yet go with that session's rollback, and one it
    /// took away may yet come back, so either answer counts only once nobody's
    /// uncommitted write stands on it: the row found read again as it was, its
    /// writer waited out, or none found, no delete of the key in flight
    /// (<see cref="KeyIsGone"/>). What others write beside the key is no reason
    /// to read it again.
    /// </summary>
    private static ((int Page, int Slot) Address, byte[] Bytes)? FindCarrier(
        BatchContext batch, HeapTable table, int[] storageOrdinals, SqlType[] commons, SqlValueKey probe, LockMode mode = LockMode.Exclusive,
        BooleanExpression? filter = null, HashSet<(int, int)>? excluded = null)
    {
        AwaitUncommittedKeyWriters(batch, table, storageOrdinals, commons, probe, mode);
        for (var reads = 1; ; reads++)
        {
            var putBack = Volatile.Read(ref table.KeysPutBack);
            var found = Find();
            if (reads == MaxTargetWalks || (found is { } row ? Stands(row.Address, row.Bytes) : KeyIsGone(batch, table, storageOrdinals, commons, probe, mode, putBack)))
                return found;
        }

        ((int Page, int Slot) Address, byte[] Bytes)? Find()
        {
            SqlValue[]? values = null;
            foreach (var (page, slot, bytes) in HeapSeekCache.For(table.Heap).MatchingRows(table.Heap, table.StoredColumns, storageOrdinals, commons, probe))
            {
                if (excluded?.Contains((page, slot)) != true
                    && (filter is null || EvaluateIndexFilter(filter, table, DecodeFullRow(table, bytes, ref values), batch) == true))
                {
                    return ((page, slot), bytes);
                }
            }
            return null;
        }

        bool Stands((int Page, int Slot) address, byte[] bytes)
        {
            try
            {
                return (batch.IsSkipping || !batch.AwaitLiveKeyHolder(table, address, storageOrdinals, probe, mode, IsUniqueKeyTuple(table, storageOrdinals)))
                    && table.Heap.ReadLiveRow(address.Page, address.Slot) is { } now && now.AsSpan().SequenceEqual(bytes);
            }
            catch (SimulatedSqlException timeout) when (timeout.Number == 1222 && mode == LockMode.Exclusive)
            {
                throw SimulatedSqlException.LockRequestTimeOutExceeded(47);
            }
        }
    }

    /// <summary>
    /// Whether <paramref name="probe"/>, which a read of <paramref name="table"/>
    /// found on no row, or on all the rows that have it, isn't on one the read
    /// missed: no other session has taken it off a row and not committed, each
    /// that had being waited out, and none has been put back since
    /// <paramref name="putBack"/>, <see cref="HeapTable.KeysPutBack"/> as of
    /// ahead of the read.
    /// </summary>
    private static bool KeyIsGone(BatchContext batch, HeapTable table, int[] storageOrdinals, SqlType[] commons, SqlValueKey probe, LockMode mode, long putBack)
    {
        try
        {
            return (batch.IsSkipping || !batch.AwaitSupersededKeyHolders(table, storageOrdinals, commons, probe, mode, IsUniqueKeyTuple(table, storageOrdinals)))
                && Volatile.Read(ref table.KeysPutBack) == putBack;
        }
        catch (SimulatedSqlException timeout) when (timeout.Number == 1222 && mode == LockMode.Exclusive)
        {
            throw SimulatedSqlException.LockRequestTimeOutExceeded(47);
        }
    }

    // Whether storageOrdinals are exactly the key of one of the table's
    // PRIMARY KEY / UNIQUE constraints or unique indexes.
    private static bool IsUniqueKeyTuple(HeapTable table, int[] storageOrdinals)
    {
        foreach (var constraint in table.KeyConstraints)
        {
            if (constraint.StorageOrdinals.AsSpan().SequenceEqual(storageOrdinals))
                return true;
        }
        foreach (var index in table.Indexes)
        {
            if (index.IsUnique && index.KeyStorageOrdinals.AsSpan().SequenceEqual(storageOrdinals))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The table a duplicate-key message names: schema-qualified, a temp
    /// table or table variable under <c>dbo</c> (probed 2026-09-26 against SQL
    /// Server 2025: a key on <c>s.p</c> names <c>s.p</c>). A memory-optimized
    /// table is named alone (probed 2026-10-02).
    /// </summary>
    internal static string QualifiedForViolation(HeapTable table) =>
        table is { IsMemoryOptimized: true, IsTableVariable: false } ? table.Name
        : table.OwningDatabase is { } database && SchemaQualifyTableName(table, database) is var qualified && qualified.Contains('.', StringComparison.Ordinal)
            ? qualified
            : $"{Database.DefaultSchemaName}.{table.Name}";

    /// <summary>Msg 2627 for <paramref name="constraint"/>, rendering the
    /// offending key tuple the way SQL Server does. Shared by the INSERT and
    /// UPDATE enforcement paths.</summary>
    private static SimulatedSqlException KeyConstraintViolation(HeapTable table, KeyConstraint constraint, SqlValue[] storedValues)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < constraint.StorageOrdinals.Length; i++)
        {
            if (i > 0)
                _ = sb.Append(", ");
            _ = sb.Append(FormatKeyValue(storedValues[constraint.StorageOrdinals[i]]));
        }
        return SimulatedSqlException.ViolationOfKeyConstraint(constraint.ViolationKindWord, constraint.Name, QualifiedForViolation(table), sb.ToString());
    }

    /// <summary>
    /// Msg 2627 / Msg 2601 rendered from a full row rather than a stored one —
    /// the shape a key naming a non-persisted computed column needs, since that
    /// column's value exists only on the evaluated full row.
    /// </summary>
    private static SimulatedSqlException KeyConstraintViolationOnComputedKey(HeapTable table, KeyConstraint constraint, SqlValue[] fullRow)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < constraint.FullOrdinals.Length; i++)
        {
            if (i > 0)
                _ = sb.Append(", ");
            _ = sb.Append(FormatKeyValue(fullRow[constraint.FullOrdinals[i]]));
        }
        return SimulatedSqlException.ViolationOfKeyConstraint(constraint.ViolationKindWord, constraint.Name, QualifiedForViolation(table), sb.ToString());
    }

    /// <inheritdoc cref="KeyConstraintViolationOnComputedKey"/>
    private static SimulatedSqlException UniqueIndexViolationOnComputedKey(Storage.Index index, string qualifiedTableName, SqlValue[] fullRow) =>
        SimulatedSqlException.ViolationOfUniqueIndex(index.Name, qualifiedTableName, FormatIndexKeyValues(ReadKeyByFullOrdinals(index.KeyFullOrdinals, fullRow)));

    /// <summary>Msg 2601 for <paramref name="index"/>. Shared by the INSERT and
    /// UPDATE enforcement paths.</summary>
    private static SimulatedSqlException UniqueIndexViolation(Storage.Index index, string qualifiedTableName, SqlValue[] storedValues)
    {
        var key = new SqlValue[index.KeyStorageOrdinals.Length];
        for (var i = 0; i < key.Length; i++)
            key[i] = storedValues[index.KeyStorageOrdinals[i]];
        return SimulatedSqlException.ViolationOfUniqueIndex(index.Name, qualifiedTableName, FormatIndexKeyValues(key));
    }

    /// <summary>
    /// The unique-index half of <see cref="EnforceRowKeys"/>: walks
    /// <see cref="HeapTable.Indexes"/> for every UNIQUE entry and notes
    /// Msg 2601 in <paramref name="checks"/> for a key-tuple collision against
    /// existing rows. When an index has a <c>Index.Filter</c>, only rows for
    /// which the filter evaluates true on both sides participate in the
    /// uniqueness check (filtered-unique-index semantic) — the seek narrows the
    /// candidates by key and the filter is then evaluated on each candidate's
    /// own decoded row, so a filtered index seeks like any other. Mirrors
    /// <see cref="EnforceKeyConstraints"/>'s seek-or-scan shape; called
    /// alongside it after a successful row build.
    /// </summary>
    private static void EnforceUniqueIndexes(HeapTable destinationTable, SqlValue[] rowValues, SqlValue[] storedRowValues, BatchContext batch, ref RowKeyChecks checks, bool dropping)
    {
        if (destinationTable.Indexes.IsEmpty)
            return;

        var hasUnique = false;
        foreach (var ix in destinationTable.Indexes)
        {
            if (ix.IsUnique && !ix.IsDisabled)
            {
                hasUnique = true;
                break;
            }
        }
        if (!hasUnique)
            return;

        var qualifiedTableName = QualifiedForViolation(destinationTable);

        foreach (var index in destinationTable.Indexes)
        {
            if (!index.IsUnique || index.IsDisabled || DropsDuplicates(index) != dropping || checks.Settles(index.IndexId, index.IgnoreDupKey))
                continue;
            if (index.Filter is not null && Simulation.EvaluateIndexFilter(index.Filter, destinationTable, rowValues, batch) != true)
                continue;

            // A key naming a non-persisted computed column can't be seeked, so
            // it probes the statement's own key set instead — built from one
            // scan and extended with each admitted row.
            if (!index.KeysAreStored)
            {
                var fullOrdinals = index.KeyFullOrdinals;
                if (!AdmitsComputedKey(destinationTable, index, fullOrdinals, index.Filter, batch, new SqlValueKey(ReadKeyByFullOrdinals(fullOrdinals, rowValues))))
                    checks.Note(destinationTable, index, index.IgnoreDupKey ? null : UniqueIndexViolationOnComputedKey(index, qualifiedTableName, rowValues));
                continue;
            }

            if (TryPrepareKeySeek(destinationTable, index.KeyStorageOrdinals, storedRowValues, out var commons, out var probe))
            {
                if (dropping)
                    batch.LockIgnoreDupKeyProbe(destinationTable, index, probe);
                if (KeyIsCarried(batch, destinationTable, index.KeyStorageOrdinals, commons, probe, dropping ? LockMode.Update : LockMode.Exclusive, filter: index.Filter))
                    checks.Note(destinationTable, index, index.IgnoreDupKey ? null : UniqueIndexViolation(index, qualifiedTableName, storedRowValues));
                continue;
            }

            if (ScanFindsKey(destinationTable, index.KeyStorageOrdinals, storedRowValues, index.Filter, excluded: null, batch))
            {
                checks.Note(destinationTable, index, index.IgnoreDupKey ? null : UniqueIndexViolation(index, qualifiedTableName, storedRowValues));
            }
        }
    }

    /// <summary>
    /// Renders a key-tuple slot the way SQL Server's Msg 2627 / 2601 do.
    /// Probed against SQL Server 2025 across every key-eligible type
    /// (2026-08-08), which settles it into three rules rather than a per-type
    /// table:
    /// <list type="bullet">
    /// <item>NULL is <c>&lt;NULL&gt;</c>.</item>
    /// <item>A string is its raw text — no quotes, and <c>char</c>'s padding
    /// kept (<c>ab   </c> for a <c>char(5)</c>).</item>
    /// <item>The opaque-identifier family is <b>lower case</b>: a
    /// <c>uniqueidentifier</c>, and <c>0x</c>-prefixed hex for the binary types
    /// and <c>hierarchyid</c> (which reports its OrdPath bytes, not its path
    /// text). Both diverge from their own conversions, which are upper case —
    /// <c>CAST(&lt;guid&gt; AS varchar)</c> and <c>CONVERT(varchar, &lt;bin&gt;, 1)</c>
    /// each render upper case on real.</item>
    /// <item>Everything else is the ordinary implicit string conversion, which
    /// is exactly what <c>CAST(&lt;value&gt; AS varchar)</c> produces — so
    /// <c>datetime</c> / <c>smalldatetime</c> take style 0's
    /// <c>Aug  8 2026  1:02AM</c> rather than an ISO layout, <c>datetime2(n)</c>
    /// / <c>time(n)</c> / <c>datetimeoffset(n)</c> trim to their declared
    /// precision, <c>money</c> keeps two decimals rather than four, and
    /// <c>float</c> takes style 0.</item>
    /// </list>
    /// A <c>sql_variant</c> unwraps and its inner value takes the same rules.
    /// </summary>
    private static string FormatKeyValue(SqlValue value) =>
        value.IsNull ? "<NULL>"
        : value.Type.Category == SqlTypeCategory.String ? value.AsString
        : value.Type switch
        {
            SqlVariantSqlType => FormatKeyValue(value.AsVariantInner),
            _ when value.Type == SqlType.UniqueIdentifier => value.AsGuid.ToString("D", CultureInfo.InvariantCulture),
            _ when value.Type == SqlType.HierarchyId => $"0x{Convert.ToHexStringLower(value.AsHierarchyIdBytes)}",
            // A CLR type's serialized bytes, in upper case (probed 2026-09-28).
            ClrUdtSqlType => $"0x{Convert.ToHexString(value.AsClrUdtBytes)}",
            VarbinarySqlType or BinarySqlType or ImageSqlType or RowVersionSqlType =>
                $"0x{Convert.ToHexStringLower(value.AsBytes)}",
            _ => value.CoerceTo(SqlType.NVarchar).AsString,
        };
}
