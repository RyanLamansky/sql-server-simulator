#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// shapes.cs <first seed> <seeds> [show one | -1] [seconds to shrink]: each seed makes small tables of random rows and asks 60 random queries of them, on real and here
using System.Data.Common;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var first = int.Parse(args[0]); var seeds = int.Parse(args[1]); var only = args.Length > 2 ? int.Parse(args[2]) : -1;
var cs = Reference.Database();
var found = new List<(string Kind, int Seed, int Q, string Sql, bool Ordered)>(); int ran = 0, bothErr = 0, differ = 0, errNo = 0; var gate = new object(); var kinds = new Dictionary<string, int>(); var errs = new Dictionary<string, int>();
Parallel.For(first, first + seeds, new ParallelOptions { MaxDegreeOfParallelism = 3 }, seed =>
{
    var g = new Gen(seed);
    var setup = g.Setup();
    using DbConnection real = new SqlConnection(cs); real.Open();
    using DbConnection sim = new Simulation().CreateDbConnection(); sim.Open();
    foreach (var s in setup) { var x = Run(real, s, false); var y = Run(sim, s, false); if (x.Err != 0 || y.Err != 0) { lock (gate) Console.WriteLine($"SETUP {x.Msg} / {y.Msg}: {s}"); return; } }
    for (var q = 0; q < 60; q++)
    {
        var (sql, ordered) = g.Top();
        if (only >= 0 && q != only) continue;
        var a = Run(real, sql, ordered); var b = Run(sim, sql, ordered);
        lock (gate)
        {
            ran++;
            if (only >= 0) { foreach (var s in setup) Console.WriteLine(s); Console.WriteLine(sql); Console.WriteLine("real " + a.Msg + "\n" + a.Rows); Console.WriteLine("sim  " + b.Msg + "\n" + b.Rows); }
            if (a.Err != 0 && b.Err != 0) { bothErr++; var k = $"{a.Err}/{b.Err}"; errs[k] = errs.GetValueOrDefault(k) + 1; if (a.Err != b.Err) errNo++; continue; }
            if (a.Err != b.Err || a.Rows != b.Rows)
            {
                differ++;
                var kind = a.Err != 0 ? $"real {a.Err}: {a.Msg}" : b.Err != 0 ? $"sim {b.Err}: {b.Msg}" : a.Rows.Split('\n')[0] != b.Rows.Split('\n')[0] ? "types" : "rows";
                kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                if (kinds[kind] <= 2 || kind is "rows" or "types" && kinds[kind] <= 6) found.Add((kind, seed, q, sql, ordered));
            }
        }
    }
});
var limit = DateTime.UtcNow.AddSeconds(args.Length > 3 ? int.Parse(args[3]) : 60);
if (only < 0) Parallel.ForEach(found, new ParallelOptions { MaxDegreeOfParallelism = 3 }, f =>
{
    var setup = new Gen(f.Seed).Setup();
    using DbConnection real = new SqlConnection(cs); real.Open();
    using DbConnection sim = new Simulation().CreateDbConnection(); sim.Open();
    foreach (var s in setup) { Run(real, s, false); Run(sim, s, false); }
    string? Kind(string sql, out string shown)
    {
        shown = "";
        var a = Run(real, sql, false); var b = Run(sim, sql, false);
        if (a.Err == -2 || (a.Err != 0 && b.Err != 0) || (a.Err == b.Err && a.Rows == b.Rows)) return null;
        shown = $"  real: {(a.Err != 0 ? a.Msg : Cut(a.Rows))}\n  sim:  {(b.Err != 0 ? b.Msg : Cut(b.Rows))}";
        return a.Err != 0 ? "real " + a.Err : b.Err != 0 ? "sim " + b.Err : a.Rows.Split('\n')[0] != b.Rows.Split('\n')[0] ? "types" : "rows";
    }
    var tokens = System.Text.RegularExpressions.Regex.Matches(f.Sql, @"'[^']*'|\[[^\]]*\]|[#\w]+(\.\d+)?|<>|<=|>=|\S").Select(m => m.Value).ToList();
    var want = Kind(string.Join(" ", tokens), out var show);
    if (want is null) { lock (gate) Console.WriteLine($"--- seed {f.Seed} q {f.Q} [{f.Kind}] only in order: {f.Sql}"); return; }
    static bool Sound(List<string> t) => t.Count(x => x == "order") >= t.Count(x => x is "top" or "row_number" or "ntile" or "lag" or "lead" or "first_value" or "last_value");
    for (var again = true; again && DateTime.UtcNow < limit;)
    {
        again = false;
        for (var size = tokens.Count / 2; size >= 1; size = size > 12 ? size * 2 / 3 : size - 1)
        {
            for (var at = 0; at + size <= tokens.Count && DateTime.UtcNow < limit;)
            {
                var hit = false;
                var cut = tokens.GetRange(at, size);
                if (cut.Count(x => x == "(") == cut.Count(x => x == ")"))
                {
                    foreach (var with in size == 1 ? new string?[] { null } : size < 40 ? [null, "1", "null"] : [null])
                    {
                        var next = tokens.ToList(); next.RemoveRange(at, size); if (with is not null) next.Insert(at, with);
                        if (Sound(next) && Kind(string.Join(" ", next), out var s) == want) { tokens = next; show = s; hit = again = true; break; }
                    }
                }
                if (!hit) at++;
            }
        }
    }
    lock (gate) Console.WriteLine($"--- seed {f.Seed} q {f.Q} [{f.Kind}]\n{string.Join(" ", tokens)}\n{show}");
});
Console.WriteLine($"ran {ran}, both refused {bothErr} ({errNo} by another number), differ {differ}");
foreach (var (k, n) in kinds.OrderByDescending(k => k.Value)) Console.WriteLine($"  {n,5} {k[..Math.Min(150, k.Length)]}");
Console.WriteLine("  refused by both: " + string.Join(", ", errs.OrderByDescending(e => e.Value).Take(14).Select(e => $"{e.Key} ×{e.Value}")));

