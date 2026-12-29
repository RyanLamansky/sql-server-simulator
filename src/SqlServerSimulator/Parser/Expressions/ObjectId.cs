using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// SQL <c>OBJECT_ID(name [, type])</c>: returns the int <c>object_id</c> of a
/// named object, or NULL when not found. The name argument is a runtime
/// string parsed as a 1–3-part dotted identifier with bracket-quoting
/// supported (<c>'[dbo].[foo]'</c>, <c>'dbo.foo'</c>, <c>'claude.dbo.foo'</c>
/// all resolve the same). Probe-confirmed against SQL Server 2025: single-arg
/// form matches any object type; the 2-arg form filters by the object's
/// <c>char(2)</c> type code, so it is case-insensitive and reads a trailing
/// padding space as part of the code (<c>'U '</c> resolves, <c>'U  '</c> and
/// <c>' U'</c> don't); a NULL anywhere propagates NULL; a 4-part name
/// (linked-server form) returns NULL silently. Result type is always
/// <see cref="SqlType.Int32"/>.
/// </summary>
/// <remarks>
/// <para>
/// Type codes today: <c>'U'</c> (user table), <c>'V'</c> (view, including the
/// registered <c>sys.*</c> / <c>INFORMATION_SCHEMA.*</c> catalog views),
/// <c>'P'</c> (stored procedure), <c>'FN'</c> / <c>'IF'</c> (scalar / inline-TVF
/// functions), <c>'TR'</c> (DML trigger), <c>'SN'</c> (synonym), and the five
/// constraint families <c>'PK'</c> / <c>'UQ'</c> / <c>'C'</c> / <c>'D'</c> /
/// <c>'F'</c> (see <see cref="ConstraintLookup"/>). Other documented codes
/// (<c>'TF'</c>, …) return NULL pending those features.
/// </para>
/// <para>
/// A temp table resolves through <c>tempdb..#foo</c>, or a one- or two-part
/// name while <c>tempdb</c> is the current database; elsewhere
/// <c>OBJECT_ID('#foo')</c> is NULL, as on real.
/// </para>
/// </remarks>
internal sealed class ObjectId : Expression
{
    private readonly Expression nameArg;
    private readonly Expression? typeArg;

    public ObjectId(ParserContext context)
    {
        this.nameArg = Parse(context);
        if (context.Token is Tokens.Operator { Character: ',' })
        {
            this.typeArg = Parse(context.MoveNextRequiredReturnSelf());
            if (context.Token is Tokens.Operator { Character: ',' })
                throw SimulatedSqlException.FunctionRequiresNArguments("object_id", 2);
        }
        if (context.Token is not Tokens.Operator { Character: ')' })
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        // A call whose arguments read no column answers the same thing for
        // every row, so it is frozen for the statement the way the RAND()
        // call-site family is (`StatementContext.StatementScopedValues`, keyed
        // by this instance). Real computes it once too — it is a constant
        // scalar in the plan.
        //
        // This is worth the lookup because resolving a name that matches
        // *nothing* is the expensive direction: a hit stops at the first
        // dictionary that holds it, while a miss walks every schema's tables,
        // views, procedures and every table's constraints before answering
        // NULL. Re-run per row that cost 6.9 s on the SSMS / DacFx
        // `WHERE object_id = OBJECT_ID(N'[dbo].[missing]')` idiom over a
        // 300-table database against real's 3 ms; frozen, 13 ms. The same
        // statement written with the call hoisted into a variable by hand was
        // always fast, which is what identified it.
        var frame = runtime.Batch.CurrentStatement;
        var freezable = this.IsRowIndependent;
        if (freezable && frame.StatementScopedValues is { } scoped && scoped.TryGetValue(this, out var frozen))
            return frozen;

        // A name OBJECT_ID reads resolves as its caller would, inside a module
        // body too, where the body's own references search the module's schema
        // (probed 2026-10-04 against SQL Server 2025).
        var batch = runtime.Batch;
        var suspended = batch.SuspendsModuleSchema;
        batch.SuspendsModuleSchema = true;
        SqlValue value;
        SchemaObject? contested;
        // The lookup keeps no lock on what it finds: its Sch-S waits out
        // another transaction's change to the object and goes at once (probed
        // 2026-10-10 against SQL Server 2025: sys.dm_tran_locks lists no object
        // lock in the statement that calls OBJECT_ID, where a call of the
        // function holds its Sch-S).
        var heldBefore = batch.StatementSchemaLocks.Count;
        try
        {
            value = this.Resolve(runtime, out contested);
        }
        finally
        {
            batch.SuspendsModuleSchema = suspended;
            batch.ReleaseStatementSchemaStabilitySince(heldBefore);
        }
        // A name another transaction's uncommitted change held answers with
        // the id the lookup found before waiting the change out, so NULL once
        // that object is gone — a CREATE rolled back answers NULL though the
        // object it replaced is back (probed 2026-10-10 against SQL Server
        // 2025).
        if (contested is not null && !value.IsNull && value.AsInt32 != contested.ObjectId)
            value = SqlValue.Null(SqlType.Int32);
        // Folded while the walk parses the statement for its run, which may be
        // given up, it is asked again instead.
        if (freezable && !batch.ParsesForRun)
        {
            (frame.StatementScopedValues ??= new Dictionary<Expression, SqlValue>(ReferenceEqualityComparer.Instance))[this] = value;
        }
        return value;
    }

