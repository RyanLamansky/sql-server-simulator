using SqlServerSimulator.Parser;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// Which variables of a batch and parameters of a procedure Always Encrypted
// makes ciphertext, and what a value that isn't gets for it (EncryptionDeduction).
partial class Simulation
{
    /// <summary>A batch's encrypted variables under the schema version they were found at, by its text and database.</summary>
    private readonly BoundedCache<(string Text, string Database), (long SchemaVersion, Dictionary<string, EncryptedSqlType>? Found)> encryptedVariables = new(PlanCacheCapacity);

    /// <summary>
    /// Declares <paramref name="batch"/>'s variables encrypted where its
    /// statements need them so, before it compiles, and answers the error of a
    /// parameter that came otherwise than they need it: Msg 206, before
    /// anything runs. Nothing is looked for until some column is encrypted.
    /// </summary>
    /// <remarks>
    /// A text that ran before under another schema, with the parameters it
    /// needed then, compiles with them once more and reports what that meets
    /// (Msg 206 or 402 alone), as real does recompiling the plan it kept;
    /// from the next run it is this error, on which a client asks again what
    /// to encrypt (captured 2026-12-28 against SQL Server 2025). A text that
    /// declares a table variable, or finds what it needs through a procedure
    /// it calls, is judged so from the first.
    /// </remarks>
    private SimulatedSqlException? EncryptVariables(BatchContext batch, SimulatedDbCommand command)
    {
        if (!this.DeclaresColumnEncryption || !command.CommandText.Contains('@', StringComparison.Ordinal))
            return null;
        var key = (command.CommandText, batch.Connection.CurrentDatabase.Name);
        var schemaVersion = Volatile.Read(ref this.SchemaVersion);
        var recompiles = false;
        var ranBefore = this.encryptedVariables.TryGetValue(key, out var kept);
        if (!ranBefore || kept.SchemaVersion != schemaVersion)
        {
            recompiles = ranBefore && AsNeeded(kept.Found);
            BatchContext? walked = null;
            var foundByCall = false;
            // What the text needs doesn't rest on what this client sent: a
            // parameter that came encrypted is a plain one to the walk.
            var found = this.DeduceEncryption(() =>
            {
                foundByCall |= EncryptionDeduction.Current!.FoundByCall;
                var walk = walked = CompileContextFor(batch, command);
                foreach (var (name, slot) in batch.Variables)
                {
                    if (slot.DeclaredType is EncryptedSqlType { Plain: var plain })
                        walk.Variables[name] = new VariableSlot(plain, declaredMaxLength: null, SqlValue.Null(plain), parameter: null);
                }
                return walk;
            });
            recompiles &= !foundByCall && walked!.TableVariables is not { Count: > 0 };
            kept = (schemaVersion, found);
            this.encryptedVariables.Set(key, kept);
        }
        batch.VariableEncryption = kept.Found;
        if (recompiles)
            return null;
        foreach (var (name, slot) in batch.Variables)
        {
            if (Needed(kept.Found, name, slot.DeclaredType) is var needed && !ReferenceEquals(needed, slot.DeclaredType))
                return SimulatedSqlException.OperandTypeClash(slot.DeclaredType, needed);
        }
        return null;

        // Whether the variables came as the text needed them before.
        bool AsNeeded(Dictionary<string, EncryptedSqlType>? before) =>
            batch.Variables.All(variable => ReferenceEquals(Needed(before, variable.Key, variable.Value.DeclaredType), variable.Value.DeclaredType));

        static SqlType Needed(Dictionary<string, EncryptedSqlType>? found, string name, SqlType sent)
        {
            var plain = (sent as EncryptedSqlType)?.Plain ?? sent;
            return found?.TryGetValue(name, out var encrypted) == true ? encrypted.Of(plain) : plain;
        }
    }