static string Cut(string s) { s = s.Replace("\n", " ; "); return s.Length > 700 ? s[..700] + "…" : s; }
static (int Err, string Msg, string Rows) Run(DbConnection c, string sql, bool ordered)
{
    try
    {
        using var k = c.CreateCommand(); k.CommandText = sql; k.CommandTimeout = 20;
        using var r = k.ExecuteReader();
        var head = r.FieldCount == 0 ? "" : Environment.GetEnvironmentVariable("SCHEMA") is null ? string.Join(",", Enumerable.Range(0, r.FieldCount).Select(i => r.GetDataTypeName(i)))
            : string.Join(",", ((System.Data.Common.IDbColumnSchemaGenerator)r).GetColumnSchema().Select(c => $"{c.ColumnName}:{c.DataTypeName}({(c.DataTypeName is "decimal" or "numeric" ? $"{c.NumericPrecision},{c.NumericScale}" : c.ColumnSize)}){(c.AllowDBNull == true ? "?" : "")}"));
        var rows = new List<string>();
        while (r.Read()) rows.Add(string.Join("|", Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "~" : r.GetValue(i) is DateTime d ? d.ToString("yyyy-MM-dd HH:mm:ss.fff") : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture))));
        while (r.NextResult()) { }
        if (!ordered) rows.Sort(StringComparer.Ordinal);
        return (0, "", head + "\n" + string.Join("\n", rows));
    }
    catch (DbException e) { return (e is SqlException s ? s.Number : e is SimulatedSqlException t ? t.Number : -1, e.Message.Split('\n')[0].Trim(), ""); }
    catch (Exception e) { return (-2, e.GetType().Name + " " + e.Message.Split('\n')[0], ""); }
}

enum T { Int, Dec, Str, Date }

sealed class Gen(int seed)
{
    readonly Random r = new(seed);
    int alias; bool sets; string? agg;
    int depth;
    readonly List<string> ctes = [];
    readonly List<(string Name, List<(string N, T T)> Cols)> cteCols = [];

    static readonly List<(string N, T T)> A = [("id", T.Int), ("g", T.Int), ("h", T.Int), ("d", T.Dec), ("s", T.Str), ("dt", T.Date)];
    static readonly List<(string N, T T)> B = [("id", T.Int), ("aid", T.Int), ("v", T.Int), ("m", T.Dec), ("t", T.Str)];
    static readonly List<(string N, T T)> C = [("k", T.Int), ("w", T.Str)];

    bool P(int percent) => this.r.Next(100) < percent;
    TV Pick<TV>(IReadOnlyList<TV> of) => of[this.r.Next(of.Count)];
    string Lit(T t) => t switch { T.Int => this.r.Next(-1, 6).ToString(), T.Dec => (this.r.Next(-2, 12) * 0.5m).ToString("0.00", CultureInfo.InvariantCulture), T.Str => Pick(new[] { "'a'", "'b'", "'ab'", "'bb'", "''", "'c'", "'abc'" }), _ => $"cast('2024-0{this.r.Next(1, 4)}-0{this.r.Next(1, 5)}' as date)" };
    string LitN(T t) => P(18) ? "null" : this.Lit(t);

