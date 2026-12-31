#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
using System.Data; using System.Data.Common; using System.Globalization; using System.Text; using System.Text.RegularExpressions; using Microsoft.Data.SqlClient; using SqlServerSimulator;
// guarded-joins.cs <first seed> <count> <show>: joins on converted text whose other rows a test in the WHERE or the ON keeps out: rows compared, and which side raises.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var first = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]);
using var real = new SqlConnection(Reference.Database()); real.Open();
var simulation = new Simulation(); using var sim = simulation.CreateDbConnection(); sim.Open();
var setup = new[] { "drop table if exists gj_t, gj_n, gj_m", "create table gj_t (id int primary key, s varchar(9), kind char(1), q int, doc nvarchar(99))", "create table gj_n (k int primary key, v varchar(9), w int)", "create table gj_m (id int primary key, s varchar(9), r int)",
  "insert gj_t values (1, '1', 'n', 1, N'[1,2]'), (2, 'x', 't', 0, N'no'), (3, '5', 'n', 5, N'[\"5\",{\"a\":7}]'), (4, null, 'n', null, null), (5, '1,5', 't', 0, N'{\"a\":1}'), (6, '7', 'N', 7, N'[]'), (7, '', 'n', 2, N'[5]'), (8, 'abc', 't', -1, N'x[')",
  "insert gj_n values (0, 'zero', 0), (1, 'one', 5), (5, 'five', 1), (7, 'seven', null), (9, 'x', 7)", "insert gj_m values (1, '7', 5), (2, 'zz', 0), (3, '1', 1), (4, '5', null), (5, 'x', 9)",
  "create index gj_i1 on gj_t (kind)", "create index gj_i2 on gj_m (s)", "create index gj_i3 on gj_n (w)" };
