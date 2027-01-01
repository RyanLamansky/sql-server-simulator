using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Parses <c>DECLARE @v TYPE [= expr] [, @w TYPE [= expr] ...]</c>.
    /// Variables register on <see cref="BatchContext.Variables"/> with their
    /// declared type and (optional) initializer-evaluated value, defaulting
    /// to typed NULL. Re-declaring an existing name (including a name
    /// occupied by a SqlClient parameter) raises Msg 134.
    /// </summary>
    /// <remarks>
    /// On entry the cursor is on the <c>DECLARE</c> keyword. On return the
    /// cursor sits on the first token after the last declaration — typically
    /// a <c>;</c>, the next statement keyword, or end of batch.
    /// </remarks>
    private static int? TryParseDeclare(ParserContext context)
    {
        var rowsAffected = (int?)null;
        var sawScalar = false;
        var initialized = false;
        var variableIndex = 0;
        // Names this one DECLARE statement has already introduced, so a
        // repeat within the same statement stays Msg 134.
        var declaredHere = new List<string>();
        // A legacy LOB declarator's Msg 2739, raised once the statement is
        // read: real still declares the variable, so a later reference to it
        // doesn't add a Msg 137 (probed 2026-10-02 against SQL Server 2025).
        SimulatedSqlException? legacyLobRefusal = null;
        var assignedSequences = new List<Sequence>();

        do
        {
            variableIndex++;
            if (context.GetNextRequired() is not AtPrefixedString variableToken)
                throw SimulatedSqlException.SyntaxErrorNear(context);

            var variableName = variableToken.Value;
            // Variable declarations are compile-scoped batch-wide: a DECLARE
            // inside an un-taken IF branch still registers its slot, and a
            // duplicate name raises Msg 134 even when either declaration
            // sits in a dead branch (probe-confirmed against SQL Server
            // 2025). Only the initializer is execution-scoped.
            //
            // But a loop body re-dispatches its statements, so the *same*
            // DECLARE runs again on every pass, and re-running one is legal:
            // T-SQL hoists the declaration and leaves only the assignment
            // behind. The two cases are told apart by where the declaration
            // was written — a re-execution reports the same statement offset,
            // a second textual DECLARE a different one. `declaredHere` covers
            // the remaining case that offset alone cannot: `DECLARE @a int,
            // @a int` is one statement naming the same variable twice, which
            // real still refuses (all probe-confirmed).
            var declarationSite = context.Batch.CurrentStatement.StartIndex;
            var alreadyDeclared = context.Batch.Variables.ContainsKey(variableName)
                || context.Batch.HasTableVariable(variableName)
                || context.Batch.HasCursorVariable(variableName);
            var reExecution = alreadyDeclared
                && !declaredHere.Contains(variableName, BatchContext.VariableNameComparer)
                && context.Batch.VariableDeclarationSites?.TryGetValue(variableName, out var priorSite) == true
                && priorSite == declarationSite;
            if (alreadyDeclared && !reExecution)
                throw RepeatedDeclaration(context, variableName);
            declaredHere.Add(variableName);
            (context.Batch.VariableDeclarationSites ??= new(BatchContext.VariableNameComparer))[variableName] = declarationSite;

            // Optional AS keyword between name and type spec — `DECLARE @v AS INT`.
            context.MoveNextRequired();
            if (context.Token is ReservedKeyword { Keyword: Keyword.As })
                context.MoveNextRequired();

            switch (context.Token)
            {
                // Cursor variable: `DECLARE @c CURSOR`. Registers an unallocated
                // slot (CURSOR_STATUS('variable','@c') → -2 until SET) in the
                // frame's cursor-variable namespace. No type spec follows.
                case ReservedKeyword { Keyword: Keyword.Cursor }:
                    if (!reExecution)
                        context.Batch.SetCursorVariable(variableName, null);
                    context.MoveNextOptional();
                    sawScalar = true;
                    continue;

                // Table variable form: `DECLARE @t TABLE (cols)`. Only one
                // table-variable declaration per statement (probe-confirmed:
                // `DECLARE @t1 TABLE (...), @t2 TABLE (...)` raises Msg 102, and
                // mixing scalar + table in one DECLARE raises Msg 156). The
                // table form must be the only declaration in the statement —
                // a leading scalar (sawScalar = true) means we already passed
                // a `,`, so reject. A trailing `,` after the column list also
                // raises Msg 102.
                case ReservedKeyword { Keyword: Keyword.Table }:
                    if (sawScalar)
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    ParseDeclareTableVariable(context, variableName, reExecution);
                    return context.Token is Operator { Character: ',' }
                        ? throw SimulatedSqlException.SyntaxErrorNear(context)
                        : null;
            }

            // User-defined table type form: `DECLARE @t [schema.]MyType`.
            // Distinct from inline TABLE — multi-variable DECLARE is allowed
            // (probe-confirmed: `DECLARE @t1 dbo.MyType, @t2 dbo.MyType`
            // works, unlike the inline TABLE form which raises Msg 102).
            // A multi-part name unambiguously means user-defined type (built-
            // in scalars are 1-part only); for 1-part names, table-type
            // lookup runs first with fallback to the scalar path.
            SqlType declaredType;
            int? declaredMaxLength;
            XmlSchemaCollection? xmlSchemaCollection;
            AliasType? aliasType = null;
            var xmlDocument = false;
            var spelledNumeric = false;
            try
            {
                if (context.Token is Name firstNameToken && TryParseDeclareTableTypeVariable(context, firstNameToken, variableName, variableIndex, reExecution))
                {
                    sawScalar = true;
                    continue;
                }

                spelledNumeric = IsNumericTypeWord(context);
                (declaredType, declaredMaxLength, xmlSchemaCollection) = ParseDeclareTypeSpec(context, variableName, out aliasType, out xmlDocument);
                spelledNumeric = aliasType?.SpelledNumeric ?? spelledNumeric;
                // A variable typed by a collection takes EXECUTE on it: Msg
                // 229, the variable declared NULL and its initializer never
                // run (probed 2026-10-04 against SQL Server 2025).
                if (xmlSchemaCollection is not null && !context.Batch.IsSkipping && !reExecution)
                {
                    try
                    {
                        PermissionEnforcement.CheckXmlSchemaCollection(context.Batch, xmlSchemaCollection, "EXECUTE");
                    }
                    catch (SimulatedSqlException)
                    {
                        context.Batch.Variables[variableName] = new VariableSlot(declaredType, declaredMaxLength, SqlValue.Null(declaredType), parameter: null)
                        {
                            XmlSchemaCollection = xmlSchemaCollection,
                            XmlDocument = xmlDocument,
                        };
                        throw;
                    }
                }
            }
            catch (SimulatedSqlException legacyLob) when (legacyLob.Number == 2739)
            {
                legacyLobRefusal ??= legacyLob;
                (declaredType, declaredMaxLength, xmlSchemaCollection) = (SqlType.SqlVariant, null, null);
            }
            catch (SimulatedSqlException missingType) when (missingType.Number is 2715 or 2716 or 2717 or 2750 or 6314 && context.Batch.CreateTimeBindErrors is { } bindErrors)
            {
                // Binding without running, real reports the missing type or
                // XML schema collection — or
                // a width or precision the type refuses — and still declares the
                // variable, so a later reference to it binds rather than
                // raising Msg 137 (a table-type use raises Msg 1087, since the
                // variable isn't a table) — probed 2026-09-24 against SQL
                // Server 2025.
                var batch = context.Batch;
                missingType.ResolveDiagnostics(batch.CurrentStatement.StartLine, batch.LineOffset, batch.ErrorProcedureName);
                missingType.PreemptsBinderErrors = true;
                bindErrors.Add(missingType);
                (declaredType, declaredMaxLength, xmlSchemaCollection) = (SqlType.SqlVariant, null, null);
            }

            if (context.Batch.VariableEncryption is not null && context.Batch.EncryptedAs(variableName, declaredType) is EncryptedSqlType encrypted)
                (declaredType, declaredMaxLength) = (encrypted, null);

            // Optional initializer.
            var initialValue = SqlValue.Null(declaredType);
            Expression? initExpressionForMask = null;
            var hasInitializer = context.Token is Operator { Character: '=' };
            initialized |= hasInitializer;
            if (hasInitializer)
            {
                // A DECLARE that initializes is a SELECT-kind statement, the
                // whole statement counting one row (probed 2026-09-28 against
                // SQL Server 2025).
                context.Batch.CurrentStatement.DoneKind = StatementDoneKind.Select;
                context.Batch.CurrentStatement.DoneCount = 1;
                if (!context.Batch.IsSkipping)
                    context.Batch.CountedStatementLine = context.Batch.CurrentStatement.StartLine;
                context.MoveNextRequired();
                Expression initExpression;
                try
                {
                    using (ParserScope.Enter(ref context.SequenceCollector, assignedSequences))
                    using (ParserScope.Enter(ref context.InSkippedInitializer, context.Batch.IsSkipping))
                        initExpression = ParseBodyExpression(context, Expression.Parse);
                    ParserContext.RejectSequenceDrawnTwice(assignedSequences);
                }
                catch (SimulatedSqlException failure) when (!reExecution && (!context.Batch.IsSkipping || failure.Class != 15))
                {
                    // A subquery takes its locks as it parses, so a lock timeout
                    // or deadlock in the initializer is raised here, running;
                    // and binding, the statements after it bind against the
                    // variable whatever its initializer met — short of a
                    // syntax error, which leaves the statement uncompiled and
                    // the variable undeclared (Msg 137 at each later use).
                    DeclareNull();
                    throw;
                }
                initExpressionForMask = initExpression;
                if (context.Batch.IsSkipping && StaticTypeOrNull(initExpression, context.Batch) is { } deduced && EncryptionDeduction.Current is not null)
                    EncryptionDeduction.NoteAssigned(variableName, slot: null, declaredType, initExpression, deduced);
                if (!context.Batch.IsSkipping && legacyLobRefusal is null)
                {
                    var initType = initExpression.GetSqlType(context.Batch, NoColumnTypeResolver);
                    UnresolvedCollation.RequireAssignable(initType);
                    AssignmentRules.RequireAssignable(initExpression, initType, declaredType);
                    try
                    {
                        var initSource = initExpression.Run(new RuntimeContext(NoColumnResolver, context.Batch));
                        Parser.Expressions.Cast.RejectRoundingUnderRoundAbort(initSource, declaredType, context.Batch);
                        initialValue = DataMasking.ForAssignment(context.Batch, initExpression, initSource, SqlValue.NameVariantBase(initSource, Parser.Expressions.AssignmentExpression.Assigned(initSource, declaredType, declaredMaxLength, context.Batch), initExpression.ResultReportsNumeric), declaredType, functionResults: false);
                    }
                    catch (SimulatedSqlException) when (!reExecution)
                    {
                        DeclareNull();
                        throw;
                    }
                    rowsAffected = 1; // initializer counts as one row for @@ROWCOUNT (probe-confirmed)
                }

                // An initializer that fails still declares the variable, NULL,
                // for whatever runs after the error (probed 2026-09-25 against
                // SQL Server 2025, and 2026-10-03 for a subquery's lock timeout).
                void DeclareNull() =>
                    context.Batch.Variables[variableName] = new VariableSlot(declaredType, declaredMaxLength, SqlValue.Null(declaredType), parameter: null)
                    {
                        XmlSchemaCollection = xmlSchemaCollection,
                        XmlDocument = xmlDocument,
                        AliasType = aliasType,
                        SpelledNumeric = spelledNumeric,
                    };
            }

            if (reExecution)
            {
                // The slot stays; only the initializer runs again. Without one
                // the value carries into the next pass untouched, which is
                // what real does (probe-confirmed: an un-initialized DECLARE
                // in a three-pass loop accumulates rather than resetting).
                // Skip mode still parses the body — the pass that ends a WHILE
                // walks it to advance past it — and the initializer is
                // execution-scoped, so assigning there would overwrite the
                // last real iteration's value with NULL.
                if (hasInitializer && !context.Batch.IsSkipping)
                    context.Batch.Variables[variableName].Assign(initialValue);
            }
            else
            {
                var slot = new VariableSlot(declaredType, declaredMaxLength, SqlValue.Null(declaredType), parameter: null)
                {
                    XmlSchemaCollection = xmlSchemaCollection,
                    XmlBinding = xmlSchemaCollection is null ? null : new TypedXmlDeclaration(variableName, context.Batch.XmlSchemaAlterationsAtStart),
                    XmlDocument = xmlDocument,
                    AliasType = aliasType,
                    SpelledNumeric = spelledNumeric,
                    Mask = context.Batch.UdfFrame is { AnalyzesReturnMask: true } && initExpressionForMask is not null ? DataMask.Of(initExpressionForMask, static _ => null, typeOf: null) : null,
                };
                // Through Assign rather than the constructor so an initializer
                // against an xml(<collection>) declaration is validated and
                // canonicalized, as it is on every later assignment; without
                // one there is nothing to assign.
                if (hasInitializer)
                    slot.Assign(initialValue);
                context.Batch.Variables[variableName] = slot;
            }
            sawScalar = true;
        } while (context.Token is Operator { Character: ',' });

        // A declaration with no initializer leaves real's compile no line.
        if (!initialized)
        {
            context.Batch.LastCompiledLine = -1;
            context.Batch.CurrentStatement.DeclaresOnly = true;
        }
        return legacyLobRefusal is not null ? throw legacyLobRefusal : rowsAffected;
    }

    /// <summary>
    /// Msg 134 for a variable declared again, which real raises once it has
    /// read the declaration, on the token after it — a later statement's line
    /// (probed 2027-01-01 against SQL Server 2025) — but a table variable's on
    /// its own. A syntax error in the declaration comes first.
    /// </summary>
    private static SimulatedSqlException RepeatedDeclaration(ParserContext context, string variableName)
    {
        var repeated = SimulatedSqlException.VariableAlreadyDeclared(variableName);
        context.MoveNextRequired();
        if (context.Token is ReservedKeyword { Keyword: Keyword.As })
            context.MoveNextRequired();
        switch (context.Token)
        {
            case ReservedKeyword { Keyword: Keyword.Table }:
                return repeated;
            case ReservedKeyword { Keyword: Keyword.Cursor }:
                context.MoveNextOptional();
                return repeated;
        }
        _ = TypeNameSynonyms.ReadTypeName(context);
        context.MoveNextOptional();
        if (context.Token is Operator { Character: '(' })
        {
            while (context.Token is not Operator { Character: ')' })
                context.MoveNextRequired();
            context.MoveNextOptional();
        }
        if (context.Token is Operator { Character: '=' })
        {
            context.MoveNextRequired();
            _ = ParseBodyExpression(context, Expression.Parse);
        }
        return repeated;
    }

    /// <summary>
    /// Parses a SqlType reference following a variable name in <c>DECLARE</c>:
    /// a type-name token plus optional <c>(N)</c> / <c>(p, s)</c> spec,
    /// resolving via <see cref="SqlType.GetByName"/>. On entry the cursor is
    /// on the type-name token; on return it sits one past the type spec.
    /// Length/scale information beyond the SqlType (e.g. <c>varchar(N)</c>'s
    /// max-length) is captured by length-bearing singleton variants of the
    /// type itself when applicable.
    /// </summary>
    private static (SqlType Type, int? MaxLength, XmlSchemaCollection? XmlSchemaCollection) ParseDeclareTypeSpec(ParserContext context, string variableName, out AliasType? aliasType, out bool xmlDocument)
    {
        var (qualifiedTypeName, typeName) = TypeNameSynonyms.ReadTypeName(context);

        // Optional: a scalar declaration with no length spec and no initializer
        // may end the batch (`DECLARE @x int`), so the token after the type
        // name is not required.
        context.MoveNextOptional();
        int? declaredMaxLength = null;
        int? declaredScale = null;
        XmlSchemaCollection? xmlSchemaCollection = null;
        aliasType = null;
        xmlDocument = false;
        if (context.Token is Operator { Character: '(' })
        {
            // `DECLARE @x xml(<collection>)` — the parens hold a name, not a
            // length, exactly as they do on a column declaration. Real takes
            // the CONTENT / DOCUMENT forms here too.
            if (qualifiedTypeName.Count == 1
                && BuiltInToken.Equals(typeName.Value, "xml")
                && PeekIsXmlSchemaArgument(context))
            {
                try
                {
                    (xmlSchemaCollection, xmlDocument) = ParseXmlSchemaCollectionArgument(context);
                }
                catch (SimulatedSqlException missingCollection) when (missingCollection.Number == 6314)
                {
                    context.MoveNextOptional();
                    ExpectDeclarationFollower(context);
                    throw;
                }
                context.MoveNextOptional();
                return (SqlType.Xml, null, xmlSchemaCollection);
            }

            _ = context.GetNextRequired();
            declaredMaxLength = TypeNameSynonyms.ReadFirstTypeArgument(context, columnDefinition: false);

            switch (context.GetNextRequired())
            {
                case Operator { Character: ',' }:
                    _ = context.GetNextRequired();
                    declaredScale = TypeNameSynonyms.ReadSecondTypeArgument(context, typeName);
                    if (context.GetNextRequired() is not Operator { Character: ')' })
                        throw SimulatedSqlException.SyntaxErrorNear(context);
                    break;
                case Operator { Character: ')' }:
                    break;
                default:
                    throw SimulatedSqlException.SyntaxErrorNear(context);
            }

            // A sized declaration with no initializer may also end the batch
            // (`DECLARE @x varchar(20)`).
            context.MoveNextOptional();
        }

        SqlType resolved;
        int? maxLength;
        try
        {
            (resolved, maxLength, _, aliasType) = ResolveTypeReference(
                context.Batch, qualifiedTypeName, typeName, declaredMaxLength, declaredScale,
                // Real numbers a variable among every one the batch declares.
                context.Batch.Variables.Count + 1, TypeSpecSite.Scalar, "@" + variableName);
        }
        catch (SimulatedSqlException unbound) when (unbound.Number is 2715 or 2716 or 2717 or 2750)
        {
            ExpectDeclarationFollower(context);
            throw;
        }
        // The legacy LOB types are column-only — real refuses them for a local
        // variable outright (probe-confirmed), which is why no string function
        // ever sees one through a variable.
        return resolved is TextSqlType or NTextSqlType || resolved == SqlType.Image
            ? throw SimulatedSqlException.LegacyLobTypeInvalidForLocals()
            : (resolved, maxLength, xmlSchemaCollection);
    }

    /// <summary>
    /// Whether the type about to be parsed is written <c>numeric</c>, or
    /// <c>sys.numeric</c> — the spelling a variable, parameter or return type
    /// keeps though it shares <c>decimal</c>'s type. The cursor stays.
    /// </summary>
    internal static bool IsNumericTypeWord(ParserContext context)
    {
        if (context.Token is not Name { Value: var word })
            return false;
        if (!string.Equals(word, "sys", StringComparison.OrdinalIgnoreCase))
            return string.Equals(word, "numeric", StringComparison.OrdinalIgnoreCase);
        var checkpoint = context.SaveCheckpoint();
        var numeric = context.GetNextOptional() is Operator { Character: '.' }
            && context.GetNextOptional() is Name { Value: var leaf } && string.Equals(leaf, "numeric", StringComparison.OrdinalIgnoreCase);
        context.RestoreCheckpoint(checkpoint);
        return numeric;
    }

    /// <summary>
    /// Column resolver passed when running an expression that has no FROM
    /// clause (DECLARE initializer, SET RHS). Any column reference in such
    /// an expression should fail at evaluate time as an unknown identifier;
    /// this resolver provides a default by raising Msg 207.
    /// </summary>
    internal static SqlValue NoColumnResolver(MultiPartName name) =>
        throw NoSuchColumn(name);

    /// <summary>A qualifier names nothing here, which real reports on the whole name (Msg 4104); an unqualified name is Msg 207.</summary>
    private static SimulatedSqlException NoSuchColumn(MultiPartName name) => name.Count > 1
        ? SimulatedSqlException.MultiPartIdentifierCouldNotBeBound(name.ToString())
        : SimulatedSqlException.InvalidColumnName(name);

    /// <summary>
    /// Real reads a declaration's whole type spec — its name, width list and
    /// the token that ends it — before it binds the name, so a malformed one
    /// is a syntax error ahead of a missing or misused type. The cursor is on
    /// the token past the spec.
    /// </summary>
    private static void ExpectDeclarationFollower(ParserContext context)
    {
        if (context.Token is not (null or Operator { Character: ',' or '=' or ';' }) && !IsStatementBoundary(context.Token))
            throw SimulatedSqlException.SyntaxErrorNear(context);
    }

    /// <summary>
    /// Reads the <c>(n)</c> / <c>(MAX)</c> / <c>(n, m)</c> width list after a
    /// type name real can't bind, the cursor on the token past the name and
    /// left past the list; <c>MAX</c> takes no second number. Answers the
    /// numbers read, null for each absent one.
    /// </summary>
    private static (int? Precision, int? Scale) ReadUnboundWidthSpec(ParserContext context)
    {
        if (context.Token is not Operator { Character: '(' })
            return (null, null);
        var isMax = context.GetNextRequired() is UnquotedString { ContextualKeyword: ContextualKeyword.Max };
        int? precision = null, scale = null;
        if (!isMax)
            precision = context.Token is Numeric { Value: { IsNull: false, Type: Int32SqlType } first } ? first.AsInt32 : throw SimulatedSqlException.SyntaxErrorNear(context);
        switch (context.GetNextRequired())
        {
            case Operator { Character: ',' } when !isMax:
                scale = context.GetNextRequired() is Numeric { Value: { IsNull: false, Type: Int32SqlType } second } ? second.AsInt32 : throw SimulatedSqlException.SyntaxErrorNear(context);
                if (context.GetNextRequired() is not Operator { Character: ')' })
                    throw SimulatedSqlException.SyntaxErrorNear(context);
                break;
            case Operator { Character: ')' }:
                break;
            default:
                throw SimulatedSqlException.SyntaxErrorNear(context);
        }
        context.MoveNextOptional();
        return (precision, scale);
    }

    /// <summary>
    /// The type-resolver twin of <see cref="NoColumnResolver"/>, for binding
    /// a FROM-less condition (<c>IF</c> / <c>WHILE</c>) while compiling.
    /// </summary>
    internal static SqlType NoColumnTypeResolver(MultiPartName name) =>
        throw NoSuchColumn(name);

    /// <summary>
    /// Tries to bind <paramref name="variableName"/> to a user-defined
    /// <see cref="TableType"/>. Returns true on success (a fresh
    /// <see cref="HeapTable"/> clone is registered on
    /// <see cref="BatchContext.TableVariables"/> and the cursor sits past
    /// the type name); returns false to fall through to the scalar parser.
    /// Multi-part names always commit (a miss raises Msg 2715 — probe-
    /// confirmed); 1-part names only commit on a successful TableTypes
    /// lookup so built-in scalars still resolve.
    /// </summary>
    private static bool TryParseDeclareTableTypeVariable(ParserContext context, Name firstNameToken, string variableName, int variableIndex, bool reExecution)
    {
        // Peek for `.` continuation. Multi-part means a user-defined type, or a
        // built-in one of the sys schema.
        var checkpoint = context.SaveCheckpoint();
        var sawDot = context.MoveNext() && context.Token is Operator { Character: '.' };
        context.RestoreCheckpoint(checkpoint);

        if (sawDot)
        {
            var objectName = BatchContext.ParseObjectName(context);
            // A type name takes at most a schema prefix.
            if (objectName.Count > 2)
                throw SimulatedSqlException.TooManyTypeNamePrefixes(objectName.ToString());
            if (context.Batch.TryResolveTableType(objectName, out var tableType))
            {
                context.MoveNextOptional();
                RefuseWidthOnTableType(context, objectName.ToString(), variableIndex);
                RegisterTableTypeVariable(context, variableName, tableType, reExecution);
                return true;
            }
            // Multi-part may also resolve to an alias type — fall through to
            // the scalar parser when so. ParseDeclareTypeSpec re-parses the
            // multi-part name itself (cursor restored).
            // So may a system type's, under sys.
            if (context.Batch.TryResolveAliasType(objectName, out _) || BuiltInToken.Equals(objectName.ImmediateQualifier ?? "", "sys"))
            {
                context.RestoreCheckpoint(checkpoint);
                return false;
            }
            context.MoveNextOptional();
            _ = ReadUnboundWidthSpec(context);
            ExpectDeclarationFollower(context);
            throw SimulatedSqlException.CannotFindDataType(variableIndex, objectName.ToString(), "@" + variableName);
        }

        // 1-part name. Try TableType lookup; on miss, fall through to scalar
        // (which itself may resolve to a 1-part alias type or a built-in).
        if (!context.Batch.TryResolveTableType(new MultiPartName(firstNameToken.Value), out var singleType))
            return false;
        context.MoveNextOptional();
        RefuseWidthOnTableType(context, firstNameToken.Value, variableIndex);
        RegisterTableTypeVariable(context, variableName, singleType, reExecution);
        return true;
    }

    /// <summary>
    /// A width list after a table type's name parses, then binds as Msg 2716
    /// (state 3) naming the type as written, the cursor on the token past the
    /// name; a scale past the precision is Msg 192 first.
    /// </summary>
    private static void RefuseWidthOnTableType(ParserContext context, string writtenName, int variableIndex)
    {
        if (context.Token is not Operator { Character: '(' })
            return;
        var (precision, scale) = ReadUnboundWidthSpec(context);
        ExpectDeclarationFollower(context);
        throw precision < scale
            ? SimulatedSqlException.ScaleExceedsPrecision()
            : SimulatedSqlException.CannotSpecifyColumnWidthOnAlias(writtenName, variableIndex);
    }

    private static void RegisterTableTypeVariable(ParserContext context, string variableName, TableType tableType, bool reExecution)
    {
        if (!reExecution)
            context.Batch.SetTableVariable(variableName, tableType.Clone("@" + variableName, context.Batch));
    }

    /// <summary>
    /// Parses the column-list body of <c>DECLARE @t TABLE (...)</c> and
    /// registers the resulting <see cref="HeapTable"/> on
    /// <see cref="BatchContext.TableVariables"/>. Cursor on entry: the
    /// <c>TABLE</c> keyword; cursor on exit: one past the closing <c>)</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Reuses the CREATE TABLE column-list parser via the shared
    /// <c>ParseColumnList(..., isTableVariable: true)</c> entry point. Two
    /// shapes are gated off for <c>@t</c> via the flag (Msg 102, probe-
    /// confirmed against SQL Server 2025): <c>CONSTRAINT name</c> (real SQL
    /// Server's grammar disallows named constraints in table-variable
    /// declarations) and <c>REFERENCES</c> (foreign keys). All other column
    /// shapes work: IDENTITY, NOT NULL/NULL, DEFAULT, inline + table-level
    /// PRIMARY KEY / UNIQUE / CHECK, computed columns (with optional PERSISTED),
    /// rowversion. Statement-level atomicity for <c>@t</c> mutations is
    /// modeled via the per-statement <see cref="BatchContext.CurrentTableVarUndoLog"/>;
    /// transaction-scoped <c>ROLLBACK</c> does NOT undo <c>@t</c> writes
    /// (probe-confirmed: real SQL Server's table variables are
    /// non-transactional).
    /// </para>
    /// <para>
    /// Storage: builds a <see cref="HeapTable"/> with
    /// <see cref="HeapTable.IsTableVariable"/> set so DML routes through the
    /// non-transactional mutation path. The table's name is <c>"@t"</c> with
    /// the leading <c>@</c> kept so error wording for NOT NULL / PK / UNIQUE
    /// / CHECK violations renders as <c>table '@t'</c> matching real SQL
    /// Server. The dict key on <see cref="BatchContext.TableVariables"/>
    /// strips the <c>@</c> (matching the
    /// <see cref="BatchContext.Variables"/> dict's convention).
    /// </para>
    /// </remarks>
    private static void ParseDeclareTableVariable(ParserContext context, string variableName, bool reExecution)
    {
        var fullName = "@" + variableName;
        // The false return (skip mode) is ignored here: table-variable
        // declarations are compile-scoped batch-wide like scalar DECLAREs,
        // so an un-taken IF branch still registers @t (probe-confirmed
        // against SQL Server 2025). Only CREATE FUNCTION's RETURNS @r TABLE
        // caller uses the skip signal, to avoid registering the function.
        var pendingIndexes = new List<PendingInlineIndex>();
        HeapColumn[] columns;
        KeyConstraint[] keyConstraints;
        CheckConstraint[] checkConstraints;
        int[] indexObjectIds;
        try
        {
            _ = TryParseTableVariableColumnsAndConstraints(context, fullName, out columns, out keyConstraints, out checkConstraints, out indexObjectIds, pendingIndexes);
        }
        catch (SimulatedSqlException missingType) when (missingType.Number == 2715)
        {
            // Parse-phase on real, as a scalar DECLARE's is: it stands alone.
            missingType.PreemptsBinderErrors = true;
            throw;
        }
        if (Array.Exists(columns, static column => column.Type == SqlType.RowVersion))
            FunctionBodyShape.NoteSideEffect(context.Batch, "TIMESTAMP", FunctionBodyShape.TimestampColumnState);
        // A table variable's oversized row is reported as the batch compiles,
        // twice, and once more as a module body binds at CREATE — never as the
        // DECLARE runs (probed 2026-10-06 against SQL Server 2025). The
        // compile's second report follows every first one, at the line the
        // compile ends on (probed 2026-10-17 against SQL Server 2025).
        if (context.Batch.CreateTimeBinding && MaximumRowExceedsLimit(columns))
        {
            var batch = context.Batch;
            (batch.CompileMessages ??= []).Add(SimulatedSqlException.MaximumRowSizeExceededMessage(batch, fullName, state: 2));
            if (batch.CompilingForRun)
                (batch.CompileMessagesAfterWalk ??= []).Add(SimulatedSqlException.MaximumRowSizeExceededMessage(batch, fullName, state: 2));
        }
        var (objectId, internalName) = context.Connection.Simulation.AllocateTableVariableIdentity();
        RenameAutoNamedConstraints(internalName, fullName, columns, keyConstraints, checkConstraints, tempNamePadding: internalName.Length);

        var heapTable = new HeapTable(
            fullName,
            columns,
            objectId,
            schemaId: Database.DboSchemaId,
            createDate: context.Batch.CurrentStatement.UtcNow,
            keyConstraints: keyConstraints,
            checkConstraints: checkConstraints,
            isTableVariable: true)
        {
            InternalName = internalName,
        };
        AddInlineIndexes(context.Batch, heapTable, fullName, pendingIndexes, indexObjectIds);
        // A re-executed DECLARE does not empty the table: real accumulates
        // across the loop's passes (probe-confirmed — three inserts in a
        // three-pass loop leave three rows). The column list is still parsed,
        // because the cursor has to advance past it either way.
        if (!reExecution)
            context.Batch.SetTableVariable(variableName, heapTable);
    }

    /// <summary>
    /// Shared <c>TABLE (column-list)</c> parser for <c>DECLARE @t TABLE</c>
    /// and <c>CREATE FUNCTION ... RETURNS @r TABLE</c>. Cursor on entry: the
    /// <c>TABLE</c> reserved keyword. Cursor on exit: one token past the
    /// closing <c>)</c>. <paramref name="fullName"/> is the surface name
    /// reported in error messages (e.g. <c>"@r"</c>). Inline indexes collect
    /// into <paramref name="pendingIndexes"/> where the caller passes one; a
    /// caller that doesn't refuses them. The out-params are
    /// populated unconditionally; the return value is <see langword="false"/>
    /// under <see cref="BatchContext.IsSkipping"/> (an un-taken IF branch) so
    /// the CREATE FUNCTION caller can avoid registering the function, while
    /// DECLARE registers its compile-scoped table variable either way.
    /// </summary>
    private static bool TryParseTableVariableColumnsAndConstraints(
        ParserContext context,
        string fullName,
        out HeapColumn[] resolvedColumns,
        out KeyConstraint[] keyConstraints,
        out CheckConstraint[] checkConstraints,
        out int[] indexObjectIds,
        List<PendingInlineIndex>? pendingIndexes = null)
    {
        resolvedColumns = [];
        keyConstraints = [];
        checkConstraints = [];
        indexObjectIds = [];

        context.MoveNextRequired(); // consume TABLE
        if (context.Token is not Operator { Character: '(' })
            throw SimulatedSqlException.SyntaxErrorNear(context);

        using var declaring = ParserScope.Enter(ref context.DeclaresInTempdb, true);
        var heapColumns = new List<HeapColumn?>();
        var pendingComputed = new List<(int Index, string Name, Expression Expression, bool Persisted, bool Nullable, string Definition)>();
        var pendingKeys = new List<(KeyConstraintKind Kind, string? Name, int[] FullOrdinals, bool? Clustered, IndexOptions Options, bool[] Descending)>();
        var pendingChecks = new List<(string? Name, BooleanExpression Predicate, string? InlineColumn, string Definition, bool NotForReplication)>();

        // Real refuses a variable here in its CREATE TABLE's words (probed
        // 2026-10-06 against SQL Server 2025).
        using (ParserScope.Enter(ref context.VariablesRefusedIn, "CREATE TABLE"))
        using (ParserScope.Enter(ref context.ColumnIndexOptions, IndexOptionStatement.CreateTable))
        {
            if (!ParseColumnList(context, fullName, isTableVariable: true, isTableType: false, heapColumns, pendingKeys, pendingChecks, pendingComputed, pendingIndexes: pendingIndexes))
                throw SimulatedSqlException.SyntaxErrorNear(context);
            RejectTooManyColumns(heapColumns, fullName, at => pendingComputed.Find(computed => computed.Index == at).Name);
        }

        context.MoveNextOptional();

        // Pass 2: resolve computed columns now that every column name has
        // been seen. Same two-pass discipline CREATE TABLE uses — pulls the
        // declared length off the resolved type for var-length string/binary
        // families so EnforceMaxLength sees the same cap that GetSqlType
        // inferred.
        SqlType ResolveComputedReference(MultiPartName reference)
        {
            RejectOtherQualifier(context.Batch.CurrentDatabase, reference, "");
            for (var i = 0; i < heapColumns.Count; i++)
            {
                if (heapColumns[i] is { } existing && context.DeclaredNames.Equals(existing.Name, reference.Leaf))
                {
                    return existing.Computed is not null
                        ? throw SimulatedSqlException.ComputedColumnReferencedInComputed(existing.Name, fullName)
                        : existing.Type;
                }
                if (heapColumns[i] is null)
                {
                    foreach (var pending in pendingComputed)
                    {
                        if (pending.Index == i && context.DeclaredNames.Equals(pending.Name, reference.Leaf))
                            throw SimulatedSqlException.ComputedColumnReferencedInComputed(pending.Name, fullName);
                    }
                }
            }
            throw SimulatedSqlException.InvalidColumnName(reference);
        }

        foreach (var pending in pendingComputed)
        {
            if (Parser.Expressions.XmlMethodCall.AppearsIn(pending.Expression))
                throw SimulatedSqlException.XmlMethodInComputedColumn(pending.Name, fullName, "CREATE TABLE", tableVariable: true);
            RejectNullComputedColumn(pending.Expression, pending.Definition, pending.Index + 1);
            if (pending.Persisted)
                RejectNondeterministicPersisted(context, heapColumns, pending.Name, fullName, pending.Definition);
            var resolvedType = pending.Expression.GetSqlType(context.Batch, ResolveComputedReference);
            int? computedMaxLength = resolvedType switch
            {
                VarcharSqlType v when v.length > 0 => v.length,
                NVarcharSqlType nv when nv.length > 0 => nv.length,
                VarbinarySqlType vb when vb.length > 0 => vb.length,
                _ => null,
            };
            heapColumns[pending.Index] = new HeapColumn(
                pending.Name,
                resolvedType,
                maxLength: computedMaxLength,
                nullable: pending.Nullable && ComputedColumnIsNullable(context, heapColumns, pending.Expression, ResolveComputedReference) && !(pending.Persisted && IsPendingPrimaryKeyOrdinal(pendingKeys, pending.Index)),
                computedExpression: pending.Expression,
                isPersisted: pending.Persisted,
                computedDefinition: pending.Definition);
        }
        RejectOversizedMinimumRow([.. heapColumns!], fullName);

        // No CHECK predicate may read a non-persisted computed column —
        // Msg 1764, ahead of the Msg 8141 walk. Same as CREATE TABLE.
        RejectChecksOverNonPersistedComputedColumns(context.DeclaredNames, fullName, heapColumns, pendingChecks);

        RejectInlineChecksOfOtherColumns(context.DeclaredNames, fullName, pendingChecks);

        resolvedColumns = [.. heapColumns!];
        RejectUnusableKeysAndIndexes(context.DeclaredNames, fullName, fullName, resolvedColumns, pendingKeys, pendingIndexes ?? []);
        var (keyObjectIds, inlineIndexObjectIds) = AllocateDeclarationObjectIds(context.CurrentDatabase, pendingKeys, pendingIndexes ?? []);
        indexObjectIds = inlineIndexObjectIds;
        keyConstraints = ResolveKeyConstraints(fullName, heapColumns!, pendingKeys, context.CurrentDatabase, context.Batch.CurrentStatement.UtcNow, keyObjectIds);
        checkConstraints = ResolveCheckConstraints(fullName, pendingChecks, context.CurrentDatabase, context.Batch.CurrentStatement.UtcNow);
        return !context.Batch.IsSkipping;
    }
}