    /// <summary>
    /// The variables and parameters <paramref name="module"/>'s body makes
    /// ciphertext, or null for none: what <c>sys.parameters</c> reports of its
    /// parameters and a call's arguments must be.
    /// </summary>
    internal Dictionary<string, EncryptedSqlType>? EncryptionOf(BatchContext batch, SchemaObject module)
    {
        if (!this.DeclaresColumnEncryption || BodyOf(module) is not { Text: { } text } || !text.Contains('@', StringComparison.Ordinal))
            return null;
        var schemaVersion = Volatile.Read(ref this.SchemaVersion);
        if (Volatile.Read(ref module.VariableEncryption) is { } kept && kept.Item1 == schemaVersion)
            return kept.Item2;
        // One that calls itself takes from the call only what the walk under
        // way has found.
        if (EncryptionDeduction.Of(module) is { } underWay)
            return underWay.Found;
        var connection = batch.Connection;
        using var command = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // the module's own stored body
        command.CommandText = text;
#pragma warning restore CA2100
        var (savedQuotedIdentifiers, savedAnsiNulls) = (connection.QuotedIdentifiers, connection.AnsiNulls);
        (connection.QuotedIdentifiers, connection.AnsiNulls) = (module.UsesQuotedIdentifier, module.UsesAnsiNulls);
        ModuleDatabaseScope? database = module switch
        {
            Procedure procedure => ModuleDatabaseScope.Enter(connection, procedure.Schema.Database, bindsIdentity: false),
            UserDefinedFunction function => ModuleDatabaseScope.Enter(connection, function.Schema.Database, bindsIdentity: false),
            _ => null,
        };
        try
        {
            var found = this.DeduceEncryption(() => ModuleBody(module, command, batch), module);
            Volatile.Write(ref module.VariableEncryption, Tuple.Create(schemaVersion, found));
            return found;
        }
        finally
        {
            database?.Exit();
            (connection.QuotedIdentifiers, connection.AnsiNulls) = (savedQuotedIdentifiers, savedAnsiNulls);
        }
    }

    /// <summary>
    /// Binds the arguments of a table-valued call whose parameters its body
    /// makes ciphertext: one that isn't encrypted alike is Msg 206, or, in a
    /// walk that looks for them, a variable found.
    /// </summary>
    internal static void RequireEncryptedArguments(BatchContext batch, UserDefinedFunction function, Expression?[] arguments, Func<MultiPartName, SqlType>? resolveColumnType)
    {
        var simulation = batch.Connection.Simulation;
        if (!simulation.DeclaresColumnEncryption || simulation.EncryptionOf(batch, function) is not { } encrypted)
            return;
        for (var i = 0; i < arguments.Length && i < function.Parameters.Length; i++)
        {
            if (arguments[i] is not { } argument || !encrypted.TryGetValue(function.Parameters[i].Name, out var type))
                continue;
            AssignmentRules.RequireAssignable(argument, argument.GetSqlType(batch, resolveColumnType ?? NoColumnTypeResolver), type.Of(function.Parameters[i].Type));
        }
    }

    /// <summary>What a call's argument for <paramref name="parameter"/> converts to: the parameter's type, encrypted where the body makes it so.</summary>
    internal SqlType ArgumentType(BatchContext batch, UserDefinedFunction function, UdfParameter parameter) =>
        this.DeclaresColumnEncryption && this.EncryptionOf(batch, function) is { } found && found.TryGetValue(parameter.Name, out var encrypted)
            ? encrypted.Of(parameter.Type)
            : parameter.Type;

    /// <summary>Walks the text <paramref name="context"/> makes a batch of, unrun, until it finds no further encrypted variable; null for none.</summary>
    private Dictionary<string, EncryptedSqlType>? DeduceEncryption(Func<BatchContext> context, SchemaObject? module = null)
    {
        var enclosing = EncryptionDeduction.Current;
        var deduction = new EncryptionDeduction(module, enclosing);
        EncryptionDeduction.Current = deduction;
        try
        {
            do
            {
                deduction.BeginWalk();
                var walk = context();
                DeclareEncrypted(walk, deduction.Found);
                try
                {
                    _ = this.BindWithoutRunning(walk, []);
                }
                catch (SimulatedSqlException)
                {
                    // The text's own errors are its compile's to report.
                }
            }
            while (deduction.FoundAnother);
        }
        finally
        {
            EncryptionDeduction.Current = enclosing;
        }
        return deduction.Found.Count == 0 ? null : deduction.Found;
    }

