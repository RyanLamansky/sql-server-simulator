using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>DB_ID([name])</c>: returns the database id for the named
/// database, or the current database's id when called with no argument.
/// Result type is <see cref="SqlType.SmallInt"/> (smallint) — matches real
/// SQL Server's projected column type for this function.
/// </summary>
/// <remarks>
/// The simulator surfaces ids via <see cref="DatabasesWithIds"/>: the four
/// system databases carry their fixed reserved ids (master = 1, tempdb = 2,
/// model = 3, msdb = 4), and user databases carry the stored id assigned at
/// registration (smallest free id ≥ 5, in creation order with dropped ids
/// reused) — the same value projected by <c>sys.databases.database_id</c>.
/// Unknown name returns NULL; NULL argument returns NULL, and so does a
/// database the session can't see (<see cref="Simulation.CanSeeDatabase"/>).
/// </remarks>
internal sealed class DbId : Expression
{
    private readonly Expression? nameArg;

    public DbId(ParserContext context)
    {
        if (context.Token is Tokens.Operator { Character: ')' })
            return;
        this.nameArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var targetName = this.nameArg is null ? runtime.Batch.Connection.ReportedDatabase.Name : ResolveNameArgument(runtime);
        if (targetName is null)
            return SqlValue.Null(SqlType.SmallInt);
        var connection = runtime.Batch.Connection;
        foreach (var (db, id) in DatabasesWithIds(connection.Simulation))
        {
            if (BuiltInToken.Comparer.Equals(db.Name, targetName))
                return connection.Simulation.CanSeeDatabase(connection, db) ? SqlValue.FromInt16(id) : SqlValue.Null(SqlType.SmallInt);
        }
        return SqlValue.Null(SqlType.SmallInt);
    }

    private string? ResolveNameArgument(RuntimeContext runtime)
    {
        var v = this.nameArg!.Run(runtime);
        return v.IsNull ? null : v.CoerceTo(SqlType.NVarchar).AsString;
    }

    /// <summary>
    /// Pairs each hosted database with its stored <c>database_id</c>
    /// (<see cref="Database.Id"/>): the four system databases carry their fixed
    /// reserved ids (master = 1, tempdb = 2, model = 3, msdb = 4), and every
    /// user database carries the smallest-free id it was assigned at
    /// registration (<see cref="Simulation.RegisterUserDatabase"/>) — user ids
    /// start at 5 in creation order and a dropped database's id is reused by
    /// the next create. Single source of truth for <see cref="DbId"/> /
    /// <see cref="DbName"/>, <c>OBJECT_NAME</c>'s database routing,
    /// <c>sys.databases.database_id</c>, and <c>DBCC SHRINKDATABASE</c>'s
    /// numeric-id form. Yielded in ascending id order.
    /// </summary>
    internal static IEnumerable<(Database Database, short Id)> DatabasesWithIds(Simulation simulation) =>
        simulation.Databases.EnumerateValues().OrderBy(static d => d.Id).Select(static d => (d, d.Id));

    /// <summary>
    /// The database carrying <paramref name="requested"/> as its
    /// <c>database_id</c>, or <see langword="null"/> when no hosted database
    /// does — what the explicit <c>database_id</c> argument of
    /// <c>OBJECT_NAME</c> / <c>OBJECT_SCHEMA_NAME</c> resolves through.
    /// </summary>
    internal static Database? DatabaseWithId(Simulation simulation, int requested)
    {
        foreach (var (db, id) in DatabasesWithIds(simulation))
        {
            if (id == requested)
                return db;
        }
        return null;
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (this.nameArg is not null)
            _ = AssignmentRules.ArgumentType(this.nameArg, SqlType.NVarchar, batch, resolveColumnType);
        return SqlType.SmallInt;
    }

    internal override string DebugDisplay() => this.nameArg is null ? "DB_ID()" : $"DB_ID({this.nameArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.nameArg);
}

/// <summary>
/// SQL <c>DB_NAME([id])</c>: returns the database name for the given
/// <c>database_id</c>, or the current database's name when called with
/// no argument. NULL argument, unknown id, or the id of a database the session
/// can't see returns NULL. Result type is
/// <see cref="Expression.MetadataNameType"/>.
/// </summary>
internal sealed class DbName : Expression
{
    private readonly Expression? idArg;

    public DbName(ParserContext context)
    {
        if (context.Token is Tokens.Operator { Character: ')' })
            return;
        this.idArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        if (this.idArg is null)
            return SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), runtime.Batch.Connection.ReportedDatabase.Name);
        var v = this.idArg.Run(runtime);
        if (v.IsNull)
            return SqlValue.Null(MetadataNameType(runtime.Batch));
        var requested = ScalarArguments.CoerceToInt(v);
        var connection = runtime.Batch.Connection;
        foreach (var (db, id) in DbId.DatabasesWithIds(connection.Simulation))
        {
            if (id == requested)
            {
                return connection.Simulation.CanSeeDatabase(connection, db)
                    ? SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), db.Name)
                    : SqlValue.Null(MetadataNameType(runtime.Batch));
            }
        }
        return SqlValue.Null(MetadataNameType(runtime.Batch));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        if (this.idArg is not null)
            _ = AssignmentRules.ArgumentType(this.idArg, SqlType.Int32, batch, resolveColumnType);
        return MetadataNameType(batch);
    }

    internal override string DebugDisplay() => this.idArg is null ? "DB_NAME()" : $"DB_NAME({this.idArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.idArg);
}