    public List<string> Setup()
    {
        var list = new List<string>
        {
            "create table #a (id int not null primary key, g int null, h int not null, d decimal(9,2) null, s varchar(10) null, dt date null)",
            "create table #b (id int not null, aid int null, v int null, m money null, t nvarchar(10) null)",
            "create table #c (k int null, w varchar(5) null)",
        };
        if (P(50)) list.Add("create index ia on #a (g, h)");
        if (P(50)) list.Add("create clustered index ib on #b (aid)");
        if (P(30)) list.Add("create index ibv on #b (v) include (t)");
        var n = this.r.Next(0, 14);
        for (var i = 1; i <= n; i++) list.Add($"insert #a values ({i}, {LitN(T.Int)}, {Lit(T.Int)}, {LitN(T.Dec)}, {LitN(T.Str)}, {LitN(T.Date)})");
        n = this.r.Next(0, 16);
        for (var i = 1; i <= n; i++) list.Add($"insert #b values ({i}, {(P(15) ? "null" : this.r.Next(0, 14))}, {LitN(T.Int)}, {LitN(T.Dec)}, {LitN(T.Str)})");
        n = this.r.Next(0, 5);
        for (var i = 1; i <= n; i++) list.Add($"insert #c values ({LitN(T.Int)}, {LitN(T.Str)})");
        // PAST=1: tables that have had rows deleted, rolled back, moved and widened.
        if (Environment.GetEnvironmentVariable("PAST") == "1")
        {
            foreach (var (table, columns) in new[] { ("#a", "id, g, h, d, s, dt"), ("#b", "id, aid, v, m, t"), ("#c", "k, w") })
            {
                var key = columns.Split(',')[0];
                for (var turn = 0; turn < 3; turn++)
                {
                    list.Add(this.r.Next(7) switch
                    {
                        0 => $"insert {table} ({columns}) select {(table == "#a" ? "100 + value, value, value, value, 'gone', '20200101'" : table == "#b" ? "100 + value, value, value, value, N'gone'" : "100 + value, 'gone'")} from generate_series(1, {this.r.Next(1, 40)}); delete {table} where {key} > 100",
                        1 => $"begin tran; insert {table} ({columns}) select {(table == "#a" ? "100 + value, value, value, value, 'gone', '20200101'" : table == "#b" ? "100 + value, value, value, value, N'gone'" : "100 + value, 'gone'")} from generate_series(1, {this.r.Next(1, 40)}); rollback",
                        2 => $"begin tran; delete {table}; rollback",
                        3 => $"select * into #kept from {table} where {key} % 2 = 0; delete {table} where {key} % 2 = 0; insert {table} select * from #kept; drop table #kept",
                        4 => $"select * into #kept from {table}; truncate table {table}; insert {table} select * from #kept; drop table #kept",
                        5 => table == "#a" ? "begin tran; update #a set id = id + 1000, s = 'widened'; rollback" : table == "#b" ? "begin tran; update #b set t = N'widened', aid = aid + 1; rollback" : "begin tran; update #c set w = 'wide'; rollback",
                        _ => table == "#a" ? "update #a set id = id + 1000; update #a set id = id - 1000" : table == "#b" ? "update #b set v = v + 1; update #b set v = v - 1" : "update #c set k = k + 1; update #c set k = k - 1",
                    });
                }
            }
        }
        return list;
    }

    public (string Sql, bool Ordered) Top()
    {
        this.alias = 0; this.depth = 0; this.ctes.Clear(); this.cteCols.Clear();
        if (P(25))
        {
            var count = this.r.Next(1, 3);
            for (var i = 0; i < count; i++)
            {
                if (P(18))
                {
                    this.ctes.Add($"c{i} as (select id as c0, g as c1, cast(s as varchar(40)) as c2, 0 as c3 from #a where g is null or g = {this.r.Next(0, 4)} union all select a.id, a.g, cast(concat(r.c2, a.s) as varchar(40)), r.c3 + 1 from c{i} r join #a a on a.{Pick(new[] { "g", "h", "id" })} = r.c{Pick(new[] { 0, 0, 1 })} where r.c3 < {this.r.Next(1, 4)})");
                    this.cteCols.Add(($"c{i}", [("c0", T.Int), ("c1", T.Int), ("c2", T.Str), ("c3", T.Int)]));
                    continue;
                }
                var (body, cols) = this.Query(null, 2);
                this.ctes.Add($"c{i} as ({body})");
                this.cteCols.Add(($"c{i}", cols));
            }
        }
        var (sql, outs) = this.Query(null, 0);
        var with = this.ctes.Count == 0 ? "" : "with " + string.Join(", ", this.ctes) + " ";
        if (P(12)) return (with + $"select * from ({sql}) doc order by {string.Join(", ", outs.Select(c => c.N))} for json {Pick(new[] { "path", "path, include_null_values", "path, without_array_wrapper", "auto" })}", true);
        if (P(6)) return (with + $"select * into #made from ({sql}) made; select * from #made; drop table #made", false);
        var ordered = P(45);
        if (!ordered) return (with + sql, false);
        var order = " order by " + string.Join(", ", outs.Select((c, i) => (P(50) ? c.N : (i + 1).ToString()) + (P(30) ? " desc" : "")));
        var tail = P(30) ? $" offset {this.r.Next(0, 4)} rows" + (P(70) ? $" fetch next {this.r.Next(1, 6)} rows only" : "") : "";
        return (with + sql + order + tail, true);
    }

    // A query and its columns, all of them named.
    (string, List<(string N, T T)>) Query(List<(string N, T T)>? outer, int level, List<T>? shape = null)
    {
        this.depth++;
        try
        {
            var n = shape?.Count ?? this.r.Next(1, 5);
            shape ??= [.. Enumerable.Range(0, n).Select(_ => Pick(new[] { T.Int, T.Int, T.Int, T.Dec, T.Str, T.Str, T.Date }))];
            var roll = this.r.Next(100);
            if (roll < 14 && level < 3)
            {
                var (x, cx) = this.Query(outer, level + 1, shape); var (y, _) = this.Query(outer, level + 1, shape);
                if (P(35)) (x, y) = (P(70) ? "(" + x + ")" : Wrap(x), "(" + y + ")"); else (x, y) = (Wrap(x), Wrap(y));
                return ($"{x} {Pick(new[] { "union", "union all", "except", "intersect" })} {y}", cx);
            }
            if (roll < 40) return this.Grouped(outer, level, shape);
            if (roll < 60) return this.Windowed(outer, level, shape);
            if (roll < 68 && outer is null) return this.Pivoted(level, shape);
            return this.Plain(outer, level, shape);
        }
        finally { this.depth--; }
        static string Wrap(string q) => q.Contains(" union ") || q.Contains(" except ") || q.Contains(" intersect ") ? "(" + q + ")" : q;
    }

