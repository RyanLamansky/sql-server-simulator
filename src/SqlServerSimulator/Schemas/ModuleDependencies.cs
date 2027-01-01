using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Schemas;

/// <summary>
/// The expression-dependency graph behind <c>sys.sql_expression_dependencies</c>,
/// <c>sys.dm_sql_referencing_entities</c>, <c>sys.dm_sql_referenced_entities</c>
/// and <c>sp_depends</c>: which entity references which object, and which of
/// that object's columns it reads or writes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Computed on read, never stored.</b> The graph is derived from each
/// entity's own saved definition text every time a surface asks for it, the
/// way <see cref="SchemaBinding"/> derives its gate. That is not only cheaper
/// than a registry — it <em>is</em> real's semantic. Probed against SQL Server
/// 2025 (2026-08-02): a row survives a <c>DROP</c> of the object it names with
/// <c>referenced_id</c> gone NULL and the name intact, gets its id back when an
/// object of that name is recreated, and keeps naming the <em>old</em> name
/// after an <c>sp_rename</c> of the referenced table (with a NULL id) — all of
/// which say the store holds names and resolves ids at read. An <c>ALTER</c>
/// refreshing the rows and a <c>DROP</c> of the referencing module taking them
/// away then fall out for free, since the definition text is the only input.
/// </para>
/// <para>
/// <b>Reference extraction is a token walk</b>, for the same reason
/// <see cref="SchemaBinding"/>'s is: scalar-function, procedure and trigger
/// bodies are stored as source and re-parsed per call, so there is no
/// expression tree to visit, and one walk reaches every referencing kind — the
/// four module kinds, DML and DDL triggers, computed columns, and CHECK /
/// DEFAULT constraint expressions — through one mechanism. The walk splits a
/// definition into statement frames, classifies each dotted name chain by the
/// keyword that introduces it, and resolves the result against the live schema.
/// </para>
/// <para>
/// <b>Object-row flags come from the reference position, not from the
/// columns.</b> Probe-confirmed: a procedure whose only mention of a table is
/// <c>UPDATE t SET a = 5 WHERE b = 'q'</c> reports the table itself as
/// <c>is_updated</c> and <em>not</em> <c>is_selected</c>, even though column
/// <c>b</c> is read. The same procedure adding a <c>SELECT … FROM t</c> reports
/// both.
/// </para>
/// <para>
/// <b>Column granularity is name-based</b>, inheriting
/// <see cref="SchemaBinding"/>'s model: a frame counts as touching column
/// <c>C</c> of referenced object <c>T</c> when it names <c>T</c> and mentions
/// the identifier <c>C</c>, and <c>T</c> has a column by that name. A
/// <em>qualified</em> mention narrows to the source its qualifier names, so a
/// join, an <c>APPLY</c> and a <c>MERGE</c> between two objects sharing a
/// column name each report what real reports; an <em>unqualified</em> mention
/// in a multi-source frame still reaches every source that has a column by
/// that name, where real's binder picks one.
/// </para>
/// </remarks>
internal static class ModuleDependencies
{
    /// <summary><c>referenced_class</c> 1 — a table, view, module, synonym or sequence.</summary>
    internal const byte ObjectOrColumnClass = 1;

    /// <summary><c>referenced_class</c> 6 — an alias or table type a parameter, a variable or a returned value is declared with.</summary>
    internal const byte TypeClass = 6;

    /// <summary><c>referenced_class</c> 10 — the XML schema collection of a declared <c>xml</c>.</summary>
    internal const byte XmlSchemaCollectionClass = 10;

    /// <summary><c>referenced_class</c> 21 — a partition function reached through <c>$PARTITION</c>.</summary>
    internal const byte PartitionFunctionClass = 21;

    /// <summary>The <c>referenced_class_desc</c> of <paramref name="referencedClass"/>.</summary>
    internal static string ClassDescription(byte referencedClass) => referencedClass switch
    {
        TypeClass => "TYPE",
        XmlSchemaCollectionClass => "XML_SCHEMA_COLLECTION",
        PartitionFunctionClass => "PARTITION_FUNCTION",
        _ => "OBJECT_OR_COLUMN",
    };

    /// <summary><c>referencing_class</c> 7 — a filtered index, through the columns its filter reads.</summary>
    internal const byte IndexClass = 7;

    /// <summary><c>referencing_class</c> 12 — a database-scoped DDL trigger.</summary>
    internal const byte DatabaseDdlTriggerClass = 12;

    /// <summary>The separator that keeps a reference's name parts from colliding in the dedupe key.</summary>
    private const char KeySeparator = '\u0001';

    /// <summary>How one column of a referenced object is touched by the referencing definition.</summary>
    internal sealed class ColumnUse(string name)
    {
        public readonly string Name = name;

        /// <summary>The column is read — <c>is_selected</c>.</summary>
        public bool Selected;

        /// <summary>The column is written by an UPDATE's SET list or an INSERT's column list — <c>is_updated</c>.</summary>
        public bool Updated;

        /// <summary>The column is covered by a <c>*</c> rather than named — <c>is_select_all</c>.</summary>
        public bool SelectAll;
    }

    /// <summary>
    /// One (referencing entity, referenced entity) pair, keyed by the referenced
    /// name <em>as written</em> — which is what real stores, and why two
    /// spellings of one object are two rows.
    /// </summary>
    internal sealed class Reference(string? serverName, string? databaseName, string? schemaName, string entityName, byte referencedClass)
    {
        /// <summary>Leading segment of a four-part name; null otherwise.</summary>
        public readonly string? ServerName = serverName;

        /// <summary>Database segment of a three-part name; null when the reference is local.</summary>
        public readonly string? DatabaseName = databaseName;

        /// <summary>Schema as written — null for a name written without one, which real also reports as NULL.</summary>
        public readonly string? SchemaName = schemaName;

        public readonly string EntityName = entityName;

        /// <summary>What the reference names, as <c>referenced_class</c> numbers it.</summary>
        public readonly byte ReferencedClass = referencedClass;

        /// <summary>True when the referencing definition is schema bound — <c>is_schema_bound_reference</c>.</summary>
        public bool IsSchemaBound;

        /// <summary>True for an <c>EXEC</c> name written without its schema, which only the caller settles.</summary>
        public bool IsCallerDependent;

        /// <summary>
        /// True for a <c>q.m(…)</c> call whose qualifier names a column or a
        /// source of the statement: an XML or CLR type's method.
        /// </summary>
        public bool IsMethodCall;

        /// <summary>True when a statement with rows in scope calls it, whose columns its qualifier could name.</summary>
        public bool CalledWithRows;

        /// <summary>True when a statement with no rows in scope calls it.</summary>
        public bool CalledAlone;

        /// <summary>
        /// <c>is_ambiguous</c>, as <c>sys.sql_expression_dependencies</c>
        /// reports it: every call of the function could be a method of a
        /// column named as its schema (probed 2026-12-27 against SQL Server
        /// 2025).
        /// </summary>
        public bool IsAmbiguous => this.IsMethodCall || (this.CalledWithRows && !this.CalledAlone);

        /// <summary>
        /// True when a statement reads, writes or calls something under this
        /// name that isn't there, which leaves the report incomplete. An
        /// <c>EXEC</c> or a <c>TRUNCATE</c> of a missing object doesn't
        /// (probed 2026-10-06 and 2026-12-27 against SQL Server 2025).
        /// </summary>
        public bool IsGap;

        /// <summary>True when a statement that binds uses it, which is what the legacy pair stores.</summary>
        public bool IsBound;

        /// <summary>
        /// True when a statement that can't bind uses it — one naming a
        /// temporary table or something missing — which says nothing of how.
        /// </summary>
        public bool UsedUnbound;

        /// <summary>
        /// True for a synonym whose base names nothing: real reports the
        /// synonym's id but marks the row incomplete, with no use flags.
        /// </summary>
        public bool SynonymBaseMissing;

        /// <summary>
        /// The object a three-part name binds to in another database of the
        /// simulation, which <c>sys.dm_sql_referenced_entities</c> resolves —
        /// id, columns and all — where the catalog view and the legacy pair
        /// report no id (probed 2026-10-06 against SQL Server 2025).
        /// </summary>
        public SchemaObject? CrossDatabaseResolved;

        /// <summary>
        /// A statement read the object without reaching any of its columns
        /// (<c>SELECT 1 FROM t</c>), or wrote it without naming a column it
        /// writes — a <c>DELETE</c>, a <c>MERGE</c>'s insert — for which the
        /// legacy pair has a <c>referenced_minor_id = 0</c> row with the
        /// object's own flags beside any column rows.
        /// </summary>
        public bool IsUsedWhole;

        /// <summary>
        /// True when the definition names this entity as an object — a FROM
        /// source, a DML target, an <c>EXEC</c>, a function call — rather than
        /// reaching it only through a column. Drives whether the
        /// <c>referenced_minor_id = 0</c> row exists.
        /// </summary>
        public bool HasObjectReference;

        public bool IsSelected;

        public bool IsUpdated;

        public bool IsSelectAll;

        /// <summary>True for an <c>INSERT t VALUES …</c> that carries no column list.</summary>
        public bool IsInsertAll;

        /// <summary>Per-column detail, in the referenced object's own column order.</summary>
        public readonly List<ColumnUse> Columns = [];

        /// <summary>The object this reference resolves to, or null when nothing of that name exists.</summary>
        public SchemaObject? Resolved;

        /// <summary>The id of what a reference of another class than an object's resolves to, or null when nothing of that name exists.</summary>
        public int? ResolvedId;

        /// <summary>
        /// True for a trigger's <c>inserted</c> or <c>deleted</c>, which has no
        /// id where <c>sys.sql_expression_dependencies</c> lists it.
        /// </summary>
        public bool IsPseudoTable;

        /// <summary>
        /// The table an AFTER trigger's pseudo-table stands for to
        /// <c>sys.dm_sql_referenced_entities</c> and the legacy pair; an INSTEAD
        /// OF trigger's stands for nothing and has no columns (probed
        /// 2026-12-27 against SQL Server 2025).
        /// </summary>
        public SchemaObject? PseudoTableOf;

        /// <summary>The object whose columns the reference reaches: this database's, or another's for a three-part name.</summary>
        public SchemaObject? Bound => this.SynonymBaseMissing ? null : this.Resolved ?? this.CrossDatabaseResolved ?? this.PseudoTableOf;

        /// <summary>Whether a statement uses the object as more than a name: real's <c>is_all_columns_found</c>, but for a statement that can't bind.</summary>
        public bool IsUsed => this.IsSelected || this.IsUpdated || this.IsSelectAll || this.IsInsertAll;

        /// <summary><c>referenced_id</c> — NULL for another database's object, a caller-dependent name, a method or something missing.</summary>
        public int? ReferencedId =>
            this.ServerName is not null || this.IsCallerDependent || this.IsMethodCall ? null
            : this.ReferencedClass != ObjectOrColumnClass ? this.ResolvedId
            : this.Resolved?.ObjectId;
    }

    /// <summary>One entity that carries dependencies, together with what it references.</summary>
    internal sealed class Entity(
        int referencingId, int referencingMinorId, byte referencingClass,
        string schemaName, string entityName, string objectTypeCode, List<Reference> references)
    {
        public readonly int ReferencingId = referencingId;

        /// <summary>Nonzero only for a computed column, where it is the column's <c>column_id</c>.</summary>
        public readonly int ReferencingMinorId = referencingMinorId;

        /// <summary><see cref="ObjectOrColumnClass"/> or <see cref="DatabaseDdlTriggerClass"/>.</summary>
        public readonly byte ReferencingClass = referencingClass;

        public readonly string SchemaName = schemaName;

        public readonly string EntityName = entityName;

        /// <summary>The <c>sys.objects</c> type code, which <c>sp_depends</c> renders as a label.</summary>
        public readonly string ObjectTypeCode = objectTypeCode;

        public readonly List<Reference> References = references;
    }

