#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// unread-joins.cs <first seed> <count> <show>: random queries over outer joins, applies, views and derived tables, few of whose columns are read; answers compared with real
using Microsoft.Data.SqlClient; using SqlServerSimulator; using System.Globalization;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
await using var listener = await new Simulation().ListenLocalAsync(0, default);
using var sim = new SqlConnection($"Server=127.0.0.1,{listener.Port};User Id=sa;Password=x;TrustServerCertificate=true;Encrypt=false;Pooling=false");
using var real = new SqlConnection(Reference.Database());
sim.Open(); real.Open();
string[] setup = ["drop view if exists ju1, ju2, ju3; drop table if exists jua, jub, juc, jud",
 "create table jua (id int primary key, x int, y int, s varchar(5)); create table jub (id int primary key, x int unique, y int, z int); create table juc (p int, q int, v int, primary key (p, q)); create table jud (k int, w int); create unique index dk on jud (k) where w > 0; create index dw on jud (w)",
 "insert jua select value, nullif(value % 7, 3), value % 4, char(97 + value % 5) from generate_series(1, 14); insert jub select value, nullif(value + 1, 5), value % 3, value * 2 from generate_series(0, 6); insert juc select a.value, b.value, a.value * b.value from generate_series(1, 4) a cross join generate_series(0, 2) b; insert jud values (1, 1), (1, 0), (2, 5), (3, 0), (3, -1), (null, null), (4, 2)",
 "create view ju1 as select a.id, a.x, a.y, b.y b2, b.z from jua a left join jub b on b.id = a.x", "create view ju2 as select c.p, c.q, c.v, a.s, b.z from juc c left join jua a on a.id = c.p left join jub b on b.x = a.y", "create view ju3 as select y, count(*) n, max(id) m from jua group by y"];
// TYPES=1 adds keys of other types and collations, whose comparison may convert them, and a table's history
var types = Environment.GetEnvironmentVariable("TYPES") == "1";
string[] typed = ["drop view if exists juhv; drop table if exists jut, juk; if object_id('juh') is not null alter table juh set (system_versioning = off); drop table if exists juh, juhh",
 "create table jut (s varchar(5) primary key, n nvarchar(5) not null unique, f float unique, m money unique, i int); create table juk (k varchar(5) collate Latin1_General_BIN2 primary key, a nvarchar(5) collate Latin1_General_CI_AI unique, v int)",
 "insert jut values ('1', N'01', 1, 1, 1), ('01', N'1', 1.5, 2, 2), ('2', N'2', 2, 1.5, 3), ('02', N'002', 3, 3, 4), (' 3', N'3', 4, 5, 5); insert juk values ('a', N'a', 1), ('A', N'b', 2), ('b', N'c', 3), ('B', N'd', 4), ('c', N'E', 5)",
 "create table juh (id int primary key, x int, vf datetime2 generated always as row start hidden, vt datetime2 generated always as row end hidden, period for system_time (vf, vt)) with (system_versioning = on (history_table = dbo.juhh))",
 "insert juh (id, x) values (1, 1), (2, 2), (3, 3)", "waitfor delay '00:00:00.1'", "update juh set x = x + 1 where id < 3", "waitfor delay '00:00:00.1'", "update juh set x = x + 1 where id < 2", "waitfor delay '00:00:00.1'", "delete juh where id = 3", "create view juhv as select id, x from juh"];