    List<(string N, T T)> Named(List<T> shape) => [.. shape.Select((t, i) => ($"c{i}", t))];

    (string, List<(string N, T T)>) Plain(List<(string N, T T)>? outer, int level, List<T> shape)
    {
        var (from, cols) = this.From(outer, level);
        var scope = new Scope(cols, outer, level);
        var list = string.Join(", ", shape.Select((t, i) => $"{this.E(t, scope, 2)} as c{i}"));
        var where = P(65) ? " where " + this.B0(scope, 2) : "";
        var head = P(25) ? "distinct " : "";
        // A TOP is over an order of every column, so that ties are alike.
        if (head == "" && P(14) && level > 0)
        {
            var ties = P(25) ? " with ties" : "";
            var order = string.Join(", ", Enumerable.Range(0, shape.Count).Select(i => $"c{i}" + (P(40) ? " desc" : "")));
            return ($"select top ({this.r.Next(0, 6)}){(P(15) ? " percent" : "")}{ties} {list} {from}{where} order by {order}", this.Named(shape));
        }
        return ($"select {head}{list} {from}{where}", this.Named(shape));
    }

    (string, List<(string N, T T)>) Grouped(List<(string N, T T)>? outer, int level, List<T> shape)
    {
        var (from, cols) = this.From(outer, level);
        var scope = new Scope(cols, null, 9);
        var where = P(45) ? " where " + this.B0(new Scope(cols, outer, level), 2) : "";
        var keys = Enumerable.Range(0, P(18) ? 0 : this.r.Next(1, 4)).Select(_ => { var t = Pick(new[] { T.Int, T.Int, T.Str, T.Dec, T.Date }); var c = cols.Where(c => c.T == t).ToList(); return c.Count == 0 ? (Pick(cols).N, default(T?)) : P(75) ? (Pick(c).N, (T?)t) : (this.Fn(t, scope), (T?)t); })
            .Select(k => (N: k.Item1, T: k.Item2 ?? cols.First(c => c.N == k.Item1).T)).DistinctBy(k => k.N).ToList();
        var names = keys.Select(k => k.N).ToList();
        var (by, sets) = ("", false);
        if (keys.Count != 0)
        {
            (by, sets) = this.r.Next(100) switch
            {
                < 55 => (string.Join(", ", names), false),
                < 68 => ($"rollup ({string.Join(", ", names)})", true),
                < 78 => ($"cube ({string.Join(", ", names)})", true),
                < 84 when names.Count > 1 => ($"{names[0]}, rollup ({string.Join(", ", names.Skip(1))})", true),
                _ => ($"grouping sets ({string.Join(", ", Enumerable.Range(0, this.r.Next(1, 4)).Select(_ => { var sub = names.Where(_ => P(60)).ToList(); return "(" + string.Join(", ", sub) + ")"; }).Append("(" + string.Join(", ", names) + ")"))})", true),
            };
            by = " group by " + by;
        }
        var (savedSets, savedAgg) = (this.sets, this.agg);
        (this.sets, this.agg) = (sets, null);
        string Out(T t)
        {
            var mine = keys.Where(k => k.T == t).ToList();
            if (mine.Count != 0 && P(55)) { var k = Pick(mine).N; return P(70) ? k : t switch { T.Int => $"isnull({k}, -7)", T.Str => $"concat({k}, '!')", _ => $"case when {k} is null then {this.Lit(t)} else {k} end" }; }
            if (sets && t == T.Int && P(30)) return P(50) ? $"grouping({Pick(names)})" : $"grouping_id({string.Join(", ", names)})";
            var agg = this.Agg(t, scope);
            return P(20) ? $"coalesce({agg}, {this.Lit(t)})" : P(12) ? $"case when {this.Agg(T.Int, scope)} > {this.r.Next(0, 4)} then {agg} end" : agg;
        }
        var list = string.Join(", ", shape.Select((t, i) => $"{Out(t)} as c{i}"));
        var having = P(30) ? $" having {this.Agg(T.Int, scope)} {Pick(new[] { ">", "<", ">=", "<>", "=" })} {this.r.Next(0, 5)}" + (keys.Count != 0 && P(30) ? $" {Pick(new[] { "or", "and" })} {Pick(names)} is {(P(50) ? "not " : "")}null" : "") : "";
        (this.sets, this.agg) = (savedSets, savedAgg);
        return ($"select {(P(10) ? "distinct " : "")}{list} {from}{where}{by}{having}", this.Named(shape));
    }