/// <summary>
/// SQL <c>HAS_DBACCESS('name')</c>: whether the current login can access the
/// named database — <c>1</c> when accessible, <c>0</c> when it exists but is
/// restricted, NULL for an unknown / empty / NULL name. Result type is
/// <see cref="SqlType.Int32"/>. Probe-confirmed against SQL Server 2025
/// (2026-07-14): a normal login reads <c>1</c> for master / tempdb / msdb and
/// any user database, but <c>0</c> for <c>model</c> (the restricted template
/// database); name lookup is case-insensitive and a missing argument raises
/// Msg 174. SSMS calls <c>has_dbaccess('msdb')</c> at connect to decide
/// whether to surface Policy Health / Agent features — the simulator seeds
/// msdb, so it answers <c>1</c> and the feature renders.
/// </summary>
internal sealed class HasDbAccess : Expression
{
    private readonly Expression nameArg;

    public HasDbAccess(ParserContext context)
    {
        if (context.Token is Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.FunctionRequiresNArguments("has_dbaccess", 1);
        this.nameArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var arg = this.nameArg.Run(runtime);
        if (arg.IsNull)
            return SqlValue.Null(SqlType.Int32);
        var name = arg.CoerceTo(SqlType.NVarchar).AsString;
        var connection = runtime.Batch.Connection;
        if (!connection.Simulation.Databases.TryGetValue(name, out var database))
            return SqlValue.Null(SqlType.Int32);
        if (database.State == DatabaseState.Offline)
            return SqlValue.FromInt32(0);
        // An identity minted in the session's database — EXECUTE AS USER, an
        // application role — answers there by its own CONNECT and elsewhere
        // by whether guest may connect (probed 2026-10-04 against SQL Server
        // 2025: 1 for master, tempdb and msdb, 0 for model).
        var effective = connection.Security.Effective;
        if (effective.IsDatabaseScoped && !PermissionEnforcement.Bypasses(connection, database))
        {
            var answering = ReferenceEquals(database, connection.CurrentDatabase) ? effective.DatabasePrincipalId : Database.GuestPrincipalId;
            // An active application role holds its database.
            return SqlValue.FromInt32(answering == Database.DboPrincipalId
                || (connection.Security.RunsAsApplicationRole && ReferenceEquals(database, connection.CurrentDatabase))
                || PermissionChecker.IsGranted(database, answering, Permission.Connect, PermissionChecker.ClassDatabase, 0, 0) ? 1 : 0);
        }
        return SqlValue.FromInt32(IsAccessible(connection, database) ? 1 : 0);
    }

    /// <summary>
    /// Whether the session's login can open <paramref name="database"/> — the
    /// answer <c>HAS_DBACCESS</c> gives, and the gate <c>sp_helpdb</c>,
    /// <c>sp_databases</c> and <c>sp_MSforeachdb</c> apply before listing a
    /// database. It is the question a <c>USE</c> asks: a sysadmin reaches every
    /// database, <c>model</c> included, while any other login needs a user
    /// there or an enabled <c>guest</c>, which <c>model</c> lacks (probed
    /// 2026-09-25 against SQL Server 2025 as <c>sa</c>, and earlier as an
    /// ordinary login).
    /// </summary>
    internal static bool IsAccessible(SimulatedDbConnection connection, Database database) =>
        database.State != DatabaseState.Offline
        && (PermissionEnforcement.Bypasses(connection, database)
        || PermissionEnforcement.TryResolveCrossDatabasePrincipal(connection, database, out _));

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.nameArg, SqlType.NVarchar, batch, resolveColumnType);
        return SqlType.Int32;
    }

    internal override string DebugDisplay() => $"HAS_DBACCESS({this.nameArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.nameArg);
}

/// <summary>
/// SQL <c>FILE_ID('file_name')</c> (smallint) / <c>FILE_IDEX('file_name')</c>
/// (int): the <c>file_id</c> of a logical file in the current database.
/// Reads <see cref="Database.Files"/>, as <c>sys.database_files</c> does. An
/// unknown / NULL file name returns NULL. File-name comparison is trailing-space insensitive (SQL
/// Server's internal <c>=</c>). The two forms differ only in projected result
/// type — probe-confirmed against SQL Server 2025: FILE_ID → smallint,
/// FILE_IDEX → int; both resolve identically.
/// </summary>
internal sealed class FileId : Expression
{
    private readonly Expression nameArg;
    private readonly bool extended;

