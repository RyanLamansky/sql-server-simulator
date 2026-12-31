#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
using System.Data; using System.Data.Common; using System.Globalization; using System.Text; using System.Text.RegularExpressions; using Microsoft.Data.SqlClient; using SqlServerSimulator;
// openjson.cs <first seed> <count> <show>: OPENJSON and the JSON functions over random documents, paths and WITH clauses, on real and in process.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var first = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]); var native = Environment.GetEnvironmentVariable("NATIVE") == "1";
using var real = new SqlConnection(Reference.Database()); real.Open();
var simulation = new Simulation(); using var sim = simulation.CreateDbConnection(); sim.Open();
var type = native ? "json" : "nvarchar(max)";
foreach (var c in new DbConnection[] { real, sim }) { foreach (var s in new[] { "drop table if exists oj", $"create table oj (id int primary key, doc {type}, tags {type}, v varchar(max))" }) { using var k = c.CreateCommand(); k.CommandText = s; k.ExecuteNonQuery(); } }
var groups = new SortedDictionary<string, List<string>>(StringComparer.Ordinal); var asked = 0; var clock = System.Diagnostics.Stopwatch.StartNew(); var errors = 0;
for (var seed = first; seed < first + count && clock.Elapsed.TotalSeconds < 105; seed++)
{
  var r = new Random(seed); T Pick<T>(params T[] a) => a[r.Next(a.Length)];
  string Key() => Pick("a", "a", "b", "b", "c", "A", "a b", "a.b", "", "$", "0", "ż", "x\\\"y", "\\u0061", "id", "value");
  string Str() => Pick("", "x", "abc", "12", "1.5", "-7", "true", "2024-05-06", "2024-05-06T07:08:09.123", "07:08", "11112222-3333-4444-5555-666677778888", "żó", "a\\nb", "\\u0041\\u017c", "\\/", "a\\\\b", "q\\\"q", "AQID", "null", " pad ", "\\ud83d\\ude00", new string('x', 30), "[1,2]", "{}");
  string Num() => Pick("0", "1", "-1", "5", "12", "300", "-0", "1.5", "1.50", "0.1000", "1e3", "1E-2", "2.5e+2", "12345678901", "12345678901234567890", "0.1234567890123456789", "99999.995", "1e400", "-1.5E10");
  string W() => r.Next(6) == 0 ? Pick(" ", "\n", "\t ", "  ") : "";
  string Doc(int depth) { var n = r.Next(depth > 0 ? 10 : 6); return n switch { 0 => "null", 1 => Pick("true", "false"), 2 or 3 => Num(), 4 or 5 => "\"" + Str() + "\"", 6 or 7 => "[" + W() + string.Join("," + W(), Enumerable.Range(0, r.Next(4)).Select(_ => Doc(depth - 1))) + W() + "]", _ => "{" + W() + string.Join("," + W(), Enumerable.Range(0, r.Next(5)).Select(_ => "\"" + Key() + "\"" + W() + ":" + W() + Doc(depth - 1))) + W() + "}" }; }
  string Top() { string d; do d = Doc(3); while (d[0] is not ('[' or '{') && r.Next(8) > 0); if (r.Next(12) == 0 && d.Length > 1) { var i = r.Next(d.Length); d = r.Next(3) switch { 0 => d[..i], 1 => d.Remove(i, 1), _ => d.Insert(i, Pick(",", "x", "\"", "}", "1", "'")) }; } return d; }
  string Tags() => "[" + string.Join(",", Enumerable.Range(0, r.Next(5)).Select(_ => r.Next(8) == 0 ? "null" : seed % 3 == 0 ? "\"" + Str() + "\"" : seed % 3 == 1 ? Pick("1", "2", "5", "12", "-1", "300") : Doc(0))) + "]";
  string Path() { var b = new StringBuilder(Pick("", "", "", "lax ", "strict ")).Append('$'); for (var n = r.Next(4); n > 0; n--) b.Append(r.Next(7) switch { 0 or 1 => "[" + r.Next(3) + "]", 2 => ".\"" + Pick("a b", "a.b", "", "$", "0", "ż", "a") + "\"", 3 when native || r.Next(6) == 0 => Pick("[*]", "[last]", "[0 to 1]", "[0,1]"), _ => "." + Pick("a", "b", "c", "A", "id", "value") }); if (r.Next(30) == 0) b.Append(Pick(".", "[", " ", "x", ".*")); return b.ToString(); }
  string Q(string s) => "N'" + s.Replace("'", "''") + "'";
  string Type() => Pick("int", "bigint", "smallint", "tinyint", "bit", "decimal(9,2)", "decimal(38,10)", "money", "float", "real", "varchar(5)", "nvarchar(10)", "nvarchar(max)", "varchar(max)", "char(3)", "nchar(4)", "date", "datetime", "datetime2(3)", "smalldatetime", "time", "datetimeoffset", "uniqueidentifier", "varbinary(4)", "varbinary(max)", "xml", "sysname", "nvarchar(max)", "nvarchar(4000)");
  string With() => "with (" + string.Join(", ", Enumerable.Range(0, r.Next(1, 4)).Select(i => r.Next(5) == 0 ? $"{Pick("a", "b", "c", "value", "id", "[a b]")}{i} nvarchar(max){(r.Next(2) == 0 ? " " + Q(Path()) : "")} as json" : $"{Pick("a", "b", "c", "id", "value", "[a b]") + (r.Next(3) == 0 ? "" : "" + i)} {Type()}{(r.Next(3) > 0 ? " " + Q(Path()) : "")}").DistinctBy(x => x.Split(' ')[0])) + ")";
  string Source() => r.Next(4) switch { 0 => "doc", 1 => "tags", 2 => $"json_query(doc, {Q(Path())})", _ => "doc" } + (r.Next(2) == 0 ? ", " + Q(Path()) : "");
  var ti = Pick("int", "nvarchar(max)", "nvarchar(20)", "decimal(9,2)", "bigint"); string Val() => ti.StartsWith("n") ? Q(Str().Replace("\\", "")) : Pick("1", "2", "5", "12", "300");
  string Scalar() => r.Next(8) switch { 0 or 1 => $"json_value(doc, {Q(Path())})", 2 => $"json_query(doc, {Q(Path())})", 3 => $"json_modify(doc, {Q((r.Next(4) == 0 ? "append " : "") + Path())}, {Pick("N'v'", "5", "null", "1.5", "json_query('[1]')", "cast(1 as bit)", "N'q\"q'")})", 4 => $"isjson(doc{Pick("", ", value", ", object", ", array", ", scalar")})", 5 => $"json_path_exists(doc, {Q(Path())})", 6 => $"cast(json_value(doc, {Q(Path())}) as {Type()})", _ => $"json_query(doc)" };
  var text = r.Next(12) switch {
    0 or 1 => $"select t.id, o.[key], o.value, o.type from oj t cross apply openjson({Source()}) o order by t.id, o.[key], o.value",
    2 or 3 or 4 => $"select t.id, o.* from oj t cross apply openjson({Source()}) {With()} o",
    5 => $"select t.id from oj t where {Val()} in (select value from openjson(t.tags) with (value {ti} '$')) order by t.id",
    6 => $"select t.id, (select count(*) from openjson(t.tags) with (value {ti} '$') v where v.value {Pick("=", ">", "<>", "is not null and 1 <>")} {Val()}) n from oj t order by t.id",
    7 => $"select t.id, (select v.value from openjson(t.tags) v order by cast(v.[key] as int) offset {r.Next(3)} rows fetch next 1 rows only) x from oj t order by t.id",
    8 => $"select t.id from oj t where exists (select 1 from openjson(t.doc, {Q(Path())}) {With()} v) order by t.id",
    9 => $"select t.id, o.[key], i.a, i.b from oj t cross apply openjson({Source()}) o cross apply openjson(o.value) with (a nvarchar(20), b {Type()}) i where o.type = {Pick("4", "5")}",
    _ => $"select id, {string.Join(", ", Enumerable.Range(0, r.Next(1, 4)).Select(i => Scalar() + " c" + i))} from oj order by id" };
  var rows = Enumerable.Range(1, r.Next(1, 4)).Select(i => (i, r.Next(15) == 0 ? "null" : Q(Top()), r.Next(15) == 0 ? "null" : Q(Tags()))).ToArray();
  var setup = "truncate table oj; insert oj values " + string.Join(", ", rows.Select(x => $"({x.i}, {x.Item2}, {x.Item3}, null)"));
  string Run(DbConnection c)
  {
    try { using var k = c.CreateCommand(); k.CommandText = setup; k.ExecuteNonQuery(); } catch (DbException e) { return "setup ! " + ((dynamic)e).Number; } catch (Exception e) { return "setup ! " + e.GetType().Name + " " + e.Message; }
    var b = new StringBuilder(); try { using var k = c.CreateCommand(); k.CommandText = text; k.CommandTimeout = 5; using var d = k.ExecuteReader(); for (var i = 0; i < d.FieldCount; i++) b.Append(d.GetName(i)).Append(':').Append(d.GetDataTypeName(i)).Append(' '); var l = new List<string>(); try { while (d.Read()) l.Add("(" + string.Join(", ", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "~" : d.GetValue(i) is byte[] y ? Convert.ToHexString(y) : d.GetValue(i) is double f ? f.ToString("R") : d.GetValue(i) is DateTime t ? t.ToString("O") : Convert.ToString(d.GetValue(i), CultureInfo.InvariantCulture))) + ")"); } catch (DbException e) { return b + "! " + ((dynamic)e).Number + "/" + ((dynamic)e).State + " " + e.Message.Split('\n')[0]; } if (!text.Contains("order by")) l.Sort(StringComparer.Ordinal); b.AppendJoin(' ', l); }
    catch (DbException e) { return "! " + ((dynamic)e).Number + "/" + ((dynamic)e).State + " " + e.Message.Split('\n')[0]; } catch (Exception e) { return "! " + e.GetType().Name + " " + e.Message.Split('\n')[0]; }
    return b.ToString();
  }
  var began = clock.Elapsed.TotalSeconds; if (Environment.GetEnvironmentVariable("TRACE") == "1") Console.Error.WriteLine($"[{seed}] {text} {string.Join(" ", rows.Select(q => q.Item2 + q.Item3))}"[..Math.Min(900, $"[{seed}] {text} {string.Join(" ", rows.Select(q => q.Item2 + q.Item3))}".Length)]); var x = Run(real); if (Environment.GetEnvironmentVariable("TRACE") == "1") Console.Error.WriteLine("real done"); var tr = clock.Elapsed.TotalSeconds; var y = Run(sim); if (Environment.GetEnvironmentVariable("SLOW") == "1" && clock.Elapsed.TotalSeconds - began > 0.5) Console.Error.WriteLine($"[{seed}] real {tr - began:0.0} sim {clock.Elapsed.TotalSeconds - tr:0.0} {text}"[..Math.Min(300, $"[{seed}] real {tr - began:0.0} sim {clock.Elapsed.TotalSeconds - tr:0.0} {text}".Length)]); asked++; if (x.Contains("! ")) errors++;
  static string Bare(string s) => s.Contains("! ") ? Regex.Replace(s[s.IndexOf("! ")..], "/[0-9]+ .*", "") : s;
  if (Bare(x) == Bare(y)) continue;
  string G(string s) => s.Contains("! ") ? Regex.Replace(s[s.IndexOf("! ")..], "[0-9]*'[^']*'", "#")[..Math.Min(70, Regex.Replace(s[s.IndexOf("! ")..], "[0-9]*'[^']*'", "#").Length)] : "rows";
  var g0 = Regex.Replace(text, @"N'(?:[^']|'')*'", "…"); g0 = Regex.Match(g0, "json_[a-z_]+|openjson|isjson").Value + " " + G(x) + " <> " + G(y);
  if (!groups.TryGetValue(g0, out var list)) groups[g0] = list = []; list.Add($"[{seed}] {text}\n{string.Join(" ", rows.Select(q => $"({q.Item1}, {q.Item2}, {q.Item3})"))}\nreal {x[..Math.Min(400, x.Length)]}\nsim  {y[..Math.Min(400, y.Length)]}");
}
foreach (var (g, l) in groups.OrderByDescending(p => p.Value.Count).Take(show)) Console.WriteLine($"{l.Count,5} {g}\n      " + l.MinBy(x => x.Length)!.Replace("\n", "\n      "));
Console.WriteLine($"asked {asked}, {errors} errors on real, differ {groups.Sum(g => g.Value.Count)}, {groups.Count} groups, {clock.Elapsed.TotalSeconds:0} s");
using (var k = real.CreateCommand()) { k.CommandText = "drop table oj"; k.ExecuteNonQuery(); }