    string Agg(T t, Scope s) => t switch
    {
        T.Int => this.r.Next(9) switch { 0 => "count(*)", 1 => $"count({this.E(Pick(new[] { T.Int, T.Str, T.Dec }), s, 1)})", 2 => $"count(distinct {this.E(Pick(new[] { T.Int, T.Str }), s, 1)})", 3 => $"sum({this.E(T.Int, s, 1)})", 4 => $"min({(P(50) ? "" : "distinct ")}{this.E(T.Int, s, 1)})", 5 => $"max({this.E(T.Int, s, 1)})", 6 => $"avg({this.E(T.Int, s, 1)})", 7 => $"sum(distinct {this.E(T.Int, s, 1)})", _ => $"checksum_agg({(this.sets ? "distinct " : "")}{this.E(T.Int, s, 1)})" },
        T.Dec => this.r.Next(4) switch { 0 => $"sum({this.E(T.Dec, s, 1)})", 1 => $"avg({this.E(T.Dec, s, 1)})", 2 => $"min({this.E(T.Dec, s, 1)})", _ => $"max({this.E(T.Dec, s, 1)})" },
        T.Str => this.StrAgg(s),
        _ => $"{Pick(new[] { "min", "max" })}({this.E(t, s, 1)})",
    };

    string StrAgg(Scope s)
    {
        var e = this.E(T.Str, s, 1);
        if (!this.sets && P(40)) { this.agg ??= this.Col(T.Str, s); return $"string_agg({this.agg}, ',') within group (order by {this.agg})"; }
        return $" {Pick(new[] { "min", "max" })}(lower({e}))";
    }

    (string, List<(string N, T T)>) Windowed(List<(string N, T T)>? outer, int level, List<T> shape)
    {
        var (from, cols) = this.From(outer, level);
        var scope = new Scope(cols, outer, 9);
        var where = P(45) ? " where " + this.B0(new Scope(cols, outer, level), 2) : "";
        string Win(T t)
        {
            var part = P(55) ? $"partition by {string.Join(", ", Enumerable.Range(0, this.r.Next(1, 3)).Select(_ => P(80) ? Pick(cols).N : this.Fn(T.Int, scope)))}" : "";
            // Every column, so that rows that tie are alike.
            var all = "order by " + string.Join(", ", cols.OrderBy(_ => this.r.Next()).Select(c => (c.T == T.Str ? $"cast({c.N} as varchar(60))" : c.N) + (P(35) ? " desc" : "")));
            var one = Pick(cols); var some = "order by " + (one.T == T.Str ? $"cast({one.N} as varchar(60))" : one.N) + (P(35) ? " desc" : "");
            string Rows() => P(50) ? "" : " " + Pick(new[] { "rows", "rows", "range" }) switch
            {
                "range" => Pick(new[] { "range unbounded preceding", "range between unbounded preceding and unbounded following", "range between current row and unbounded following", "range between current row and current row" }),
                _ => $"rows between {Pick(new[] { "unbounded preceding", "2 preceding", "1 preceding", "current row" })} and {Pick(new[] { "current row", "1 following", "2 following", "unbounded following" })}",
            };
            if (t == T.Int && P(45))
            {
                return this.r.Next(6) switch
                {
                    0 => $"row_number() over ({part} {all})", 1 => $"rank() over ({part} {some})", 2 => $"dense_rank() over ({part} {some})", 3 => $"ntile({this.r.Next(1, 5)}) over ({part} {all})",
                    4 => $"count(*) over ({part})", _ => $"cast(1000 * {Pick(new[] { "percent_rank", "cume_dist" })}() over ({part} {some}) as int)",
                };
            }
            if (P(45))
            {
                var e = this.E(t, scope, 1);
                return this.r.Next(4) switch
                {
                    0 => $"lag({e}{(P(50) ? $", {this.r.Next(0, 4)}" + (P(50) ? $", {this.Lit(t)}" : "") : "")}){(P(20) ? " ignore nulls" : "")} over ({part} {all})",
                    1 => $"lead({e}{(P(50) ? $", {this.r.Next(0, 4)}" + (P(50) ? $", {this.Lit(t)}" : "") : "")}){(P(20) ? " ignore nulls" : "")} over ({part} {all})",
                    2 => $"first_value({e}){(P(20) ? " ignore nulls" : "")} over ({part} {all}{Rows()})", _ => $"last_value({e}){(P(20) ? " ignore nulls" : "")} over ({part} {all}{Rows()})",
                };
            }
            var agg = t switch
            {
                T.Int => $"{Pick(new[] { "sum", "min", "max", "avg", "count" })}({this.E(T.Int, scope, 1)})", T.Dec => $"{Pick(new[] { "sum", "min", "max", "avg" })}({this.E(T.Dec, scope, 1)})",
                T.Str => $"{Pick(new[] { "min", "max" })}(lower({this.E(T.Str, scope, 1)}))", _ => $"{Pick(new[] { "min", "max" })}({this.E(t, scope, 1)})",
            };
            return $"{agg} over ({part}{(P(65) ? " " + all + Rows() : "")})";
        }
        var list = string.Join(", ", shape.Select((t, i) => $"{(P(65) ? Win(t) : this.E(t, scope, 1))} as c{i}"));
        return ($"select {(P(10) ? "distinct " : "")}{list} {from}{where}", this.Named(shape));
    }

