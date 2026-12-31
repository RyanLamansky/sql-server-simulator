#:package Microsoft.Diagnostics.Tracing.TraceEvent@3.1.23
#:property PublishAot=false
#:property Nullable=enable

// Reads a .nettrace of the runner: who allocated and what, and who waited for
// which lock. README.md has the dotnet-trace commands.
//
//   dotnet run tools/perf/traces.cs -- <trace.nettrace> [--top 25] [--under <text>] [--stack <text>] [--depth 10]

using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;

if (args.Length == 0)
{
    Console.Error.WriteLine("usage: traces.cs <trace.nettrace> [--top 25] [--under <text>] [--stack <text>] [--depth 10]");
    return 2;
}
string? Option(string name) => Array.IndexOf(args, name) is > 0 and var at && at + 1 < args.Length ? args[at + 1] : null;
var top = int.Parse(Option("--top") ?? "25");
var depth = int.Parse(Option("--depth") ?? "10");
var (under, stackOf) = (Option("--under"), Option("--stack"));

using var log = new TraceLog(TraceLog.CreateFromEventPipeDataFile(args[0]));
var allocated = new Dictionary<string, double>();
var byType = new Dictionary<string, double>();
var stacks = new Dictionary<string, double>();
var waited = new Dictionary<string, double>();
var waiting = new Dictionary<int, (double Since, string Stack)>();
foreach (var happened in log.Events)
{
    var frames = new List<string>();
    if (happened is GCAllocationTickTraceData || happened.EventName.StartsWith("Contention/Start", StringComparison.Ordinal))
    {
        for (var frame = happened.CallStack(); frame is not null; frame = frame.Caller)
        {
            var method = frame.CodeAddress.FullMethodName;
            if (method.Length > 0)
                frames.Add(method.Split('(')[0].Replace("SqlServerSimulator.", "§"));
        }
        if (under is not null && !frames.Exists(frame => frame.Contains(under)))
            continue;
    }
    if (happened is GCAllocationTickTraceData tick)
    {
        var place = $"{tick.TypeName} @ {(frames.Find(static frame => frame[0] == '§') ?? "?").TrimStart('§')}";
        Add(byType, tick.TypeName, tick.AllocationAmount64);
        Add(allocated, place, tick.AllocationAmount64);
        if (stackOf is not null && place.Contains(stackOf))
            Add(stacks, string.Join(" < ", frames.Take(depth)).Replace("§", ""), tick.AllocationAmount64);
    }
    else if (frames.Count > 0)
    {
        waiting[happened.ThreadID] = (happened.TimeStampRelativeMSec, string.Join(" < ", frames.Where(static frame => !frame.StartsWith("System.Threading.", StringComparison.Ordinal)).Take(depth)).Replace("§", ""));
    }
    else if (happened.EventName.StartsWith("Contention/Stop", StringComparison.Ordinal) && waiting.Remove(happened.ThreadID, out var wait))
    {
        Add(waited, wait.Stack, happened.TimeStampRelativeMSec - wait.Since);
    }
}
Print("allocated, by type", allocated.Count == 0 ? [] : byType);
Print("allocated, by type and the simulator's method", allocated);
Print($"allocated, by stack of {stackOf}", stacks);
Print("milliseconds waited for a lock, by stack", waited);
return 0;

static void Add(Dictionary<string, double> to, string key, double amount) => to[key] = to.GetValueOrDefault(key) + amount;

void Print(string title, Dictionary<string, double> from)
{
    if (from.Count == 0)
        return;
    var total = from.Values.Sum();
    Console.WriteLine($"\n{title}: {total:N0}");
    foreach (var (key, amount) in from.OrderByDescending(static pair => pair.Value).Take(top))
        Console.WriteLine($"{amount / total,7:P1}  {key}");
}