foreach (var c in new DbConnection[] { real, sim }) foreach (var s in setup) { using var k = c.CreateCommand(); k.CommandText = s; k.ExecuteNonQuery(); }
var groups = new SortedDictionary<string, List<string>>(StringComparer.Ordinal); var asked = 0; var bothRan = 0; var bothRaised = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
for (var seed = first; seed < first + count && clock.Elapsed.TotalSeconds < 105; seed++)
{
  var r = new Random(seed); T Pick<T>(params T[] a) => a[r.Next(a.Length)];
  string Guard(char a, string alias) => a switch {
    't' => Pick($"isnumeric({alias}.s) = 1", $"upper({alias}.kind) = 'N'", $"{alias}.kind = 'n'", $"{alias}.kind in ('n', 'N')", $"{alias}.s not like '%[^0-9]%'", $"{alias}.id in (1, 3, 6)", $"{alias}.q > 0", $"{alias}.q * 2 > 0", $"({alias}.kind = 'n' or {alias}.id = 6)", $"{alias}.id <> 2", $"len({alias}.s) = 1", $"{alias}.s is null", $"not {alias}.kind = 't'", $"coalesce({alias}.q, 0) > 0", $"try_cast({alias}.s as int) is not null", $"case when {alias}.kind = 'n' then 1 else 0 end = 1"),
    'n' => Pick($"{alias}.k > 0", $"{alias}.v <> 'x'", $"{alias}.w is not null", $"{alias}.w % 5 = 0", $"{alias}.w <> 0", $"len({alias}.v) > 1", $"{alias}.v is null"),
    _ => Pick($"isnumeric({alias}.s) = 1", $"{alias}.r > 0", $"{alias}.id in (1, 3, 4)", $"{alias}.s < 'a'", $"{alias}.r is null", $"{alias}.id % 2 = 1") };
  string Num(char a, string alias) => a switch { 't' => Pick($"cast({alias}.s as int)", $"{alias}.s", $"convert(int, {alias}.s)", $"{alias}.q", $"10 / {alias}.q", $"cast({alias}.s as int) + 0"), 'n' => Pick($"{alias}.k", $"{alias}.k", $"{alias}.w", $"5 / {alias}.w"), _ => Pick($"cast({alias}.s as int)", $"{alias}.s", $"{alias}.r", $"{alias}.id") };
  var kinds = new List<char> { Pick('t', 't', 'n', 'm') }; for (var i = r.Next(1, 4); i > 0; i--) kinds.Add(Pick('t', 'n', 'n', 'm'));
  var aliases = kinds.Select((k, i) => "" + (char)('a' + i)).ToArray();
  var from = new StringBuilder($"gj_{kinds[0]} a"); var comma = r.Next(8) == 0; var where = new List<string>(); var applied = false;
  for (var i = 1; i < kinds.Count; i++)
  {
    var j = r.Next(i); var on = new List<string> { $"{Num(kinds[i], aliases[i])} {Pick("=", "=", "=", "=", ">", "<")} {Num(kinds[j], aliases[j])}" };
    if (r.Next(4) == 0) on.Insert(r.Next(2), Guard(kinds[i], aliases[i])); if (r.Next(5) == 0) on.Insert(r.Next(on.Count + 1), Guard(kinds[j], aliases[j])); if (r.Next(6) == 0) on.Add($"{Num(kinds[i], aliases[i])} = {Num(kinds[r.Next(i)], aliases[r.Next(i)] is var z ? z : z)}".Replace("  ", " "));
    if (comma) { from.Append($", gj_{kinds[i]} {aliases[i]}"); where.AddRange(on); }
    else from.Append($" {Pick("join", "join", "join", "join", "left join", "left join", "right join", "full join")} gj_{kinds[i]} {aliases[i]} on {string.Join(" and ", on)}");
  }
  if (r.Next(7) == 0 && kinds.Contains('t')) { var a = aliases[kinds.IndexOf('t')]; from.Append($" {Pick("cross", "outer")} apply openjson({a}.doc) o"); where.Add(Pick($"isjson({a}.doc) = 1", $"{a}.id not in (2, 8)", "o.type = 2", $"{a}.kind = 'n'")); applied = true; }
  for (var n = r.Next(1, 4); n > 0; n--) { var i = r.Next(kinds.Count); where.Add(Guard(kinds[i], aliases[i])); }
  if (r.Next(8) == 0) { var i = r.Next(kinds.Count); where.Add($"{Num(kinds[i], aliases[i])} {Pick("=", ">", "<>")} {Pick("1", "5", "0")}"); }
  var w = where.OrderBy(_ => r.Next()).ToList(); var ids = string.Join(", ", kinds.Select((k, i) => aliases[i] + (k == 'n' ? ".k" : ".id") + " i" + i));
  var body = $"from {from} where {string.Join(" and ", w)}";
  var text = r.Next(12) switch { 0 => $"select count(*) c {body}", 1 => $"select a.{(kinds[0] == 'n' ? "k" : "id")} g, count(*) c {body} group by a.{(kinds[0] == 'n' ? "k" : "id")}", 2 => $"select distinct {ids} {body}", 3 => $"select {ids}, row_number() over (order by {string.Join(", ", kinds.Select((k, i) => aliases[i] + (k == 'n' ? ".k" : ".id")))}{(applied ? ", o.[key]" : "")}) rn {body}", 4 or 5 => $"select {ids} {body} order by {string.Join(", ", Enumerable.Range(0, kinds.Count).Select(i => "i" + i))}", 6 => $"select {ids} from (select {string.Join(", ", kinds.Select((k, i) => $"{aliases[i]}.{(k == 'n' ? "k" : "id")} x{i}"))} {body}) q({string.Join(", ", Enumerable.Range(0, kinds.Count).Select(i => "x" + i))})".Replace(ids, string.Join(", ", Enumerable.Range(0, kinds.Count).Select(i => "x" + i))), 7 => $"select n.k from gj_n n where exists (select 1 {body} and a.{(kinds[0] == 'n' ? "k" : "id")} = n.k)", _ => $"select {ids} {body}" };
  string Run(DbConnection c)
  {
    try { using var k = c.CreateCommand(); k.CommandText = text; k.CommandTimeout = 8; using var d = k.ExecuteReader(); var l = new List<string>(); while (d.Read()) l.Add("(" + string.Join(",", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "~" : Convert.ToString(d.GetValue(i), CultureInfo.InvariantCulture))) + ")"); if (!text.Contains("order by i0")) l.Sort(StringComparer.Ordinal); return string.Join(" ", l); }
    catch (DbException e) { return "! " + ((dynamic)e).Number; } catch (Exception e) { return "! " + e.GetType().Name + " " + e.Message.Split('\n')[0]; }
  }
  var x = Run(real); var y = Run(sim); asked++; if (x[..Math.Min(2, x.Length)] == "! " && y[..Math.Min(2, y.Length)] == "! ") { bothRaised++; continue; } if (x == y) { bothRan++; continue; }
  var g = x.StartsWith("! ") ? "real raises " + x[2..] : y.StartsWith("! ") ? "SIM RAISES " + y[2..] : "ROWS";
  if (!groups.TryGetValue(g, out var list)) groups[g] = list = []; list.Add($"[{seed}] {text}\nreal {x[..Math.Min(300, x.Length)]}\nsim  {y[..Math.Min(300, y.Length)]}");
}
foreach (var (g, l) in groups.OrderByDescending(p => p.Value.Count)) { Console.WriteLine($"{l.Count,5} {g}"); foreach (var e in l.OrderBy(x => x.Length).Take(show)) Console.WriteLine("      " + e.Replace("\n", "\n      ")); }
Console.WriteLine($"asked {asked}, both ran {bothRan}, both raised {bothRaised}, differ {groups.Sum(g => g.Value.Count)}, {clock.Elapsed.TotalSeconds:0} s");
using (var k = real.CreateCommand()) { k.CommandText = "drop table gj_t, gj_n, gj_m"; k.ExecuteNonQuery(); }