    (string, List<(string N, T T)>) Pivoted(int level, List<T> shape)
    {
        string body; List<(string N, T T)> cols;
        var src = $"p{++this.alias}";
        if (P(60))
        {
            var (inner, _) = P(50) ? ("select g, h, v from #a left join #b on #b.aid = #a.id", 0) : ("select aid as g, id % 3 as h, v from #b", 0);
            var agg = Pick(new[] { "sum", "count", "min", "max", "avg" });
            body = $"from ({inner}) z{this.alias} pivot ({agg}(v) for h in ([0], [1], [2], [3])) {src}";
            cols = [($"{src}.g", T.Int), ($"{src}.[0]", T.Int), ($"{src}.[1]", T.Int), ($"{src}.[2]", T.Int), ($"{src}.[3]", T.Int)];
        }
        else
        {
            var of = P(50) ? "select id, g, h from #a" : "select id, aid as g, v as h from #b";
            body = $"from ({of}) z{this.alias} unpivot (val for col in (g, h)) {src}";
            cols = [($"{src}.id", T.Int), ($"{src}.val", T.Int), ($"cast({src}.col as varchar(10))", T.Str)];
        }
        var scope = new Scope(cols, null, level);
        var list = string.Join(", ", shape.Select((t, i) => $"{this.E(t, scope, 1)} as c{i}"));
        return ($"select {list} {body}{(P(40) ? " where " + this.B0(scope, 1) : "")}", this.Named(shape));
    }

    // One source: its text and its columns under its alias.
    (string, List<(string N, T T)>) Source(List<(string N, T T)>? outer, int level, bool lateral)
    {
        var x = $"x{++this.alias}";
        List<(string N, T T)> Under(List<(string N, T T)> cols) => [.. cols.Select(c => ($"{x}.{c.N}", c.T))];
        var roll = this.r.Next(100);
        if (lateral || (roll < 28 && level < 3))
        {
            if (lateral && P(25))
            {
                var values = string.Join(", ", Enumerable.Range(0, this.r.Next(1, 4)).Select(_ => $"({this.E(T.Int, new Scope(outer!, null, 9), 1)}, {this.E(T.Str, new Scope(outer!, null, 9), 1)})"));
                return ($"(values {values}) {x}(n, u)", [($"{x}.n", T.Int), ($"{x}.u", T.Str)]);
            }
            var (q, cols) = this.Query(lateral ? outer : null, level + 1);
            return ($"({q}) {x}", Under(cols));
        }
        if (roll < 45 && this.cteCols.Count != 0) { var c = Pick(this.cteCols); return ($"{c.Name} {x}", Under(c.Cols)); }
        if (roll < 50) return ($"(values (1, 'a'), (2, null), (null, 'b'), (2, 'ab')) {x}(n, u)", [($"{x}.n", T.Int), ($"{x}.u", T.Str)]);
        if (roll < 53) return ($"generate_series(1, {this.r.Next(1, 6)}) {x}", [($"{x}.value", T.Int)]);
        if (roll < 55) return ($"string_split('a,b,,ab', ',', 1) {x}", [($"cast({x}.value as varchar(9))", T.Str), ($"cast({x}.ordinal as int)", T.Int)]);
        if (roll < 57) return ($"openjson('[{{\"n\":1,\"u\":\"a\"}},{{\"n\":2}},{{\"u\":\"b\"}}]') with (n int, u varchar(9)) {x}", [($"{x}.n", T.Int), ($"{x}.u", T.Str)]);
        return this.r.Next(5) switch { < 2 => ($"#a {x}", Under(A)), < 4 => ($"#b {x}", Under(B)), _ => ($"#c {x}", Under(C)) };
    }

    (string, List<(string N, T T)>) From(List<(string N, T T)>? outer, int level)
    {
        var (sql, cols) = this.Source(null, level, false);
        cols = [.. cols];
        var joins = this.r.Next(100) switch { < 50 => 0, < 85 => 1, _ => 2 };
        for (var j = 0; j < joins; j++)
        {
            if (P(22) && level < 3)
            {
                var (right, rc) = this.Source(cols, level + 1, true);
                sql += $" {Pick(new[] { "cross", "outer" })} apply {right}";
                cols.AddRange(rc);
                continue;
            }
            var (other, oc) = this.Source(null, level, false);
            var kind = Pick(new[] { "join", "join", "left join", "left join", "right join", "full join", "cross join" });
            var both = cols.Concat(oc).ToList();
            var on = "";
            if (kind != "cross join")
            {
                var t = Pick(new[] { T.Int, T.Int, T.Int, T.Str });
                var (l, rr) = (cols.Where(c => c.T == t).ToList(), oc.Where(c => c.T == t).ToList());
                on = l.Count != 0 && rr.Count != 0 && P(88) ? $" on {Pick(l).N} = {Pick(rr).N}" + (P(25) ? " and " + this.B0(new Scope(both, null, 9), 1) : "") : kind == "full join" ? " on 1 = 1" : " on " + this.B0(new Scope(both, null, 9), 1);
            }
            sql += $" {kind} {other}{on}";
            cols = both;
        }
        return ("from " + sql, cols);
    }

    sealed class Scope(List<(string N, T T)> cols, List<(string N, T T)>? outer, int level)
    {
        public readonly List<(string N, T T)> Cols = cols; public readonly List<(string N, T T)>? Outer = outer; public readonly int Level = level;
    }

