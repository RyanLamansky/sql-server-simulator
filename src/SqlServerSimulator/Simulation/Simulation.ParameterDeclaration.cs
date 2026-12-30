using System.Data;
using System.Text;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

// The parameter declaration a parameterized text command runs under, and the
// Msg 8178 a declared parameter without a value raises before the batch runs.
partial class Simulation
{
    /// <summary>
    /// The first of <paramref name="command"/>'s parameters without a value,
    /// as Msg 8178 quoting the declaration SqlClient would build from them, or
    /// null when each has one (probed 2026-10-09 against SQL Server 2025); a
    /// name the declaration has twice is Msg 134 first.
    /// </summary>
    private static SimulatedSqlException? UnsuppliedParameter(SimulatedDbCommand command)
    {
        var parameters = command.Parameters;
        HashSet<string>? names = null;
        for (var i = 1; i < parameters.Count; i++)
        {
            names ??= new(parameters.Count, StringComparer.OrdinalIgnoreCase) { BareName(parameters[0]).ToString() };
            if (!names.Add(BareName(parameters[i]).ToString()) && parameters[i].Direction != ParameterDirection.ReturnValue)
                return SimulatedSqlException.VariableAlreadyDeclared(BareName(parameters[i]).ToString()).PinLine(1);
        }
        for (var i = 0; i < parameters.Count; i++)
        {
            if (IsUnsupplied(parameters[i]))
                return SimulatedSqlException.ParameterizedQueryExpectsParameter(SqlClientParameterDeclaration(parameters), command.SentText, "@" + BareName(parameters[i]).ToString()).PinLine(0);
        }
        return null;
    }

    /// <summary>
    /// Whether <paramref name="parameter"/> is an input whose value is C# null
    /// rather than <see cref="DBNull"/>: SqlClient declares it, and sends it
    /// with its default flag and no value.
    /// </summary>
    private static bool IsUnsupplied(SimulatedDbParameter parameter) =>
        parameter.Value is null
        && parameter.Direction is ParameterDirection.Input or ParameterDirection.InputOutput
        && parameter.TypeName.Length == 0;

    private static ReadOnlySpan<char> BareName(SimulatedDbParameter parameter) =>
        parameter.ParameterName.StartsWith('@') ? parameter.ParameterName.AsSpan(1) : parameter.ParameterName;

