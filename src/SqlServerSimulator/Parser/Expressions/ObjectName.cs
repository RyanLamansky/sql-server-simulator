using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>OBJECT_NAME(object_id [, database_id])</c>: returns the leaf
/// name of the object with the given <c>object_id</c>, or NULL when not
/// found. Walks <see cref="Database.Schemas"/> → <see cref="Schema.SchemaObjects"/>
/// (the shared object-name namespace: tables / views / functions /
/// procedures / sequences / triggers) plus <see cref="Schema.TableTypes"/>,
/// then the constraint objects hanging off a table (see
/// <see cref="ConstraintLookup"/>).
/// Probe-confirmed against SQL Server 2025 (2026-05-23): the
/// <c>database_id</c> argument is load-bearing — without it the lookup is
/// scoped to the connection's current database; with it the lookup is
/// scoped to the named database (NULL / unknown / out-of-range id →
/// NULL). NULL <c>object_id</c> returns NULL; missing / negative id
/// returns NULL; result type is <see cref="Expression.MetadataNameType"/>.
/// Database-id allocation matches <see cref="DbId"/>'s
/// alphabetical-position scheme.
/// </summary>
internal sealed class ObjectName : Expression
{
    private readonly Expression idArg;
    private readonly Expression? dbIdArg;

    public ObjectName(ParserContext context)
    {
        this.idArg = Parse(context);
        if (context.Token is Tokens.Operator { Character: ',' })
        {
            this.dbIdArg = Parse(context.MoveNextRequiredReturnSelf());
            if (context.Token is Tokens.Operator { Character: ',' })
                throw SimulatedSqlException.FunctionRequiresNArguments("object_name", 2);
        }
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var idValue = this.idArg.Run(runtime);
        if (idValue.IsNull)
            return SqlValue.Null(MetadataNameType(runtime.Batch));
        var id = ScalarArguments.CoerceToInt(idValue);

        Database? targetDb;
        if (this.dbIdArg is null)
        {
            targetDb = runtime.Batch.CurrentDatabase;
        }
        else
        {
            var dbIdValue = this.dbIdArg.Run(runtime);
            if (dbIdValue.IsNull)
                return SqlValue.Null(MetadataNameType(runtime.Batch));
            var dbIdInt = ScalarArguments.CoerceToInt(dbIdValue);
            targetDb = DbId.DatabaseWithId(runtime.Batch.Connection.Simulation, dbIdInt);
            if (targetDb is null)
                return SqlValue.Null(MetadataNameType(runtime.Batch));
        }

        // A restricted principal gets NULL for an id it can't view metadata for
        // (probe-confirmed), matching sys.objects hiding. The question is asked
        // in the database the id belongs to — the explicit database_id
        // argument's, when one was given — so a login restricted there sees only
        // what that database reveals to it. Unlike OBJECT_ID's three-part name,
        // the id form never raises: a database the login has no user in simply
        // reveals nothing and the answer is NULL (probe-confirmed).
        if (!PermissionEnforcement.TryMetadataVisibilityPrincipal(runtime.Batch, targetDb, out var principalId))
            return SqlValue.Null(MetadataNameType(runtime.Batch));
        if (ObjectIdIndex.TryFindSchemaObject(runtime.Batch, targetDb, id, out var obj, out _))
        {
            var (governObjectId, governSchemaId) = obj is Trigger trigger
                ? (trigger.Parent.ObjectId, trigger.Parent.SchemaId)
                : (obj.ObjectId, obj.SchemaId);
            return principalId is { } filter && !PermissionChecker.CanViewMetadata(targetDb, filter, governObjectId, governSchemaId, ServerLoginRights.For(runtime.Batch.Connection))
                ? SqlValue.Null(MetadataNameType(runtime.Batch))
                : SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), obj.Name);
        }
        // A table type's id is its backing type table's, which answers under
        // the name sys.objects lists it by.
        if (ObjectIdIndex.TryFindTableType(runtime.Batch, targetDb, id, out var tableType, out _))
            return SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), tableType.BackingTableName);
        // A temp table lives in tempdb's catalog, so an id there names it.
        if (targetDb.Name == Simulation.TempdbDatabaseName)
        {
            foreach (var table in BuiltInResources.CatalogTables(targetDb.Schemas[Database.DefaultSchemaName], runtime.Batch))
            {
                if (table.ObjectId == id)
                    return SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), table.CatalogName);
                if (BuiltInResources.ConstraintNamed(table, id) is { } constraintName)
                    return SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), constraintName);
            }
        }
        // A system object's negative id names it in every database.
        if (BuiltInResources.TryResolveSystemObject(id, out var system))
            return SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), system.Name);
        // So does a system base table's, internal table's or shipped queue's id
        // in its own database, to a principal that may see it (probed
        // 2026-10-16 against SQL Server 2025).
        var systemName = BuiltInResources.TryResolveSystemTable(targetDb, id, out var systemTable) ? systemTable.Name
            : BuiltInResources.ShippedQueue(targetDb, id) is { } shippedQueue ? shippedQueue.Name
            : null;
        if (systemName is not null)
        {
            return principalId is { } systemFilter && !PermissionChecker.CanViewMetadata(targetDb, systemFilter, id, Database.SysSchemaId, ServerLoginRights.For(runtime.Batch.Connection))
                ? SqlValue.Null(MetadataNameType(runtime.Batch))
                : SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), systemName);
        }
        // A constraint id reads back its own name, visibility following the
        // table it hangs off (constraints aren't SchemaObjects, so the walk
        // above can't reach one).
        return ObjectIdIndex.TryFindConstraint(runtime.Batch, targetDb, id, out var constraint)
            && (principalId is not { } constraintFilter
                || PermissionChecker.CanViewMetadata(targetDb, constraintFilter, constraint.Table.ObjectId, constraint.Table.SchemaId, ServerLoginRights.For(runtime.Batch.Connection)))
            ? SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), constraint.Name)
            : SqlValue.Null(MetadataNameType(runtime.Batch));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.idArg, SqlType.Int32, batch, resolveColumnType);
        if (this.dbIdArg is not null)
            _ = AssignmentRules.ArgumentType(this.dbIdArg, SqlType.Int32, batch, resolveColumnType);
        return MetadataNameType(batch);
    }

    internal override string DebugDisplay() =>
        this.dbIdArg is null
            ? $"OBJECT_NAME({this.idArg.DebugDisplay()})"
            : $"OBJECT_NAME({this.idArg.DebugDisplay()}, {this.dbIdArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.idArg).Child(this.dbIdArg);
}