if (types) setup = [.. setup, .. typed];
foreach (var c in new[] { sim, real }) foreach (var s in setup) { using var k = c.CreateCommand(); k.CommandText = s; k.ExecuteNonQuery(); }
var from = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]); var differ = 0; var errors = 0; var oneRefused = 0; var found = new List<string>();
for (var seed = from; seed < from + count; seed++)
{
    var r = new Random(seed); string Pick(params string[] a) => a[r.Next(a.Length)]; bool Chance(int n) => r.Next(n) == 0;
    var tables = new Dictionary<string, string[]> { ["jua"] = ["id", "x", "y"], ["jub"] = ["id", "x", "y", "z"], ["juc"] = ["p", "q", "v"], ["jud"] = ["k", "w"], ["ju1"] = ["id", "x", "y", "b2", "z"], ["ju2"] = ["p", "q", "v", "z"], ["ju3"] = ["y", "n", "m"] };
    if (types) foreach (var (n, c) in new (string, string[])[] { ("jut", ["s", "n", "f", "m", "i"]), ("jut", ["s"]), ("juk", ["k", "a", "v"]), ("juh for system_time all", ["id", "x"]), ("juhv for system_time all", ["id", "x"]), ("juhv", ["id", "x"]), ("(select id, x from juh for system_time all)", ["id", "x"]), ("(select distinct s from jut)", ["s"]), ("(values ('1'), ('01'), ('2'))", ["w1"]), ("jua", ["id", "x", "s"]) }) tables[n] = c;
    (string Text, string[] Columns) Source(List<(string Alias, string[] Columns)> outer, bool lateral, int depth)
    {
        if (depth > 0 && Chance(3))
        {
            var (sql, cols) = Query(depth - 1, lateral ? outer : [], derived: true); return ($"({sql})", cols);
        }
        var t = Pick([.. tables.Keys]); return (t, tables[t]);
    }
    var alias = 0; string Of(List<(string Alias, string[] Columns)> scope) { var (a, c) = scope[r.Next(scope.Count)]; return $"{a}.{c[r.Next(c.Length)]}"; }
    string Test(List<(string Alias, string[] Columns)> scope) => r.Next(6) switch { 0 => $"{Of(scope)} is null", 1 => $"{Of(scope)} is not null", 2 => $"{Of(scope)} > {r.Next(5)}", 3 => $"{Of(scope)} in ({r.Next(6)}, {r.Next(6)})", 4 => $"{Of(scope)} = {Of(scope)}", _ => $"exists (select {Pick("1", "*")} from {Pick("jua", "jub", "ju1")} e left join jub f on f.id = e.x where e.id = {Of(scope)})" };
    (string, string[]) Query(int depth, List<(string Alias, string[] Columns)> outer, bool derived)
    {
        var scope = new List<(string Alias, string[] Columns)>(); var fromText = ""; var n = 1 + r.Next(4);
        for (var i = 0; i < n; i++)
        {
            var name = "t" + alias++; var apply = i > 0 && Chance(5); var (text, cols) = Source([.. outer, .. scope], apply, depth); var own = (name, cols); var named = name + (text.Contains("values ('") && !text.Contains("select") ? "(w1)" : "");
            if (i == 0) fromText = $"{text} {named}";
            else if (apply && text.StartsWith('(')) fromText += $" {Pick("outer apply", "outer apply", "cross apply")} {text} {named}";
            else
            {
                var kind = Pick("left join", "left join", "left join", "join", "right join", "full join"); var tie = $"{name}.{cols[r.Next(cols.Length)]} = {Of(scope)}"; if (Chance(3)) tie = $"{name}.{cols[0]} = {Of(scope)}"; if (types && Chance(4)) tie += Pick(" collate database_default", " collate Latin1_General_CI_AI", " + 0"); if (Chance(3)) tie += $" and {name}.{cols[Math.Min(1, cols.Length - 1)]} = {Pick(Of(scope), "1", "2")}"; if (Chance(6)) tie += $" and {Test([.. scope, own])}"; fromText += $" {kind} {text} {named} on {tie}";
            }
            scope.Add(own);
        }
        var where = Chance(3) ? " where " + Test([.. scope, .. outer]) + (Chance(3) ? $" {Pick("and", "or")} {Test(scope)}" : "") : outer.Count > 0 ? $" where {Of(scope)} = {Of(outer)}" : "";
        var few = Chance(2) ? [scope[0]] : scope; var columns = Enumerable.Range(0, 1 + r.Next(3)).Select(_ => Of(few)).ToList(); var names = columns.Select((_, i) => "c" + i).ToArray();
        switch (r.Next(9))
        {
            case 0: return ($"select distinct {string.Join(", ", columns.Select((c, i) => $"{c} c{i}"))} from {fromText}{where}", names);
            case 1: return ($"select {columns[0]} c0, {Pick("max", "min")}({Of(few)}) c1 from {fromText}{where} group by {columns[0]}", ["c0", "c1"]);
            case 2: return ($"select {columns[0]} c0, {Pick("count(*)", $"count({Of(few)})", $"sum({Of(few)})")} c1 from {fromText}{where} group by {columns[0]}", ["c0", "c1"]);
            case 3: return ($"select {Pick("count(*)", $"max({Of(few)})", $"min({Of(few)})", $"sum({Of(few)})")} c0 from {fromText}{where}", ["c0"]);
            case 4 when derived: return ($"select top 1 {string.Join(", ", columns.Select((c, i) => $"{c} c{i}"))} from {fromText}{where} order by {string.Join(", ", columns.Distinct())}", names);
            case 5: return ($"select {columns[0]} c0, count(*) over (partition by {Of(few)}) c1 from {fromText}{where}", ["c0", "c1"]);
            default: return ($"select {string.Join(", ", columns.Select((c, i) => $"{c} c{i}"))} from {fromText}{where}", names);
        }
    }
    var (q, _) = Query(2, [], derived: false); var (x, y) = (Ask(real, q), Ask(sim, q)); if (x.StartsWith('!')) errors++;
    if (x == y || (x.StartsWith('!') && y.StartsWith('!'))) continue; differ++; if (x.StartsWith('!') || y.StartsWith('!')) { oneRefused++; if (types) continue; } found.Add($"seed {seed}: {q}\n   real {(x.Length > 200 ? x[..200] : x)}\n   sim  {(y.Length > 200 ? y[..200] : y)}");
}
foreach (var f in found.OrderBy(f => f.Length).Take(show)) Console.WriteLine(f); Console.WriteLine($"asked {count}, real refused {errors}, differ {differ}, of them refused by one side only {oneRefused}");
static string Ask(SqlConnection c, string q)
{
    try { using var k = c.CreateCommand(); k.CommandText = q; k.CommandTimeout = 10; using var d = k.ExecuteReader(); var l = new List<string>(); while (d.Read()) l.Add(string.Join(",", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "~" : d.GetValue(i)))); l.Sort(StringComparer.Ordinal); return $"{l.Count}: " + string.Join("|", l); }
    catch (SqlException e) { if (c.State != System.Data.ConnectionState.Open) c.Open(); return $"!{e.Number} {e.Message.Split('\n')[0]}"; }
}
