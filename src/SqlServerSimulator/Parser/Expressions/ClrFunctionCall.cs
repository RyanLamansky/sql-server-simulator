using System.Reflection;
using SqlServerSimulator.Clr;
using SqlServerSimulator.Schemas;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator.Parser.Expressions;

/// <summary>
/// Call site of a CLR scalar function — <c>SELECT schema.fn(arg1, arg2)</c>
/// where <c>fn</c> was created with <c>AS EXTERNAL NAME</c>. The T-SQL
/// counterpart is <see cref="UserFunctionCall"/>; this one marshals into the
/// bound <see cref="MethodInfo"/> instead of dispatching a child batch.
/// </summary>
/// <remarks>
/// <para>
/// Arguments coerce to their declared T-SQL types first (so the caller's
/// implicit conversions match a T-SQL UDF's), then marshal through
/// <see cref="ClrTypeMarshaller"/> into the
/// <see cref="System.Data.SqlTypes"/> struct the method declares. NULL is
/// passed as the struct's own <c>Null</c> sentinel, not CLR
/// <see langword="null"/> — a SQLCLR routine is expected to test
/// <c>IsNull</c> itself, and a NULL argument answers for it only where the
/// function was created <c>WITH RETURNS NULL ON NULL INPUT</c>.
/// </para>
/// <para>
/// Anything the routine throws surfaces as Msg 6522 at the function's
/// <see cref="ClrFunction.ThrowState"/>, as does a string return value longer
/// than the declared <c>nvarchar(n)</c>, matching real SQL Server's wrapper
/// around a faulted user routine. A function marked to read data runs with a
/// context connection (<see cref="Simulation.ClrContextConnection"/>).
/// </para>
/// </remarks>
internal sealed class ClrFunctionCall(ClrScalarFunction function, Expression?[] arguments) : Expression
{
    private readonly ClrScalarFunction function = function;
    private readonly Expression?[] arguments = arguments;

    public override SqlType GetSqlType(BatchContext batch, Func<MultiPartName, SqlType> resolveColumnType)
    {
        // As UserFunctionCall's.
        for (var i = 0; i < this.arguments.Length; i++)
        {
            if (this.arguments[i] is { } argument)
                AssignmentRules.RequireAssignable(argument, argument.GetSqlType(batch, resolveColumnType), this.function.Parameters[i].Type);
        }
        return this.function.ReturnType;
    }

    public override SqlValue Run(RuntimeContext runtime)
    {
        // Same gate the T-SQL scalar-UDF call carries: a skipped statement —
        // a dead branch, or a module body binding at CREATE time — must not
        // reach managed code through the FROM-less-SELECT parse-time fold.
        if (runtime.Batch.IsSkipping)
            return SqlValue.Null(this.function.ReturnType);

        var parameters = this.function.Entry.Method!.GetParameters();
        var values = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var argExpr = this.arguments[i];
            var declared = this.function.Parameters[i].Type;
            var value = (argExpr ?? this.function.Parameters[i].Default)?.Run(runtime).CoerceTo(declared) ?? SqlValue.Null(declared);
            if (value.IsNull && this.function.ReturnsNullOnNullInput)
                return SqlValue.Null(this.function.ReturnType);
            values[i] = ClrTypeMarshaller.Argument(value, parameters[i].ParameterType, this.function.Name, i + 1, throwState: 2);
        }

        var entry = this.function.Entry;
        var result = Invoke(runtime.Batch, this.function.Name, entry.Assembly, this.function.DataAccess, entry.Method!, target: null, values, this.function.ThrowState);
        return ClrTypeMarshaller.TryFromClr(result, entry.Method!.ReturnType, this.function.ReturnType, out var returned, out var refusal)
            ? returned
            : throw SimulatedSqlException.ClrRoutineThrew(this.function.Name, refusal, state: 2);
    }

    /// <summary>
    /// Calls a function, or a CLR type's method, under the routine context it
    /// gets: with a context connection when it is marked to read data
    /// (<paramref name="access"/>), and a throw reported as Msg 6522 at
    /// <paramref name="throwState"/> naming <paramref name="routineName"/>.
    /// </summary>
    internal static object? Invoke(BatchContext batch, string routineName, SqlAssembly assembly, (bool User, bool System) access, MethodBase method, object? target, object?[]? values, byte throwState)
    {
        var contextConnection = assembly.UsesServerContext && (access.User || access.System)
            ? new Simulation.ClrContextConnection(batch, routineName, assembly, pipe: null, triggerFrame: null, isFunction: true, restrictsUserData: !access.User)
            : null;
        object? result = null;
        string? report = null;
        SimulatedSqlException? ending;
        try
        {
            using (CultureScope.Clr())
            using (assembly.UsesServerContext ? ClrHost.Enter(pipe: null, contextConnection: contextConnection) : default(ClrHost.RoutineScope?))
                result = method.Invoke(target, values);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            report = ClrExceptionReport.Describe(ex.InnerException, method);
        }
        finally
        {
            ending = contextConnection?.Leave(report);
        }

        if (report is not null)
            throw ending ?? SimulatedSqlException.ClrRoutineThrew(routineName, report, throwState);
        return ending is null ? result : throw ending;
    }

    internal override string DebugDisplay() =>
        $"{this.function.Schema.Name}.{this.function.Name}({string.Join(", ", this.arguments.Select(a => a?.DebugDisplay() ?? "DEFAULT"))})";

    internal override void Describe(NodeShape shape) => shape.Local(this.function).Children(this.arguments);

    /// <summary>
    /// Parses the argument list of a CLR function call. Cursor on entry: the
    /// token <em>after</em> the opening <c>(</c>; on exit, the closing
    /// <c>)</c>.
    /// </summary>
    public static ClrFunctionCall ParseCall(ClrScalarFunction function, ParserContext context)
    {
        // Whether CLR runs is settled compiling, by the compile walk's own parse.
        if (context.Batch.ParsesForRun)
            throw new RunParseDeclinedException();
        context.SecurableSink?.Add(new ReferencedSecurable(function.Schema.Database, function, function.Schema.Name, "EXECUTE"));
        Simulation.RequireClrWhileCompiling(context.Batch);
        return new(function, UserFunctionCall.ParseFunctionArguments(function, context));
    }
}
