#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
using System.Data; using System.Data.Common; using System.Globalization; using System.Text; using Microsoft.Data.SqlClient; using SqlServerSimulator;
// keyed-joins.cs <first seed> <count> <show>: what a query knows of its keys: grouped, DISTINCT and partly read bodies over joins whose ON pins and equates key columns, on real and here.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var first = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]);
using var real = new SqlConnection(Reference.Database()); real.Open();
var simulation = new Simulation(); using var sim = simulation.CreateDbConnection(); sim.Open();
var setup = new[] { "drop view if exists kg_v; drop table if exists kg_a, kg_b, kg_c, kg_d",
  "create table kg_a (p int, q int, v int, w int, primary key (p, q))", "create table kg_b (p int primary key, q int, v int, w int)", "create table kg_c (p int, q int not null, v int, w int, unique (q, p))", "create table kg_d (p int, q int, v int, w int)",
  "insert kg_a select a.value, b.value, nullif(a.value * b.value % 5, 2), a.value - b.value from generate_series(0, 3) a cross join generate_series(0, 2) b",
  "insert kg_b select value, value % 3, nullif(value % 4, 3), value from generate_series(0, 5)",
  "insert kg_c select nullif(a.value, 3), b.value, a.value + b.value, nullif(b.value, 1) from generate_series(0, 3) a cross join generate_series(0, 2) b",
  "insert kg_d values (0, 0, 1, 1), (0, 0, 2, 2), (1, 0, null, 3), (1, 1, 4, null), (null, 1, 5, 5), (2, null, 6, 6)",
  "create view kg_v as select a.p, a.q, b.v, a.w from kg_a a left join kg_b b on b.p = a.q" };