    /// <summary>
    /// Has <paramref name="body"/>, a module's about to be bound unrun, declare
    /// what <paramref name="build"/>, which makes it again, shows to be
    /// encrypted. One of <paramref name="declared"/>, its parameters, whose
    /// default is a plain value is Msg 206.
    /// </summary>
    private void EncryptBody(BatchContext body, Func<BatchContext> build, IEnumerable<(string Name, SqlType Type, Expression? Default)>? declared)
    {
        if (!this.DeclaresColumnEncryption || !body.Parser.Command.CommandText.Contains('@', StringComparison.Ordinal))
            return;
        // Each walk declares the body's own variables beside its parameters,
        // perhaps in one dictionary.
        var parameters = body.Variables.ToArray();
        var found = this.DeduceEncryption(() =>
        {
            var walk = build();
            Seed(walk);
            walk.ModuleSchema = body.ModuleSchema;
            return walk;
        });
        Seed(body);
        if (found is null)
            return;
        DeclareEncrypted(body, found);
        foreach (var (name, type, value) in declared ?? [])
        {
            if (value is not null && found.TryGetValue(name, out var encrypted))
                AssignmentRules.RequireAssignable(value, value.GetSqlType(body, NoColumnTypeResolver), encrypted.Of(type));
        }

        void Seed(BatchContext batch)
        {
            batch.Variables.Clear();
            foreach (var (name, slot) in parameters)
                batch.Variables[name] = slot;
        }
    }

    /// <summary>Gives <paramref name="batch"/> the encrypted variables, those it has as parameters declared so already.</summary>
    private static void DeclareEncrypted(BatchContext batch, Dictionary<string, EncryptedSqlType> found)
    {
        batch.VariableEncryption = found;
        foreach (var (name, slot) in batch.Variables.ToArray())
        {
            if (slot.DeclaredType is not EncryptedSqlType && found.TryGetValue(name, out var encrypted) && encrypted.Of(slot.DeclaredType) is var type)
                batch.Variables[name] = new VariableSlot(type, declaredMaxLength: null, SqlValue.Null(type), parameter: null);
        }
    }

    /// <summary>
    /// <c>sp_describe_parameter_encryption @tsql, @params</c>, which a client
    /// with column encryption on asks before it sends a statement: the keys
    /// that encrypt its parameters, a row for each protection a key holds,
    /// then how each parameter is encrypted, 0 for one that isn't. A statement
    /// that doesn't compile is its errors and Msg 8180.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeSpDescribeParameterEncryption(BatchContext batch)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;
        string[] names = ["tsql", "params"];
        for (var i = 0; i < names.Length; i++)
        {
            if (ArgumentFor(arguments, i, names[i]) is not { IsDefault: false })
                throw SimulatedSqlException.ProcedureExpectsParameter("sp_describe_parameter_encryption", names[i], state: 11);
        }
        RequireSystemProcedureShape("sp_describe_parameter_encryption", arguments, names);
        var (statement, declaration) = (TextArgument(arguments, 0, "tsql") ?? "", TextArgument(arguments, 1, "params") ?? "");

        var connection = batch.Connection;
        List<SpExecuteSqlParam> parameters;
        Dictionary<string, EncryptedSqlType>? encrypted;
        try
        {
            parameters = ParseSpExecuteSqlParamDefinitions(declaration, connection);
            var variables = new Dictionary<string, VariableSlot>(BatchContext.VariableNameComparer);
            foreach (var parameter in parameters)
            {
                if (parameter.TableType is null)
                    variables[parameter.Name] = parameter.NewSlot();
            }
            using var command = new SimulatedDbCommand(this, connection);
#pragma warning disable CA2100 // the statement is the application's input; it is compiled, never run
            command.CommandText = statement.Length == 0 ? " " : statement;
#pragma warning restore CA2100
            var described = new BatchContext(command, variables, new ProcFrame("<dynamic-sql>", isDynamicSql: true), EmptyTableValuedParameters(parameters, batch));
            encrypted = this.DeclaresColumnEncryption ? this.DeduceEncryption(() => CompileContextFor(described, command)) : null;
            if (encrypted is not null)
                DeclareEncrypted(described, encrypted);
            if (this.CompileBatch(CompileContextFor(described, command), key: null, out _, sendsOnce: false) is { } compileError)
                throw compileError;
        }
        catch (SimulatedSqlException error)
        {
            throw NotPrepared(error, "sp_describe_parameter_encryption");
        }