    /// <summary>Whether <paramref name="name"/> is a temporary object's under a database, or in a session's current one, that isn't tempdb.</summary>
    internal static bool NamesTempTableElsewhere(MultiPartName name, BatchContext batch) =>
        name.Leaf.StartsWith('#')
            && !(name.Count < 3 ? batch.CurrentDatabase.Name : name[name.Count - 3]).Equals(Simulation.TempdbDatabaseName, StringComparison.OrdinalIgnoreCase);

    private SqlValue Resolve(RuntimeContext runtime, out SchemaObject? contested)
    {
        contested = null;
        var nameValue = this.nameArg.Run(runtime);
        if (nameValue.IsNull)
            return SqlValue.Null(SqlType.Int32);

        string? typeFilter = null;
        if (this.typeArg is not null)
        {
            var typeValue = this.typeArg.Run(runtime);
            if (typeValue.IsNull)
                return SqlValue.Null(SqlType.Int32);
            typeFilter = typeValue.CoerceTo(SqlType.NVarchar).AsString;
            // Real compares the argument against the object's char(2) type
            // code, so ANSI padding decides which whitespace matters
            // (probe-confirmed): a one-character code tolerates the padding
            // space ('U ' resolves), a third character never fits ('U  ' and
            // 'PK ' are both NULL), and a leading space or a tab is a
            // different char(2) value entirely. Case is ignored ('u' works).
            if (typeFilter.Length > 2)
                return SqlValue.Null(SqlType.Int32);
            typeFilter = typeFilter.TrimEnd(' ');
        }

        // Classify the written code once. Every branch below then tests the
        // discriminator instead of re-running the linguistic compare the code
        // has to be matched with, which a single OBJECT_ID call would
        // otherwise do a dozen times over.
        var filter = ClassifyTypeFilter(typeFilter);

        var nameStr = nameValue.CoerceTo(SqlType.NVarchar).AsString;
        if (!TryParseObjectName(nameStr, out var parsed))
            return SqlValue.Null(SqlType.Int32);
        if (runtime.Batch.TryResolveCallerSchema(parsed, out var holder) && !holder.DefinitionLocks.IsEmptyLockFree()
            && holder.DefinitionLocks.ContainsKey(parsed.Leaf) && holder.TryFindInSharedNamespace(parsed.Leaf, out var found))
        {
            contested = found;
        }
        // A temp table or procedure lives in tempdb, so a name not naming that
        // database finds it only while tempdb is the current one, and a name
        // naming another database never (probed 2026-10-01 and 2026-10-16
        // against SQL Server 2025: OBJECT_ID('#t') is NULL elsewhere, and so is
        // OBJECT_ID('master..#t')).
        if (NamesTempTableElsewhere(parsed, runtime.Batch))
            return SqlValue.Null(SqlType.Int32);
        // A temp table's or table variable's name inside tempdb finds it as
        // tempdb's catalog lists it, whichever session made it (probed
        // 2026-10-06 against SQL Server 2025).
        if (parsed.Leaf.StartsWith('#') && filter is ObjectTypeFilter.Any or ObjectTypeFilter.Table
            && runtime.Batch.Connection.Simulation.Databases.TryGetValue(Simulation.TempdbDatabaseName, out var tempdb)
            && (parsed.Count < 3 || tempdb.Collation.Equals(parsed[0], tempdb.Name))
            && tempdb.Schemas.TryGetValue(Database.DefaultSchemaName, out var tempdbSchema))
        {
            foreach (var tempTable in BuiltInResources.TempCatalogTables(tempdbSchema, runtime.Batch))
            {
                if (tempTable.InternalName is { } internalName && tempdb.Collation.Equals(internalName, parsed.Leaf))
                    return SqlValue.FromInt32(tempTable.ObjectId);
            }
        }
        // So does a local temporary procedure's (probed 2026-10-16).
        if (BatchContext.IsLocalTempName(parsed.Leaf) && filter is ObjectTypeFilter.Any or ObjectTypeFilter.Procedure
            && runtime.Batch.Connection.Simulation.TempdbDbo.Procedures.TryGetValue(parsed.Leaf, out var temporaryProcedure))
        {
            return SqlValue.FromInt32(temporaryProcedure.ObjectId);
        }

        // A restricted principal gets NULL for an object it can't view metadata
        // for (probe-confirmed: OBJECT_ID('dbo.tab_none') = NULL for a user
        // without a grant), while the resolved id passes through for dbo /
        // full-visibility sessions. Trigger visibility follows its parent.
        //
        // The question is asked in the object's OWN database, so a three-part
        // name resolves the login's user there and filters by that principal —
        // and a login with no user there earns the same Msg 916 a cross-database
        // catalog read earns. The gate runs after resolution, which is why a
        // name that matches nothing is NULL rather than a refusal even in a
        // database the login can't reach (probe-confirmed, type-filter misses
        // included).
        SqlValue GateAs(Database database, int resultId, int governObjectId, int governSchemaId) =>
            PermissionEnforcement.MetadataVisibilityPrincipal(runtime.Batch, database) is not { } principalId
            || PermissionChecker.CanViewMetadata(database, principalId, governObjectId, governSchemaId, ServerLoginRights.For(runtime.Batch.Connection))
                ? SqlValue.FromInt32(resultId)
                : SqlValue.Null(SqlType.Int32);
        // A temp table a session reaches is its own, or one all may use.
        SqlValue Gate(SchemaObject resolved) =>
            resolved is HeapTable { OwningDatabase: null } temporary && temporary.Name.StartsWith('#') ? SqlValue.FromInt32(temporary.ObjectId) : GateAs(runtime.Batch.DatabaseFor(resolved), resolved.ObjectId, resolved.ObjectId, resolved.SchemaId);

        // A synonym answers with its OWN id and is never followed to its base:
        // probe-confirmed that OBJECT_ID('syn', 'U') is NULL even when the base
        // is a table, so the synonym check has to precede (and short-circuit)
        // the kind-specific branches below, whose resolvers apply the redirect.
        if (runtime.Batch.TryResolveSynonym(parsed, out var synonym))
        {
            return filter is ObjectTypeFilter.Any or ObjectTypeFilter.Synonym
                ? Gate(synonym)
                : SqlValue.Null(SqlType.Int32);
        }
        if (filter == ObjectTypeFilter.Synonym)
            return SqlValue.Null(SqlType.Int32);

        // A system function the simulator models answers with real's id under
        // its own type code, a `fn_` one unqualified too (probed 2026-10-16
        // against SQL Server 2025: OBJECT_ID('sys.dm_exec_sql_text', 'IF') and
        // OBJECT_ID('fn_my_permissions') are ids, OBJECT_ID('dm_exec_sql_text')
        // and OBJECT_ID('sys.dm_exec_sql_text', 'FN') NULL).
        if (SystemFunction(runtime.Batch, parsed) is { } systemFunctionObject)
        {
            var typeMatches = filter switch
            {
                ObjectTypeFilter.Any => true,
                ObjectTypeFilter.ScalarFunction => systemFunctionObject.Type == "FN",
                ObjectTypeFilter.InlineTableValuedFunction => systemFunctionObject.Type == "IF",
                ObjectTypeFilter.Unrecognized => BuiltInToken.Equals(systemFunctionObject.Type, typeFilter),
                _ => false,
            };
            if (typeMatches)
                return SqlValue.FromInt32(systemFunctionObject.ObjectId);
        }

        // 'FN' / 'IF' / no filter: try function resolution. With a specific
        // filter the function must match that kind (scalar vs. inline TVF);
        // without a filter, any kind matches. 'TF' isn't in the accept-list,
        // so a multi-statement TVF answers only the no-filter form.
        if (filter is ObjectTypeFilter.Any or ObjectTypeFilter.ScalarFunction or ObjectTypeFilter.InlineTableValuedFunction)
        {
            // TryResolveFunction takes 2-/3-part names only, because a bare
            // f() at a *call* site is Msg 195 on real. OBJECT_ID is a name
            // lookup rather than a call, and real resolves the unqualified
            // form as any unqualified name (probe-confirmed: OBJECT_ID('f')
            // returns the id).
            if (runtime.Batch.TryResolveFunctionName(parsed, out var function))
            {
                var kindMatches = filter switch
                {
                    ObjectTypeFilter.Any => true,
                    ObjectTypeFilter.ScalarFunction => function is ScalarFunction,
                    ObjectTypeFilter.InlineTableValuedFunction => function is InlineTableValuedFunction,
                    _ => false,
                };
                if (kindMatches)
                    return Gate(function);
            }
            // The system table-valued function is an inline one.
            if (filter is ObjectTypeFilter.Any or ObjectTypeFilter.InlineTableValuedFunction
                && runtime.Batch.TryResolveCatalogView(parsed, out var systemFunction, out _)
                && systemFunction.Name.StartsWith("fn_", StringComparison.OrdinalIgnoreCase))
            {
                return SqlValue.FromInt32(systemFunction.ObjectId);
            }
            if (filter != ObjectTypeFilter.Any)
                return SqlValue.Null(SqlType.Int32);
        }

        // 'V' / no filter: try view resolution before falling through to
        // tables. With a specific 'V' filter, a table miss returns NULL.
        if (filter is ObjectTypeFilter.Any or ObjectTypeFilter.View)
        {
            if (runtime.Batch.TryResolveView(parsed, out var view))
                return Gate(view);
            // Registered sys.* / INFORMATION_SCHEMA.* catalog views resolve as
            // system views (type 'V'). Their id is process-stable but not
            // byte-identical to real SQL Server's fixed system-view ids; the
            // load-bearing property is non-NULL — SSMS's Query Store probe
            // gates on OBJECT_ID('[sys].[database_query_store_options]').
            if (runtime.Batch.TryResolveCatalogView(parsed, out var catalogView, out _)
                && !catalogView.Name.StartsWith("fn_", StringComparison.OrdinalIgnoreCase))
            {
                return SqlValue.FromInt32(catalogView.ObjectId);
            }
            if (filter != ObjectTypeFilter.Any)
                return SqlValue.Null(SqlType.Int32);
        }

        // 'P' / no filter: try procedure resolution. Procs share the
        // object-name namespace with tables / views / functions, so the
        // no-filter form falls through here too.
        if (filter is ObjectTypeFilter.Any or ObjectTypeFilter.Procedure)
        {
            if (runtime.Batch.TryResolveProcedure(parsed, out var procedure))
                return Gate(procedure);
            // A system procedure resolves under any schema qualifier, as it
            // does on real (probed 2026-09-24: sp_help, sys.sp_help and
            // dbo.sp_help share one id).
            // Under any database that exists, too (probed 2026-10-11).
            if ((parsed.Count <= 2 || (parsed.Count == 3 && runtime.Batch.Connection.Simulation.Databases.ContainsKey(parsed[0])))
                && SystemProcedureId(parsed.Leaf) is { } systemProcedureId)
            {
                return SqlValue.FromInt32(systemProcedureId);
            }
            if (filter != ObjectTypeFilter.Any)
                return SqlValue.Null(SqlType.Int32);
        }

        // 'TR' / no filter: try DML trigger resolution. Triggers share the
        // object-name namespace, so the no-filter form falls through here too.
        if (filter is ObjectTypeFilter.Any or ObjectTypeFilter.Trigger)
        {
            if (runtime.Batch.TryResolveTrigger(parsed, out var trigger))
                return GateAs(runtime.Batch.DatabaseFor(trigger), trigger.ObjectId, trigger.Parent.ObjectId, trigger.Parent.SchemaId);
            if (filter != ObjectTypeFilter.Any)
                return SqlValue.Null(SqlType.Int32);
        }

        // 'U' filter or no filter: try table resolution.
        if ((filter is ObjectTypeFilter.Any or ObjectTypeFilter.Table)
            && runtime.Batch.TryResolveTable(parsed, out var table))
        {
            return Gate(table);
        }

        // A constraint name resolves like any other schema-scoped object
        // (probe-confirmed for a DEFAULT, a CHECK and a PRIMARY KEY, qualified
        // or not), scoped to the schema of the table that owns it. Visibility
        // follows that table, the way a trigger's follows its parent.
        if (filter is ObjectTypeFilter.Any or ObjectTypeFilter.PrimaryKey or ObjectTypeFilter.Unique
            or ObjectTypeFilter.Check or ObjectTypeFilter.Default or ObjectTypeFilter.ForeignKey)
        {
            if (ConstraintLookup.TryResolveByName(runtime.Batch, parsed, out var constraint)
                && (filter == ObjectTypeFilter.Any || filter == ClassifyTypeFilter(constraint.TypeCode)))
            {
                return GateAs(runtime.Batch.DatabaseFor(constraint.Table), constraint.ObjectId, constraint.Table.ObjectId, constraint.Table.SchemaId);
            }
        }

        // A system base table or internal table answers under its sys schema,
        // a shipped queue under dbo, in the database the name names, to a
        // principal that may see it (probed 2026-10-16 against SQL Server
        // 2025: OBJECT_ID('sys.sysschobjs') and
        // OBJECT_ID('sys.plan_persist_query', 'IT') are ids,
        // OBJECT_ID('sysschobjs') and OBJECT_ID('dbo.sysschobjs') NULL, and
        // every one NULL to a user without permissions).
        if (filter is ObjectTypeFilter.Any or ObjectTypeFilter.Unrecognized
            && (parsed.Count < 3 ? runtime.Batch.CurrentDatabase : runtime.Batch.Connection.Simulation.Databases.GetValueOrDefault(parsed[0])) is { } systemDatabase)
        {
            if (parsed.Count >= 2 && BuiltInToken.Equals(parsed.ImmediateQualifier, "sys")
                && BuiltInResources.TryResolveSystemTable(systemDatabase, parsed.Leaf, out var systemTable)
                && (typeFilter is null || BuiltInToken.Equals(systemTable.TypeCode.TrimEnd(), typeFilter)))
            {
                return GateAs(systemDatabase, systemTable.ObjectId, systemTable.ObjectId, Database.SysSchemaId);
            }
            if ((parsed.Count == 1 || BuiltInToken.Equals(parsed.ImmediateQualifier, Database.DefaultSchemaName))
                && (typeFilter is null || BuiltInToken.Equals(typeFilter, "SQ")))
            {
                foreach (var queue in systemDatabase.ServiceBroker.SystemQueues)
                {
                    if (systemDatabase.Collation.Equals(queue.Name, parsed.Leaf))
                        return GateAs(systemDatabase, queue.ObjectId, queue.ObjectId, queue.SchemaId);
                }
            }
        }

        // Every other schema-scoped kind — a sequence, a multi-statement or CLR
        // function under its own code, a CREATE DEFAULT / CREATE RULE object —
        // answers when the filter is absent or names its sys.objects type
        // (probed 2026-09-26 against SQL Server 2025).
        if (filter is ObjectTypeFilter.Any or ObjectTypeFilter.Default or ObjectTypeFilter.Unrecognized
            && runtime.Batch.TryResolveSchema(parsed, out var ownerSchema)
            && ownerSchema.TryFindInSharedNamespace(parsed.Leaf, out var other)
            && (typeFilter is null || BuiltInToken.Equals(other.ObjectTypeCode.TrimEnd(), typeFilter)))
        {
            return Gate(other);
        }
        return SqlValue.Null(SqlType.Int32);
    }

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        _ = AssignmentRules.ArgumentType(this.nameArg, SqlType.NVarchar, batch, resolveColumnType);
        return SqlType.Int32;
    }

    /// <summary>
    /// The modeled system function <paramref name="name"/> names — a
    /// <c>sys.</c> name, one a database that exists qualifies, or a bare
    /// <c>fn_</c> one — or null.
    /// </summary>
    private static BuiltInResources.SystemObject? SystemFunction(BatchContext batch, MultiPartName name)
    {
        var qualifies = name.Count switch
        {
            1 => name.Leaf.StartsWith("fn_", StringComparison.OrdinalIgnoreCase),
            2 => BuiltInToken.Equals(name.ImmediateQualifier, "sys"),
            3 => BuiltInToken.Equals(name.ImmediateQualifier, "sys") && batch.Connection.Simulation.Databases.ContainsKey(name[0]),
            _ => false,
        };
        if (!qualifies)
            return null;
        foreach (var system in BuiltInResources.SystemObjects.Value)
        {
            if (system.Type is "FN" or "IF" or "TF" && system.SchemaId == Database.SysSchemaId && string.Equals(system.Name, name.Leaf, StringComparison.OrdinalIgnoreCase))
                return system;
        }
        return null;
    }

    private static int? SystemProcedureId(string name)
    {
        foreach (var system in BuiltInResources.SystemObjects.Value)
        {
            if (system.Type is "P " or "X " && string.Equals(system.Name, name, StringComparison.OrdinalIgnoreCase))
                return system.ObjectId;
        }
        return null;
    }

    /// <summary>
    /// The <c>OBJECT_ID(…, '&lt;code&gt;')</c> type filters the resolver
    /// models: <c>'U'</c> (user table), <c>'FN'</c> (scalar UDF), <c>'IF'</c>
    /// (inline table-valued function), <c>'V'</c> (view), <c>'P'</c> (stored
    /// procedure), <c>'TR'</c> (DML trigger), <c>'SN'</c> (synonym), and the
    /// five constraint families. Every other code classifies as
    /// <see cref="Unrecognized"/> and matches the resolved object's own
    /// <c>sys.objects</c> type (<c>'SO'</c>, <c>'TF'</c>, <c>'FS'</c>,
    /// <c>'R'</c> …).
    /// </summary>
    private enum ObjectTypeFilter
    {
        /// <summary>A code outside the dedicated set, matched against the resolved object's own type code.</summary>
        Unrecognized,

        /// <summary>No second argument was written, so every kind answers.</summary>
        Any,
        Check,
        Default,
        ForeignKey,
        InlineTableValuedFunction,
        PrimaryKey,
        Procedure,
        ScalarFunction,
        Synonym,
        Table,
        Trigger,
        Unique,
        View,
    }

    /// <summary>
    /// Resolves a written type code (or a missing one) to its filter.
    /// </summary>
    /// <remarks>
    /// Real matches the code case-, width- and kanatype-insensitively, so the
    /// comparison has to stay linguistic — which rules out both a <c>switch</c>
    /// over string constants (ordinal) and a frozen dictionary (whose hash of
    /// the same options costs more than this whole walk). Running the walk
    /// once per call and dispatching on the result is what keeps it off the
    /// per-branch path.
    /// </remarks>
    private static ObjectTypeFilter ClassifyTypeFilter(string? code) => code switch
    {
        null => ObjectTypeFilter.Any,
        _ when BuiltInToken.Equals(code, "U") => ObjectTypeFilter.Table,
        _ when BuiltInToken.Equals(code, "V") => ObjectTypeFilter.View,
        _ when BuiltInToken.Equals(code, "P") => ObjectTypeFilter.Procedure,
        _ when BuiltInToken.Equals(code, "FN") => ObjectTypeFilter.ScalarFunction,
        _ when BuiltInToken.Equals(code, "IF") => ObjectTypeFilter.InlineTableValuedFunction,
        _ when BuiltInToken.Equals(code, "TR") => ObjectTypeFilter.Trigger,
        _ when BuiltInToken.Equals(code, "SN") => ObjectTypeFilter.Synonym,
        _ when BuiltInToken.Equals(code, "PK") => ObjectTypeFilter.PrimaryKey,
        _ when BuiltInToken.Equals(code, "UQ") => ObjectTypeFilter.Unique,
        _ when BuiltInToken.Equals(code, "C") => ObjectTypeFilter.Check,
        _ when BuiltInToken.Equals(code, "D") => ObjectTypeFilter.Default,
        _ when BuiltInToken.Equals(code, "F") => ObjectTypeFilter.ForeignKey,
        _ => ObjectTypeFilter.Unrecognized,
    };

    // OBJECT_ID resolves a name against the current database at runtime,
    // independent of any table row — row-independent exactly when its
    // name/type arguments are (the canonical `OBJECT_ID(N'[dbo].[T]')` case).
    internal override bool IsRowIndependent =>
        this.nameArg.IsRowIndependent && (this.typeArg is null || this.typeArg.IsRowIndependent);

    internal override string DebugDisplay() =>
        this.typeArg is null
            ? $"OBJECT_ID({this.nameArg.DebugDisplay()})"
            : $"OBJECT_ID({this.nameArg.DebugDisplay()}, {this.typeArg.DebugDisplay()})";

    internal override void Describe(NodeShape shape) => shape.Child(this.nameArg).Child(this.typeArg);

    /// <summary>
    /// Splits a runtime-string object name into a <see cref="MultiPartName"/>
    /// as real's name parser does (probed 2026-10-04 against SQL Server 2025):
    /// a part is bracketed (<c>[a.b]</c>, <c>]]</c> escaping <c>]</c>),
    /// double-quoted (<c>"a.b"</c>, <c>""</c> escaping <c>"</c>) or plain, and
    /// nothing is trimmed — <c>' dbo.t'</c> names a schema <c>' dbo'</c>, and
    /// a space beside a quoted part makes the name unparseable. Leading empty
    /// parts are the omitted server or database, an empty middle part
    /// substitutes <see cref="Database.DefaultSchemaName"/> (so
    /// <c>'db..table'</c> resolves as <c>'db.dbo.table'</c>, matching
    /// <see cref="BatchContext.ParseObjectName"/>), and a trailing empty part,
    /// more than four parts, a part over 128 characters or a stray quote
    /// return false.
    /// </summary>
    internal static bool TryParseObjectName(string input, out MultiPartName result)
    {
        result = default;
        if (string.IsNullOrEmpty(input))
            return false;
        var segments = new List<string>(4);
        var leadingEmpty = true;
        var schemaOmitted = false;
        var position = 0;
        while (true)
        {
            string segment;
            if (position < input.Length && input[position] is '[' or '"')
            {
                var close = input[position] == '[' ? ']' : '"';
                var builder = new System.Text.StringBuilder();
                var i = position + 1;
                while (true)
                {
                    if (i >= input.Length)
                        return false;
                    if (input[i] == close)
                    {
                        if (i + 1 < input.Length && input[i + 1] == close)
                        {
                            _ = builder.Append(close);
                            i += 2;
                            continue;
                        }
                        i++;
                        break;
                    }
                    _ = builder.Append(input[i++]);
                }
                if (i < input.Length && input[i] != '.')
                    return false;
                segment = builder.ToString();
                position = i;
                if (segment.Length is 0 or > 128)
                    return false;
            }
            else
            {
                var end = input.IndexOf('.', position);
                if (end < 0)
                    end = input.Length;
                segment = input[position..end];
                if (segment.AsSpan().IndexOfAny('[', ']', '"') >= 0 || segment.Length > 128)
                    return false;
                position = end;
            }

            var last = position >= input.Length;
            if (segment.Length == 0)
            {
                // An omitted server or database leads; an omitted schema sits
                // in the middle; nothing may trail.
                if (last)
                    return false;
                if (!leadingEmpty)
                {
                    segments.Add(Database.DefaultSchemaName);
                    schemaOmitted = true;
                }
            }
            else
            {
                leadingEmpty = false;
                segments.Add(segment);
            }
            if (last)
                break;
            position++;
        }
        if (segments.Count is 0 or > 4)
            return false;
        // A name in a string is never a table variable's, @ or not.
        result = segments is [['@', ..] only] ? new MultiPartName(only, delimited: true) : new MultiPartName(segments[0]);
        for (var i = 1; i < segments.Count; i++)
            result = result.WithAddedPart(segments[i]);
        // `db..name` searches as an unqualified name does in that database.
        if (schemaOmitted && segments.Count == 3)
            result = result.WithOmissions(0, schema: true);
        return true;
    }
}
