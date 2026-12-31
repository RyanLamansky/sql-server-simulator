#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
using System.Data.Common; using System.Globalization; using System.Text; using System.Text.RegularExpressions; using Microsoft.Data.SqlClient; using SqlServerSimulator;
// shrink.cs <setup file, statements by line> <query file> [seconds]: deletes what it can of a query while real and the simulator still differ the same way.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
using var real = new SqlConnection(Reference.Database()); real.Open();
var simulation = new Simulation(); using var sim = simulation.CreateDbConnection(); sim.Open();
foreach (var c in new DbConnection[] { real, sim }) foreach (var s in File.ReadAllLines(args[0]).Where(l => l.Length > 0)) { using var k = c.CreateCommand(); k.CommandText = s; k.ExecuteNonQuery(); }
var slowly = Environment.GetEnvironmentVariable("SLOW") == "1"; var limit = args.Length > 2 ? int.Parse(args[2]) : 60; var clock = System.Diagnostics.Stopwatch.StartNew(); var asked = 0;
string Run(DbConnection c, string text)
{
  asked++;
  try { using var k = c.CreateCommand(); k.CommandText = text; k.CommandTimeout = slowly ? 2 : 5; using var d = k.ExecuteReader(); var l = new List<string>(); while (d.Read()) l.Add("(" + string.Join(",", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "~" : d.GetValue(i) is double f ? f.ToString("G10") : Convert.ToString(d.GetValue(i)))) + ")"); l.Sort(StringComparer.Ordinal); return string.Join(" ", l); }
  catch (DbException e) { return "! " + ((dynamic)e).Number; } catch (Exception e) { return "! " + e.GetType().Name; }
}
string start = "ROWS";
// SLOW=1 keeps a query that takes a second here and a twentieth of that on real, instead.

// KEEP=<regex>: what every version of the query must still match.
var keep = Environment.GetEnvironmentVariable("KEEP") is { } pattern ? new Regex(pattern) : null;
string Class(string text)
{
  if (keep?.IsMatch(text) == false) return "";
  if (slowly) { var w = System.Diagnostics.Stopwatch.StartNew(); var a = Run(sim, text); var here = w.ElapsedMilliseconds; if (here < 1000 || (a.StartsWith("! ") && a != "! -2")) return ""; w.Restart(); var b = Run(real, text); return b.StartsWith("! ") || w.ElapsedMilliseconds * 20 > here ? "" : "SLOW"; }
  var y = Run(sim, text); if (y.StartsWith("! ") && char.IsDigit(y[2]) && start.StartsWith("ROWS")) return "";
  var x = Run(real, text); return x == y ? "" : x.StartsWith("! ") ? "real " + x : y.StartsWith("! ") ? "sim " + y : "ROWS";
}
var query = File.ReadAllText(args[1]).Trim(); start = "?"; start = Class(query); Console.WriteLine($"{start}, {query.Length} characters"); if (start == "") return;
List<string> Tokens(string q) => [.. Regex.Matches(q, @"N?'(?:[^']|'')*'|@{0,2}[\w#]+(?:\.\w+)*|<>|<=|>=|\+=|\s+|.").Select(m => m.Value).Where(v => v.Trim().Length > 0)];
string Join(IEnumerable<string> l) => Regex.Replace(Regex.Replace(string.Join(" ", l), @"\s+([,)])", "$1"), @"\(\s+", "(");
var tokens = Tokens(query); var changed = true;
while (changed && clock.Elapsed.TotalSeconds < limit)
{
  changed = false;
  for (var size = tokens.Count - 1; size > 0 && clock.Elapsed.TotalSeconds < limit; size = size > 40 ? size * 9 / 10 : size - 1)
    for (var i = 0; i + size <= tokens.Count && clock.Elapsed.TotalSeconds < limit; i++)
    {
      var depth = 0; var ok = true; for (var j = i; j < i + size && ok; j++) { depth += tokens[j] == "(" ? 1 : tokens[j] == ")" ? -1 : 0; ok = depth >= 0; } if (!ok || depth != 0) continue;
      foreach (var with in size > 3 && tokens[i] == "(" && tokens[i + size - 1] == ")" ? new[] { null, "kg_a" } : new string?[] { null })
      {
        var tried = new List<string>(tokens); tried.RemoveRange(i, size); if (with is not null) tried.Insert(i, with);
        if (Class(Join(tried)) == start) { tokens = tried; changed = true; i = Math.Max(-1, i - 2); break; }
      }
    }
}
query = Join(tokens); Console.WriteLine($"{query}\nreal {Cut(Run(real, query))}\nsim  {Cut(Run(sim, query))}\n{asked} asked, {clock.Elapsed.TotalSeconds:0} s");
string Cut(string s) => s.Length > 300 ? s[..300] + "…" : s;