        var keys = new List<ColumnEncryptionKey>();
        var rows = new List<SqlValue[]>();
        foreach (var parameter in parameters)
        {
            var type = encrypted is not null && encrypted.TryGetValue(parameter.Name, out var found) ? found : null;
            if (type is not null && !keys.Contains(type.Key))
                keys.Add(type.Key);
            rows.Add(
            [
                SqlValue.FromInt32(rows.Count + 1), SqlValue.FromNVarchar("@" + parameter.Name), SqlValue.FromByte(type is null ? (byte)0 : (byte)2),
                SqlValue.FromByte(type is null ? (byte)0 : type.Randomized ? (byte)2 : (byte)1), SqlValue.FromInt32(type is null ? 0 : keys.IndexOf(type.Key) + 1), SqlValue.FromByte(1),
            ]);
        }
        var keyRows = new List<SqlValue[]>();
        foreach (var key in keys)
        {
            foreach (var value in key.Values.Values)
            {
                keyRows.Add(
                [
                    SqlValue.FromInt32(keys.IndexOf(key) + 1), SqlValue.FromInt32(key.Database.Id), SqlValue.FromInt32(key.Id), SqlValue.FromInt32(1),
                    SqlValue.FromBinary(BinarySqlType.Get(8), key.MetadataVersion), SqlValue.FromVarbinary(value.EncryptedValue),
                    SqlValue.FromNVarchar(value.MasterKey.ProviderName), SqlValue.FromNVarchar(value.MasterKey.Path), SqlValue.FromNVarchar(value.AlgorithmName),
                    SqlValue.FromBoolean(false), SqlValue.Null(SqlType.Varbinary),
                ]);
            }
        }
        yield return new SimulatedSqlResultSet(ParameterKeySchema, ParameterKeyColumnNames, keyRows.ConvertAll(static row => RowEncoder.EncodeRow(ParameterKeySchema, row)));
        yield return new SimulatedSqlResultSet(ParameterEncryptionSchema, ParameterEncryptionColumnNames, rows.ConvertAll(static row => RowEncoder.EncodeRow(ParameterEncryptionSchema, row)));
    }

    private static readonly SqlType[] ParameterKeySchema =
    [
        SqlType.Int32, SqlType.Int32, SqlType.Int32, SqlType.Int32, BinarySqlType.Get(8), VarbinarySqlType.Get(4000),
        NVarcharSqlType.Get(128, Collation.Baseline, Coercibility.CoercibleDefault), NVarcharSqlType.Get(4000, Collation.Baseline, Coercibility.CoercibleDefault), NVarcharSqlType.Get(128, Collation.Baseline, Coercibility.CoercibleDefault), SqlType.Bit, VarbinarySqlType.Get(8000),
    ];

    private static readonly string[] ParameterKeyColumnNames =
    [
        "column_encryption_key_ordinal", "database_id", "column_encryption_key_id", "column_encryption_key_version", "column_encryption_key_metadata_version", "column_encryption_key_encrypted_value",
        "column_master_key_store_provider_name", "column_master_key_path", "column_encryption_key_encryption_algorithm_name", "is_requested_by_enclave", "column_master_key_signature",
    ];

    private static readonly SqlType[] ParameterEncryptionSchema = [SqlType.Int32, NVarcharSqlType.Get(128, Collation.Baseline, Coercibility.CoercibleDefault), SqlType.TinyInt, SqlType.TinyInt, SqlType.Int32, SqlType.TinyInt];

    private static readonly string[] ParameterEncryptionColumnNames =
        ["parameter_ordinal", "parameter_name", "column_encryption_algorithm", "column_encryption_type", "column_encryption_key_ordinal", "column_encryption_normalization_rule_version"];

    /// <summary>Tells the walk under way that <paramref name="arguments"/>' variables are what <paramref name="name"/>'s parameters are.</summary>
    private void NoteArgumentEncryption(BatchContext batch, MultiPartName name, List<ProcArgument> arguments)
    {
        // A synonym for one isn't looked through (probed 2026-12-28 against
        // SQL Server 2025).
        if (EncryptionDeduction.Current is not { } deduction || !batch.TryResolveProcedure(name, out var procedure)
            || this.EncryptionOf(batch, procedure) is not { } encrypted)
        {
            return;
        }
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i].VariableName is not { } variable)
                continue;
            var parameter = arguments[i].Name is { } named
                ? Array.Find(procedure.Parameters, parameter => batch.CurrentDatabase.Collation.Equals(parameter.Name, named))
                : i < procedure.Parameters.Length ? procedure.Parameters[i] : null;
            if (parameter is not null && encrypted.TryGetValue(parameter.Name, out var type) && batch.Variables.TryGetValue(variable, out var slot) && slot.DeclaredType is not EncryptedSqlType)
            {
                deduction.Record(variable, type);
                deduction.FoundByCall = true;
            }
        }
    }
}