    /// <summary>
    /// The declaration SqlClient's <c>sp_executesql</c> call carries for
    /// <paramref name="parameters"/>: each non-return parameter in order,
    /// comma-joined without spaces, its type (<see cref="ParameterBinding.Bind"/>)
    /// spelled as SqlClient spells it — a MAX type with a trailing space — and
    /// an output-capable one suffixed <c>output</c>
    /// (probed 2026-10-09 against SQL Server 2025 through SqlClient 7).
    /// </summary>
    internal static string SqlClientParameterDeclaration(SimulatedDbParameterCollection parameters)
    {
        var declaration = new StringBuilder();
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            if (parameter.Direction is ParameterDirection.ReturnValue)
                continue;
            if (declaration.Length != 0)
                _ = declaration.Append(',');
            if (!parameter.ParameterName.StartsWith('@'))
                _ = declaration.Append('@');
            if (TableValuedParameterBinding.CarriesTable(parameter))
            {
                _ = declaration.Append(parameter.ParameterName).Append(' ').Append(TableValuedParameterBinding.DeclaredType(parameter)).Append(" READONLY");
                continue;
            }
            // A value of no DbType has no declaration here, as its getter says
            // by throwing.
            _ = parameter.DbType;
            var type = (parameter.Bound ?? ParameterBinding.Bind(parameter, database: null)).Type;
            _ = declaration.Append(parameter.ParameterName).Append(' ').Append(type.DeclaredText);
            if (type is NVarcharSqlType { length: SqlType.MaxLengthSentinel } or VarcharSqlType { length: SqlType.MaxLengthSentinel } or VarbinarySqlType { length: SqlType.MaxLengthSentinel })
                _ = declaration.Append(' ');
            if (parameter.Direction is ParameterDirection.Output or ParameterDirection.InputOutput)
                _ = declaration.Append(" output");
        }
        return declaration.ToString();
    }

    /// <summary>
    /// Gives each of <paramref name="command"/>'s parameters the type
    /// <paramref name="declaration"/>, the client's own, declares it with,
    /// whatever type it was sent in, and one without a value its declared
    /// default. Returns the error of a declaration that doesn't parse, of a
    /// parameter it leaves without a value — Msg 8178, which quotes it verbatim
    /// (probed 2026-10-09 against SQL Server 2025) — of one it doesn't declare,
    /// or of a value that won't convert.
    /// </summary>
    private SimulatedSqlException? DeclareParameters(SimulatedDbCommand command, string declaration)
    {
        try
        {
            var parameters = command.Parameters;
            var declared = this.DeclaredParameters(command.Connection!, declaration);
            var supplied = new SimulatedDbParameter?[declared.Count];
            Dictionary<string, SimulatedDbParameter>? byName = null;
            for (var i = 0; i < declared.Count; i++)
            {
                // A client sends them in the order it declared them, and one
                // that doesn't has them found by name.
                var name = declared[i].Name;
                if (i < parameters.Count && BareName(parameters[i]).Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    supplied[i] = parameters[i];
                }
                else
                {
                    if (byName is null)
                    {
                        byName = new(parameters.Count, StringComparer.OrdinalIgnoreCase);
                        for (var j = 0; j < parameters.Count; j++)
                            _ = byName.TryAdd(BareName(parameters[j]).ToString(), parameters[j]);
                    }
                    _ = byName.TryGetValue(name, out supplied[i]);
                }
                if (declared[i].Default is null && (supplied[i] is not { } found || IsUnsupplied(found)))
                    return SimulatedSqlException.ParameterizedQueryExpectsParameter(declaration, command.SentText, "@" + name).PinLine(0);
            }

            var sentCount = 0;
            foreach (var found in supplied)
                sentCount += found is null ? 0 : 1;
            if (sentCount < parameters.Count)
                return SimulatedSqlException.TooManyArgumentsToFunction("").PinLine(0);

            for (var i = 0; i < declared.Count; i++)
            {
                var parameter = declared[i];
                if (parameter.TableType is { } tableType)
                {
                    if (supplied[i] is { TypeName.Length: 0 } untyped)
                        untyped.TypeName = $"{QuoteName(tableType.Schema.Name)}.{QuoteName(tableType.Name)}";
                    continue;
                }
                if (supplied[i] is not { } sent)
                {
                    sent = command.CreateParameter();
                    sent.ParameterName = parameter.Name;
                    _ = parameters.Add(sent);
                }
                if (IsUnsupplied(sent))
                    sent.Bound = new(parameter.Type, parameter.DeclaredMaxLength, parameter.Default!.Value);
                if (sent.Bound is not { } bound)
                    continue;
                // Ciphertext makes its parameter one of its encryption.
                var type = bound.Value.Type is EncryptedSqlType encrypted ? encrypted.Of(parameter.Type) : parameter.Type;
                // A NULL's type counts too, but not that of one the endpoint
                // stands in to describe a statement being prepared.
                if (sent.FromWire || !bound.Value.IsNull)
                    AssignmentRules.RequireAssignable(bound.Value.Type, type, sourceIsNumeric: true);
                // An output meets the rule the other way too, ahead of the text
                // (probed 2026-12-30 against SQL Server 2025).
                if (bound.ReturnType is { } returned && sent.Direction is ParameterDirection.Output or ParameterDirection.InputOutput && bound.Value.Type is not EncryptedSqlType)
                    AssignmentRules.RequireAssignable(type, returned, targetIsNumeric: true);
                if (!ReferenceEquals(bound.Value.Type, type) || parameter.Xml is not null)
                {
                    var slot = parameter.NewSlot(type);
                    slot.Assign(BindParameterValue(bound.Value, type, parameter.DeclaredMaxLength, procedure: "", sourceName: bound.Value.Type is DecimalSqlType ? "numeric" : null));
                    sent.Bound = new(type, parameter.DeclaredMaxLength, slot.Value, parameter.Xml, bound.ReturnType, bound.ReturnLength);
                }
            }
            return null;
        }
        catch (SimulatedSqlException error)
        {
            return error;
        }
    }

    // Declarations read before, each under the key of a batch without a text.
    private readonly BoundedCache<PlanCacheKey, (long SchemaVersion, List<SpExecuteSqlParam> Parameters)> declarations = new(PlanCacheCapacity);

    /// <summary>What <paramref name="declaration"/> declares, read once while the schema its types' names resolve in stands.</summary>
    private List<SpExecuteSqlParam> DeclaredParameters(SimulatedDbConnection connection, string declaration)
    {
        var schemaVersion = Volatile.Read(ref this.SchemaVersion);
        if (PlanCacheKeyFor(connection, "", declaration) is not { } key)
            return ParseSpExecuteSqlParamDefinitions(declaration, connection);
        if (this.declarations.TryGetValue(key, out var known) && known.SchemaVersion == schemaVersion)
            return known.Parameters;
        var parameters = ParseSpExecuteSqlParamDefinitions(declaration, connection);
        this.declarations.Set(key, (schemaVersion, parameters));
        return parameters;
    }

    /// <summary>
    /// The parameters a declaration string like <c>@a int, @b decimal(10,2)
    /// OUTPUT, @c int = 5</c> declares, in order, each name with its <c>@</c>
    /// and whether it declares a default, honoring parenthesized type
    /// arguments and quoted defaults when splitting.
    /// </summary>
    internal static List<(string Name, bool HasDefault)> SplitParameterDeclaration(string declaration)
    {
        var declared = new List<(string, bool)>();
        var depth = 0;
        var quoted = false;
        var hasDefault = false;
        var segmentStart = 0;
        for (var i = 0; i <= declaration.Length; i++)
        {
            if (i < declaration.Length)
            {
                var c = declaration[i];
                if (c == '\'')
                    quoted = !quoted;
                if (quoted)
                    continue;
                if (c == '(')
                    depth++;
                else if (c == ')')
                    depth--;
                else if (c == '=' && depth == 0)
                    hasDefault = true;

                if (c != ',' || depth != 0)
                    continue;
            }

            var segment = declaration.AsSpan(segmentStart, i - segmentStart).Trim();
            segmentStart = i + 1;
            var segmentHasDefault = hasDefault;
            hasDefault = false;
            if (segment.Length == 0 || segment[0] != '@')
                continue;

            var end = 0;
            while (end < segment.Length && !Tokenizer.IsBlank(segment[end]))
                end++;

            declared.Add((segment[..end].ToString(), segmentHasDefault));
        }

        return declared;
    }
}
