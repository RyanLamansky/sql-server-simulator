using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>COL_NAME(table_id, col_id)</c>: returns the name of the
/// column at the given 1-based position in the table identified by
/// <c>table_id</c>. NULL on either argument or unknown id returns NULL.
/// Sibling of <see cref="ObjectName"/> for column-level metadata.
/// </summary>
internal sealed class ColName : Expression
{
    private readonly Expression tableIdArg;
    private readonly Expression colIdArg;

    public ColName(ParserContext context)
    {
        this.tableIdArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.colIdArg = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var tableIdValue = this.tableIdArg.Run(runtime);
        var colIdValue = this.colIdArg.Run(runtime);
        if (tableIdValue.IsNull || colIdValue.IsNull)
            return SqlValue.Null(MetadataNameType(runtime.Batch));
        var tableId = ScalarArguments.CoerceToInt(tableIdValue);
        var colId = ScalarArguments.CoerceToInt(colIdValue);
        // Any object with columns answers, by the stable column_id a dropped
        // column leaves a hole in (probed 2026-09-26 against SQL Server 2025).
        var columns = ColumnProperty.ColumnsOf(runtime.Batch, runtime.Batch.CurrentDatabase, tableId);
        for (var i = 0; i < columns?.Length; i++)
        {
            if ((columns[i].ColumnId == 0 ? i + 1 : columns[i].ColumnId) == colId)
                return SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), columns[i].Name);
        }
        return SqlValue.Null(MetadataNameType(runtime.Batch));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.tableIdArg, SqlType.Int32, batch, resolveColumnType);
        _ = AssignmentRules.ArgumentType(this.colIdArg, SqlType.Int32, batch, resolveColumnType);
        return MetadataNameType(batch);
    }

    internal override string DebugDisplay() => $"COL_NAME({this.tableIdArg.DebugDisplay()}, {this.colIdArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.tableIdArg).Child(this.colIdArg);
}

/// <summary>
/// SQL <c>COL_LENGTH(table, col)</c>: returns the declared
/// storage length (in bytes) of the named column — the
/// <c>sys.columns.max_length</c> value. Routes through
/// <see cref="ObjectId"/>-style name resolution (1- or 2-part dotted
/// form). NULL on either argument or unknown column returns NULL.
/// Result type is <see cref="SqlType.SmallInt"/>.
/// </summary>
internal sealed class ColLength : Expression
{
    private readonly Expression tableNameArg;
    private readonly Expression colNameArg;

    public ColLength(ParserContext context)
    {
        this.tableNameArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ',' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
        this.colNameArg = Parse(context.MoveNextRequiredReturnSelf());
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var tn = this.tableNameArg.Run(runtime);
        var cn = this.colNameArg.Run(runtime);
        // A synonym answers NULL (probed 2026-12-27 against SQL Server 2025),
        // and a temp table's bare name outside tempdb.
        if (tn.IsNull || cn.IsNull || !ObjectId.TryParseObjectName(tn.CoerceTo(SqlType.NVarchar).AsString, out var multiPart)
            || runtime.Batch.TryResolveSynonym(multiPart, out _)
            || ObjectId.NamesTempTableElsewhere(multiPart, runtime.Batch))
        {
            return SqlValue.Null(SqlType.SmallInt);
        }
        var colNameStr = cn.CoerceTo(SqlType.NVarchar).AsString;
        // A catalog view answers too — `COL_LENGTH('sys.objects', 'name')` is
        // 256 (probe-confirmed 2026-09-23) — and so does any other object with
        // columns, a view or a table-valued function (probed 2026-10-02).
        HeapColumn[]? columns;
        Collation? names = null;
        if (runtime.Batch.TryResolveTable(multiPart, out var table))
        {
            // A table the principal can't see answers NULL, as OBJECT_ID does
            // (probed 2026-10-04 against SQL Server 2025).
            var tableDatabase = runtime.Batch.DatabaseFor(table);
            if (table.Name is not ['#', ..] && !table.IsTableVariable
                && PermissionEnforcement.TryMetadataVisibilityPrincipal(runtime.Batch, tableDatabase, out var filter) && filter is int principalId
                && !PermissionChecker.CanViewMetadata(tableDatabase, principalId, table.ObjectId, table.SchemaId, ServerLoginRights.For(runtime.Batch.Connection)))
            {
                return SqlValue.Null(SqlType.SmallInt);
            }
            (columns, names) = (table.Columns, table.CaseSensitiveNames);
        }
        else if (runtime.Batch.TryResolveCatalogView(multiPart, out var view, out _))
        {
            columns = view.Columns;
        }
        else if (runtime.Batch.TryResolveCallerSchema(multiPart, out var schema) && schema.TryFindInSharedNamespace(multiPart.Leaf, out var other))
        {
            (columns, names) = (ColumnProperty.ColumnsOf(runtime.Batch, schema.Database, other.ObjectId), schema.Database.CaseSensitiveNames);
        }
        else
        {
            return SqlValue.Null(SqlType.SmallInt);
        }
        foreach (var col in columns ?? [])
        {
            // The width sys.columns.max_length reports, an encrypted column's
            // its ciphertext's (probed 2026-12-28 against SQL Server 2025).
            if (MultiPartName.Same(names, col.Name, colNameStr))
                return SqlValue.FromInt16(col.Type is EncryptedSqlType encrypted ? (short)encrypted.CipherLength : BuiltInResources.GetSysColumnMetadata(col).MaxLength);
        }
        return SqlValue.Null(SqlType.SmallInt);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.tableNameArg, SqlType.NVarchar, batch, resolveColumnType);
        _ = AssignmentRules.ArgumentType(this.colNameArg, SqlType.NVarchar, batch, resolveColumnType);
        return SqlType.SmallInt;
    }

    internal override string DebugDisplay() => $"COL_LENGTH({this.tableNameArg.DebugDisplay()}, {this.colNameArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.tableNameArg).Child(this.colNameArg);
}