// INDEXES=1 adds indexes beside the keys, BIG=1 some hundred rows a table, whose results are read as totals.
var subs = Environment.GetEnvironmentVariable("SUBS") == "1"; var typed = Environment.GetEnvironmentVariable("TYPED") == "1"; if (typed) setup = [.. setup, "alter table kg_a alter column w varchar(9)", "alter table kg_b alter column v decimal(9, 2)", "update kg_b set v = v / 3.0", "alter table kg_c alter column w varchar(9)", "alter table kg_d alter column v decimal(9, 2)"];
var big = Environment.GetEnvironmentVariable("BIG") == "1"; if (Environment.GetEnvironmentVariable("INDEXES") == "1") setup = [.. setup, "create index kg_i1 on kg_a (w)", "create index kg_i2 on kg_b (q) include (v)", "create index kg_i3 on kg_c (v)", "create index kg_i4 on kg_d (p)", "create index kg_i5 on kg_a (v)", "create index kg_i6 on kg_b (v)"];
if (big) setup = [.. setup, "insert kg_a select value / 3 + 4, value % 3, nullif(value % 11, 7), value % 40 - 5 from generate_series(0, 899)", "insert kg_b select value, value % 60, nullif(value % 9, 3), value % 50 from generate_series(6, 700)", "insert kg_c select value % 200 + 4, value / 200 + 3, value % 70, nullif(value % 13, 5) from generate_series(0, 799)", "insert kg_d select value % 90, value % 7, nullif(value % 8, 2), value % 30 from generate_series(0, 299)"];
foreach (var c in new DbConnection[] { real, sim }) foreach (var s in setup) { using var k = c.CreateCommand(); k.CommandText = s; k.ExecuteNonQuery(); }
var groups = new SortedDictionary<string, List<string>>(StringComparer.Ordinal); var asked = 0; var realMs = 0d; var simMs = 0d; var slow = new List<(double Sim, double Real, string Text)>(); var same = 0; var raised = 0; var empty = 0; var causes = new Dictionary<string, int>(); var clock = System.Diagnostics.Stopwatch.StartNew();
for (var seed = first; seed < first + count && clock.Elapsed.TotalSeconds < 85; seed++)
{
  var r = new Random(seed); var ctes = new List<string>(); string Pick(params string[] a) => a[r.Next(a.Length)];
  string Source(int depth)
  {
    if (depth > 0 && r.Next(5) == 0) return "(" + Body(depth - 1, true) + ")";
    if (depth > 0 && r.Next(9) == 0) { var name = "w" + ctes.Count; var held = Body(depth - 1, true); name = "w" + ctes.Count; ctes.Add($"{name} (p, q, v, w) as ({held})"); return name; }
    if (ctes.Count > 0 && r.Next(6) == 0) return "w" + r.Next(ctes.Count);
    if (depth > 0 && r.Next(8) == 0) return "(" + Body(depth - 1, true) + " union all " + Body(depth - 1, true) + ")";
    if (r.Next(9) == 0) return "(values (0, 0, 1, 7), (1, 0, 2, 8), (2, 1, 3, null))";
    return "kg_" + Pick("a", "a", "b", "b", "c", "d", "v");
  }
  string Aliased(string source, string alias) => source[0] == '(' ? $"{source} {alias}(p, q, v, w)" : $"{source} {alias}";
  string From(int depth, out int n)
  {
    n = r.Next(1, 4); var text = new StringBuilder(Aliased(Source(depth), "t0"));
    for (var i = 1; i < n; i++)
    {
      var on = new List<string>();
      for (var k = r.Next(1, 4); k > 0; k--)
      {
        var o = "t" + r.Next(i); var me = "t" + i;
        on.Add(r.Next(6) switch { 0 => $"{me}.{Pick("p", "q", big ? "v" : "p")} = {r.Next(3)}", 1 => $"{o}.{Pick("p", "q", big ? "w" : "q")} = {r.Next(3)}", 2 => $"{me}.{Pick("p", "q", "v")} > {r.Next(2)}", _ => $"{me}.{Pick("p", "p", "q")} = {o}.{Pick("p", "p", "q", "v")}" });
      }
      text.Append($" {Pick("join", "left join", "left join", "right join", "right join", "full join")} {Aliased(Source(depth), "t" + i)} on {string.Join(" and ", on)}");
    }
    if (depth > 0 && r.Next(4) == 0)
    {
      string Of(string a) => $"{a}.{Pick("p", "q", "v", "w")}"; var o = "t" + r.Next(n); var me = "t" + n; var filter = $"z.{Pick("p", "p", "q")} = {o}.{Pick("p", "q", "v")}" + Pick("", "", $" and z.{Pick("p", "q")} = {r.Next(3)}");
      text.Append($" {Pick("cross", "outer", "outer")} apply (" + r.Next(3) switch
      {
        0 => $"select {Of("z")} p, isnull({Of("z")}, 3) q, {Of("z")} + {Of(o)} v, case when {Of("z")} is null then 1 else {Of(o)} end w from {Aliased(Source(depth - 1), "z")} where {filter}",
        1 => $"select max({Of("z")}) p, count({Of("z")}) q, sum({Of("z")}) v, count(*) w from {Aliased(Source(depth - 1), "z")} where {filter}",
        _ => $"select {Of(o)} p, isnull({Of(o)}, 2) q, {Of(o)} + 1 v, 5 w where {Of(o)} {Pick("> 0", "is not null", "= 1")}",
      } + $") {me}(p, q, v, w)"); n++;
    }
    return text.ToString();
  }
  // Four columns, named p to w.
  string Body(int depth, bool inner)
  {
    var from = From(depth, out var n); string Col() => $"t{r.Next(n)}.{Pick("p", "p", "q", "q", "v", "w")}";
    var where = r.Next(3) == 0 ? " where " + Pick($"{Col()} = {r.Next(3)}", $"{Col()} = {Col()}", $"{Col()} is not null", $"{Col()} is null", $"{Col()} > 0", subs ? $"exists (select 1 from {Aliased(Source(0), "z")} where z.p = {Col()} and z.q = {Col()})" : $"{Col()} > 0", subs ? $"{Col()} {Pick("in", "not in")} (select z.p from kg_b z where z.q = {Col()})" : $"{Col()} > 1", subs ? $"{Col()} >= (select min(z.v) from {Aliased(Source(0), "z")} where z.q = {Col()})" : $"{Col()} = 1") : "";
    string Sub() { var o = Col(); var f = $"z.{Pick("p", "p", "q")} = {Col()}"; return r.Next(7) switch { 0 => $"(select max(z.{Pick("v", "w", "q")}) from {Aliased(Source(0), "z")} where {f})", 1 => $"(select count(*) from {Aliased(Source(0), "z")} where {f} and z.q > {r.Next(3)})", 2 => $"(select top 1 isnull(z.v, 9) from kg_b z where z.p = {Col()})", 3 => $"isnull((select z.v from kg_b z where z.p = {Col()}), -2)", 4 => $"case when exists (select 1 from {Aliased(Source(0), "z")} where {f}) then 1 else 0 end", 5 => $"case when {o} in (select z.{Pick("p", "q", "v")} from {Aliased(Source(0), "z")}) then 1 when {o} not in (select z.p from kg_a z where z.q = {Col()}) then 2 else 3 end", _ => $"(select sum(z.v + isnull({o}, 0)) from kg_a z where z.p = {Col()})" }; }
    string Text() => Pick($"isnull(cast({Col()} as varchar(20)), 'none')", $"concat({Col()}, '-', {Col()})", $"case when {Col()} is null then 'n' else 'y' end", $"coalesce(cast({Col()} as varchar(20)), '?')", $"cast({Col()} as varchar(20)) + '!'", $"upper(concat('a', {Col()}))", $"format(try_cast({Col()} as decimal(9, 2)), 'N2')", $"replace(cast({Col()} as varchar(20)), '1', 'x')", $"json_value(concat('{{\"a\":\"', {Col()}, '\"}}'), '$.a')", $"string_agg(cast({Col()} as varchar(20)), ',') over_");
    string Computed() => subs && r.Next(3) == 0 ? Sub() : typed && r.Next(2) == 0 ? "len(" + Text().Replace(" over_", "").Replace("string_agg(", "concat(") + ")" : r.Next(3) == 0 ? Col() : Pick($"isnull({Col()}, 3)", $"coalesce({Col()}, {Col()}, 7)", $"case when {Col()} is null then 1 else 0 end", $"{Col()} + 1", $"-{Col()}", $"{Col()} + {Col()}", $"isnull({Col()} + {Col()}, -1)", $"cast({Col()} as bigint)", $"abs({Col()})", $"iif({Col()} > 0, 5, null)", $"nullif({Col()}, 1)", "4", $"len(concat({Col()}, 'x', {Col()}))", $"len(cast({Col()} as varchar(9)) + 'ab')", $"isnull(len(nullif(concat({Col()}, ''), '')), 9)", $"try_cast(concat({Col()}, '') as int)", $"count(*) over (partition by {Col()})", $"max({Col()}) over (partition by {Col()})", $"choose({Col()}, 10, 20, null)", $"greatest({Col()}, {Col()})", $"datepart(day, dateadd(day, {Col()}, '2024-01-05'))");
    switch (r.Next(6))
    {
      case 0: return $"select {Col()} p, {Col()} q, {Col()} v, {Col()} w from {from}{where}";
      case 4: case 5: return $"select {Col()} p, {Computed()} q, {Computed()} v, {Computed()} w from {from}{where}";
      case 1: return $"select distinct {Col()} p, {Col()} q, {Col()} v, {Col()} w from {from}{where}";
      default:
        var k = r.Next(3) == 0 ? new[] { Col() } : [Col(), Col()]; if (k.Length == 2 && k[0] == k[1]) k = [k[0]]; var fn = () => Pick("sum", "sum", "min", "max", "count", "avg", "count_big", "stdevp") + $"({Pick("", "", "distinct ")}{Col()})"; var second = k.Length == 2 ? k[1] : "count(*)";
        return $"select {k[0]} p, {second} q, {fn()} v, {fn()} w from {from}{where} group by {string.Join(", ", k)}" + (r.Next(8) == 0 ? $" having {fn()} > 0" : "");
    }
  }
  var body = Body(r.Next(1, 3), false);
  var with = ctes.Count > 0 ? "with " + string.Join(", ", ctes) + " " : ""; var writes = Environment.GetEnvironmentVariable("WRITES") == "1";
  var text = writes ? "begin tran; create table #r (p int, q int, v bigint, w bigint, n int); " + r.Next(9) switch
  {
    0 => $"{with}insert #r (p, v) select x.p, x.v from ({body}) x; select p, v from #r",
    1 => $"{with}insert #r (p, q, v, w) output inserted.p, inserted.w select x.p, x.q, x.v, x.w from ({body}) x; select count(*), sum(v), sum(w) from #r",
    2 => $"{with}select x.p, x.v into #i from ({body}) x; select * from #i; drop table #i",
    3 => $"{with}update b set w = x.n from kg_b b join (select x.p, max(x.v) m, count(x.w) n from ({body}) x group by x.p) x on x.p = b.p; select * from kg_b",
    4 => $"{with}delete b from kg_b b join (select x.q, x.w from ({body}) x) x on x.q = b.p; select * from kg_b",
    5 => $"{with}merge kg_b b using (select x.p, max(x.v) m, count(*) n from ({body}) x where x.p is not null group by x.p) x on x.p = b.p when matched and x.n > 1 then update set v = x.n when not matched then insert (p, q) values (x.p, x.n) when not matched by source then delete; select * from kg_b",
    6 => $"declare @a int, @b int; {with}select @a = count(x.v), @b = max(x.w) from ({body}) x; select @a, @b",
    7 => $"declare c cursor {Pick("static", "keyset", "forward_only", "fast_forward")} for {with}select x.p, x.v from ({body}) x; declare @p int, @v bigint, @n int = 0, @s bigint = 0; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += isnull(@p, 100) + isnull(@v, 1000); fetch c into @p, @v end; close c; deallocate c; select @n, @s",
    _ => $"{with}select b.p, (select count(x.v) from ({body}) x where x.p = b.p), case when exists (select x.w from ({body}) x where x.q = b.q and x.w is null) then 1 else 0 end from kg_b b",
  } + "; drop table #r; rollback" : r.Next(6) switch
  {
    0 when !big => body, 1 when !big => $"select x.p, x.q from ({body}) x", 2 => $"select x.v, count(*) c from ({body}) x group by x.v", _ when big => $"select count(*) c, sum(cast(x.p as bigint)) p, sum(cast(x.q as bigint)) q, sum(cast(x.v as float)) s, sum(cast(x.w as float)) t, count(x.v) v, count(x.w) w from ({body}) x", 3 => $"select distinct x.p, x.w from ({body}) x", 4 => $"select count(*) c, sum(x.v) s, sum(x.w) t from ({body}) x",
    _ => $"select b.p, b.q, x.v, x.w from kg_{Pick("a", "b", "d")} b {Pick("left join", "left join", "join", "full join")} ({body}) x on x.p = b.p{Pick("", " and x.q = b.q", " and x.q = 1", " and b.q = 1")}",
  };
  if (ctes.Count > 0 && !writes) text = "with " + string.Join(", ", ctes) + " " + text;
  string Run(DbConnection c)
  {
    try { using var k = c.CreateCommand(); k.CommandText = text; k.CommandTimeout = 8; using var d = k.ExecuteReader(); var l = new List<string>(); do while (d.Read()) l.Add("(" + string.Join(",", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "~" : d.GetValue(i) is double f ? f.ToString("G10") : Convert.ToString(d.GetValue(i)))) + ")"); while (d.NextResult()); l.Sort(StringComparer.Ordinal); return string.Join(" ", l); }
    catch (DbException e) { if (writes) { try { using var k = c.CreateCommand(); k.CommandText = "if @@trancount > 0 rollback; if cursor_status('global', 'c') >= -1 deallocate c"; k.ExecuteNonQuery(); } catch (DbException) { } } return "! " + ((dynamic)e).Number; } catch (Exception e) { return "! " + e.GetType().Name + " " + e.Message.Split('\n')[0]; }
  }
  var before = clock.Elapsed.TotalMilliseconds; var x = Run(real); var middle = clock.Elapsed.TotalMilliseconds; var y = Run(sim); var after = clock.Elapsed.TotalMilliseconds; realMs += middle - before; simMs += after - middle; if (after - middle > 1000) slow.Add((after - middle, middle - before, $"[{seed}] {text}")); asked++; if (x == y) { same++; if (x.StartsWith("! ")) { raised++; causes[x] = causes.GetValueOrDefault(x) + 1; } else if (x.Length == 0) empty++; continue; }
  var g = x.StartsWith("! ") ? "real raises " + x[2..] : y.StartsWith("! ") ? "SIM RAISES " + y[2..] : "ROWS";
  if (!groups.TryGetValue(g, out var list)) groups[g] = list = []; list.Add($"[{seed}] {text}\nreal {x[..Math.Min(300, x.Length)]}\nsim  {y[..Math.Min(300, y.Length)]}");
}
foreach (var (g, l) in groups.OrderByDescending(p => p.Value.Count)) { Console.WriteLine($"{l.Count,5} {g}"); foreach (var e in l.OrderBy(x => x.Length).Take(show)) Console.WriteLine("      " + e.Replace("\n", "\n      ")); }
foreach (var (s, q, e) in slow.OrderByDescending(s => s.Sim).Take(show)) Console.WriteLine($"SLOW here {s:0} ms, real {q:0} ms {e}"); Console.WriteLine($"asked {asked}, real {realMs:0} ms, here {simMs:0} ms, {slow.Count} over a second here, same {same} ({raised} refused by both: {string.Join(", ", causes.OrderByDescending(c => c.Value).Take(4).Select(c => c.Key[2..] + " x" + c.Value))}; {empty} without rows), differ {groups.Sum(g => g.Value.Count)}, {clock.Elapsed.TotalSeconds:0} s");