    string Col(T t, Scope s)
    {
        var from = s.Outer is { } o && P(30) ? o : s.Cols;
        var c = from.Where(c => c.T == t).ToList();
        if (c.Count == 0) c = [.. s.Cols.Where(c => c.T == t)];
        if (c.Count != 0) return Pick(c).N;
        var any = Pick(s.Cols);
        return (t, any.T) switch
        {
            (T.Str, T.Date) => $"convert(varchar(10), {any.N}, 23)", (T.Str, _) => $"cast({any.N} as varchar(20))", (T.Int, T.Str) => $"len({any.N})", (T.Int, T.Date) => $"day({any.N})", (T.Int, _) => $"cast({any.N} as int)",
            (T.Dec, T.Int) => $"cast({any.N} as decimal(9, 2))", (T.Dec, T.Str) => $"cast(len({any.N}) as decimal(9, 2))", (T.Dec, _) => $"cast(day({any.N}) as decimal(9, 2))", (T.Date, T.Int) => $"dateadd(day, {any.N}, cast('2024-01-01' as date))", (T.Date, T.Str) => $"dateadd(day, len({any.N}), cast('2024-01-01' as date))", _ => $"dateadd(day, cast({any.N} as int), cast('2024-01-01' as date))",
        };
    }

    string Fn(T t, Scope s) => t switch
    {
        T.Int => this.r.Next(6) switch { 0 => $"{this.Col(T.Int, s)} % 3", 1 => $"len({this.Col(T.Str, s)})", 2 => $"month({this.Col(T.Date, s)})", 3 => $"abs({this.Col(T.Int, s)})", 4 => $"isnull({this.Col(T.Int, s)}, 0)", _ => $"{this.Col(T.Int, s)} + 1" },
        T.Dec => $"round(cast({this.Col(T.Dec, s)} as decimal(12, 3)), {this.r.Next(0, 2)})",
        T.Str => this.r.Next(3) switch { 0 => $"left({this.Col(T.Str, s)}, 1)", 1 => $"lower({this.Col(T.Str, s)})", _ => $"isnull({this.Col(T.Str, s)}, 'n')" },
        _ => $"dateadd(day, 1, {this.Col(T.Date, s)})",
    };

    string E(T t, Scope s, int d)
    {
        var roll = this.r.Next(100);
        if (d == 0 || roll < 45) return roll < 38 ? this.Col(t, s) : this.Lit(t);
        if (roll < 58) return this.Fn(t, s);
        if (roll < 66) return $"case when {this.B0(s, 1)} then {this.E(t, s, d - 1)}{(P(60) ? $" else {this.E(t, s, d - 1)}" : "")} end";
        if (roll < 70) return $"coalesce({this.Col(t, s)}, {this.E(t, s, d - 1)})";
        if (roll < 74) return $"nullif({this.E(t, s, d - 1)}, {this.E(t, s, d - 1)})";
        if (roll < 77) return $"iif({this.B0(s, 1)}, {this.E(t, s, d - 1)}, {this.Col(t, s)})";
        if (roll < 87 && s.Level < 3 && this.depth < 4) return this.ScalarSub(t, s);
        return t switch
        {
            T.Int => this.r.Next(6) switch { 0 => $"{this.E(T.Int, s, d - 1)} + {this.E(T.Int, s, d - 1)}", 1 => $"{this.E(T.Int, s, d - 1)} * {this.E(T.Int, s, d - 1)}", 2 => $"-{this.Col(T.Int, s)}", 3 => $"{this.Col(T.Int, s)} / nullif({this.Col(T.Int, s)}, 0)", 4 => Pick(new[] { $"charindex('b', {this.Col(T.Str, s)})", $"isnull(try_cast({this.Col(T.Str, s)} as int), {this.Lit(T.Int)})", $"sign({this.Col(T.Int, s)})", $"~{this.Col(T.Int, s)}", $"({this.Col(T.Int, s)} & 3)", $"choose({this.Col(T.Int, s)}, 10, 20, 30)", $"greatest({this.Col(T.Int, s)}, {this.E(T.Int, s, d - 1)})", $"least({this.Col(T.Int, s)}, 2, {this.Col(T.Int, s)})", $"cast({this.Col(T.Dec, s)} as int)", $"datepart(weekday, {this.Col(T.Date, s)})", $"patindex('%[bc]%', {this.Col(T.Str, s)})", $"unicode({this.Col(T.Str, s)})" }), _ => $"datediff(day, {this.Col(T.Date, s)}, {this.Lit(T.Date)})" },
            T.Dec => this.r.Next(4) switch { 0 => $"{this.Col(T.Dec, s)} + {this.E(T.Dec, s, d - 1)}", 1 => $"{this.Col(T.Dec, s)} * {this.Col(T.Int, s)}", 2 => $"{this.Col(T.Dec, s)} / nullif({this.Col(T.Int, s)}, 0)", _ => $"cast({this.Col(T.Int, s)} as decimal(9, 2))" },
            T.Str => this.r.Next(4) switch { 0 => $"{this.Col(T.Str, s)} + {this.E(T.Str, s, d - 1)}", 1 => $"concat({this.Col(T.Int, s)}, '-', {this.Col(T.Str, s)})", 2 => Pick(new[] { $"substring({this.Col(T.Str, s)}, 1, 2)", $"reverse({this.Col(T.Str, s)})", $"stuff({this.Col(T.Str, s)}, 1, 1, 'z')", $"cast(replicate({this.Col(T.Str, s)}, 2) as varchar(30))", $"concat_ws('/', {this.Col(T.Str, s)}, {this.Col(T.Int, s)}, {this.Col(T.Dec, s)})", $"cast({this.Col(T.Dec, s)} as varchar(20))", $"right({this.Col(T.Str, s)}, 2)", $"quotename({this.Col(T.Str, s)})", $"format({this.Col(T.Int, s)}, '000')", $"str({this.Col(T.Int, s)}, 4)", $"nullif({this.Col(T.Str, s)}, 'a')", $"translate({this.Col(T.Str, s)}, 'ab', 'xy')" }), _ => $"cast(replace({this.Col(T.Str, s)}, 'a', 'x') as varchar(30))" },
            _ => Pick(new[] { $"eomonth({this.Col(T.Date, s)})", $"dateadd(month, {this.r.Next(-2, 3)}, {this.Col(T.Date, s)})", $"datefromparts(2024, 1 + abs({this.Col(T.Int, s)}) % 12, 3)", $"cast(datetrunc(month, {this.Col(T.Date, s)}) as date)" }),
        };
    }

