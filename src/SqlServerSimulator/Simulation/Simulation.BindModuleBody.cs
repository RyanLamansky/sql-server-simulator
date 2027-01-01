using System.Runtime.InteropServices;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Binds a module body at <c>CREATE</c> / <c>ALTER</c> time: the body is
    /// re-tokenized on a throwaway child <see cref="BatchContext"/> that runs
    /// in skip mode (<see cref="BatchContext.SkipModeFlag"/>) with
    /// <see cref="BatchContext.CreateTimeBinding"/> set, so every statement
    /// parses and resolves its names but nothing executes. The binder errors
    /// the pass raises abort the <c>CREATE</c>, which leaves the module
    /// uncreated (and an <c>ALTER</c>'s previous body in place, since every
    /// caller binds before it touches the schema dict).
    /// <para>Real reports <em>every</em> binder error a body contains, so a
    /// severity-16 error is gathered on
    /// <see cref="BatchContext.CreateTimeBindErrors"/> and the walk resumes at
    /// the next statement; the whole run leaves as one exception carrying an
    /// entry each, in source order, which is how a client sees a multi-error
    /// response (probe-confirmed: SqlClient's own
    /// <c>SqlException.Errors</c> holds both Msg 207s of a two-bad-column
    /// body).</para>
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>What defers</strong> is exactly what skip mode already defers:
    /// a FROM-clause table or schema-qualified function that doesn't resolve
    /// becomes a placeholder source (<c>FromSource.DeferredPlaceholder</c>) and
    /// makes the whole statement's column binding lenient, and a missing DML
    /// target / DROP target raises Msg 208, which the dispatch loop swallows.
    /// That mirrors real SQL Server's deferred name resolution: probe-confirmed
    /// (SQL Server 2025, 2026-08-01) that a procedure body naming a missing
    /// table, a missing column on a missing table, a missing table-valued
    /// function, a missing INSERT / MERGE / DROP target, a <c>#temp</c> that
    /// doesn't exist yet, a missing database, an <c>EXEC</c> of a missing
    /// procedure, or a not-yet-created scalar UDF (which is what makes a
    /// recursive UDF legal) all create successfully.
    /// </para>
    /// <para>
    /// <strong>What binds</strong> is everything else the parser checks — the
    /// probed set includes Msg 207 (invalid column on an existing table),
    /// 8116 (legacy LOB as a string-scalar argument), 10700 (writing a READONLY
    /// TVP), 8120 (GROUP BY containment), 147, 174, 156 / 102, 137, 134, 135,
    /// 209, 306, 110, 108, 402, 8144 and 178.
    /// </para>
    /// <para>
    /// <strong>Errors that don't abort the CREATE</strong>: a
    /// <see cref="NotSupportedException"/> names a feature the simulator hasn't
    /// built rather than something real's binder rejects, so raising it at
    /// CREATE would refuse a module real accepts — it is swallowed here and
    /// surfaces at invocation as before. A deferred-name error raised
    /// mid-statement abandons the rest of the pass for the reason recorded on
    /// <see cref="BatchContext.CreateTimeBinding"/>.
    /// </para>
    /// </remarks>
    /// <param name="outerContext">The <c>CREATE</c> statement's own parser context.</param>
    /// <param name="bodyText">The captured body source; an empty body binds to nothing.</param>
    /// <param name="moduleName">
    /// Unqualified module name. Real attributes a bind error to the bare leaf
    /// even for a schema-qualified module (probe-confirmed: <c>Procedure p8a</c>,
    /// not <c>dbo.p8a</c>) — the opposite of the schema-qualified attribution an
    /// invocation-time body error carries for a procedure.
    /// </param>
    /// <param name="bodyLineOffset">
    /// Newlines between the <c>CREATE</c> statement's first character and the
    /// body's start. Msg 111 forces the <c>CREATE</c> to open its batch, so a
    /// statement-relative line is also the batch-relative line real reports.
    /// </param>
    /// <param name="buildBindBatch">
    /// Builds the child batch over the synthesized body command — one of the
    /// per-kind <see cref="BatchContext"/> constructors, so the body sees the
    /// same frame (and therefore the same <c>RETURN</c> / <c>INSERTED</c> /
    /// TVP rules) it will see when it runs.
    /// </param>
    /// <param name="shape">
    /// Non-null for a scalar UDF / multi-statement TVF, whose body real also
    /// checks for shape (Msg 455 / 444 / 443) — the walk gathers violations and
    /// they are appended behind the binder's own errors once the whole body has
    /// bound, which is the order real reports them in.
    /// </param>
    /// <param name="closingEnd">
    /// For a function body, the <c>END</c> that closes it as written, which
    /// the captured text leaves out — the token an error at the text's end
    /// is reported near.
    /// </param>
    /// <param name="rejectsNextValueFor">
    /// True for the module kinds real names in Msg 11719 — a scalar UDF and a
    /// multi-statement TVF — so a <c>NEXT VALUE FOR</c> anywhere in the body
    /// refuses the <c>CREATE</c>. A procedure's or trigger's body is not one of
    /// them and passes false.
    /// </param>
    /// <param name="parameters">The module's parameters, a default of which the body may make ciphertext (<see cref="EncryptBody"/>).</param>
    private void BindModuleBodyAtCreate(
        ParserContext outerContext,
        string bodyText,
        string moduleName,
        int bodyLineOffset,
        Func<SimulatedDbCommand, BatchContext> buildBindBatch,
        FunctionBodyShape? shape = null,
        bool rejectsNextValueFor = false,
        string? closingEnd = null,
        IEnumerable<(string Name, SqlType Type, Expression? Default)>? parameters = null)
    {
        var connection = outerContext.Batch.Connection;
        if (string.IsNullOrEmpty(bodyText) || connection.ReplaysUnbound)
            return;

        using var bodyCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // bodyText is the simulator's own captured body span
        bodyCommand.CommandText = bodyText;
#pragma warning restore CA2100

        var bindErrors = new List<SimulatedSqlException>();
        var bindBatch = buildBindBatch(bodyCommand);
        bindBatch.ModuleSchema = outerContext.Batch.DefiningModuleSchema;
        bindBatch.FunctionBodyShape = shape;
        bindBatch.LineOffset = bodyLineOffset;
        bindBatch.ErrorProcedureName = moduleName;
        // A FROM-less projection over GETDATE() / SYSDATETIME() evaluates its
        // static type against the statement freeze; adopt the CREATE's own so
        // the bind reads a live instant rather than year 1.
        bindBatch.AdoptStatementFreezeFrom(outerContext.Batch);
        // A user-defined function's body is one of the constructs real names in
        // Msg 11719, and it refuses the CREATE (probe-confirmed, attributed to
        // the function). A stored procedure's body is not — real runs
        // `CREATE PROCEDURE p AS SELECT NEXT VALUE FOR s` and the proc draws a
        // value per call.
        if (rejectsNextValueFor)
            bindBatch.Parser.RaiseNextValueForFloor(NextValueForScope.Nested);
        bindBatch.Parser.SchemaBoundBody = outerContext.SchemaBoundBody;
        bindBatch.MissingProcedureReferences = [];
        this.EncryptBody(bindBatch, () => buildBindBatch(bodyCommand), parameters);

        bool walkedToEnd;
        try
        {
            walkedToEnd = this.BindWithoutRunning(bindBatch, bindErrors);
        }
        catch (SimulatedSqlException parsePhase) when (parsePhase.Number == 102 && bindBatch.Parser.Token is null && closingEnd is not null)
        {
            // The body ran out where its END stands.
            var atEnd = SimulatedSqlException.SyntaxErrorNearKeyword(closingEnd);
            atEnd.ResolveDiagnostics(Token.LineAt(bodyText, bodyText.Length), bodyLineOffset, moduleName);
            throw atEnd;
        }
        catch (SimulatedSqlException parsePhase) when (IsRecoverableSyntaxError(parsePhase) && bindBatch.Parser.Token is { } errorToken)
        {
            // Real's parser recovers inside a body as it does in a batch, and
            // reports every syntax error it finds past the first.
            throw this.WithRecoveredSyntaxErrors(bindBatch, parsePhase, errorToken, command =>
            {
                var recovery = buildBindBatch(command);
                recovery.AdoptStatementFreezeFrom(outerContext.Batch);
                if (rejectsNextValueFor)
                    recovery.Parser.RaiseNextValueForFloor(NextValueForScope.Nested);
                return recovery;
            }, closingEnd);
        }

        // Only a walk that reached the end of the body saw the statement the
        // last-statement rule is about; a deferral abandoned partway
        // (BatchAborted) leaves that rule unchecked.
        if (shape is { } walked)
            walked.WalkCompleted = walkedToEnd && !bindBatch.BatchAborted;

        // Shape violations queue behind the binder's own errors, so a body
        // carrying both reports every binder error first — real's own ordering.
        // Their diagnostics are stamped here rather than by an enclosing
        // dispatch frame: a violation belongs to a body statement, not to the
        // CREATE (the gathered binder errors were stamped at the bind frame as
        // they were caught).
        if (shape is { } walkedShape)
        {
            foreach (var (line, error) in walkedShape.AllViolations())
            {
                error.ResolveDiagnostics(line, bodyLineOffset, moduleName);
                bindErrors.Add(error);
            }
        }

        if (SettleSilentCompileEnd(bindBatch, bindErrors) is { } silent)
            throw silent;
        SimulatedSqlException.DropBinderErrorsBehindDeclarations(bindErrors);
        if (bindErrors.Count > 0)
        {
            // Each body statement settled its own report as it bound.
            var report = SimulatedSqlException.Aggregate(bindErrors);
            report.BindReportSettled = true;
            report.CatchReadsFirstEntry = true;
            throw report;
        }

        // A body calling a procedure that doesn't exist is still created, with
        // a Msg 2007 note per call, at the CREATE's line (probed 2026-10-02
        // against SQL Server 2025), which an ALTER of a module that doesn't
        // exist sends none of (probed 2027-01-01).
        if (!outerContext.Batch.IsSkipping)
        {
            bindBatch.SendFipsWarnings();
            foreach (var message in bindBatch.CompileMessages ?? [])
                connection.PendingMessages.Enqueue(message);
            foreach (var missing in bindBatch.MissingProcedureReferences)
                (outerContext.Batch.CurrentStatement.ModuleNotes ??= []).Add(SimulatedSqlException.ModuleDependsOnMissingObjectMessage(outerContext.Batch, moduleName, missing));
        }
    }

    /// <summary>Sends what the bind of the module's body had to note, its name having been found free or its own to replace.</summary>
    private static void SendModuleNotes(ParserContext context)
    {
        foreach (var note in context.Batch.CurrentStatement.ModuleNotes ?? [])
            context.Batch.Connection.PendingMessages.Enqueue(note);
        context.Batch.CurrentStatement.ModuleNotes = null;
    }

    /// <summary>
    /// Walks <paramref name="bindBatch"/>'s text through the dispatch loop in
    /// skip mode with <see cref="BatchContext.CreateTimeBinding"/> set, so every
    /// statement parses and resolves its names but nothing runs, gathering
    /// severity-16 binder errors on <paramref name="bindErrors"/>. A preempting
    /// parse-phase error propagates. Answers whether the walk reached the end of
    /// the text without an exception.
    /// </summary>
    /// <remarks>
    /// A <see cref="NotSupportedException"/> names a feature the simulator hasn't
    /// built rather than something real's binder rejects, so it ends the walk
    /// quietly and the gap surfaces when the statement runs.
    /// </remarks>
    private bool BindWithoutRunning(BatchContext bindBatch, List<SimulatedSqlException> bindErrors)
    {
        bindBatch.SkipModeFlag = true;
        bindBatch.CreateTimeBinding = true;
        bindBatch.Parser.FlagsNonAnsi = bindBatch.Connection.FipsFlagger != FipsLevel.Off;
        bindBatch.CreateTimeBindErrors = bindErrors;

        // Nesting counts while the bind walks so a text that calls back into
        // module parsing can't recurse without bound.
        var connection = bindBatch.Connection;
        connection.NestingLevel++;
        // What the session queued ahead of the walk — a CREATE's own Msg 2701
        // ahead of its body's bind — waits for its statement's end, which the
        // outcomes the walk drains and discards never reach.
        var queuedAhead = connection.PendingMessages.SetAside();
        try
        {
            bindBatch.Parser.MoveNextOptional();
            foreach (var _ in DispatchStatementsUntil(bindBatch, endKeyword: null))
            {
                // Skip mode yields no outcomes; the enumeration exists only to
                // drive the parse.
            }
            return true;
        }
        catch (NotSupportedException)
        {
            return false;
        }
        catch (SimulatedSqlException) when (bindBatch.BatchAborted)
        {
            // The walk was abandoned mid-statement (a deferral, or an error
            // that ends the report), and an enclosing block's parser is
            // reporting the unfinished statement it was left on.
            return false;
        }
        catch (SimulatedSqlException error) when (bindErrors.Count > 0 && !bindBatch.BindResumedCleanly && error.Number != 1054)
        {
            // A severity-15 error raised after a binder error was gathered,
            // from a position the recovery scan guessed at — it may be a
            // diagnostic against a fragment rather than against the text, so
            // report what bound instead. Raised from a clean resume it
            // propagates, which is real's parse phase preempting the binder's
            // whole report — as does a schema-bound body's Msg 1054, which a
            // statement's own parse raises wherever the walk resumed.
            return false;
        }
        finally
        {
            connection.NestingLevel--;
            connection.PendingMessages.PutBack(queuedAhead);
        }
    }

    /// <summary>
    /// Binds a stored-procedure body at CREATE time. Parameters seed the bind
    /// batch exactly as an invocation does — scalar parameters as typed NULL
    /// variable slots, a table-valued parameter as an empty READONLY clone of
    /// its type (which is what lets a body writing to it raise Msg 10700), and
    /// a cursor parameter as an unallocated cursor variable.
    /// </summary>
    private void BindProcedureBodyAtCreate(
        ParserContext outerContext,
        string procedureName,
        List<ProcedureParameter> parameters,
        string bodyText,
        int bodyLineOffset,
        bool nativelyCompiled)
    {
        var (variables, tableVariables) = SeedProcedureParameters(CollectionsMarshal.AsSpan(parameters), outerContext.Batch);
        BindModuleBodyAtCreate(outerContext, bodyText, procedureName, bodyLineOffset, bodyCommand =>
        {
            var batch = new BatchContext(bodyCommand, variables, new ProcFrame(procedureName), tableVariables)
            {
                NativelyCompiledBody = nativelyCompiled,
            };
            foreach (var param in parameters)
            {
                if (param.IsCursor)
                    batch.SetCursorVariable(param.Name, null);
            }
            return batch;
        }, parameters: parameters.Select(static parameter => (parameter.Name, parameter.Type, parameter.Default)));
    }

    /// <summary>
    /// Binds a scalar-UDF body at CREATE time. The <see cref="UdfFrame"/> is
    /// what makes value-form <c>RETURN</c> legal inside the body, so the bind
    /// must carry one for the same reason the invocation does.
    /// </summary>
    private void BindScalarFunctionBodyAtCreate(
        ParserContext outerContext,
        string functionName,
        List<UdfParameter> parameters,
        SqlType returnType,
        string bodyText,
        int bodyLineOffset,
        string closingEnd,
        bool nativelyCompiled)
    {
        var variables = SeedFunctionParameters(CollectionsMarshal.AsSpan(parameters));
        BindModuleBodyAtCreate(outerContext, bodyText, functionName, bodyLineOffset,
            bodyCommand =>
            {
                var batch = new BatchContext(bodyCommand, variables, new UdfFrame(returnType)) { NativelyCompiledBody = nativelyCompiled };
                SeedTableValuedParameters(batch, outerContext.Batch, CollectionsMarshal.AsSpan(parameters));
                return batch;
            },
            new FunctionBodyShape(),
            rejectsNextValueFor: true,
            closingEnd,
            parameters.Select(static parameter => (parameter.Name, parameter.Type, parameter.Default)));
    }

    /// <summary>
    /// Binds a multi-statement-TVF body at CREATE time. The return table seeds
    /// the bind batch's table variables so <c>INSERT INTO @r</c> resolves, and
    /// the batch deliberately carries no frame — that absence is what raises
    /// Msg 178 on a value-form <c>RETURN</c>, which real also reports at CREATE.
    /// </summary>
    private void BindMultiStatementTvfBodyAtCreate(
        ParserContext outerContext,
        string functionName,
        List<UdfParameter> parameters,
        string returnVariableName,
        HeapColumn[] outputColumns,
        KeyConstraint[] keyConstraints,
        CheckConstraint[] checkConstraints,
        string bodyText,
        int bodyLineOffset,
        int? timestampColumnLine,
        string closingEnd)
    {
        var outerBatch = outerContext.Batch;
        var variables = SeedFunctionParameters(CollectionsMarshal.AsSpan(parameters));
        var returnTable = new HeapTable(
            "@" + returnVariableName,
            outputColumns,
            outerBatch.CurrentDatabase.AllocateObjectId(),
            schemaId: Database.DboSchemaId,
            createDate: outerBatch.CurrentStatement.UtcNow,
            keyConstraints: keyConstraints,
            checkConstraints: checkConstraints,
            isTableVariable: true);

        // A timestamp column in the return table is the first shape violation,
        // at the line of the return variable, so it follows every binder error
        // the body holds (probed 2026-09-30 against SQL Server 2025).
        var shape = new FunctionBodyShape();
        if (timestampColumnLine is { } line)
            shape.Violations.Add((line - bodyLineOffset, SimulatedSqlException.SideEffectingOperatorInFunction("TIMESTAMP", FunctionBodyShape.TimestampColumnState)));

        BindModuleBodyAtCreate(outerContext, bodyText, functionName, bodyLineOffset, bodyCommand =>
        {
            var batch = new BatchContext(bodyCommand, variables);
            SeedTableValuedParameters(batch, outerBatch, CollectionsMarshal.AsSpan(parameters));
            batch.SetTableVariable(returnVariableName, returnTable);
            return batch;
        },
        shape,
        rejectsNextValueFor: true,
        closingEnd,
        parameters.Select(static parameter => (parameter.Name, parameter.Type, parameter.Default)));
    }

    /// <summary>
    /// Binds a trigger body at CREATE time against <paramref name="frame"/>'s
    /// empty <c>INSERTED</c> / <c>DELETED</c> pseudo-tables, so a bad column on
    /// either one reports Msg 207 the way real does.
    /// </summary>
    private void BindTriggerBodyAtCreate(
        ParserContext outerContext,
        string triggerName,
        TriggerFrame frame,
        string bodyText,
        int bodyLineOffset,
        bool nativelyCompiled = false)
        => BindModuleBodyAtCreate(outerContext, bodyText, triggerName, bodyLineOffset,
            bodyCommand => new BatchContext(bodyCommand, frame) { NativelyCompiledBody = nativelyCompiled });

    /// <summary>
    /// The binder errors <paramref name="module"/>'s stored body has against
    /// the objects as they are, as creating it again would report them; empty
    /// where it binds, or defers to what is missing.
    /// </summary>
    internal List<SimulatedSqlException> RebindErrors(BatchContext batch, SchemaObject module)
    {
        var connection = batch.Connection;
        if (BodyOf(module) is not { Text: { Length: > 0 } bodyText, LineOffset: var lineOffset })
            return [];
        using var bodyCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // a module's own stored body
        bodyCommand.CommandText = bodyText;
#pragma warning restore CA2100
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.QuotedIdentifiers = module.UsesQuotedIdentifier;
        connection.AnsiNulls = module.UsesAnsiNulls;
        var errors = new List<SimulatedSqlException>();
        try
        {
            var bind = ModuleBody(module, bodyCommand, batch);
            if (this.EncryptionOf(batch, module) is { } encrypted)
                DeclareEncrypted(bind, encrypted);
            bind.LineOffset = lineOffset;
            bind.ErrorProcedureName = module.Name;
            bind.AdoptStatementFreezeFrom(batch);
            bind.MissingProcedureReferences = [];
            _ = this.BindWithoutRunning(bind, errors);
        }
        catch (SimulatedSqlException error) when (!error.EndedLockWait)
        {
            errors.Add(error);
        }
        finally
        {
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
        }
        return errors;
    }

    /// <summary>The stored body of <paramref name="module"/> and the line it starts at in its definition; null for a CLR one's and for what has none.</summary>
    private static (string Text, int LineOffset)? BodyOf(SchemaObject module) => module switch
    {
        Procedure { ClrEntry: null } procedure => (procedure.BodyText, procedure.BodyLineOffset),
        ClrFunction => null,
        UserDefinedFunction function => (function.BodyText, function.BodyLineOffset),
        Trigger trigger => (trigger.BodyText, trigger.BodyLineOffset),
        DdlTrigger ddlTrigger => (ddlTrigger.BodyText, ddlTrigger.BodyLineOffset),
        View view => (view.BodyText, view.BodyLineOffset),
        _ => null,
    };

    /// <summary>A batch of <paramref name="module"/>'s stored body, which is <paramref name="bodyCommand"/>'s text, to be bound unrun: its parameters without values and a trigger's rows none.</summary>
    private static BatchContext ModuleBody(SchemaObject module, SimulatedDbCommand bodyCommand, BatchContext batch)
    {
        var built = module switch
        {
            Procedure procedure => ProcedureBody(procedure),
            UserDefinedFunction function => FunctionBody(function),
            Trigger trigger => new BatchContext(bodyCommand, new TriggerFrame(
                trigger,
                MaterializePseudoTable(PseudoColumns(trigger), "inserted", [], batch),
                MaterializePseudoTable(PseudoColumns(trigger), "deleted", [], batch),
                columnsUpdatedMask: [])),
            DdlTrigger ddlTrigger => new BatchContext(bodyCommand, new TriggerFrame(ddlTrigger, eventData: "")),
            _ => new BatchContext(bodyCommand, new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer)),
        };
        built.NativelyCompiledBody = module.IsNativelyCompiled;
        if (batch.CurrentDatabase.Schemas.EnumerateValues().FirstOrDefault(schema => schema.SchemaId == module.SchemaId) is { } moduleSchema)
            built.ModuleSchema = moduleSchema;
        return built;

        static HeapColumn[] PseudoColumns(Trigger trigger) => trigger.Parent is View view ? view.DefinedColumns ?? view.OutputColumns : ((HeapTable)trigger.Parent).Columns;

        BatchContext ProcedureBody(Procedure procedure)
        {
            var (variables, tableVariables) = SeedProcedureParameters(procedure.Parameters, batch);
            var body = new BatchContext(bodyCommand, variables, new ProcFrame(procedure.Name), tableVariables);
            foreach (var parameter in procedure.Parameters)
            {
                if (parameter.IsCursor)
                    body.SetCursorVariable(parameter.Name, null);
            }
            return body;
        }

        BatchContext FunctionBody(UserDefinedFunction function)
        {
            var variables = SeedFunctionParameters(function.Parameters);
            var body = function is MultiStatementTableValuedFunction
                ? new BatchContext(bodyCommand, variables)
                : new BatchContext(bodyCommand, variables, new UdfFrame(function is ScalarFunction scalar ? scalar.ReturnType : SqlType.Int32));
            if (function is MultiStatementTableValuedFunction filled)
                body.SetTableVariable(filled.ReturnVariableName, filled.CatalogShape());
            SeedTableValuedParameters(body, batch, function.Parameters);
            return body;
        }
    }

    /// <summary>
    /// The masked columns <paramref name="function"/>'s result reads, which a
    /// principal without <c>UNMASK</c> reads as <c>default()</c> of the return
    /// type wherever a query projects the call — a select list, a
    /// <c>SET</c>, an <c>UPDATE … SET</c>, an <c>INSERT … SELECT</c> — though
    /// the body itself reads and compares stored values (probed 2026-09-27
    /// against SQL Server 2025, inlineable or not).
    /// </summary>
    /// <remarks>
    /// Real settles it by data flow through the body: a variable assigned from
    /// a masked column carries it until reassigned from something that doesn't,
    /// a <c>CASE WHEN</c> condition or <c>IF</c> test over it passes nothing
    /// on, and every <c>RETURN</c> counts whichever branch it sits in. The
    /// body is walked once without running, as it binds at <c>CREATE</c>, with
    /// each assignment recording its mask on the variable's slot in source
    /// order; the answer is kept per <see cref="SchemaVersion"/>. A call inside
    /// the function's own analysis (recursion) reads as unmasked.
    /// </remarks>
    internal DataMask? ScalarFunctionReturnMask(BatchContext batch, ScalarFunction function)
    {
        var version = Volatile.Read(ref this.SchemaVersion);
        if (Volatile.Read(ref function.ReturnMask) is { } settled && settled.Item1 == version)
            return settled.Item2;
        return FunctionBodyWalks<DataMask?>.AnswerOf(function, null, () => this.WalkForReturnMask(batch, function), DataMask.Adds,
            (walked, mask) => Volatile.Write(ref ((ScalarFunction)walked).ReturnMask, Tuple.Create(version, mask)));
    }

    private DataMask? WalkForReturnMask(BatchContext batch, ScalarFunction function)
    {
        var connection = batch.Connection;
        using var bodyCommand = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // BodyText is the function's own stored body
        bodyCommand.CommandText = function.BodyText;
#pragma warning restore CA2100
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        foreach (var param in function.Parameters)
        {
            if (param.TableType is null)
                variables[param.Name] = new VariableSlot(this.ArgumentType(batch, function, param), param.DeclaredMaxLength, SqlValue.Null(this.ArgumentType(batch, function, param)), parameter: null) { SpelledNumeric = param.SpelledNumeric, XmlSchemaCollection = param.XmlSchemaCollection, XmlDocument = param.XmlDocument };
        }
        // Where a GOTO leads, what an assignment replaced and what comes after
        // it may still be read: nothing is cleared, and every variable counts.
        var jumps = function.BodyText.Contains("goto", StringComparison.OrdinalIgnoreCase);
        var frame = new UdfFrame(function.ReturnType) { AnalyzesReturnMask = true, ConditionalDepth = jumps ? 1 : 0 };
        var analysis = new BatchContext(bodyCommand, variables, frame) { SuppressDiagnosticsResolution = true, CalledFunctionBody = true, ModuleSchema = function.Schema };
        SeedTableValuedParameters(analysis, batch, function.Parameters);
        // The body names what its own database holds, whoever calls it from where.
        var moduleScope = ModuleDatabaseScope.Enter(connection, function.Schema.Database, bindsIdentity: false);
        var savedQuotedIdentifiers = connection.QuotedIdentifiers;
        var savedAnsiNulls = connection.AnsiNulls;
        connection.QuotedIdentifiers = function.UsesQuotedIdentifier;
        connection.AnsiNulls = function.UsesAnsiNulls;
        DataMask? mask = null;
        try
        {
            // A lock the walk didn't get settles nothing about the body.
            var met = new List<SimulatedSqlException>();
            _ = this.BindWithoutRunning(analysis, met);
            if (met.Find(static error => error.EndedLockWait) is { } waited)
                throw waited;
            if (jumps)
            {
                foreach (var (_, variable) in analysis.Variables)
                    frame.ReturnMask = DataMask.Merge(frame.ReturnMask, variable.Mask);
            }
            if (frame.ReturnMask is { } read)
                mask = read.AsDefault();
        }
        catch (SimulatedSqlException error) when (!error.EndedLockWait)
        {
            // A body that no longer binds raises when it runs; its result
            // masks nothing until then.
        }
        finally
        {
            connection.QuotedIdentifiers = savedQuotedIdentifiers;
            connection.AnsiNulls = savedAnsiNulls;
            moduleScope.Exit();
        }
        return mask;
    }

    /// <summary>
    /// A procedure's declared parameters as its body binds against them: typed
    /// NULL variable slots, and read-only empty tables for the table-valued.
    /// </summary>
    private static (Dictionary<string, VariableSlot> Variables, Dictionary<string, HeapTable> TableVariables) SeedProcedureParameters(ReadOnlySpan<ProcedureParameter> parameters, BatchContext outerBatch)
    {
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        var tableVariables = new Dictionary<string, HeapTable>(BatchContext.VariableNameComparer);
        foreach (var param in parameters)
        {
            if (param.IsCursor)
                continue;
            if (param.TableType is { } tvpType)
            {
                tableVariables[param.Name] = tvpType.Clone("@" + param.Name, outerBatch, isTableValuedParameter: true);
                continue;
            }
            variables[param.Name] = new VariableSlot(param.Type, param.DeclaredMaxLength, SqlValue.Null(param.Type), parameter: null)
            {
                SpelledNumeric = param.SpelledNumeric,
                XmlSchemaCollection = param.XmlSchemaCollection,
                XmlDocument = param.XmlDocument,
            };
        }
        return (variables, tableVariables);
    }

    /// <summary>
    /// Seeds a function's declared parameters as typed NULL variable slots, so
    /// a body reference to <c>@p</c> binds instead of raising Msg 137.
    /// </summary>
    private static Dictionary<string, VariableSlot> SeedFunctionParameters(ReadOnlySpan<UdfParameter> parameters)
    {
        var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
        foreach (var param in parameters)
        {
            if (param.TableType is null)
                variables[param.Name] = new VariableSlot(param.Type, declaredMaxLength: null, SqlValue.Null(param.Type), parameter: null) { SpelledNumeric = param.SpelledNumeric, XmlSchemaCollection = param.XmlSchemaCollection, XmlDocument = param.XmlDocument };
        }
        return variables;
    }

    /// <summary>
    /// Seeds a function's table-valued parameters into <paramref name="body"/>
    /// as read-only table variables — empty at CREATE, and holding a copy of
    /// the argument's rows (<paramref name="arguments"/>, by parameter
    /// position) when called; a <c>DEFAULT</c> argument is an empty table.
    /// </summary>
    internal static void SeedTableValuedParameters(BatchContext body, BatchContext outerBatch, ReadOnlySpan<UdfParameter> parameters, HeapTable?[]? arguments = null)
    {
        for (var i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].TableType is { } tableType)
                body.SetTableVariable(parameters[i].Name, CloneTableValuedArgument(tableType, parameters[i].Name, outerBatch, arguments?[i]));
        }
    }

    /// <summary>
    /// A table-valued parameter's read-only table variable: an empty clone of
    /// its type, filled with <paramref name="supplied"/>'s rows when the call
    /// passed a table.
    /// </summary>
    internal static HeapTable CloneTableValuedArgument(TableType tableType, string parameterName, BatchContext outerBatch, HeapTable? supplied)
    {
        var clone = tableType.Clone("@" + parameterName, outerBatch, isTableValuedParameter: true);
        if (supplied is null)
            return clone;
        // Row bytes can point into the source heap's off-row pages (LOB
        // chains, overflow-pushed var columns), so off-row-capable schemas
        // decode and re-encode each row against the clone's heap; pointer-free
        // schemas copy the bytes as-is.
        var reencode = supplied.Heap.ReclaimColumns is not null;
        foreach (var row in supplied.Heap.EnumerateRows())
        {
            _ = clone.Heap.Insert(reencode
                ? RowEncoder.EncodeRow(supplied.StoredColumns, RowDecoder.DecodeRow(supplied.StoredColumns, row, supplied.Heap), clone.Heap)
                : row);
        }
        return clone;
    }
}
