#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
using System.Data.Common; using System.Globalization; using Microsoft.Data.SqlClient; using SqlServerSimulator;
// Window functions over ties and NULLs: every function by partition, order and frame, over tables, groups and joins, in select lists, CASEs and arithmetic, read through
// derived tables with filters on them; each on real (database zz_fuzz_…) and here. windows.cs <first seed> <count> <show>
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var first = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]);
using var real = new SqlConnection(Reference.Database()); real.Open();
using var sim = new Simulation().CreateDbConnection(); sim.Open();
string[] setup = ["drop table if exists wf_a, wf_b", "create table wf_a (id int primary key, g int, h varchar(3), v int, d decimal(9, 2), f float, t date); create index wf_i on wf_a (g, v) include (d); create table wf_b (id int primary key, g int, w int)",
    "insert wf_a select value, nullif(value % 4, 3), nullif(concat('h', value % 3), 'h2'), nullif(value * 7 % 5, 4), nullif(value % 6, 5) * 1.25, nullif(value % 7, 6) / 4.0, dateadd(day, value % 9, '2026-01-01') from generate_series(1, 40)", "insert wf_b select value, value % 5, nullif(value % 3, 2) from generate_series(1, 12)"];
foreach (var c in new DbConnection[] { real, sim }) foreach (var s in setup) { using var k = c.CreateCommand(); k.CommandText = s; k.ExecuteNonQuery(); }
var groups = new SortedDictionary<string, List<string>>(StringComparer.Ordinal); int asked = 0, same = 0, refused = 0; double realMs = 0, simMs = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
for (var seed = first; seed < first + count && clock.Elapsed.TotalSeconds < 80; seed++)
{
    var r = new Random(seed); string Pick(params string[] a) => a[r.Next(a.Length)]; bool One(int n) => r.Next(n) == 0;
    var grouped = One(5); var joined = !grouped && One(4);
    string Num() => grouped ? Pick("a.g", "count(*)", "sum(a.v)", "max(a.d)", "min(a.id)") : joined ? Pick("a.v", "a.g", "a.d", "b.w", "a.id") : Pick("a.v", "a.v", "a.d", "a.g", "a.id", "a.v + a.g", "nullif(a.v, 1)", "a.f");
    string Any() => grouped || One(3) ? Num() : Pick("a.h", "a.t", Num());
    string Key() => grouped ? Pick("a.g", "count(*)", "sum(a.v)") : Pick("a.v", "a.g", "a.h", "a.d", "a.t", "a.v % 2", "isnull(a.h, 'z')");
    string Id() => grouped ? "a.g" : joined ? "a.id, b.id" : "a.id";
    string Partition() => One(4) ? "" : "partition by " + Key() + (One(4) ? ", " + Key() : "") + " ";
    string Order(bool total)
    {
        var terms = new List<string>(); if (!total || !One(3)) terms.Add(Key() + Pick("", " desc")); if (!total && One(4)) terms.Add(Key());
        if (total) terms.Add(Id() + (joined ? "" : Pick("", " desc"))); return "order by " + string.Join(", ", terms.DistinctBy(x => x.Split(' ')[0]));
    }
    string Frame(bool total)
    {
        string[] bounds = ["unbounded preceding", "2 preceding", "1 preceding", "0 preceding", "current row", "1 following", "2 following", "unbounded following"]; var low = r.Next(7); var high = r.Next(Math.Max(low, 1), 8);
        if (!total) return Pick("", "", " range between unbounded preceding and current row", " range between current row and unbounded following", " range between unbounded preceding and unbounded following", " range unbounded preceding");
        return One(3) ? "" : One(4) ? " rows " + Pick("unbounded preceding", "2 preceding", "current row") : $" rows between {bounds[low]} and {bounds[high]}";
    }
    string Window(bool text = false)
    {
        string Any1() => text ? Any() : Num();
        switch (r.Next(14))
        {
            case 0: return $"row_number() over ({Partition()}{Order(true)})";
            case 1: return $"{Pick("rank()", "dense_rank()", "percent_rank()", "cume_dist()")} over ({Partition()}{Order(false)})";
            case 2: return $"ntile({r.Next(1, 6)}) over ({Partition()}{Order(true)})";
            case 3: case 4: return $"{Pick("lag", "lead")}({Any1()}{Pick("", ", 1", ", 2", ", 0", grouped ? ", 1" : ", a.id % 3")}) {Pick("", "", "ignore nulls ", "respect nulls ")}over ({Partition()}{Order(true)})";
            case 5: { var x = Num(); return $"{Pick("lag", "lead")}({x}, {r.Next(1, 4)}, {Pick("-1", "0", "null", Num())}) over ({Partition()}{Order(true)})"; }
            case 6: case 7: return $"{Pick("first_value", "last_value")}({Any1()}) {Pick("", "", "ignore nulls ")}over ({Partition()}{Order(true)}{Frame(true)})";
            case 8: return $"{Pick("percentile_cont", "percentile_disc")}({Pick("0", "0.25", "0.5", "1")}) within group (order by {(grouped ? "a.g" : Pick("a.v", "a.d", "a.id"))}{Pick("", " desc")}) over ({(grouped ? "" : Partition().Trim())})";
            case 9: return $"{Pick("sum", "count", "min", "max", "avg", "count_big")}({Num()}) over ({Partition().Trim()})";
            case 10: return $"{Pick("sum", "count", "min", "max", "avg")}({Num()}) over ({Partition()}{Order(false)}{Frame(false)})";
            case 11: return $"{Pick("stdev", "var", "stdevp", "varp")}({(grouped ? "a.g" : Pick("a.v", "a.id"))}) over ({Partition()}{Order(true)}{Frame(true)})";
            case 12: return $"count(*) over ({Partition()}{Order(true)}{Frame(true)})";
            default: return $"{Pick("sum", "count", "min", "max", "avg")}({Num()}) over ({Partition()}{Order(true)}{Frame(true)})";
        }
    }
    string Item() => r.Next(8) switch { 0 => $"case when {Window()} > 2 then 1 else 0 end", 1 => $"isnull({Window()}, {(One(2) ? "0" : "1")})", 2 => $"{Window()} + {Num()}", 3 => $"cast({Window(true)} as varchar(30))", _ => Window(true) };
    var from = grouped ? "wf_a a" : joined ? $"wf_a a {Pick("join", "left join")} wf_b b on b.g = a.g" : "wf_a a"; var where = One(2) ? $" where a.id {Pick("< 20", "% 3 <> 0", "> 38", "< 0", "between 5 and 31")}" : "";
    var n = r.Next(1, 4); var items = Enumerable.Range(0, n).Select(i => $"{Item()} w{i}").ToArray(); var keys = grouped ? "a.g k" : joined ? "a.id k, b.id j" : "a.id k";
    var text = $"select {keys}, {string.Join(", ", items)} from {from}{where}{(grouped ? " group by a.g" + (One(3) ? " having count(*) > 5" : "") : "")}";
    text = r.Next(7) switch
    {
        0 => $"select * from ({text}) x where x.w0 {Pick("= 1", "<= 2", "> 1", "is null", "is not null", "between 1 and 3")}", 1 => $"select x.w0, count(*) c from ({text}) x group by x.w0", 2 => $"select max(x.w0) m, count(distinct x.w{n - 1}) c from ({text}) x where x.k > 3",
        3 => $"with c as ({text}) select c.k, d.w0 from c join c d on d.k = c.k + 1{(joined ? " and d.j = c.j" : "")}", 4 => $"select top (5) * from ({text}) x order by x.k{(joined ? ", x.j" : "")}", _ => text,
    };
    string Run(DbConnection c)
    {
        try { using var k = c.CreateCommand(); k.CommandText = text; k.CommandTimeout = 8; using var d = k.ExecuteReader(); var l = new List<string>(); while (d.Read()) l.Add("(" + string.Join(",", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "-" : d.GetValue(i) is double f ? f.ToString("G10") : d.GetValue(i).ToString())) + ")"); l.Sort(StringComparer.Ordinal); return string.Concat(l) + " "; }
        catch (DbException e) { return "! " + ((e is SqlException s ? s.Number : e.Data["HelpLink.EvtID"])?.ToString() ?? e.GetType().Name); }
        catch (Exception e) { return "! " + e.GetType().Name + " " + e.Message[..Math.Min(100, e.Message.Length)]; }
    }
    var at = clock.Elapsed.TotalMilliseconds; var a = Run(real); var mid = clock.Elapsed.TotalMilliseconds; var b = Run(sim); realMs += mid - at; simMs += clock.Elapsed.TotalMilliseconds - mid; asked++;
    if (a == b) { same++; if (a[0] == '!') refused++; continue; }
    var g = a[0] == '!' ? b[0] == '!' ? $"both raise, real {a[2..]}, here {b[2..]}" : "real raises " + a[2..] : b[0] == '!' ? "SIM RAISES " + b[2..] : "ROWS";
    if (!groups.TryGetValue(g, out var list)) groups[g] = list = []; list.Add($"[{seed}] {text}\n   real {a[..Math.Min(260, a.Length)]}\n   sim  {b[..Math.Min(260, b.Length)]}");
}
foreach (var (g, l) in groups.OrderByDescending(p => p.Value.Count)) { Console.WriteLine($"{l.Count,5} {g}"); foreach (var e in l.OrderBy(x => x.Length).Take(show)) Console.WriteLine("  " + e); }
Console.WriteLine($"asked {asked}, same {same} ({refused} refused by both), differ {asked - same}, real {realMs:0} ms, here {simMs:0} ms, {clock.Elapsed.TotalSeconds:0} s");