    /// <summary>
    /// Every dependency-bearing entity in <paramref name="database"/>, ordered
    /// by referencing object id then minor id. Views, procedures, functions and
    /// DML triggers contribute their bodies; DDL triggers theirs under
    /// <see cref="DatabaseDdlTriggerClass"/>; a table contributes one entity per
    /// computed column and one per CHECK / DEFAULT constraint, all schema bound
    /// the way real records them. On <paramref name="includeIndexes"/> a
    /// filtered index contributes its filter under <see cref="IndexClass"/>,
    /// which only <c>sys.sql_expression_dependencies</c> reports — the legacy
    /// views, the referencing-entities DMVs and <c>sp_depends</c> don't list
    /// it (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static List<Entity> Enumerate(Database database, bool includeIndexes = false, Func<string, Database?>? otherDatabases = null)
    {
        List<Entity> entities = [];
        foreach (var (_, schema) in database.Schemas)
        {
            foreach (var (_, view) in schema.Views)
                AddModule(database, entities, view, schema.Name, otherDatabases);
            foreach (var (_, procedure) in schema.Procedures)
                AddModule(database, entities, procedure, schema.Name, otherDatabases);
            foreach (var (_, function) in schema.Functions)
                AddModule(database, entities, function, schema.Name, otherDatabases);
            foreach (var (_, trigger) in schema.Triggers)
                AddModule(database, entities, trigger, schema.Name, otherDatabases);
            foreach (var (_, table) in schema.HeapTables)
            {
                AddTableExpressions(database, entities, schema, table);
                if (includeIndexes)
                    AddFilteredIndexes(database, entities, schema, table);
            }
            foreach (var (_, policy) in schema.SecurityPolicies)
                AddSecurityPolicy(database, entities, schema, policy);
        }

        foreach (var (_, ddlTrigger) in database.DdlTriggers)
            AddModule(database, entities, ddlTrigger, Database.DefaultSchemaName, otherDatabases);

        entities.Sort(static (a, b) => a.ReferencingId != b.ReferencingId
            ? a.ReferencingId.CompareTo(b.ReferencingId)
            : a.ReferencingMinorId.CompareTo(b.ReferencingMinorId));
        return entities;
    }

    /// <summary>
    /// The entities <paramref name="module"/>, or without one the table,
    /// constraint or policy with id <paramref name="objectId"/>, carries, in
    /// minor-id order: a module's or a constraint's one, or a table's one per
    /// computed column — empty when it carries no dependency-bearing
    /// definition. With <paramref name="nothingBinds"/> set, no statement of
    /// the module tells how it uses what it names.
    /// </summary>
    internal static List<Entity> ForObject(Database database, int objectId, SchemaObject? module, string schemaName, Func<string, Database?>? otherDatabases = null, bool nothingBinds = false)
    {
        if (module is null)
            return Enumerate(database, otherDatabases: otherDatabases).FindAll(entity => entity.ReferencingId == objectId && entity.ReferencingClass == ObjectOrColumnClass);
        List<Entity> entities = [];
        AddModule(database, entities, module, schemaName, otherDatabases, nothingBinds);
        return entities;
    }

    /// <summary>
    /// The object id of the CHECK or DEFAULT constraint named
    /// <paramref name="name"/> on one of <paramref name="schema"/>'s tables, or
    /// null — the two constraint kinds whose expression carries dependencies.
    /// </summary>
    internal static int? ExpressionConstraintId(Database database, Schema schema, string name)
    {
        foreach (var (_, table) in schema.HeapTables)
        {
            foreach (var check in table.CheckConstraints)
            {
                if (database.Collation.Equals(check.Name, name))
                    return check.ObjectId;
            }
            foreach (var column in table.Columns)
            {
                if (column.DefaultConstraint is { } constraint && database.Collation.Equals(constraint.Name, name))
                    return constraint.ObjectId;
            }
        }
        return null;
    }

    /// <summary>
    /// Orders two referencing entities by schema, then name, under the catalog
    /// collation — the order real's referencing-entities DMV and
    /// <c>sp_depends</c>' "referenced by" set list them in (probed 2026-09-30
    /// against SQL Server 2025).
    /// </summary>
    internal static int CompareByName(Entity a, Entity b)
    {
        var bySchema = Collation.Catalog.Compare(a.SchemaName, b.SchemaName);
        return bySchema != 0 ? bySchema : Collation.Catalog.Compare(a.EntityName, b.EntityName);
    }

    /// <summary>
    /// The objects of <paramref name="database"/> that <paramref name="bodyText"/>
    /// names and that exist, each once — what a compiled module body depends on.
    /// </summary>
    internal static List<SchemaObject> ObjectsNamedBy(Database database, string bodyText)
    {
        List<SchemaObject> objects = [];
        foreach (var reference in AnalyzeBody(new Analysis(database, isSchemaBound: false, otherDatabases: null), bodyText))
        {
            if (reference.Resolved is { } resolved && !objects.Contains(resolved))
                objects.Add(resolved);
        }
        return objects;
    }

    /// <summary>
    /// A schema-bound security policy's predicates, one entity each with the
    /// predicate's id as its minor id: the target, the columns the arguments
    /// read, and the function. A policy that isn't schema bound records
    /// nothing (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    private static void AddSecurityPolicy(Database database, List<Entity> entities, Schema schema, SecurityPolicy policy)
    {
        if (!policy.State.IsSchemaBound)
            return;
        foreach (var predicate in policy.State.Predicates)
        {
            var target = new Reference(null, null, SchemaNameOf(database, predicate.Target), predicate.Target.Name, ObjectOrColumnClass)
            {
                IsSchemaBound = true,
                HasObjectReference = true,
                IsBound = true,
                IsSelected = true,
                Resolved = predicate.Target,
            };
            if (ColumnsOf(predicate.Target) is { } columns)
            {
                foreach (var column in columns)
                {
                    var reads = false;
                    foreach (var argument in predicate.Arguments)
                        argument.VisitColumnReferences(name => reads |= database.Collation.Equals(name.Leaf, column.Name));
                    if (reads)
                        target.Columns.Add(new ColumnUse(column.Name) { Selected = true });
                }
            }
            _ = database.Schemas.TryGetValue(predicate.FunctionSchema, out var functionSchema);
            var function = new Reference(null, null, predicate.FunctionSchema, predicate.FunctionName, ObjectOrColumnClass)
            {
                IsSchemaBound = true,
                HasObjectReference = true,
                IsBound = true,
                IsSelected = true,
                Resolved = functionSchema?.Functions.GetValueOrDefault(predicate.FunctionName),
            };
            entities.Add(new Entity(policy.ObjectId, predicate.Id, ObjectOrColumnClass, schema.Name, policy.Name, policy.ObjectTypeCode, [target, function]));
        }

        static string? SchemaNameOf(Database database, SchemaObject target)
        {
            foreach (var (name, candidate) in database.Schemas)
            {
                if (candidate.SchemaId == target.SchemaId)
                    return name;
            }
            return null;
        }
    }

    /// <summary>
    /// A module's entity: what its body names, and the types its parameters
    /// and its returned value are declared with (probed 2026-12-27 against SQL
    /// Server 2025).
    /// </summary>
    private static void AddModule(Database database, List<Entity> entities, SchemaObject module, string schemaName, Func<string, Database?>? otherDatabases, bool nothingBinds = false)
    {
        var (body, isSchemaBound) = module switch
        {
            View view => (view.BodyText, view.IsSchemaBound),
            Procedure procedure => (procedure.BodyText, false),
            UserDefinedFunction function => (function.BodyText, function.IsSchemaBound),
            Trigger trigger => (trigger.BodyText, false),
            DdlTrigger ddlTrigger => (ddlTrigger.BodyText, false),
            _ => ("", false),
        };
        var analysis = new Analysis(database, isSchemaBound, otherDatabases)
        {
            ModuleSchema = schemaName,
            NothingBinds = nothingBinds,
            Trigger = module as Trigger,
        };
        var references = AnalyzeBody(analysis, body);
        switch (module)
        {
            case Procedure procedure:
                foreach (var parameter in procedure.Parameters)
                    RecordParameterType(analysis, parameter.TableType, parameter.AliasType, parameter.XmlSchemaCollection);
                break;
            case UserDefinedFunction function:
                foreach (var parameter in function.Parameters)
                    RecordParameterType(analysis, parameter.TableType, parameter.AliasType, parameter.XmlSchemaCollection);
                if (function is ScalarFunction scalar)
                    RecordParameterType(analysis, null, scalar.ReturnAliasType, null);
                if (function is MultiStatementTableValuedFunction { OutputColumns: { } columns })
                {
                    foreach (var column in columns)
                        RecordParameterType(analysis, null, column.AliasType, column.XmlSchemaCollection);
                }
                break;
        }
        if (references.Count > 0)
        {
            entities.Add(new Entity(
                module.ObjectId, 0, module is DdlTrigger ? DatabaseDdlTriggerClass : ObjectOrColumnClass,
                schemaName, module.Name, module.ObjectTypeCode, references));
        }
    }

    private static void RecordParameterType(Analysis analysis, TableType? tableType, AliasType? aliasType, XmlSchemaCollection? collection)
    {
        var database = analysis.Database;
        if (tableType is not null)
            _ = analysis.Remember(new Reference(null, null, SchemaNameOf(database, tableType.SchemaId), tableType.Name, TypeClass) { ResolvedId = tableType.UserTypeId });
        if (aliasType is not null)
            _ = analysis.Remember(new Reference(null, null, aliasType.Schema.Name, aliasType.Name, TypeClass) { ResolvedId = aliasType.UserTypeId });
        if (collection is not null)
            _ = analysis.Remember(new Reference(null, null, SchemaNameOf(database, collection.SchemaId), collection.Name, XmlSchemaCollectionClass) { ResolvedId = collection.Id });
    }

    /// <summary>
    /// A table's own expression-bearing pieces: one entity per computed column
    /// (referencing the table itself, with the column's <c>column_id</c> as the
    /// referencing minor id) and one per CHECK / DEFAULT constraint (referencing
    /// under the constraint's own object id). All three are schema bound, and
    /// all three reach their own table's columns without an object-level
    /// reference to it — which is why real reports them as column rows with no
    /// <c>referenced_minor_id = 0</c> companion.
    /// </summary>
    private static void AddTableExpressions(Database database, List<Entity> entities, Schema schema, HeapTable table)
    {
        foreach (var column in table.Columns)
        {
            if (column.ComputedDefinition is not { } definition)
                continue;
            var references = AnalyzeExpression(database, schema, table, definition);
            if (references.Count > 0)
            {
                entities.Add(new Entity(
                    table.ObjectId, column.ColumnId, ObjectOrColumnClass,
                    schema.Name, table.Name, table.ObjectTypeCode, references));
            }
        }

        foreach (var check in table.CheckConstraints)
        {
            if (check.Definition is not { } definition)
                continue;
            var references = AnalyzeExpression(database, schema, table, definition);
            if (references.Count > 0)
                entities.Add(new Entity(check.ObjectId, 0, ObjectOrColumnClass, schema.Name, check.Name, "C ", references));
        }

        foreach (var column in table.Columns)
        {
            if (column.DefaultConstraint is not { } constraint || constraint.Definition is not { } definition)
                continue;
            var references = AnalyzeExpression(database, schema, table, definition);
            if (references.Count > 0)
                entities.Add(new Entity(constraint.ObjectId, 0, ObjectOrColumnClass, schema.Name, constraint.Name, "D ", references));
        }
    }

    /// <summary>
    /// A filtered index's entity: the index id as the referencing minor id
    /// under the table's own id, its filter's columns as schema-bound column
    /// references on the table.
    /// </summary>
    private static void AddFilteredIndexes(Database database, List<Entity> entities, Schema schema, HeapTable table)
    {
        foreach (var identity in table.IndexIdentities())
        {
            if (identity.Index is not { FilterDefinition: { } filter })
                continue;
            var references = AnalyzeExpression(database, schema, table, filter);
            if (references.Count > 0)
                entities.Add(new Entity(table.ObjectId, identity.IndexId, IndexClass, schema.Name, table.Name, table.ObjectTypeCode, references));
        }
    }

