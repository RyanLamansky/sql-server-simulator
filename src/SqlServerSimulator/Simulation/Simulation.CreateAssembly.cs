using System.Reflection;
using SqlServerSimulator.Clr;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses
    /// <c>CREATE ASSEMBLY name [AUTHORIZATION owner] FROM 0x… [WITH PERMISSION_SET = {SAFE|EXTERNAL_ACCESS|UNSAFE}]</c>.
    /// Cursor on entry: the <c>ASSEMBLY</c> word (matched by the CREATE
    /// dispatcher).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The bytes are validated by <see cref="ClrAssemblyMetadata.VerifyImage"/>, <see cref="ClrAssemblyMetadata.VerifyCatalogReferences"/> and <see cref="ClrAssemblyMetadata.VerifySafeContent"/>
    /// before anything is loaded, so a rejected candidate never gets to run a
    /// module initializer. Registration itself does not load the assembly at
    /// all — that happens lazily on first invocation.
    /// </para>
    /// <para>
    /// Real SQL Server accepts <c>FROM '&lt;path&gt;'</c> as well; the
    /// simulator has no server-side filesystem to read from, so only the
    /// binary-literal form is modeled.
    /// </para>
    /// <para>
    /// <c>clr enabled</c> does <em>not</em> gate this statement on real SQL
    /// Server — probe-confirmed, <c>CREATE ASSEMBLY</c> succeeds with the
    /// option off and only execution raises Msg 6263. The simulator's
    /// host-level <see cref="EnableClr"/> gate is stricter on purpose: it
    /// governs whether foreign bytes may be registered at all.
    /// </para>
    /// </remarks>
    private static bool TryParseCreateAssembly(ParserContext context)
    {
        context.MoveNextRequired();
        var assemblyName = BatchContext.ParseObjectName(context).Leaf;

        context.MoveNextRequired();
        string? ownerName = null;
        if (context.Token is ReservedKeyword { Keyword: Keyword.Authorization })
        {
            context.MoveNextRequired();
            ownerName = BatchContext.ParseObjectName(context).Leaf;
            context.MoveNextRequired();
        }

        if (context.Token is not ReservedKeyword { Keyword: Keyword.From })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        var contentToken = context.GetNextRequired();
        if (contentToken is not Literal { Value: { IsNull: false } content } || content.Type is not VarbinarySqlType)
        {
            throw contentToken is Literal
                ? new NotSupportedException("CREATE ASSEMBLY ... FROM '<path>' is not modeled — the simulator has no server-side filesystem. Supply the assembly as a binary literal (FROM 0x...).")
                : SimulatedSqlException.SyntaxErrorNear(context);
        }

        var permissionSet = AssemblyPermissionSet.Safe;
        context.MoveNextOptional();
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            if (context.GetNextRequired() is not Name permissionWord
                || !permissionWord.Value.Equals("PERMISSION_SET", StringComparison.OrdinalIgnoreCase))
            {
                throw SimulatedSqlException.SyntaxErrorNear(context);
            }

            if (context.GetNextRequired() is not Operator { Character: '=' })
                throw SimulatedSqlException.SyntaxErrorNear(context);

            permissionSet = context.GetNextRequired() switch
            {
                Name { Value: var word } when word.Equals("SAFE", StringComparison.OrdinalIgnoreCase) => AssemblyPermissionSet.Safe,
                Name { Value: var word } when word.Equals("EXTERNAL_ACCESS", StringComparison.OrdinalIgnoreCase) => AssemblyPermissionSet.ExternalAccess,
                Name { Value: var word } when word.Equals("UNSAFE", StringComparison.OrdinalIgnoreCase) => AssemblyPermissionSet.Unsafe,
                _ => throw SimulatedSqlException.SyntaxErrorNear(context),
            };
            context.MoveNextOptional();
        }

        if (context.Batch.IsSkipping)
            return true;

        context.CurrentDatabase.RejectWriteWhenReadOnly();

        // Database-scope CREATE ASSEMBLY gate (Msg 262 state 1) — probe-confirmed
        // ahead of the assembly-content checks.
        if (!PermissionEnforcement.HasDatabasePermission(context.Batch, context.CurrentDatabase, Permission.CreateAssembly))
            throw SimulatedSqlException.DatabasePermissionDenied("CREATE ASSEMBLY", context.CurrentDatabase.Name);

        LockOwner(context.Batch, context.CurrentDatabase, ownerName);
        if (ownerName is not null && !context.CurrentDatabase.Principals.ContainsKey(ownerName))
            throw SimulatedSqlException.AssemblyOwnerNotFound(ownerName);
        var owner = ownerName is null ? Database.DboPrincipalId : ResolveNewOwner(context, context.CurrentDatabase, ownerName, acceptsSchemaOwner: false)!.Value;
        RegisterAssembly(context, assemblyName, content.AsBytes, permissionSet, owner);
        return true;
    }

    /// <summary>
    /// Validates and records one assembly. Shared by <c>CREATE ASSEMBLY</c> and
    /// any other registration path.
    /// </summary>
    private static void RegisterAssembly(ParserContext context, string assemblyName, byte[] content, AssemblyPermissionSet permissionSet, int principalId)
    {
        if (!context.Batch.Connection.Simulation.EnableClr)
        {
            throw new NotSupportedException(
                $"CREATE ASSEMBLY is disabled. Registering '{assemblyName}' would load and run its code inside this process, so it requires an explicit opt-in: set EnableClr on the Simulation (new Simulation {{ EnableClr = true }}).");
        }

        var database = context.CurrentDatabase;
        if (database.Assemblies.ContainsKey(assemblyName))
            throw SimulatedSqlException.AssemblyAlreadyExists(assemblyName, database.Name);

        var identity = ClrAssemblyMetadata.VerifyImage(content, assemblyName, "CREATE");

        // The Linux server loads SAFE assemblies alone, refused once the name
        // is free and the bytes read as an assembly, naming the assembly by
        // its own name (probed 2026-10-07 and 2026-10-08 against SQL Server
        // 2025).
        if (permissionSet != AssemblyPermissionSet.Safe)
            throw SimulatedSqlException.AssemblyNotSafeOnThisEdition(identity.Name);

        ClrAssemblyMetadata.VerifyCatalogReferences(content, assemblyName, "CREATE");

        foreach (var (_, existing) in database.Assemblies)
        {
            if (ClrAssemblyMetadata.ReadIdentity(existing.Content, "CREATE", existing.Name).Mvid == identity.Mvid)
                throw SimulatedSqlException.AssemblyDuplicateMvid("CREATE", existing.Name);
        }

        // Under clr strict security the server takes an assembly it trusts:
        // its hash added by sp_add_trusted_assembly, or any assembly of a
        // TRUSTWORTHY database whose owner holds UNSAFE ASSEMBLY (probed
        // 2026-10-07 against SQL Server 2025). Signing isn't modeled.
        var simulation = context.Batch.Connection.Simulation;
        if (simulation.ClrStrictSecurity
            && !simulation.TrustedAssemblies.ContainsKey(TrustedAssemblyKey(System.Security.Cryptography.SHA512.HashData(content)))
            && !(database.Trustworthy && simulation.HoldsServerPermission(database.OwnerLoginName, Permission.UnsafeAssembly)))
        {
            throw SimulatedSqlException.AssemblyRefusedByStrictSecurity(identity.Name);
        }

        ClrAssemblyMetadata.VerifySafeContent(content, assemblyName, permissionSet, "CREATE");

        _ = database.Assemblies.TryAdd(assemblyName, new SqlAssembly(
            simulation,
            assemblyName,
            LockNewSecurable(context.Batch, database, PermissionChecker.ClassAssembly, database.AllocateAssemblyId()),
            content,
            permissionSet,
            principalId,
            context.Batch.CurrentStatement.UtcNow));
    }

    /// <summary>
    /// Parses the <c>EXTERNAL NAME assembly.[class].method</c> tail of a
    /// <c>CREATE FUNCTION</c>, binds the named method, and registers the
    /// resulting <see cref="ClrScalarFunction"/>. Cursor on entry: the
    /// <c>EXTERNAL</c> word.
    /// </summary>
    /// <remarks>
    /// Binding happens here rather than at first call so the Msg 6505 / 6506 /
    /// 6550 / 6551 / 6552 diagnostics fire at CREATE time, matching real SQL
    /// Server. The class segment is commonly bracketed
    /// (<c>asm.[Namespace.Class].Method</c>) because the namespace-qualified
    /// form contains dots; the object-name parser keeps a bracketed segment
    /// whole, so both spellings land in one part.
    /// </remarks>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
        "Trimming",
        "IL2075:DynamicallyAccessedMembers",
        Justification = "The target assembly is registered from bytes at run time, so it is outside the application's static closure and trimming cannot affect its members.")]
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
        "Trimming",
        "IL2026:RequiresUnreferencedCode",
        Justification = "Assembly.GetType resolves against bytes supplied at run time by CREATE ASSEMBLY; the type name comes from the EXTERNAL NAME clause, and trimming cannot reach into an assembly outside the application's static closure.")]
    private static bool ParseClrScalarTail(
        ParserContext context,
        Schema schema,
        MultiPartName functionName,
        List<UdfParameter> parameters,
        List<SimulatedSqlException> declarationErrors,
        SqlType returnType,
        bool isSchemaBound,
        bool isAlter,
        bool createOrAlter)
    {
        var externalName = ParseExternalName(context, 3);

        if (context.Batch.IsSkipping)
            return true;

        context.Batch.LockDefinitionName(schema, functionName.Leaf, DefinitionNameUse.Alters);
        CheckModuleDdlPermission(
            context, "CREATE FUNCTION", functionName, schema, isAlter, createOrAlter,
            schema.Functions.GetValueOrDefault(functionName.Leaf));

        var replaced = ResolveClrFunctionAlterTarget<ClrScalarFunction>(context, schema, functionName, isAlter, createOrAlter);

        var (assembly, type) = ResolveClrClass(context, externalName[0], externalName[1]);
        var method = ResolveClrMethod(type, externalName[2], externalName[1], assembly.Name);
        // Real resolves the assembly ahead of the declaration's own errors
        // (a missing one is Msg 6528 over a READONLY parameter or a timestamp
        // return; probed 2026-09-30 against SQL Server 2025).
        if (HeldDeclarationErrors(declarationErrors) is { } held)
            throw held;

        var methodParameters = method.GetParameters();
        if (methodParameters.Length != parameters.Count)
            throw SimulatedSqlException.ClrParameterCountMismatch("CREATE FUNCTION");

        if (!ClrTypeMarshaller.Matches(returnType, method.ReturnType))
            throw SimulatedSqlException.ClrReturnTypeMismatch("CREATE FUNCTION", functionName.Leaf);

        for (var i = 0; i < methodParameters.Length; i++)
        {
            if (!ClrTypeMarshaller.Matches(parameters[i].Type, methodParameters[i].ParameterType))
                throw SimulatedSqlException.ClrParameterTypeMismatch("CREATE FUNCTION", functionName.Leaf, "@" + parameters[i].Name);
        }

        var clrFunction = new ClrScalarFunction(
            schema,
            functionName.Leaf,
            replaced?.ObjectId ?? context.CurrentDatabase.AllocateObjectId(),
            [.. parameters],
            returnType,
            new ClrEntryPoint(assembly, externalName[1], externalName[2], type, method),
            replaced?.CreateDate ?? context.Batch.CurrentStatement.UtcNow)
        {
            IsSchemaBound = isSchemaBound,
        };
        if (replaced is not null)
            clrFunction.ModifyDate = context.Batch.CurrentStatement.UtcNow;
        context.Batch.LockDefinition(schema, clrFunction, created: true);
        schema.Functions[functionName.Leaf] = clrFunction;
        RecordSlotUndo(context, schema.Functions, functionName.Leaf, replaced);
        return true;
    }

    /// <summary>
    /// Reads the <c>NAME assembly.[class].method</c> after <c>EXTERNAL</c>,
    /// leaving the cursor after it. Cursor on entry: the <c>EXTERNAL</c> word.
    /// Any other number of parts is Msg 102 at the last one.
    /// </summary>
    private static MultiPartName ParseExternalName(ParserContext context, int parts)
    {
        if (context.GetNextRequired() is not Name nameWord || !nameWord.Value.Equals("NAME", StringComparison.OrdinalIgnoreCase))
            throw SimulatedSqlException.SyntaxErrorNear(context);

        context.MoveNextRequired();
        var externalName = BatchContext.ParseObjectName(context);
        if (externalName.Count != parts)
            throw SimulatedSqlException.SyntaxErrorNear(context);
        context.MoveNextOptional();
        return externalName;
    }

    /// <summary>
    /// Finds the registered assembly (Msg 6528) and the class inside it (Msg
    /// 6505) an <c>EXTERNAL NAME</c> clause names, loading the assembly — which
    /// the host must have enabled CLR for (Msg 6263).
    /// </summary>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
        "Trimming",
        "IL2026:RequiresUnreferencedCode",
        Justification = "Assembly.GetType resolves against bytes supplied at run time by CREATE ASSEMBLY; the type name comes from the EXTERNAL NAME clause, and trimming cannot reach into an assembly outside the application's static closure.")]
    private static (SqlAssembly Assembly, Type Type) ResolveClrClass(ParserContext context, string assemblyName, string className, bool forAggregate = false)
    {
        var database = context.CurrentDatabase;
        if (!database.Assemblies.TryGetValue(assemblyName, out var assembly))
            throw SimulatedSqlException.AssemblyNotFoundInDatabase(assemblyName, database.Name);

        var type = assembly.Load().GetType(className);
        return type is not null
            ? (assembly, type)
            : throw (forAggregate
                ? SimulatedSqlException.Aggregate([SimulatedSqlException.ClrAggregateTypeNotFound(className, assemblyName), SimulatedSqlException.ClrAggregateFailed()])
                : SimulatedSqlException.ClrTypeNotFound(className, assemblyName));
    }

    /// <summary>
    /// The public static method an <c>EXTERNAL NAME</c> clause names (Msg 6506
    /// when there is none), preferring the first overload.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage(
        "Trimming",
        "IL2070:DynamicallyAccessedMembers",
        Justification = "The type comes from an assembly registered from bytes at run time, outside the application's static closure, so trimming cannot affect its members.")]
    private static MethodInfo ResolveClrMethod(Type type, string methodName, string className, string assemblyName)
    {
        foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            if (method.Name == methodName)
                return method;
        }

        throw SimulatedSqlException.ClrMethodNotFound(methodName, className, assemblyName);
    }

    /// <summary>
    /// Parses <c>DROP ASSEMBLY [IF EXISTS] name [, …] [WITH NO DEPENDENTS]</c>.
    /// Cursor on entry: the <c>ASSEMBLY</c> word (matched by the DROP
    /// dispatcher). An assembly still bound by a CLR routine raises Msg 6590
    /// unless <c>WITH NO DEPENDENTS</c> was given.
    /// </summary>
    private static bool TryParseDropAssembly(ParserContext context)
    {
        context.MoveNextRequired();
        var ifExists = false;
        if (context.Token is ReservedKeyword { Keyword: Keyword.If })
        {
            if (context.GetNextRequired() is not ReservedKeyword { Keyword: Keyword.Exists })
                return false;
            ifExists = true;
            context.MoveNextRequired();
        }

        List<string> names = [];
        while (true)
        {
            names.Add(BatchContext.ParseObjectName(context).Leaf);
            context.MoveNextOptional();
            if (context.Token is not Operator { Character: ',' })
                break;
            context.MoveNextRequired();
        }

        var checkDependents = true;
        if (context.Token is ReservedKeyword { Keyword: Keyword.With })
        {
            if (context.GetNextRequired() is not Name noWord || !noWord.Value.Equals("NO", StringComparison.OrdinalIgnoreCase))
                throw SimulatedSqlException.SyntaxErrorNear(context);
            if (context.GetNextRequired() is not Name dependentsWord || !dependentsWord.Value.Equals("DEPENDENTS", StringComparison.OrdinalIgnoreCase))
                throw SimulatedSqlException.SyntaxErrorNear(context);
            checkDependents = false;
            context.MoveNextOptional();
        }

        if (context.Batch.IsSkipping)
            return true;

        var database = context.CurrentDatabase;
        // Real refuses ahead of the name lookup — a DROP naming no assembly in
        // a read-only database still reports Msg 3906 (probe-confirmed).
        database.RejectWriteWhenReadOnly();
        foreach (var name in names)
        {
            if (!database.Assemblies.TryGetValue(name, out var assembly))
            {
                if (ifExists)
                    continue;
                throw SimulatedSqlException.AssemblyNotFoundInDatabase(name, database.Name);
            }

            if (checkDependents && FindClrDependent(database, assembly) is string dependent)
                throw SimulatedSqlException.DropAssemblyHasDependent(name, dependent);
            if (FindClrTypeDependent(database, assembly) is string dependentType)
                throw SimulatedSqlException.DropAssemblyReferencedByType(name, dependentType);

            if (database.Assemblies.TryRemove(name, out var removed))
                removed.Unload();
        }

        return true;
    }

    /// <summary>
    /// The name of the first CLR module bound to <paramref name="assembly"/> —
    /// a function of any kind, a procedure or a trigger, the earliest created
    /// as real names it — or <see langword="null"/> when nothing references it.
    /// </summary>
    private static string? FindClrDependent(Database database, SqlAssembly assembly)
    {
        SchemaObject? first = null;
        void Consider(SchemaObject module, ClrEntryPoint? entry)
        {
            if (entry?.Assembly == assembly && (first is null || module.ObjectId < first.ObjectId))
                first = module;
        }

        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, function) in schema.Functions)
                Consider(function, (function as ClrFunction)?.Entry);
            foreach (var (_, procedure) in schema.Procedures)
                Consider(procedure, procedure.ClrEntry);
            foreach (var (_, trigger) in schema.Triggers)
                Consider(trigger, trigger.ClrEntry);
        }

        foreach (var (_, ddl) in database.DdlTriggers)
            Consider(ddl, ddl.ClrEntry);

        return first?.Name;
    }
}