    public FileId(ParserContext context, bool extended)
    {
        this.extended = extended;
        this.nameArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        SqlType resultType = this.extended ? SqlType.Int32 : SqlType.SmallInt;
        var value = this.nameArg.Run(runtime);
        if (value.IsNull)
            return SqlValue.Null(resultType);
        // File-name matching is trailing-space insensitive (SQL Server's
        // internal = comparison); the modeled names carry no trailing spaces,
        // so trimming the argument is sufficient.
        var name = value.CoerceTo(SqlType.NVarchar).AsString.TrimEnd(' ');
        // A memory-optimized container's id, from 65537, is past smallint:
        // FILE_ID answers NULL for it and FILE_IDEX the id (probed 2026-10-02
        // against SQL Server 2025).
        if (runtime.Batch.CurrentDatabase.FindFile(name) is not { FileId: var fileId } || (!this.extended && fileId > short.MaxValue))
            return SqlValue.Null(resultType);
        return this.extended ? SqlValue.FromInt32(fileId) : SqlValue.FromInt16((short)fileId);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) =>
        this.extended ? SqlType.Int32 : SqlType.SmallInt;

    internal override string DebugDisplay() =>
        $"{(this.extended ? "FILE_IDEX" : "FILE_ID")}({this.nameArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Local(this.extended).Child(this.nameArg);
}

/// <summary>
/// SQL <c>FILE_NAME(file_id)</c>: the logical name of a file in the current
/// database, from <see cref="Database.Files"/>. An id no file carries or a
/// NULL argument returns NULL. Result type is
/// <see cref="Expression.MetadataNameType"/>.
/// </summary>
internal sealed class FileNameLookup : Expression
{
    private readonly Expression idArg;

    public FileNameLookup(ParserContext context)
    {
        this.idArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var value = this.idArg.Run(runtime);
        if (value.IsNull)
            return SqlValue.Null(MetadataNameType(runtime.Batch));
        return runtime.Batch.CurrentDatabase.FindFile(ScalarArguments.CoerceToInt(value)) is { } file
            ? SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), file.Name)
            : SqlValue.Null(MetadataNameType(runtime.Batch));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.idArg, SqlType.Int32, batch, resolveColumnType);
        return MetadataNameType(batch);
    }

    internal override string DebugDisplay() => $"FILE_NAME({this.idArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.idArg);
}

/// <summary>
/// SQL <c>FILEGROUP_ID('filegroup_name')</c>: the <c>data_space_id</c> of a
/// filegroup in the current database, read from <see cref="Database.Filegroups"/>
/// (PRIMARY = 1, user filegroups 2, 3, … in registration order). An unknown /
/// NULL name returns NULL. Name lookup is case-insensitive per the database
/// collation. Result type is <see cref="SqlType.SmallInt"/> (smallint) —
/// probe-confirmed against SQL Server 2025.
/// </summary>
internal sealed class FilegroupId : Expression
{
    private readonly Expression nameArg;

    public FilegroupId(ParserContext context)
    {
        this.nameArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var value = this.nameArg.Run(runtime);
        if (value.IsNull)
            return SqlValue.Null(SqlType.SmallInt);
        // Filegroup-name matching is trailing-space insensitive (probe-confirmed);
        // registered names carry no trailing spaces, so trim the argument.
        var name = value.CoerceTo(SqlType.NVarchar).AsString.TrimEnd(' ');
        return runtime.Batch.CurrentDatabase.Filegroups.TryGetValue(name, out var id)
            ? SqlValue.FromInt16((short)id)
            : SqlValue.Null(SqlType.SmallInt);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType) => SqlType.SmallInt;

    internal override string DebugDisplay() => $"FILEGROUP_ID({this.nameArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.nameArg);
}

/// <summary>
/// SQL <c>FILEGROUP_NAME(filegroup_id)</c>: the name of a filegroup in the
/// current database, reverse-looked-up in <see cref="Database.Filegroups"/>.
/// An unknown id (0, negative, or unregistered) or a NULL argument returns
/// NULL. Result type is <see cref="Expression.MetadataNameType"/>.
/// </summary>
internal sealed class FilegroupName : Expression
{
    private readonly Expression idArg;

    public FilegroupName(ParserContext context)
    {
        this.idArg = Parse(context);
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        var value = this.idArg.Run(runtime);
        if (value.IsNull)
            return SqlValue.Null(MetadataNameType(runtime.Batch));
        // The parameter is declared smallint, so an id past smallint range
        // reports the narrowing to *that* type — Msg 8115 "converting
        // expression to data type smallint" for a bigint id, and the
        // value-bearing Msg 220 for an int one (probe-confirmed 2026-07-31).
        var requested = ScalarArguments.CoerceToSmallInt(value);
        foreach (var (name, id) in runtime.Batch.CurrentDatabase.Filegroups)
        {
            if (id == requested)
                return SqlValue.FromNVarchar(MetadataNameType(runtime.Batch), name);
        }
        return SqlValue.Null(MetadataNameType(runtime.Batch));
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.idArg, SqlType.SmallInt, batch, resolveColumnType);
        return MetadataNameType(batch);
    }

    internal override string DebugDisplay() => $"FILEGROUP_NAME({this.idArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.idArg);
}