    string ScalarSub(T t, Scope s)
    {
        var (from, cols) = this.SubFrom(s);
        var inner = new Scope(cols, s.Cols, 9);
        var where = P(80) ? " where " + this.Correlation(cols, s) : "";
        if (P(25))
        {
            var e = this.E(t, new Scope(cols, null, 9), 1);
            return $"(select top (1) {e} {from}{where} order by {e}{(P(50) ? " desc" : "")})";
        }
        return $"(select {this.Agg(t, new Scope(cols, null, 9))} {from}{where})";
    }

    (string, List<(string N, T T)>) SubFrom(Scope s) => this.depth < 3 && P(35) ? this.From(null, 3) : this.Simple();

    (string, List<(string N, T T)>) Simple()
    {
        var x = $"x{++this.alias}";
        return this.r.Next(5) switch { < 2 => ($"from #a {x}", [.. A.Select(c => ($"{x}.{c.N}", c.T))]), < 4 => ($"from #b {x}", [.. B.Select(c => ($"{x}.{c.N}", c.T))]), _ => ($"from #c {x}", [.. C.Select(c => ($"{x}.{c.N}", c.T))]) };
    }

    string Correlation(List<(string N, T T)> inner, Scope outer)
    {
        var t = Pick(new[] { T.Int, T.Int, T.Str });
        var eq = $"{this.Col(t, new Scope(inner, null, 9))} {Pick(new[] { "=", "=", "=", "<", ">=", "<>" })} {this.Col(t, new Scope(outer.Cols, null, 9))}";
        return P(35) ? eq + " and " + this.B0(new Scope(inner, null, 9), 1) : P(12) ? eq + " or " + this.B0(new Scope(inner, null, 9), 1) : eq;
    }

    string B0(Scope s, int d)
    {
        var roll = this.r.Next(100);
        if (d > 0 && roll < 18) return $"({this.B0(s, d - 1)} {Pick(new[] { "and", "or" })} {this.B0(s, d - 1)})";
        if (d > 0 && roll < 23) return $"not ({this.B0(s, d - 1)})";
        var t = Pick(new[] { T.Int, T.Int, T.Int, T.Dec, T.Str, T.Date });
        if (roll < 33) return $"{this.Col(t, s)} is {(P(50) ? "not " : "")}null";
        if (roll < 40) return $"{this.E(t, s, 1)} {(P(25) ? "not " : "")}in ({string.Join(", ", Enumerable.Range(0, this.r.Next(1, 4)).Select(_ => P(8) ? "null" : this.Lit(t)))})";
        if (roll < 46) return $"{this.E(t, s, 1)} between {this.Lit(t)} and {this.E(t, s, 1)}";
        if (roll < 50) return $"{this.Col(T.Str, s)} {(P(25) ? "not " : "")}like {Pick(new[] { "'a%'", "'%b'", "'_'", "'%'", "'[ab]%'", "'%b%'" })}";
        if (roll < 54) return $"{this.Col(t, s)} is {(P(50) ? "not " : "")}distinct from {this.E(t, s, 1)}";
        if (roll < 74 && s.Level < 3 && this.depth < 4)
        {
            var (from, cols) = this.SubFrom(s);
            return this.r.Next(5) switch
            {
                < 2 => $"{(P(40) ? "not " : "")}exists (select 1 {from} where {this.Correlation(cols, s)})",
                < 4 => $"{this.E(t, s, 1)} {(P(40) ? "not " : "")}in (select {this.Col(t, new Scope(cols, null, 9))} {from}{(P(60) ? " where " + this.Correlation(cols, s) : "")})",
                _ => $"{this.E(t, s, 1)} {Pick(new[] { "=", ">", "<=" })} {Pick(new[] { "any", "all" })} (select {this.Col(t, new Scope(cols, null, 9))} {from}{(P(60) ? " where " + this.Correlation(cols, s) : "")})",
            };
        }
        return $"{this.E(t, s, 1)} {Pick(new[] { "=", "=", "<>", "<", ">", "<=", ">=" })} {this.E(t, s, 1)}";
    }
}
