using System.Reflection;
using System.Runtime.CompilerServices;

/// <summary>Says what a program of this folder takes when it is run with less.</summary>
internal static class Usage
{
    private static readonly Dictionary<string, string> Arguments = new()
    {
        ["client"] = "par|get|schema|seq|tvp|bulk first count [show]",
        ["correlated"] = "first count [show]",
        ["declarations"] = "first count show",
        ["for-clauses"] = "first count show",
        ["functions"] = "first count show",
        ["guarded-joins"] = "first count show",
        ["keyed-joins"] = "first count show",
        ["mixed-columns"] = "first count show",
        ["modules"] = "first seeds show",
        ["openjson"] = "first count show",
        ["scripts"] = "first seeds [only] [seconds]",
        ["scripts-wide"] = "first seeds [only] [seconds]",
        ["shapes"] = "first seeds [only] [seconds]",
        ["shrink"] = "setup-file query-file [seconds]",
        ["subquery-where"] = "first databases",
        ["temporal"] = "first count show",
        ["unread-joins"] = "first count show",
        ["value-pairs"] = "compare|unify|arith|convert|functions|aggregates [show]",
        ["view-writes"] = "first count",
        ["windows"] = "first count show",
        ["writes"] = "m|d|x first count [show]",
    };

    [ModuleInitializer]
    public static void Check()
    {
        var program = Assembly.GetExecutingAssembly().GetName().Name!;
        if (!Arguments.TryGetValue(program, out var arguments) || Environment.GetCommandLineArgs().Length > arguments.Split(' ').Count(static argument => argument[0] != '['))
            return;
        Console.Error.WriteLine($"usage: dotnet run -c Release tools/fuzz/{program}.cs -- {arguments}   (README.md has what each is for)");
        Environment.Exit(2);
    }
}