    /// <summary>
    /// Analyzes a computed-column / CHECK / DEFAULT expression: bare identifiers
    /// naming a column of <paramref name="owner"/> become column references on
    /// that table, and a qualified call resolving to a function becomes an
    /// object reference. Everything recorded here is schema bound.
    /// </summary>
    private static List<Reference> AnalyzeExpression(Database database, Schema schema, HeapTable owner, string definition)
    {
        Dictionary<string, Reference> byKey = new(StringComparer.OrdinalIgnoreCase);
        List<Reference> ordered = [];
        var analysis = new Analysis(database, isSchemaBound: true, otherDatabases: null);
        var tokens = Tokenize(definition);
        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i] is not Name)
                continue;
            // A default's sequence draw is an object reference to the sequence
            // (probed 2026-10-04 against SQL Server 2025).
            if (i + 3 < tokens.Count
                && tokens[i] is Name { Value: var next } && next.Equals("NEXT", StringComparison.OrdinalIgnoreCase)
                && tokens[i + 1] is Name { Value: var value } && value.Equals("VALUE", StringComparison.OrdinalIgnoreCase)
                && tokens[i + 2] is ReservedKeyword { Keyword: Keyword.For } && tokens[i + 3] is Name)
            {
                i += 3;
                if (BuildObjectReference(analysis, ReadName(tokens, ref i)) is { } sequenceReference)
                {
                    var recorded = Remember(byKey, ordered, sequenceReference);
                    recorded.HasObjectReference = true;
                    recorded.IsSchemaBound = true;
                    recorded.IsBound = true;
                }
                continue;
            }
            var name = ReadName(tokens, ref i);
            // A column may be qualified by its table (probed 2026-12-30).
            var ofOwner = name is { SegmentCount: 2, IsCall: false } && owner.Names.Equals(name.Qualifier, owner.Name);
            if (name.SegmentCount >= 2 && !ofOwner)
            {
                if (name.IsCall && BuildCallReference(analysis, name) is { } call)
                {
                    call.IsMethodCall = call.Bound is null && !database.Schemas.ContainsKey(name.Qualifier!);
                    var recorded = Remember(byKey, ordered, call);
                    recorded.HasObjectReference = true;
                    recorded.IsSchemaBound = true;
                    recorded.IsBound = true;
                }
                continue;
            }
            if (name.IsCall || FindColumn(owner, name.Leaf) is not { } column)
                continue;
            var reference = Remember(byKey, ordered, new Reference(null, null, schema.Name, owner.Name, ObjectOrColumnClass)
            {
                Resolved = owner,
                IsSchemaBound = true,
                IsBound = true,
            });
            // The column row exists, but its use flags stay 0: real reports none
            // for a computed column, CHECK or DEFAULT (probed 2026-09-29 against
            // SQL Server 2025 on sys.sql_dependencies and sp_depends).
            _ = ColumnFor(reference, column.Name);
        }
        return ordered;
    }

    /// <summary>
    /// Analyzes a module body into its reference set. The body is split into
    /// frames (a <c>;</c> or a statement-opening keyword at paren depth 0
    /// starts a new one) so each frame's column mentions attach to the objects
    /// that frame names, and so an UPDATE's SET list stays distinguishable from
    /// its WHERE; frames of one statement (an <c>INSERT</c> and its
    /// <c>SELECT</c>, a <c>WITH</c> and what follows it, the arms of a
    /// <c>UNION</c>) settle together.
    /// </summary>
    private static List<Reference> AnalyzeBody(Analysis analysis, string bodyText)
    {
        if (string.IsNullOrEmpty(bodyText))
            return analysis.Ordered;

        var tokens = Tokenize(bodyText);
        analysis.CteNames = DeclaredCteNames(tokens);
        var frame = new Frame(analysis, new Statement());
        for (var i = 0; i < tokens.Count; i++)
        {
            switch (tokens[i])
            {
                case Operator { Character: '(' }:
                    // EXEC ('…') names nothing.
                    if (frame.PendingSource == SourceRole.Procedure)
                        frame.PendingSource = SourceRole.None;
                    var isSource = frame.PendingSource == SourceRole.Selected;
                    frame.Parens.Push(new ParenGroup(
                        frame.Sources.Count, isSource, isExists: i > 0 && tokens[i - 1] is ReservedKeyword { Keyword: Keyword.Exists }, frame.Scope));
                    frame.Depth++;
                    // A join in parentheses is part of the query around it.
                    if (!isSource || OpensQuery(tokens, i))
                        frame.EnterScope(frame.Scope);
                    continue;
                case Operator { Character: ')' }:
                    frame.Depth--;
                    while (frame.FromListDepths.TryPeek(out var fromDepth) && fromDepth > frame.Depth)
                        _ = frame.FromListDepths.Pop();
                    if (frame.Depth <= 0)
                    {
                        frame.InInsertColumnList = false;
                        frame.InsertColumnListQualifier = null;
                        frame.InMergeInsertColumnList = false;
                    }
                    if (!frame.Parens.TryPop(out var group))
                        continue;
                    frame.Scope = group.OuterScope;
                    if (group.IsSource)
                    {
                        frame.PendingSource = SourceRole.None;
                        if (AliasOf(tokens, i) is { } derived)
                            frame.DerivedAliases[derived] = (group.FirstSource, frame.Sources.Count, frame.Scope);
                    }
                    continue;
                case Operator { Character: ',' } when frame.FromListDepths.TryPeek(out var listDepth) && listDepth == frame.Depth:
                    // A comma in a FROM list introduces the next source.
                    frame.PendingSource = SourceRole.Selected;
                    continue;
                case Operator { Character: ';' }:
                    frame = NextFrame(frame, sameStatement: false);
                    continue;
                case Operator { Character: '*' } when StarIsSelectAll(tokens, i):
                    frame.NoteStar(StarQualifier(tokens, i));
                    continue;
                case Operator { Character: '=' } when frame.InSetList && frame.LastMention is { } assigned:
                    assigned.Updated = true;
                    continue;
                case AtPrefixedString when frame.PendingSource == SourceRole.Procedure && !(i + 1 < tokens.Count && tokens[i + 1] is Operator { Character: '=' }):
                    // EXEC @name.
                    frame.PendingSource = SourceRole.None;
                    continue;
                case AtPrefixedString when frame.IsDeclare && frame.Depth == 0:
                    RecordDeclaredTypes(analysis, tokens, i + 1);
                    continue;
                case AtPrefixedString when frame.TakesSource:
                    // A table variable, or an xml variable's nodes('…'), holds
                    // nothing the module depends on.
                    _ = frame.TakePendingSource();
                    var isMethod = i + 3 < tokens.Count && tokens[i + 1] is Operator { Character: '.' } && tokens[i + 3] is Operator { Character: '(' };
                    if (AliasOf(tokens, isMethod ? PastParenGroup(tokens, i + 3) - 1 : i) is { } variableAlias)
                        _ = frame.LocalAliases.Add(variableAlias);
                    continue;
                case ReservedKeyword { Keyword: Keyword.For } when IsNextValueFor(tokens, i):
                    frame.PendingSource = SourceRole.Sequence;
                    continue;
                case ReservedKeyword { Keyword: Keyword.With } when i + 1 < tokens.Count && tokens[i + 1] is Operator { Character: '(' }:
                    // A source's hints, or the columns an OPENJSON reads.
                    i = PastParenGroup(tokens, i + 1) - 1;
                    continue;
                case ReservedKeyword { Keyword: Keyword.With } when !OpensCtes(tokens, i):
                    continue;
                case ReservedKeyword { Keyword: Keyword.Option } when i + 1 < tokens.Count && tokens[i + 1] is Operator { Character: '(' }:
                    i = PastParenGroup(tokens, i + 1) - 1;
                    continue;
                case ReservedKeyword { Keyword: Keyword.Delete or Keyword.Update } when i > 0 && tokens[i - 1] is ReservedKeyword { Keyword: Keyword.On or Keyword.For }:
                    // A foreign key's action, or what a cursor updates.
                    continue;
                case ReservedKeyword { Keyword: Keyword.Update } when i + 3 < tokens.Count && tokens[i + 1] is Operator { Character: '(' } && tokens[i + 2] is Name asked && tokens[i + 3] is Operator { Character: ')' }:
                    RecordUpdateTest(analysis, asked.Value);
                    i += 3;
                    continue;
                case ReservedKeyword keyword:
                    frame = ApplyKeyword(keyword.Keyword, frame, i > 0 ? (tokens[i - 1] as ReservedKeyword)?.Keyword : null);
                    continue;
                case UnquotedString { ContextualKeyword: ContextualKeyword.Apply or ContextualKeyword.Using }:
                    frame.PendingSource = SourceRole.Selected;
                    continue;
                case not Name:
                    continue;
            }

            if (frame.PendingSource == SourceRole.None && NamesResult(tokens, i))
            {
                // A derived table's alias may name its columns too.
                if (i + 1 < tokens.Count && tokens[i + 1] is Operator { Character: '(' })
                    i = PastParenGroup(tokens, i + 1) - 1;
                continue;
            }
            var name = ReadName(tokens, ref i);
            var role = frame.TakePendingSource();
            if (frame.IsDefinition)
                continue;
            switch (role)
            {
                case SourceRole.Procedure:
                    RecordProcedure(analysis, name, frame);
                    continue;
                case SourceRole.None when name.IsCall:
                    RecordCall(analysis, name, frame);
                    continue;
                case SourceRole.None:
                    frame.NoteColumn(name.SegmentCount >= 2 ? name.Qualifier : null, name.Leaf);
                    continue;
                default:
                    RecordSource(analysis, name, role, frame, tokens, i);
                    // The alias names the source, not a column.
                    if (i + 2 < tokens.Count && tokens[i + 1] is ReservedKeyword { Keyword: Keyword.As } && tokens[i + 2] is Name)
                        i += 2;
                    else if (i + 1 < tokens.Count && IsBareAlias(tokens[i + 1]))
                        i++;
                    continue;
            }
        }

        Settle(frame.Statement);
        return analysis.Ordered;
    }

    /// <summary>
    /// Records a trigger's <c>UPDATE(column)</c>, which real has read the
    /// column of the trigger's table or view under its bare name without naming
    /// the object (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    private static void RecordUpdateTest(Analysis analysis, string column)
    {
        if (analysis.Trigger?.Parent is not { } parent || FindColumnOf(parent, column) is not { } tested)
            return;
        var reference = Remember(analysis.ByKey, analysis.Ordered, new Reference(null, null, null, parent.Name, ObjectOrColumnClass) { Resolved = parent });
        reference.IsBound = true;
        reference.IsSelected = true;
        ColumnFor(reference, tested).Selected = true;
    }

    /// <summary>Whether the <c>WITH</c> at <paramref name="at"/> declares common table expressions, rather than being part of a clause (<c>WITH TIES</c>, <c>WITH ROLLUP</c>).</summary>
    private static bool OpensCtes(List<Token> tokens, int at) =>
        at + 2 < tokens.Count && tokens[at + 1] is Name && tokens[at + 2] is Operator { Character: '(' } or ReservedKeyword { Keyword: Keyword.As };

    /// <summary>
    /// The state one body's walk shares across its statement frames: the
    /// database names resolve in, the references recorded so far (deduplicated
    /// by name as written, kept in first-mention order), and how a name in
    /// another database resolves.
    /// </summary>
    private sealed class Analysis(Database database, bool isSchemaBound, Func<string, Database?>? otherDatabases)
    {
        /// <summary>The module's schema, where a name without one is looked for first.</summary>
        public string ModuleSchema = Database.DefaultSchemaName;

        /// <summary>The DML trigger the body is of; null for any other module.</summary>
        public Trigger? Trigger;

        /// <summary>The names the body's common table expressions declare.</summary>
        public HashSet<string> CteNames = [];

        /// <summary>Set for a module one of whose statements the binder refuses, which leaves none of them telling how it uses what it names.</summary>
        public bool NothingBinds;

        public readonly Database Database = database;

        public readonly bool IsSchemaBound = isSchemaBound;

        public readonly Func<string, Database?>? OtherDatabases = otherDatabases;

        public readonly Dictionary<string, Reference> ByKey = new(StringComparer.OrdinalIgnoreCase);

        public readonly List<Reference> Ordered = [];

        /// <summary>The reference recorded for <paramref name="candidate"/>'s name, itself if it is the first, put at <paramref name="position"/> among them.</summary>
        public Reference Remember(Reference candidate, int? position = null)
        {
            var reference = ModuleDependencies.Remember(this.ByKey, this.Ordered, candidate, position);
            reference.HasObjectReference = true;
            if (this.IsSchemaBound)
                reference.IsSchemaBound = true;
            return reference;
        }
    }

    /// <summary>A pair of parentheses the walk is inside: how many sources the frame had before it, whether it stands where a source does or behind <c>EXISTS</c>, and the scope around it.</summary>
    private readonly struct ParenGroup(int firstSource, bool isSource, bool isExists, int outerScope)
    {
        public readonly int FirstSource = firstSource;

        public readonly bool IsSource = isSource;

        public readonly bool IsExists = isExists;

        public readonly int OuterScope = outerScope;
    }

    /// <summary>One object a statement frame names: the reference, the alias it was introduced under, its role, and the scope it is in.</summary>
    /// <remarks>An <c>OUTPUT … INTO</c> target's alias is <see cref="OutputTargetAlias"/>, which nothing outside its column list reaches.</remarks>
    private struct FrameSource(Reference reference, string alias, SourceRole role, int scope)
    {
        public readonly Reference Reference = reference;

        public readonly string Alias = alias;

        public SourceRole Role = role;

        public readonly int Scope = scope;
    }

    /// <summary>The alias an <c>OUTPUT … INTO</c> target goes by, which no name can be.</summary>
    private const string OutputTargetAlias = "\u0001output";

    /// <summary>
    /// The frames of one statement, which binds whole or not at all: a
    /// temporary table or something missing in any of them leaves real's
    /// report without how the statement uses anything it names (probed
    /// 2026-12-27 against SQL Server 2025).
    /// </summary>
    private sealed class Statement
    {
        public readonly List<Frame> Frames = [];

        public bool Unbound;

        /// <summary>Whether <paramref name="alias"/> names a source of the statement.</summary>
        public bool Introduces(string alias) => this.Frames.Exists(frame =>
            frame.LocalAliases.Contains(alias) || frame.DerivedAliases.ContainsKey(alias) || frame.Sources.Exists(source => string.Equals(source.Alias, alias, StringComparison.OrdinalIgnoreCase)));

        /// <summary>Whether <paramref name="column"/> may be a column of one of the statement's sources, which it is taken for where one is a derived table, a table variable or the like.</summary>
        public bool HasColumn(string column) => this.Frames.Exists(frame =>
            frame.LocalAliases.Count != 0 || frame.DerivedAliases.Count != 0 || frame.Sources.Exists(source => FindColumnOf(source.Reference.Bound, column) is not null));
    }

    /// <summary>What the keyword before a name says the name is.</summary>
    private enum SourceRole
    {
        None,

        /// <summary>A FROM / JOIN / APPLY / USING source.</summary>
        Selected,

        /// <summary>An UPDATE / DELETE / MERGE target.</summary>
        Updated,

        /// <summary>An INSERT target, which also decides <c>is_insert_all</c>.</summary>
        InsertTarget,

        /// <summary>An <c>EXEC</c> name.</summary>
        Procedure,

        /// <summary>A <c>NEXT VALUE FOR</c> sequence, which real records with no read or write flag.</summary>
        Sequence,

        /// <summary>A <c>TRUNCATE</c> target, recorded with no flag either.</summary>
        Truncated,

        /// <summary>The source a write through a derived table or a common table expression changes.</summary>
        UpdatedThrough,
    }

    /// <summary>
    /// One statement's accumulation: the objects it names, the identifiers it
    /// mentions, and the cursor state (paren depth, SET-list position, pending
    /// source role) the walk needs while it runs.
    /// </summary>
    private sealed class Frame
    {
        public readonly Analysis Analysis;

        public readonly Statement Statement;

        public Frame(Analysis analysis, Statement statement)
        {
            this.Analysis = analysis;
            this.Statement = statement;
            statement.Frames.Add(this);
        }

        public int Depth;

        /// <summary>The parentheses open around the walk.</summary>
        public readonly Stack<ParenGroup> Parens = new();

        /// <summary>The scope the walk is in, an index into <see cref="ScopeParents"/>; 0 is the statement's own.</summary>
        public int Scope;

        /// <summary>
        /// Each scope's enclosing one, -1 for the statement's own. A scope is a
        /// query in parentheses, one arm of a <c>UNION</c> there, or any other
        /// group, and a name reaches the sources of its scope and of those
        /// around it.
        /// </summary>
        public readonly List<int> ScopeParents = [-1];

        /// <summary>Enters a scope of its own inside <paramref name="parent"/>.</summary>
        public void EnterScope(int parent)
        {
            this.Scope = this.ScopeParents.Count;
            this.ScopeParents.Add(parent);
        }

        /// <summary>How many scopes out from <paramref name="scope"/> the one at <paramref name="source"/> is, or -1 where it isn't around it.</summary>
        public int Reach(int scope, int source)
        {
            for (var distance = 0; scope >= 0; distance++, scope = this.ScopeParents[scope])
            {
                if (scope == source)
                    return distance;
            }
            return -1;
        }

        /// <summary>
        /// True inside a <c>MERGE</c>'s <c>WHEN NOT MATCHED THEN INSERT (…)</c>
        /// column list, whose names real records nothing for: the insert is a
        /// whole-object write (probed 2026-10-06 against SQL Server 2025).
        /// </summary>
        public bool InMergeInsertColumnList;

        /// <summary>
        /// The one-part name an UPDATE or DELETE writes, with where among the
        /// references it was met — an alias the statement's FROM introduces
        /// (<c>UPDATE x … FROM dbo.t x</c>), else an object — settled once the
        /// frame's sources are known.
        /// </summary>
        public (BodyName Name, int Position)? PendingTarget;

        /// <summary>The calls the frame makes, settled once its sources are known.</summary>
        public readonly List<(Reference Reference, BodyName Name, int Scope)> Calls = [];

        /// <summary>What the frame names that isn't one of its sources: a sequence, a procedure, a truncated table.</summary>
        public readonly List<Reference> Others = [];

        /// <summary>The aliases of the frame's sources that record nothing: temporary tables, table variables, common table expressions, an <c>xml</c> column's nodes.</summary>
        public readonly HashSet<string> LocalAliases = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The derived tables of the frame, with the range of <see cref="Sources"/> each reads and the scope it is in.</summary>
        public readonly Dictionary<string, (int First, int End, int Scope)> DerivedAliases = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>True for a <c>DECLARE</c>, whose variables' types are references.</summary>
        public bool IsDeclare;

        /// <summary>True for a statement changing a definition or a permission, or <c>UPDATE STATISTICS</c>, which real records nothing of.</summary>
        public bool IsDefinition;

        /// <summary>True for a <c>FETCH</c>, whose <c>FROM</c> names a cursor.</summary>
        public bool IsFetch;

        /// <summary>True for a <c>WITH</c>'s common table expressions, up to the statement they are for.</summary>
        public bool IsCtes;

        /// <summary>True for an <c>INSERT</c> up to its <c>VALUES</c>, <c>SELECT</c> or <c>EXEC</c>.</summary>
        public bool IsInsert;

        /// <summary>What a write through one of the frame's common table expressions records of its source, once the statement is known to bind.</summary>
        public Action? WrittenThrough;

        /// <summary>The targets the frame inserts into without a column list.</summary>
        public readonly List<Reference> InsertsAll = [];

        /// <summary>True for an <c>INSERT</c>, its rows wherever they come from.</summary>
        public bool InsertsRows;

        /// <summary>True for a <c>DELETE</c>.</summary>
        public bool IsDelete;

        /// <summary>True once the frame reads a <c>FROM</c>.</summary>
        public bool HasFrom;

        /// <summary>Whether a call in the frame has rows in scope.</summary>
        public bool HasRows => this.HasFrom || this.IsUpdateFrame || this.IsDelete || this.IsMergeFrame;

        /// <summary>Whether the next name is a table the statement reads or writes.</summary>
        public bool TakesSource => this.PendingSource is SourceRole.Selected or SourceRole.Updated or SourceRole.InsertTarget;

        /// <summary>
        /// The <c>CASE</c> expressions open in the frame, whose <c>END</c>
        /// closes the expression rather than the statement.
        /// </summary>
        public int CaseDepth;

        /// <summary>Set by an introducer keyword; consumed by the next name.</summary>
        public SourceRole PendingSource;

        /// <summary>True once an <c>UPDATE</c> opened this frame, so its <c>SET</c> is an assignment list.</summary>
        public bool IsUpdateFrame;

        /// <summary>True between an UPDATE's <c>SET</c> and the clause that ends its assignment list.</summary>
        public bool InSetList;

        /// <summary>True from an UPDATE's <c>SET</c> on, so the next one is a statement of its own.</summary>
        public bool HasSetList;

        /// <summary>True while the walk is inside an INSERT target's column list.</summary>
        public bool InInsertColumnList;

        /// <summary>
        /// The INSERT target's alias, stamped on every mention the column list
        /// yields so the written columns land on that target rather than on
        /// every source the frame reads.
        /// </summary>
        public string? InsertColumnListQualifier;

        /// <summary>True once a <c>MERGE</c> opened this frame, so its WHEN clauses' verbs stay inside it.</summary>
        public bool IsMergeFrame;

        /// <summary>
        /// The paren depths whose <c>FROM</c> list the walk is inside, innermost
        /// on top, so a comma at that depth introduces another source.
        /// </summary>
        public readonly Stack<int> FromListDepths = new();

        /// <summary>Notes a <c>FROM</c> opening its source list at the current depth.</summary>
        public void OpenFromList()
        {
            this.HasFrom = true;
            if (!this.FromListDepths.TryPeek(out var top) || top != this.Depth)
                this.FromListDepths.Push(this.Depth);
        }

        /// <summary>Notes a clause that ends the <c>FROM</c> list at the current depth.</summary>
        public void CloseFromList()
        {
            if (this.FromListDepths.TryPeek(out var top) && top == this.Depth)
                _ = this.FromListDepths.Pop();
        }

        /// <summary>The most recent mention, so an <c>=</c> can mark it written.</summary>
        public Mention? LastMention;

        /// <summary>Objects this frame names, with the alias, role and scope each was introduced under.</summary>
        public readonly List<FrameSource> Sources = [];

        /// <summary>Identifiers this frame mentions that could be columns.</summary>
        public readonly List<Mention> Mentions = [];

        /// <summary>The scope each <c>*</c> was written in, and its qualifier or null.</summary>
        public readonly List<(int Scope, string? Qualifier)> Stars = [];

        public SourceRole TakePendingSource()
        {
            var role = this.PendingSource;
            this.PendingSource = SourceRole.None;
            return role;
        }

        public void NoteColumn(string? qualifier, string name, int? scope = null)
        {
            if (this.InMergeInsertColumnList)
                return;
            var mention = new Mention(
                this.InInsertColumnList ? this.InsertColumnListQualifier ?? qualifier : qualifier,
                name,
                scope ?? this.Scope)
            {
                Updated = this.InInsertColumnList,
            };
            this.Mentions.Add(mention);
            this.LastMention = mention;
        }

        public void NoteStar(string? qualifier)
        {
            // EXISTS (SELECT * …) reads no column (probed 2026-12-27 against
            // SQL Server 2025), though a qualified star there reads its source's.
            if (qualifier is not null || !this.Parens.TryPeek(out var group) || !group.IsExists)
                this.Stars.Add((this.Scope, qualifier));
        }

        /// <summary>Whether a <c>*</c> covers <paramref name="source"/>.</summary>
        public bool IsStarred(FrameSource source) => this.Stars.Exists(star => star.Qualifier is null
            ? star.Scope == source.Scope
            : this.Reach(star.Scope, source.Scope) >= 0 && string.Equals(star.Qualifier, source.Alias, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// One identifier a statement frame mentions that could name a column of a
    /// source it reads. <see cref="Qualifier"/> is what the reference was
    /// written under — an alias or a table name — and is what keeps
    /// <c>a.id</c> off a joined <c>b</c> that also has an <c>id</c>.
    /// </summary>
    private sealed class Mention(string? qualifier, string name, int scope)
    {
        public readonly string? Qualifier = qualifier;

        public readonly string Name = name;

        /// <summary>The scope the mention is in, which bounds the sources it can see.</summary>
        public readonly int Scope = scope;

        /// <summary>True for an UPDATE SET-list target or an INSERT column-list entry.</summary>
        public bool Updated;
    }

    /// <summary>
    /// Applies a reserved keyword's effect on the frame — starting a new one,
    /// arming a source role, or moving in and out of an UPDATE's SET list.
    /// </summary>
    private static Frame ApplyKeyword(Keyword keyword, Frame frame, Keyword? previous)
    {
        if (frame.Depth > 0)
        {
            // A nested query's own clauses keep feeding the enclosing frame: its
            // sources and columns belong to the same statement, which is what
            // makes a correlated predicate attach to the outer object too. Only
            // the source-introducing and source-ending keywords matter here —
            // a nested SELECT must disarm a role an enclosing APPLY armed, or
            // the nested projection's first name would be read as a source.
            switch (keyword)
            {
                case Keyword.From:
                    frame.PendingSource = SourceRole.Selected;
                    frame.OpenFromList();
                    break;
                case Keyword.Join:
                    frame.PendingSource = SourceRole.Selected;
                    break;
                case Keyword.On or Keyword.Values:
                    frame.PendingSource = SourceRole.None;
                    break;
                case Keyword.Select or Keyword.Where or Keyword.Group or Keyword.Order or Keyword.Having or Keyword.For:
                    frame.PendingSource = SourceRole.None;
                    frame.CloseFromList();
                    break;
                case Keyword.Union or Keyword.Except or Keyword.Intersect:
                    frame.CloseFromList();
                    frame.EnterScope(frame.ScopeParents[frame.Scope]);
                    break;
            }
            return frame;
        }

        switch (keyword)
        {
            case Keyword.Update when frame.IsMergeFrame:
                // MERGE's WHEN MATCHED THEN UPDATE SET … writes the merge
                // target, so the verb opens an assignment list inside the merge
                // frame rather than a statement of its own.
                frame.IsUpdateFrame = true;
                return frame;
            case Keyword.Insert when frame.IsMergeFrame:
                // WHEN NOT MATCHED THEN INSERT (cols) — the column list opens
                // immediately and its closing paren ends it; real records
                // nothing for its names.
                frame.InMergeInsertColumnList = true;
                return frame;
            case Keyword.Delete when frame.IsMergeFrame:
                return frame;
            case Keyword.Update:
                var updateFrame = NextFrame(frame, sameStatement: frame.IsCtes);
                updateFrame.PendingSource = SourceRole.Updated;
                updateFrame.IsUpdateFrame = true;
                return updateFrame;
            case Keyword.Insert:
                var insertFrame = NextFrame(frame, sameStatement: frame.IsCtes);
                insertFrame.PendingSource = SourceRole.InsertTarget;
                insertFrame.IsInsert = true;
                insertFrame.InsertsRows = true;
                return insertFrame;
            case Keyword.Merge:
                var mergeFrame = NextFrame(frame, sameStatement: frame.IsCtes);
                mergeFrame.PendingSource = SourceRole.Updated;
                mergeFrame.IsMergeFrame = true;
                return mergeFrame;
            case Keyword.Delete:
                var deleteFrame = NextFrame(frame, sameStatement: frame.IsCtes);
                deleteFrame.PendingSource = SourceRole.Updated;
                deleteFrame.IsDelete = true;
                return deleteFrame;
            case Keyword.Exec or Keyword.Execute:
                var execFrame = NextFrame(frame, sameStatement: frame.IsInsert);
                execFrame.PendingSource = SourceRole.Procedure;
                return execFrame;
            case Keyword.Set:
                // An UPDATE's SET opens its assignment list rather than a new
                // statement, so the target and the columns it writes stay
                // together; every other SET is a statement of its own.
                if (!frame.IsUpdateFrame || (frame.HasSetList && !frame.IsMergeFrame))
                    return NextFrame(frame, sameStatement: false);
                frame.InSetList = true;
                frame.HasSetList = true;
                return frame;
            case Keyword.From when frame.IsFetch:
                return frame;
            case Keyword.From or Keyword.Join:
                // FROM keeps a still-unfilled DML target role (DELETE FROM t);
                // otherwise the name it introduces is read, not written.
                if (frame.PendingSource != SourceRole.Updated)
                    frame.PendingSource = SourceRole.Selected;
                if (keyword == Keyword.From)
                    frame.OpenFromList();
                frame.InSetList = false;
                return frame;
            case Keyword.For:
                frame.CloseFromList();
                return frame;
            case Keyword.Into:
                // INSERT INTO t / MERGE INTO t — the armed target role carries
                // through INTO. SELECT … INTO creates a table rather than
                // referencing one, so an unarmed INTO introduces nothing but
                // behind a write, where it is OUTPUT's.
                if (frame.PendingSource == SourceRole.None && (frame.IsInsert || frame.IsUpdateFrame || frame.IsDelete || frame.IsMergeFrame))
                    frame.PendingSource = SourceRole.InsertTarget;
                return frame;
            case Keyword.Where or Keyword.Having or Keyword.Group or Keyword.Order or Keyword.On or Keyword.Values:
                frame.InSetList = false;
                frame.PendingSource = SourceRole.None;
                if (keyword is not (Keyword.On or Keyword.Values))
                    frame.CloseFromList();
                if (keyword == Keyword.Values)
                    frame.IsInsert = false;
                return frame;
            case Keyword.Case:
                frame.CaseDepth++;
                return frame;
            case Keyword.End when frame.CaseDepth > 0:
                frame.CaseDepth--;
                return frame;
            case Keyword.Select:
                // The rows of an INSERT, a WITH's statement, a UNION's next
                // arm or a cursor's query.
                return NextFrame(frame, sameStatement: frame.IsInsert || frame.IsCtes
                    || previous is Keyword.Union or Keyword.All or Keyword.Except or Keyword.Intersect or Keyword.For);
            case Keyword.With:
                var cteFrame = NextFrame(frame, sameStatement: previous == Keyword.For);
                cteFrame.IsCtes = true;
                return cteFrame;
            case Keyword.Declare:
                var declareFrame = NextFrame(frame, sameStatement: false);
                declareFrame.IsDeclare = true;
                return declareFrame;
            case Keyword.Fetch:
                var fetchFrame = NextFrame(frame, sameStatement: false);
                fetchFrame.IsFetch = true;
                return fetchFrame;
            case Keyword.Truncate:
                var truncateFrame = NextFrame(frame, sameStatement: false);
                truncateFrame.PendingSource = SourceRole.Truncated;
                return truncateFrame;
            case Keyword.Create or Keyword.Alter or Keyword.Drop:
                var definitionFrame = NextFrame(frame, sameStatement: false);
                definitionFrame.IsDefinition = true;
                return definitionFrame;
            case Keyword.Statistics:
                frame.PendingSource = SourceRole.None;
                frame.IsDefinition = true;
                return frame;
            case Keyword.If or Keyword.While or Keyword.Return
                or Keyword.Print or Keyword.Begin or Keyword.End or Keyword.RaisError or Keyword.WaitFor
                or Keyword.Open or Keyword.Close or Keyword.Deallocate or Keyword.Use
                or Keyword.Grant or Keyword.Revoke or Keyword.Deny
                or Keyword.Commit or Keyword.Rollback or Keyword.Save
                or Keyword.Break or Keyword.Continue:
                return NextFrame(frame, sameStatement: false);
            default:
                return frame;
        }
    }

    /// <summary>
    /// The frame after <paramref name="frame"/>, which goes on with its
    /// statement or, the statement settled, begins another.
    /// </summary>
    private static Frame NextFrame(Frame frame, bool sameStatement)
    {
        if (sameStatement)
            return new Frame(frame.Analysis, frame.Statement);
        Settle(frame.Statement);
        return new Frame(frame.Analysis, new Statement());
    }

    /// <summary>
    /// Settles what a finished statement's frames could only decide with all
    /// of it read — what an <c>UPDATE</c>'s target and each call are, and
    /// whether the statement binds — and records how it uses what it names.
    /// </summary>
    private static void Settle(Statement statement)
    {
        foreach (var frame in statement.Frames)
        {
            SettleTarget(frame);
            SettleCalls(frame);
        }
        foreach (var frame in statement.Frames)
        {
            if (statement.Unbound || frame.Analysis.NothingBinds)
                NoteUnbound(frame);
            else
                Fold(frame);
        }
    }

    /// <summary>
    /// Finds what the one-part name an <c>UPDATE</c> or <c>DELETE</c> writes
    /// is: a source's alias, a derived table or common table expression the
    /// write goes through, or an object of its own.
    /// </summary>
    private static void SettleTarget(Frame frame)
    {
        var sources = frame.Sources;
        if (frame.PendingTarget is not var (name, position))
        {
            if ((frame.IsUpdateFrame || frame.IsDelete) && !frame.IsMergeFrame && sources is [{ Role: SourceRole.Updated } target, ..])
                _ = WritesSource(target.Reference);
            return;
        }
        // A subquery's sources are none the statement writes.
        var aliased = sources.FindIndex(source => source.Scope == 0 && string.Equals(source.Alias, name.Leaf, StringComparison.OrdinalIgnoreCase));
        if (aliased >= 0)
        {
            var source = sources[aliased];
            source.Role = SourceRole.Updated;
            sources[aliased] = source;
            return;
        }
        if (frame.DerivedAliases.TryGetValue(name.Leaf, out var derived) && derived.Scope == 0)
        {
            WriteThrough(frame, frame, derived.First, derived.End);
            return;
        }
        if (frame.LocalAliases.Contains(name.Leaf))
            return;
        if (frame.Analysis.CteNames.Contains(name.Leaf) && frame.Statement.Frames.Find(static other => other.IsCtes) is { } ctes)
        {
            WriteThrough(frame, ctes, 0, ctes.Sources.Count);
            return;
        }
        var reference = frame.Analysis.Remember(BuildObjectReference(frame.Analysis, name) ?? new Reference(null, null, null, name.Leaf, ObjectOrColumnClass), position);
        if (!WritesSource(reference))
            sources.Insert(0, new FrameSource(reference, name.Leaf, SourceRole.Updated, 0));
        NoteIfMissing(frame, reference);

        // UPDATE dbo.t … FROM dbo.t x writes the source its FROM names.
        bool WritesSource(Reference written)
        {
            var at = sources.FindIndex(source => source.Scope == 0 && source.Role == SourceRole.Selected && ReferenceEquals(source.Reference, written));
            if (at < 0)
                return false;
            var source = sources[at];
            source.Role = SourceRole.Updated;
            sources[at] = source;
            return true;
        }
    }

    /// <summary>
    /// Records a write through a derived table or common table expression
    /// against the source among <paramref name="holder"/>'s that has the
    /// column it sets, or the first one.
    /// </summary>
    private static void WriteThrough(Frame frame, Frame holder, int first, int end)
    {
        if (first >= end)
            return;
        var set = frame.Mentions.Find(static mention => mention.Updated)?.Name;
        var written = first;
        for (var i = first; i < end && set is not null; i++)
        {
            if (FindColumnOf(holder.Sources[i].Reference.Bound, set) is null)
                continue;
            written = i;
            break;
        }
        if (ReferenceEquals(frame, holder))
        {
            var source = holder.Sources[written];
            source.Role = SourceRole.UpdatedThrough;
            holder.Sources[written] = source;
            return;
        }
        var target = holder.Sources[written].Reference;
        holder.WrittenThrough = () =>
        {
            target.IsUpdated = true;
            if (frame.IsUpdateFrame || frame.IsDelete)
            {
                // Real has the sources used whole beside the write (probed
                // 2026-12-27 against SQL Server 2025).
                foreach (var source in holder.Sources)
                    source.Reference.IsUsedWhole = true;
                return;
            }
            foreach (var mention in frame.Mentions)
            {
                if (mention.Updated && FindColumnOf(target.Bound, mention.Name) is { } column)
                    ColumnFor(target, column).Updated = true;
            }
        };
    }

    /// <summary>
    /// Tells the methods among a frame's calls — <c>doc.value('…')</c>,
    /// <c>t.c.query('…')</c>, whose qualifier names a column or a source of the
    /// statement — from the functions, a missing one of which keeps the
    /// statement from binding.
    /// </summary>
    private static void SettleCalls(Frame frame)
    {
        foreach (var (reference, name, scope) in frame.Calls)
        {
            var isMethod = name.SegmentCount == 3
                ? frame.Statement.Introduces(name[0])
                : reference.Resolved is null && !frame.Analysis.Database.Schemas.ContainsKey(name.Qualifier!) && frame.Statement.HasColumn(name.Qualifier!);
            if (isMethod)
            {
                reference.IsMethodCall = true;
                frame.NoteColumn(name.SegmentCount == 3 ? name[0] : null, name.Qualifier!, scope);
                continue;
            }
            if (frame.HasRows)
                reference.CalledWithRows = true;
            else
                reference.CalledAlone = true;
            NoteIfMissing(frame, reference);
        }
    }

    /// <summary>Notes a name that finds nothing, which keeps its statement from binding.</summary>
    private static void NoteIfMissing(Frame frame, Reference reference)
    {
        if (reference.Bound is not null || reference.IsPseudoTable || (reference.DatabaseName is not null && frame.Analysis.OtherDatabases is null))
            return;
        reference.IsGap = true;
        // What a linked server's name finds isn't known here.
        if (reference.ServerName is null)
            frame.Statement.Unbound = true;
    }

    /// <summary>
    /// Records a frame of a statement that can't bind: it names what it names,
    /// an alias it writes among them, and says nothing of how it uses any
    /// (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    private static void NoteUnbound(Frame frame)
    {
        foreach (var source in frame.Sources)
            source.Reference.UsedUnbound = true;
        foreach (var (reference, _, _) in frame.Calls)
            reference.UsedUnbound = true;
        foreach (var other in frame.Others)
            other.UsedUnbound = true;
        if (frame.PendingTarget is var (name, position)
            && (frame.LocalAliases.Contains(name.Leaf) || frame.DerivedAliases.ContainsKey(name.Leaf) || frame.Sources.Exists(source => source.Scope == 0 && string.Equals(source.Alias, name.Leaf, StringComparison.OrdinalIgnoreCase))))
        {
            frame.Analysis.Remember(BuildObjectReference(frame.Analysis, name) ?? new Reference(null, null, null, name.Leaf, ObjectOrColumnClass), position).UsedUnbound = true;
        }
    }

    /// <summary>
    /// Folds a finished frame's column mentions onto the objects it named. A
    /// source's column rows are the identifiers the frame mentioned that the
    /// source actually has — or every column it has, when a <c>*</c> covering
    /// it was written, which is how real reports a <c>SELECT *</c> (all columns
    /// <c>is_select_all</c>, none <c>is_selected</c>, even one the WHERE names
    /// separately). A reference real can't find carries no use flags at all
    /// (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    private static void Fold(Frame frame)
    {
        var sources = frame.Sources;
        foreach (var source in sources)
            source.Reference.IsBound = true;
        foreach (var (reference, _, _) in frame.Calls)
            reference.IsBound = true;
        frame.WrittenThrough?.Invoke();
        // The legacy pair keeps no row for an INSERT's EXEC, for one of
        // anything but a procedure or function, or for a TRUNCATE (probed
        // 2026-12-27 against SQL Server 2025).
        if (!frame.Statement.Frames[0].InsertsRows)
        {
            foreach (var other in frame.Others)
                other.IsBound |= other.Resolved is null or Procedure or ScalarFunction or Synonym or Sequence;
        }
        foreach (var whole in frame.InsertsAll)
            whole.IsInsertAll = true;

        var aliases = new HashSet<string>(frame.LocalAliases, StringComparer.OrdinalIgnoreCase);
        aliases.UnionWith(frame.DerivedAliases.Keys);
        foreach (var source in sources)
            _ = aliases.Add(source.Alias);

        var starred = new bool[sources.Count];
        var read = new bool[sources.Count];
        var written = new bool[sources.Count];
        for (var i = 0; i < sources.Count; i++)
        {
            var (reference, role) = (sources[i].Reference, sources[i].Role);
            if (reference.Bound is null && !reference.IsPseudoTable)
                continue;
            var columns = ColumnsOf(reference.Bound);
            // Real writes a pseudo-table's star out as its columns.
            starred[i] = columns is not null && frame.IsStarred(sources[i]);
            switch (role)
            {
                case SourceRole.Selected:
                    reference.IsSelected |= !starred[i] || reference.IsPseudoTable;
                    break;
                case SourceRole.Updated or SourceRole.InsertTarget or SourceRole.UpdatedThrough:
                    reference.IsUpdated = true;
                    break;
            }
            if (!starred[i])
                continue;
            read[i] = true;
            reference.IsSelectAll |= !reference.IsPseudoTable;
            foreach (var column in columns!)
            {
                var use = ColumnFor(reference, column.Name);
                if (reference.IsPseudoTable)
                    use.Selected = true;
                else
                    use.SelectAll = true;
            }
        }

        var reached = new List<int>();
        foreach (var mention in frame.Mentions)
        {
            reached.Clear();
            for (var i = 0; i < sources.Count; i++)
            {
                if (!starred[i]
                    && frame.Reach(mention.Scope, sources[i].Scope) >= 0
                    && FindColumnOf(sources[i].Reference.Bound, mention.Name) is not null
                    && MentionReaches(mention, sources[i].Alias, aliases))
                {
                    reached.Add(i);
                }
            }
            if (mention.Qualifier is null && reached.Count > 1)
            {
                // An unqualified SET-list target binds the statement's target;
                // any other unqualified name binds the innermost scope that has
                // the column, as the binder resolves it.
                if (mention.Updated && reached.Exists(i => sources[i].Role is SourceRole.Updated or SourceRole.InsertTarget))
                {
                    _ = reached.RemoveAll(i => sources[i].Role is not (SourceRole.Updated or SourceRole.InsertTarget));
                }
                else
                {
                    var nearest = reached.Min(i => frame.Reach(mention.Scope, sources[i].Scope));
                    _ = reached.RemoveAll(i => frame.Reach(mention.Scope, sources[i].Scope) != nearest);
                }
            }
            foreach (var i in reached)
            {
                var use = ColumnFor(sources[i].Reference, FindColumnOf(sources[i].Reference.Bound, mention.Name)!);
                if (mention.Updated)
                {
                    use.Updated = true;
                    written[i] = true;
                }
                else
                {
                    use.Selected = true;
                    read[i] = true;
                }
            }
        }

        // A statement that reads or writes an object without reaching one of
        // its columns uses the whole object, which the legacy pair records
        // as an object row even beside the columns other statements reach.
        for (var i = 0; i < sources.Count; i++)
        {
            var reference = sources[i].Reference;
            if (ColumnsOf(reference.Bound) is null)
                continue;
            reference.IsUsedWhole |= !(sources[i].Role == SourceRole.Selected ? read[i] : written[i]);
        }
    }

    /// <summary>The column of <paramref name="bound"/> named <paramref name="name"/>, spelled as the object spells it, or null.</summary>
    private static string? FindColumnOf(SchemaObject? bound, string name)
    {
        if (ColumnsOf(bound) is not { } columns)
            return null;
        foreach (var column in columns)
        {
            if (string.Equals(column.Name, name, StringComparison.OrdinalIgnoreCase))
                return column.Name;
        }
        return null;
    }

    /// <summary>
    /// Whether a mention can name a column of the source introduced under
    /// <paramref name="alias"/>. An unqualified mention reaches every source in
    /// the frame but an <c>OUTPUT … INTO</c> target; a qualified one reaches its
    /// own source, and reaches all of them when its qualifier names no source
    /// the frame knows.
    /// </summary>
    private static bool MentionReaches(Mention mention, string alias, HashSet<string> aliases) =>
        alias == OutputTargetAlias ? mention.Qualifier == OutputTargetAlias
        : mention.Qualifier is not { } qualifier
        || string.Equals(qualifier, alias, StringComparison.OrdinalIgnoreCase)
        || !aliases.Contains(qualifier);

    /// <summary>
    /// Records a FROM / JOIN / DML-target name. A CTE, a temporary table and a
    /// table variable are no schema object, so none produces a row, matching
    /// real, though a temporary table keeps the statement from binding. A
    /// one-part name no object carries is a missing object, which real lists
    /// with a NULL schema; an UPDATE or DELETE target's waits for the sources,
    /// one of which it may be the alias of.
    /// </summary>
    private static void RecordSource(
        Analysis analysis, BodyName name, SourceRole role, Frame frame, List<Token> tokens, int leafIndex)
    {
        if (role == SourceRole.Updated && name.SegmentCount == 1 && !frame.IsMergeFrame && name.Leaf[0] != '#')
        {
            frame.PendingTarget = (name, analysis.Ordered.Count);
            return;
        }
        var alias = role == SourceRole.InsertTarget ? null : AliasOf(tokens, name.IsCall ? PastParenGroup(tokens, leafIndex + 1) - 1 : leafIndex);
        if (name.Leaf[0] == '#')
        {
            if (role != SourceRole.Truncated)
                frame.Statement.Unbound = true;
            _ = frame.LocalAliases.Add(alias ?? name.Leaf);
            return;
        }
        if (name.SegmentCount == 1 && role == SourceRole.InsertTarget && analysis.CteNames.Contains(name.Leaf))
        {
            frame.PendingTarget = (name, analysis.Ordered.Count);
            frame.InInsertColumnList = name.IsCall;
            frame.InsertColumnListQualifier = name.Leaf;
            return;
        }
        if (name.SegmentCount == 1 && role != SourceRole.InsertTarget
            && (analysis.CteNames.Contains(name.Leaf) || (name.IsCall && !OpensHints(tokens, leafIndex + 1) && ResolveLocal(analysis, name) is null)))
        {
            // A one-part call nothing answers is a built-in rowset
            // (STRING_SPLIT, OPENJSON …).
            _ = frame.LocalAliases.Add(alias ?? name.Leaf);
            return;
        }
        if (name.IsCall && name.SegmentCount >= 2 && string.Equals(name.Leaf, "nodes", StringComparison.OrdinalIgnoreCase) && !analysis.Database.Schemas.ContainsKey(name.Qualifier!))
        {
            // An xml column's nodes('…').
            frame.NoteColumn(name.SegmentCount == 3 ? name[0] : null, name.Qualifier!);
            if (alias is not null)
                _ = frame.LocalAliases.Add(alias);
            return;
        }

        var candidate = name.SegmentCount == 1 && role == SourceRole.Selected && analysis.Trigger is { } trigger && BuiltInToken.EqualsAny(name.Leaf, "inserted", "deleted")
            ? new Reference(null, null, null, name.Leaf, ObjectOrColumnClass) { IsPseudoTable = true, PseudoTableOf = trigger.Timing == TriggerTiming.After ? trigger.Parent : null }
            : BuildObjectReference(analysis, name);
        if (candidate is null)
        {
            if (name.SegmentCount != 1 || IsSystemObject(name))
                return;
            candidate = new Reference(null, null, null, name.Leaf, ObjectOrColumnClass);
        }

        var reference = analysis.Remember(candidate);
        if (role == SourceRole.Truncated)
        {
            reference.UsedUnbound = true;
            return;
        }
        if (role == SourceRole.Sequence)
        {
            frame.Others.Add(reference);
            NoteIfMissing(frame, reference);
            return;
        }
        NoteIfMissing(frame, reference);
        // An OUTPUT … INTO target is the write's second.
        var isOutput = role == SourceRole.InsertTarget && (!frame.IsInsert || frame.Sources.Exists(static source => source.Role == SourceRole.InsertTarget));
        if (role == SourceRole.InsertTarget)
        {
            // A target with no column list is real's is_insert_all: the
            // statement writes every column without naming one, so no column
            // rows accompany it.
            if (leafIndex + 1 < tokens.Count && tokens[leafIndex + 1] is Operator { Character: '(' })
            {
                frame.InInsertColumnList = true;
                frame.InsertColumnListQualifier = isOutput ? OutputTargetAlias : alias ?? name.Leaf;
            }
            else if (reference.Bound is not null)
            {
                frame.InsertsAll.Add(reference);
            }
        }

        frame.Sources.Add(new FrameSource(reference, isOutput ? OutputTargetAlias : alias ?? name.Leaf, role, frame.Scope));
    }

    /// <summary>Whether the parenthesis at <paramref name="at"/> behind a source's name opens hints written without <c>WITH</c>, as <c>(NOLOCK)</c> is.</summary>
    private static bool OpensHints(List<Token> tokens, int at) =>
        at + 2 < tokens.Count && tokens[at + 1] is Name hint && tokens[at + 2] is Operator { Character: ')' or ',' }
        && BuiltInToken.EqualsAny(hint.Value, "nolock", "holdlock", "paglock", "readcommitted", "readcommittedlock", "readpast", "readuncommitted", "repeatableread", "rowlock", "serializable", "snapshot", "tablock", "tablockx", "updlock", "xlock");

    /// <summary>
    /// Records an <c>EXEC</c> name. One written without its schema is real's
    /// <c>is_caller_dependent</c>: only the caller's default schema settles it,
    /// so the row carries a NULL id even when a procedure of that name exists
    /// (probe-confirmed). A system procedure is not recorded, though called
    /// through another database's <c>dbo</c> it is (probed 2026-12-27 against
    /// SQL Server 2025).
    /// </summary>
    private static void RecordProcedure(Analysis analysis, BodyName name, Frame frame)
    {
        if (name.Leaf[0] == '#')
            return;
        var withoutSchema = string.IsNullOrEmpty(name.Qualifier);
        if (CatalogViewObjectIds.ByProcedureName.ContainsKey(name.Leaf) && (withoutSchema || (IsLocal(analysis, name) && ResolveLocal(analysis, name) is null)))
            return;
        var candidate = name.SegmentCount == 1
            ? new Reference(null, null, null, name.Leaf, ObjectOrColumnClass)
            : BuildObjectReference(analysis, name);
        if (candidate is null)
            return;
        candidate.IsCallerDependent = withoutSchema;
        frame.Others.Add(analysis.Remember(candidate));
    }

    /// <summary>
    /// Records a qualified call: a function, one of <c>$PARTITION</c>'s
    /// partition functions, or an XML or CLR type's method over a column,
    /// which <see cref="SettleCalls"/> tells from a function once the
    /// statement's sources are known. A <c>modify</c> writes its column and is
    /// not recorded.
    /// </summary>
    private static void RecordCall(Analysis analysis, BodyName name, Frame frame)
    {
        if (name.SegmentCount < 2)
            return;
        if (string.Equals(name.Qualifier, "$partition", StringComparison.OrdinalIgnoreCase))
        {
            var database = analysis.Database;
            var function = database.PartitionFunctions.GetValueOrDefault(name.Leaf);
            frame.Others.Add(analysis.Remember(new Reference(null, name.SegmentCount == 3 ? name[0] : null, null, name.Leaf, PartitionFunctionClass) { ResolvedId = function?.FunctionId }));
            return;
        }
        if (frame.InSetList && string.Equals(name.Leaf, "modify", StringComparison.OrdinalIgnoreCase))
        {
            frame.NoteColumn(null, name.Qualifier!);
            frame.NoteColumn(null, name.Qualifier!);
            frame.LastMention!.Updated = true;
            return;
        }
        if (BuildCallReference(analysis, name) is { } candidate)
            frame.Calls.Add((analysis.Remember(candidate), name, frame.Scope));
    }

    /// <summary>
    /// The reference a qualified call names, resolved to a function where one
    /// has the name — null for a system function's and for a chain too long to
    /// be a call.
    /// </summary>
    private static Reference? BuildCallReference(Analysis analysis, BodyName name)
    {
        if (name.SegmentCount >= 4 || IsSystemSchema(name.Qualifier!))
            return null;
        if (IsLocal(analysis, name))
        {
            var resolved = SchemaFor(analysis.Database, name.Qualifier!) is not { } schema ? null
                : schema.Functions.TryGetValue(name.Leaf, out var function) ? (SchemaObject)function
                : schema.Synonyms.GetValueOrDefault(name.Leaf);
            return new Reference(null, name.SegmentCount == 3 ? name[0] : null, name.Qualifier, name.Leaf, ObjectOrColumnClass)
            {
                Resolved = resolved,
                SynonymBaseMissing = resolved is Synonym named && !SynonymBaseExists(analysis, named),
            };
        }
        return new Reference(null, name[0], name.Qualifier, name.Leaf, ObjectOrColumnClass)
        {
            CrossDatabaseResolved = analysis.OtherDatabases?.Invoke(name[0]) is { } other ? SchemaFor(other, name.Qualifier!)?.Functions.GetValueOrDefault(name.Leaf) : null,
        };
    }

    /// <summary>
    /// The reference an object name written in a source, target or
    /// <c>EXEC</c> position denotes. Cross-server names keep their leading
    /// segments and resolve to no id; a cross-database one resolves in that
    /// database when the simulation holds it, for the DMV that reports it. A
    /// one-part name that resolves to nothing yields null, for the caller to
    /// settle, as does a system object's; any other keeps its row with a NULL
    /// id, which is real's deferred reference.
    /// </summary>
    private static Reference? BuildObjectReference(Analysis analysis, BodyName name)
    {
        if (name.SegmentCount >= 4)
            return new Reference(name[0], name[1], name.Qualifier, name.Leaf, ObjectOrColumnClass);
        var databaseName = name.SegmentCount == 3 ? name[0] : null;
        if (IsLocal(analysis, name))
        {
            var resolved = ResolveLocal(analysis, name);
            return resolved is null && (name.SegmentCount == 1 || IsSystemObject(name))
                ? null
                : new Reference(null, databaseName, name.Qualifier, name.Leaf, ObjectOrColumnClass)
                {
                    Resolved = resolved,
                    SynonymBaseMissing = resolved is Synonym synonym && !SynonymBaseExists(analysis, synonym),
                };
        }
        // A catalog view is not a user object; real records no dependency on
        // one, in this database or another.
        return IsSystemObject(name) ? null
            : new Reference(null, databaseName, name.Qualifier, name.Leaf, ObjectOrColumnClass)
            {
                CrossDatabaseResolved = analysis.OtherDatabases?.Invoke(name[0]) is { } other && SchemaFor(other, name.Qualifier!) is { } schema ? ResolveInSchema(schema, name.Leaf) : null,
            };
    }

    /// <summary>Whether a name of three parts or fewer is one of the module's own database.</summary>
    private static bool IsLocal(Analysis analysis, BodyName name) =>
        name.SegmentCount < 3 || analysis.Database.Collation.Equals(name[0], analysis.Database.Name);

    /// <summary>The object of the module's database a name finds, one without a schema in the module's own or <c>dbo</c>.</summary>
    private static SchemaObject? ResolveLocal(Analysis analysis, BodyName name)
    {
        var database = analysis.Database;
        if (name.SegmentCount > 1)
            return SchemaFor(database, name.Qualifier!) is { } schema ? ResolveInSchema(schema, name.Leaf) : null;
        return (database.Schemas.TryGetValue(analysis.ModuleSchema, out var own) ? ResolveInSchema(own, name.Leaf) : null)
            ?? (database.Schemas.TryGetValue(Database.DefaultSchemaName, out var dbo) ? ResolveInSchema(dbo, name.Leaf) : null);
    }

    /// <summary>The schema <paramref name="written"/> names, <c>dbo</c> where the name leaves it out (<c>db..t</c>).</summary>
    private static Schema? SchemaFor(Database database, string written) =>
        database.Schemas.GetValueOrDefault(written.Length == 0 ? Database.DefaultSchemaName : written);

    /// <summary>
    /// Whether a name nothing of the user's has is a system object's, which
    /// real records nothing of: one in <c>sys</c> or
    /// <c>INFORMATION_SCHEMA</c>, or a compatibility view's
    /// (<c>sysobjects</c>, <c>master..sysdatabases</c>).
    /// </summary>
    private static bool IsSystemObject(BodyName name) =>
        name.Qualifier is { Length: > 0 } schema && !BuiltInToken.Equals(schema, Database.DefaultSchemaName)
            ? IsSystemSchema(schema)
            : name.Leaf.StartsWith("sys", StringComparison.OrdinalIgnoreCase) && Simulation.CatalogViews.ContainsKey(name.Leaf);

    /// <summary>
    /// Records the types a <c>DECLARE</c>'s variable at
    /// <paramref name="at"/> is declared with: an alias or table type, a typed
    /// <c>xml</c>'s schema collection, or those of a table variable's columns
    /// (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    private static void RecordDeclaredTypes(Analysis analysis, List<Token> tokens, int at)
    {
        if (at < tokens.Count && tokens[at] is ReservedKeyword { Keyword: Keyword.As })
            at++;
        if (at + 1 >= tokens.Count || tokens[at] is not ReservedKeyword { Keyword: Keyword.Table } || tokens[at + 1] is not Operator { Character: '(' })
        {
            RecordDeclaredType(analysis, tokens, at);
            return;
        }
        var end = PastParenGroup(tokens, at + 1);
        var depth = 0;
        for (var i = at + 1; i < end; i++)
        {
            depth += tokens[i] switch { Operator { Character: '(' } => 1, Operator { Character: ')' } => -1, _ => 0 };
            if (depth == 1 && tokens[i] is Operator { Character: '(' or ',' } && tokens[i + 1] is Name && tokens[i + 2] is Name)
                RecordDeclaredType(analysis, tokens, i + 2);
        }
    }

    private static void RecordDeclaredType(Analysis analysis, List<Token> tokens, int at)
    {
        if (at >= tokens.Count || tokens[at] is not Name)
            return;
        var database = analysis.Database;
        var name = ReadName(tokens, ref at);
        if (name.IsCall && name.SegmentCount == 1 && BuiltInToken.Equals(name.Leaf, "xml"))
        {
            at += 2;
            if (at + 1 < tokens.Count && tokens[at] is Name && tokens[at + 1] is Name)
                at++;
            if (at >= tokens.Count || tokens[at] is not Name)
                return;
            var collection = ReadName(tokens, ref at);
            _ = analysis.Remember(new Reference(null, null, collection.Qualifier, collection.Leaf, XmlSchemaCollectionClass)
            {
                ResolvedId = SchemaOf(collection)?.XmlSchemaCollections.GetValueOrDefault(collection.Leaf)?.Id,
            });
            return;
        }
        if (name.SegmentCount == 1 ? SqlType.IsSystemTypeName(name.Leaf) : IsSystemSchema(name.Qualifier!))
            return;
        var schema = SchemaOf(name);
        _ = analysis.Remember(new Reference(null, null, name.Qualifier, name.Leaf, TypeClass)
        {
            ResolvedId = schema?.AliasTypes.GetValueOrDefault(name.Leaf)?.UserTypeId ?? schema?.TableTypes.GetValueOrDefault(name.Leaf)?.UserTypeId,
        });

        Schema? SchemaOf(BodyName type) => SchemaFor(database, type.Qualifier ?? "");
    }

    /// <summary>
    /// Whether a synonym's base names an object — in this database, or in
    /// another the simulation holds; a base in a database the walk can't see
    /// counts as present.
    /// </summary>
    private static bool SynonymBaseExists(Analysis analysis, Synonym synonym)
    {
        var baseName = synonym.BaseObject;
        var database = analysis.Database;
        if (baseName.Count >= 4)
            return true;
        if (baseName.Count == 3 && !database.Collation.Equals(baseName[0], database.Name))
        {
            if (analysis.OtherDatabases?.Invoke(baseName[0]) is not { } other)
                return analysis.OtherDatabases is null;
            database = other;
        }
        var schemaName = baseName.Count >= 2 ? baseName.ImmediateQualifier! : synonym.Schema.Name;
        return database.Schemas.TryGetValue(schemaName, out var schema)
            && (ResolveInSchema(schema, baseName.Leaf) is not null || schema.TableTypes.ContainsKey(baseName.Leaf));
    }

    /// <summary>
    /// The object a reference binds to for a surface that stores <em>ids</em>
    /// rather than names — the legacy <c>sysdepends</c> /
    /// <c>sys.sql_dependencies</c> pair, whose rows real settled when the
    /// referencing module was created. It differs from
    /// <see cref="Reference.ReferencedId"/> in one shape: a one-part
    /// <c>EXEC</c> name, which the modern surfaces report NULL and
    /// caller-dependent while the legacy pair names the procedure the default
    /// schema holds (probe-confirmed).
    /// </summary>
    internal static SchemaObject? ResolveForStoredId(Database database, Reference reference) =>
        !reference.IsBound ? null
        : reference.Resolved ?? reference.PseudoTableOf
        ?? (reference is { IsCallerDependent: true, DatabaseName: null } && database.Schemas.TryGetValue(Database.DefaultSchemaName, out var schema)
            && ResolveInSchema(schema, reference.EntityName) is Procedure or ScalarFunction or Synonym
            ? ResolveInSchema(schema, reference.EntityName)
            : null);

    private static SchemaObject? ResolveInSchema(Schema schema, string leaf) =>
        schema.HeapTables.TryGetValue(leaf, out var table) ? table
        : schema.Views.TryGetValue(leaf, out var view) ? view
        : schema.Functions.TryGetValue(leaf, out var function) ? function
        : schema.Procedures.TryGetValue(leaf, out var procedure) ? procedure
        : schema.Synonyms.TryGetValue(leaf, out var synonym) ? synonym
        : schema.Sequences.TryGetValue(leaf, out var sequence) ? sequence
        : null;

    private static bool IsSystemSchema(string schemaName) =>
        string.Equals(schemaName, "sys", StringComparison.OrdinalIgnoreCase)
        || string.Equals(schemaName, "INFORMATION_SCHEMA", StringComparison.OrdinalIgnoreCase);

    private static Reference Remember(Dictionary<string, Reference> byKey, List<Reference> ordered, Reference candidate, int? position = null)
    {
        var key = string.Concat(
            candidate.ServerName, KeySeparator, candidate.DatabaseName, KeySeparator,
            candidate.SchemaName, KeySeparator, candidate.EntityName);
        if (candidate.ReferencedClass != ObjectOrColumnClass)
            key += KeySeparator + ClassDescription(candidate.ReferencedClass);
        if (byKey.TryGetValue(key, out var existing))
        {
            existing.IsCallerDependent |= candidate.IsCallerDependent;
            return existing;
        }
        byKey[key] = candidate;
        ordered.Insert(position ?? ordered.Count, candidate);
        return candidate;
    }

    private static ColumnUse ColumnFor(Reference reference, string columnName)
    {
        foreach (var existing in reference.Columns)
        {
            if (string.Equals(existing.Name, columnName, StringComparison.OrdinalIgnoreCase))
                return existing;
        }
        var use = new ColumnUse(columnName);
        reference.Columns.Add(use);
        return use;
    }

    /// <summary>The column set a referenced object exposes — a table-valued function's result among them — or null when it has none (a procedure, a synonym, a sequence).</summary>
    internal static HeapColumn[]? ColumnsOf(SchemaObject? resolved) => resolved switch
    {
        HeapTable table => table.Columns,
        View view => view.OutputColumns,
        InlineTableValuedFunction function => function.OutputColumns,
        MultiStatementTableValuedFunction function => function.OutputColumns,
        ClrTableValuedFunction function => function.OutputColumns,
        _ => null,
    };

    /// <summary>The <c>column_id</c> a referenced column carries, or 0 when the object has no column by that name.</summary>
    internal static int ColumnIdOf(SchemaObject? resolved, string columnName) =>
        resolved is HeapTable table
            ? FindColumn(table, columnName)?.ColumnId ?? 0
            : Array.FindIndex(ColumnsOf(resolved) ?? [], column => string.Equals(column.Name, columnName, StringComparison.OrdinalIgnoreCase)) + 1;

    private static HeapColumn? FindColumn(HeapTable table, string columnName)
    {
        foreach (var column in table.Columns)
        {
            if (string.Equals(column.Name, columnName, StringComparison.OrdinalIgnoreCase))
                return column;
        }
        return null;
    }

    private static string SchemaNameOf(Database database, int schemaId)
    {
        foreach (var (_, schema) in database.Schemas)
        {
            if (schema.SchemaId == schemaId)
                return schema.Name;
        }
        return Database.DefaultSchemaName;
    }

    /// <summary>True when <c>FOR</c> at <paramref name="index"/> closes a <c>NEXT VALUE FOR</c>.</summary>
    private static bool IsNextValueFor(List<Token> tokens, int index) =>
        index >= 2
        && tokens[index - 2] is UnquotedString { ContextualKeyword: ContextualKeyword.Next }
        && tokens[index - 1] is UnquotedString { ContextualKeyword: ContextualKeyword.Value };

    /// <summary>
    /// True when the <c>*</c> at <paramref name="index"/> is a select-list
    /// wildcard rather than multiplication — which turns on what precedes it (a
    /// <c>SELECT</c>, a comma, or the dot of a qualified star), never on an
    /// operand.
    /// </summary>
    private static bool StarIsSelectAll(List<Token> tokens, int index) => index > 0 && tokens[index - 1] switch
    {
        ReservedKeyword { Keyword: Keyword.Select or Keyword.Distinct or Keyword.Top } => true,
        Operator { Character: ',' or '.' } => true,
        _ => EndsTop(tokens, index - 1),
    };

    /// <summary>Whether the token at <paramref name="at"/> ends a <c>TOP</c>'s count, behind which the select list begins.</summary>
    private static bool EndsTop(List<Token> tokens, int at)
    {
        while (at > 0 && tokens[at] is UnquotedString { ContextualKeyword: not ContextualKeyword.NotAKeyword } or ReservedKeyword { Keyword: Keyword.Percent or Keyword.With })
            at--;
        if (at > 0 && tokens[at] is Operator { Character: ')' })
        {
            for (var depth = 0; at > 0; at--)
            {
                if (tokens[at] is Operator { Character: ')' })
                    depth++;
                else if (tokens[at] is Operator { Character: '(' } && --depth == 0)
                    break;
            }
        }
        return at > 0 && tokens[at - 1] is ReservedKeyword { Keyword: Keyword.Top };
    }

    /// <summary>
    /// Whether the name at <paramref name="at"/> is what a value or a derived
    /// table before it goes by, or the type of a <c>CAST</c>, rather than a
    /// name the statement reads.
    /// </summary>
    private static bool NamesResult(List<Token> tokens, int at) => at > 0 && tokens[at - 1] switch
    {
        ReservedKeyword { Keyword: Keyword.As } => true,
        Operator { Character: ')' } or Literal or Numeric or AtPrefixedString or ReservedKeyword { Keyword: Keyword.End } =>
            IsBareAlias(tokens[at]) && !(at + 1 < tokens.Count && tokens[at + 1] is Operator { Character: '.' }) && !EndsTop(tokens, at - 1),
        _ => false,
    };

    /// <summary>Whether the parenthesis at <paramref name="at"/>, any more behind it passed over, opens a query or rows rather than a join.</summary>
    private static bool OpensQuery(List<Token> tokens, int at)
    {
        at++;
        if (at >= tokens.Count)
            return false;
        if (tokens[at] is not Operator { Character: '(' })
            return tokens[at] is ReservedKeyword { Keyword: Keyword.Select or Keyword.With or Keyword.Values or Keyword.Merge or Keyword.Insert or Keyword.Update or Keyword.Delete };
        // A query in parentheses of its own ends there, or goes on as one arm
        // of a UNION; with an alias it is the first source of a join.
        var after = PastParenGroup(tokens, at);
        return OpensQuery(tokens, at)
            && (after >= tokens.Count || tokens[after] is Operator { Character: ')' } or ReservedKeyword { Keyword: Keyword.Union or Keyword.Except or Keyword.Intersect or Keyword.Order });
    }

    /// <summary>The qualifier of a <c>q.*</c>, or null for a bare <c>*</c>.</summary>
    private static string? StarQualifier(List<Token> tokens, int index) =>
        index >= 2 && tokens[index - 1] is Operator { Character: '.' } && tokens[index - 2] is Name qualifier
            ? qualifier.Value
            : null;

    /// <summary>
    /// The alias a source was introduced under — the name after <c>AS</c>, or a
    /// bare name following the object name. Read only to attribute a
    /// <c>q.*</c> to the right source.
    /// </summary>
    private static string? AliasOf(List<Token> tokens, int leafIndex) =>
        leafIndex + 1 >= tokens.Count ? null
        : tokens[leafIndex + 1] is ReservedKeyword { Keyword: Keyword.As }
            ? leafIndex + 2 < tokens.Count && tokens[leafIndex + 2] is Name aliased ? aliased.Value : null
        : IsBareAlias(tokens[leafIndex + 1]) ? ((Name)tokens[leafIndex + 1]).Value
        : null;

    /// <summary>
    /// True for a name following a source that is its alias, rather than the
    /// word of a clause that follows it (<c>USING</c>, <c>CROSS APPLY</c>'s
    /// <c>APPLY</c>, a table hint's <c>TABLESAMPLE</c> …).
    /// </summary>
    private static bool IsBareAlias(Token token) => token switch
    {
        UnquotedString word => word.ContextualKeyword == ContextualKeyword.NotAKeyword,
        Name => true,
        _ => false,
    };

    /// <summary>One name chain lifted out of a definition's token stream.</summary>
    private readonly struct BodyName(string[] segments, bool isCall)
    {
        private readonly string[] segments = segments;

        /// <summary>True when an open paren follows the leaf.</summary>
        public readonly bool IsCall = isCall;

        /// <summary>A part as written, empty where the name leaves it out (<c>db..t</c>).</summary>
        public string this[int index] => this.segments[index];

        public int SegmentCount => this.segments.Length;

        public string Leaf => this.segments[^1];

        public string? Qualifier => this.segments.Length >= 2 ? this.segments[^2] : null;
    }

    /// <summary>
    /// Reads the dotted chain starting at <paramref name="index"/>, leaving the
    /// index on the chain's leaf so the caller's loop advances past it.
    /// </summary>
    private static BodyName ReadName(List<Token> tokens, ref int index)
    {
        List<string> segments = [((Name)tokens[index]).Value];
        while (index + 2 < tokens.Count && tokens[index + 1] is Operator { Character: '.' })
        {
            if (tokens[index + 2] is Name next)
            {
                segments.Add(next.Value);
                index += 2;
            }
            else if (index + 3 < tokens.Count && tokens[index + 2] is Operator { Character: '.' } && tokens[index + 3] is Name or Operator { Character: '.' })
            {
                // db..t leaves the schema out.
                segments.Add("");
                index++;
            }
            else
            {
                break;
            }
        }
        return new BodyName(
            [.. segments],
            index + 1 < tokens.Count && tokens[index + 1] is Operator { Character: '(' });
    }

    private static List<Token> Tokenize(string definition)
    {
        List<Token> tokens = [];
        var index = 0;
        while (Tokenizer.NextToken(definition, ref index, Collation.Baseline) is { } token)
        {
            if (token is not (Whitespace or Comment))
                tokens.Add(token);
        }
        return tokens;
    }

    /// <summary>
    /// The names every <c>WITH cte [(col, …)] AS (…) [, …]</c> prefix in the
    /// body declares, wherever its statement sits. A one-part source reference
    /// matching one of these is the CTE, not a missing table of that name.
    /// </summary>
    private static HashSet<string> DeclaredCteNames(List<Token> tokens)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var start = 0; start < tokens.Count; start++)
        {
            if (tokens[start] is not ReservedKeyword { Keyword: Keyword.With })
                continue;
            var i = start + 1;
            while (i < tokens.Count && tokens[i] is Name cteName)
            {
                var at = i + 1;
                if (at < tokens.Count && tokens[at] is Operator { Character: '(' })
                    at = PastParenGroup(tokens, at);
                if (at + 1 >= tokens.Count || tokens[at] is not ReservedKeyword { Keyword: Keyword.As } || tokens[at + 1] is not Operator { Character: '(' })
                    break;
                _ = names.Add(cteName.Value);
                i = PastParenGroup(tokens, at + 1);
                if (i >= tokens.Count || tokens[i] is not Operator { Character: ',' })
                    break;
                i++;
            }
        }
        return names;
    }

    private static int PastParenGroup(List<Token> tokens, int openIndex)
    {
        var depth = 0;
        for (var i = openIndex; i < tokens.Count; i++)
        {
            switch (tokens[i])
            {
                case Operator { Character: '(' }:
                    depth++;
                    break;
                case Operator { Character: ')' }:
                    depth--;
                    if (depth == 0)
                        return i + 1;
                    break;
            }
        }
        return tokens.Count;
    }
}
