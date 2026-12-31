#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// writes.cs <m|d|x> <first seed> <count> [show]: random MERGEs (m), UPDATEs and DELETEs (d), or either through views, triggers and CTEs (x); error, count, OUTPUT and rows compared
using System.Globalization; using System.Text; using SqlServerSimulator;
string[] shapes = ["primary key (k), index ig (g)", "index cg clustered (g)", "primary key (g, k)", "primary key nonclustered (k), index cu clustered (g, k desc)", "primary key (k), index ig (g) include (v)", "index ig (g) where g > 2", "unique (k), index iv (v), index ig (g desc)"];
int from = int.Parse(args[1]), count = int.Parse(args[2]);
string Merge(Random r, out string shape, out string rows, out string src, out bool outputs) { string P(params string[] o) => o[r.Next(o.Length)];
        int n = r.Next(0, 12), m = r.Next(1, 6);
        rows = string.Join(", ", Enumerable.Range(1, n).Select(k => $"({k}, {r.Next(1, 6)}, {r.Next(0, 4)})"));
        src = string.Join(", ", Enumerable.Range(1, m).Select(k => $"({r.Next(1, 14)}, {r.Next(1, 7)}, {r.Next(0, 4)})").Distinct());
        shape = shapes[r.Next(shapes.Length)];
        var on = P("s.g = t.g", "s.g = t.g", "s.k = t.k", "s.g = t.g and s.k = t.k", "s.g = t.g and t.v > 0", "s.g = t.g and s.w = 1", "t.g = s.g and t.k > s.k", "s.w = t.v and s.g = t.g");
        var clauses = new List<string>();
        if (r.Next(4) != 0) clauses.Add($"when matched {P("", "", "and t.k > 3", "and s.w > 1", "and t.v <> s.w", "and dbo.rf(t.g) > 4", "and (select count(*) from t x where x.g <> t.g) > 2", "and exists (select 1 from t x where x.v = t.v and x.k < t.k)")} then {P("update set v = t.v + s.w", "update set v = s.w, g = t.g", "update set v = 9", "update set v = t.v + 1, g = t.g + 1", "update set v = dbo.rf(t.g)", "update set v = (select isnull(sum(x.v), 0) from t x where x.k <> t.k)", "update set g = dbo.rf(s.g) % 5, v = v + 1", "delete")}");
        if (r.Next(2) == 0 || clauses.Count == 0) clauses.Add($"when not matched {P("", "and s.w > 0", "and dbo.rf(s.g) < 9", "and not exists (select 1 from t x where x.v = s.w and x.g = s.g)")} then insert (k, g, v) values (s.k + 100, s.g, {P("s.w", "s.w", "dbo.rf(s.g)", "(select count(*) from t x where x.g <> s.g)")})");
        if (r.Next(5) == 0) clauses.Add($"when not matched by source {P("", "and t.k > 5")} then {P("delete", "update set v = -1")}");
        var output = P("", "output $action, inserted.k, deleted.k, inserted.v into @o"); outputs = output != "";
        var source = P("s", "s", $"(values {src}) s (k, g, w)", "(select distinct k, g, w from s) s", "(select top (100) * from s order by w, k, g) s");
        var merge = $"merge {P("", "", "top (100) ")}t using {source} on {on} {string.Join(' ', clauses)} {output};";
        return merge; }
string Dml(Random r, out string shape, out string rows, out string src, out bool outputs) { string P(params string[] o) => o[r.Next(o.Length)];
        int n = r.Next(0, 12), m = r.Next(1, 6);
        rows = string.Join(", ", Enumerable.Range(1, n).Select(k => $"({k}, {r.Next(1, 6)}, {r.Next(0, 4)})"));
        src = string.Join(", ", Enumerable.Range(1, m).Select(k => $"({r.Next(1, 14)}, {r.Next(1, 7)}, {r.Next(0, 4)})").Distinct());
        shape = shapes[r.Next(shapes.Length)];
        int a = r.Next(1, 7), b = r.Next(1, 7), d = r.Next(0, 4);
        string One() => P($"t.g = {a}", $"t.g > {a}", $"t.g between {a} and {b}", $"t.g in ({a}, {b})", $"t.k = {a}", $"t.k <> {a}", $"t.v = {d}", $"t.g = {a} and t.k > {b}", $"(t.g = {a} or t.k = {b})", $"not t.g = {a}", $"t.g + 1 = {a}", $"t.v < {d}",
            $"exists (select 1 from s where s.g = t.g)", $"not exists (select 1 from s where s.g = t.g and s.w > {d})", $"t.g in (select g from s)", $"t.g not in (select g from s where w = {d})", $"t.k = (select max(k) from t)", $"t.g = (select min(g) from s)", $"dbo.rf(t.g) > {d + 2}", $"(select sum(x.v) from t x where x.g <> t.g) > {d}", $"t.v >= all (select w from s where s.g = t.g)", $"t.g = {a} and t.v = {d}", $"t.g = '{a}'", $"t.g = {a}.0", $"t.g > {a}.5", $"t.k % 2 = 0 and t.g >= {a}");
        // a CTE written by its own name, or as a source of the FROM clause
        string Through(string with, string verb, string where) => r.Next(2) == 0
            ? with + System.Text.RegularExpressions.Regex.Replace(verb.Replace("update t ", "update c ").Replace("delete t", "delete c").Replace("(100) t", "(100) c"), @"\bt\.", "c.") + System.Text.RegularExpressions.Regex.Replace(where, @"\bt\.", "c.")
            : with + verb + " from c t" + where;
        string Where() => P("", One(), One(), One() + " and " + One(), One() + " or " + One()) is { Length: > 0 } w ? " where " + w : "";
        var set = P("v = t.v + 1", "g = t.g + 1", "k = t.k + 50", "g = t.v, v = t.g", "v = 9, g = 3", "v = (select count(*) from s where s.g = t.g)", "v = (select sum(v) from t x where x.g = t.g)", "v = dbo.rf(t.g)", "g = dbo.rf(t.g) % 6", "k = t.k + 50, g = t.g - 1");
        var output = P("", "", "output deleted.k", "output deleted.k, deleted.v");
        var source = P("s", "(select distinct g from s) s", "(select g, max(w) w from s group by g) s", "(values (1), (2), (5)) s (g)");
        var view = P("t", "(select k, g, v from t) t", $"(select * from t where g > {a}) t", $"(select *, v + g vg from t) t");
        var merge = r.Next(9) switch
        {
            0 or 1 => $"update t set {set} {output.Replace("deleted.k", "deleted.k, inserted.g")} from t{Where()}",
            2 => $"delete t {output} from t{Where()}",
            3 => $"update t set {set} {output} from t join {source} on s.g = t.g{Where()}",
            4 => $"delete t {output} from t join {source} on s.g = t.g{Where()}",
            5 => $"update t set {set} from t left join (select distinct g from s) s on s.g = t.g where s.g is null and {One()}",
            6 => Through($"with c as (select * from {view}) ", $"update t set {set} {output}", Where()),
            7 => Through($"with c as (select * from {view}) ", $"delete t {output}", Where()),
            _ => Through($"with c as (select *, row_number() over (partition by g order by k) n from t) ", P("delete t", "update t set v = 7", "delete top (100) t"), $" where n > 1 and {One()}"),
        };
        if (r.Next(12) == 0) merge = $"insert t (k, g, v) select k + 60, g, v from t{Where()}";
        outputs = false; return merge; }
string Rich(int seed)
{
    var r = new Random(seed); string P(params string[] o) => o[r.Next(o.Length)]; bool One(int n) => r.Next(n) == 0;
    string G() => One(5) ? "null" : r.Next(1, 5).ToString(); string S() => One(5) ? "null" : "'" + P("a", "A", "b", "B ", "ab", "") + "'"; string D() => One(5) ? "null" : r.Next(0, 4) + P("", ".5", ".25");
    string Row(int k) => $"({k}, {G()}, {S()}, {D()}, {r.Next(0, 4)})";
    var shape = P("primary key (k)", "primary key (k), index ig (g)", "primary key (k), index ist (s, g)", "primary key nonclustered (k), index cg clustered (g desc)", "index ic (c)", "primary key (k), index id (d) include (v)", "primary key (k), index iv (v) where v > 1", "index cs clustered (s, k)", "unique (k, g), index ic (c) include (s)", "primary key (k), index igd (g, d desc)");
    var computed = P("c as g + 1", "c as g + 1 persisted", "c as isnull(g, 0) * 2", "c as concat(s, g) persisted");
    var set = P("v = t.v + 1", "g = t.g + 1", "g = null", "s = upper(t.s)", "s = t.s + 'x'", "d = t.d * 2", "d = t.g", "v = isnull(t.g, 7), g = t.v", "k = t.k + 20", "v = (select count(*) from u where u.g = t.g)", "v = isnull((select max(u.v) from u where u.s = t.s), -1)", "v = t.c", "g = case when t.d > 1 then 1 else t.g end", "v = row_ok.x");
    if (set == "v = row_ok.x") set = "v += 2, d -= 1";
    string Q() => P($"t.g = {r.Next(1, 5)}", $"t.g is null", $"t.g is not null", $"t.g <> {r.Next(1, 5)}", $"t.s = '{P("a", "A", "b", "ab", "B")}'", $"t.s like '{P("a%", "%B", "_")}'", $"t.s > 'a'", $"t.d = {D()}", $"t.d between 0.5 and 2", $"t.d > t.g", $"t.c = {r.Next(1, 6)}", "t.v in (0, 2, 2)", $"t.k % 2 = {r.Next(2)}", $"isnull(t.g, -1) = {P("-1", "2")}",
        "exists (select 1 from u where u.g = t.g)", "not exists (select 1 from u where u.s = t.s)", "t.g in (select g from u)", "t.g not in (select g from u where g is not null)", "t.d >= all (select d from u where u.g = t.g and d is not null)", "t.k = (select max(k) from t x where x.g = t.g)", "coalesce(t.s, 'z') <> 'a'", $"t.g = '{r.Next(1, 5)}'", $"t.v = {r.Next(0, 4)}.0", "nullif(t.g, 2) is null", "len(t.s) = 1");
    if (computed.Contains("concat")) { }
    string W(string join = " where ") => r.Next(5) switch { 0 => "", 1 or 2 => join + Q(), 3 => join + Q() + " and " + Q(), _ => join + "(" + Q() + " or " + Q() + ")" };
    var trigger = One(4) ? P("create trigger tr on t after update, delete as insert h select 'x', k, v from deleted", "create trigger tr on t after insert, update as begin insert h select 'i', k, v from inserted; update t set d = 1 from t join inserted i on i.k = t.k where t.d is null end", "create trigger tr on t instead of delete as insert h select 'n', k, v from deleted") : "";
    var view = P("select * from t", "select k, g, s, d, v, c from t where g > 1 or g is null", "select k, g, s, d, v, c, v * 10 vt from t", "select top (100) percent k, g, s, d, v, c from t", "select k, g, s, d, v, c from t where v < 3 with check option");
    var o1 = trigger == "" ? P("", "output 'd', deleted.k, deleted.v into @o") : ""; var o2 = trigger == "" ? P("", "output 'u', inserted.k, deleted.v into @o") : "";
    string T(string x) => x;
    var write = r.Next(12) switch
    {
        0 or 1 => $"update t set {set} {o2} from t{W()}", 2 => $"delete t {o1} from t{W()}", 3 => $"update t set {set} from vw t{W()}", 4 => $"delete t from vw t{W()}",
        5 => $"update t set {set} {o2} from t {P("join", "left join")} (select g, max(v) mv from u group by g) u2 on u2.g = t.g{W()}", 6 => $"delete t {o1} from t join (select distinct s from u) u2 on u2.s = t.s{W()}",
        7 => $"insert t (k, g, s, d, v) {(o2 == "" ? "" : "output 'i', inserted.k, inserted.v into @o ")}select k + 40, g, s, d, v from {P("u", "t", "vw")} t{W().Replace("t.c", "t.v")}", 8 => $"update t set {set} from t cross apply (select top (1) v uv from u where u.g = t.g order by v, k) a{W()}",
        9 => $"with t as (select *, row_number() over (partition by g order by k) n, count(*) over (partition by s) m from t0) update t set v = n * 10 + m where n {P("= 1", "> 1", "<= m")}".Replace("t0", "dbo.t"), 10 => $"with t as (select *, dense_rank() over (order by d, k) n from dbo.t) delete t where n {P("= 1", "> 2", "% 2 = 0")}",
        _ => $"merge t using (select g, min(k) k, max(v) v, max(s) s from u group by g) s on {P("s.g = t.g", "s.k = t.k", "s.s = t.s and s.g = t.g")} when matched {P("", "and t.v < 3")} then {P("update set v = s.v + 1", "update set s = s.s, d = t.v", "delete")} when not matched then insert (k, g, s, v) values (s.k + 60, s.g, s.s, s.v){(One(3) ? " when not matched by source and t.g is null then delete" : "")}",
    };
    int n = r.Next(0, 10), m = r.Next(1, 7);
    return "drop view if exists vw; drop table if exists t, u, h;\n" + $"create table t (k int not null, g int null, s varchar(10) null, d decimal(8, 2) null, v int not null, {computed}, {shape}); create table u (k int, g int, s varchar(10), d decimal(8, 2), v int); create table h (a varchar(2), k int, v int);\n" +
        $"insert u values {string.Join(", ", Enumerable.Range(1, m).Select(Row))};{(n == 0 ? "" : $" insert t (k, g, s, d, v) values {string.Join(", ", Enumerable.Range(1, n).Select(Row))};")}\n" +
        $"exec ('create view vw as {view.Replace("'", "''")}');{(trigger == "" ? "" : $" exec ('{trigger.Replace("'", "''")}');")}\n" +
        "declare @o table (a varchar(2), b int, c int); declare @r varchar(20);\n" + $"begin try {write}; set @r = @@rowcount; end try begin catch set @r = concat('Msg ', error_number()); end catch;\n" +
        $"select concat('{seed}: ', @r, ' | ', (select string_agg(concat(a, ',', b, ',', c), ' ') within group (order by a, b, c) from @o), ' | ', (select string_agg(concat(a, ',', k, ',', v), ' ') within group (order by a, k, v) from h), ' | ', (select string_agg(concat(k, ',', isnull(cast(g as varchar), '~'), ',', isnull(s, '~'), ',', isnull(cast(d as varchar), '~'), ',', v, ',', isnull(cast(c as varchar), '~')), ' ') within group (order by k, g, v, s, d) from t))";
}
string Batch(int seed)
{
    if (args[0][0] == 'x') return Rich(seed);
    var r = new Random(seed); string shape, rows, src; bool outputs;
    var write = args[0][0] == 'm' ? Merge(r, out shape, out rows, out src, out outputs) : Dml(r, out shape, out rows, out src, out outputs);
    if (args[0][0] == 'd') write = System.Text.RegularExpressions.Regex.Replace(write, @"output deleted\.k(, (deleted|inserted)\.[gv])?", "");
    return $"drop table if exists t, s; create table t (k int not null, g int not null, v int not null, {shape}); create table s (k int, g int, w int); insert s values {src}; exec ('create or alter function rf (@g int) returns int {(seed % 2 == 0 ? "" : "with inline = off ")}as begin return (select isnull(sum(v), 0) from dbo.t where g <> @g) end');{(rows == "" ? "" : $" insert t values {rows};")}\n" +
        $"declare @o table (a nvarchar(10), b int, c int, d int); declare @r varchar(20);\nbegin try {write.TrimEnd(';')}; set @r = @@rowcount; end try begin catch set @r = concat('Msg ', error_number()); end catch;\n" +
        $"select concat('{seed}: ', @r, ' | ', (select string_agg(concat(a, ',', b, ',', c, ',', d), ' ') within group (order by a, b, c, d) from @o), ' | ', (select string_agg(concat(k, ',', g, ',', v), ' ') within group (order by k, g, v) from t))";
}
using var reference = new Microsoft.Data.SqlClient.SqlConnection(Reference.Database()); reference.Open();
// The drops ahead of the batch that makes the tables, which compiles against those there.
string After(System.Data.Common.DbConnection to, int seed) { var batch = Batch(seed); using var cmd = to.CreateCommand(); cmd.CommandText = "drop view if exists vw; drop table if exists t, u, h, s"; cmd.ExecuteNonQuery(); return batch; }
string Theirs(int seed) { try { var batch = After(reference, seed); using var cmd = reference.CreateCommand(); cmd.CommandText = batch; return (cmd.ExecuteScalar() as string)?.TrimEnd(); } catch (Microsoft.Data.SqlClient.SqlException) { return null; } }
int same = 0, missing = 0, refused = 0; var bad = new List<string>();
using var c = new Simulation().CreateDbConnection(); c.Open();
for (var i = from; i < from + count; i++)
{
    string mine; try { var batch = After(c, i); using var cmd = c.CreateCommand(); cmd.CommandText = batch; mine = ((string)cmd.ExecuteScalar()!).TrimEnd(); } catch (Exception e) { mine = i + ": threw " + e.GetType().Name + " " + ((e as SimulatedSqlException)?.Number) + " " + e.Message.Split('\n')[0] + (e is SimulatedSqlException ? "" : " @ " + string.Join(" < ", (e.StackTrace ?? "").Split('\n').Take(5).Select(l => l.Trim().Split(" in ")[0].Split('(')[0].Split('.').Last() + ":" + l.Split("line ").Last().Trim()))); }
    if (Theirs(i) is not { } theirs) { missing++; if (!mine.Contains("threw")) bad.Add($"real gave no answer; here {mine}\n{Batch(i)}"); continue; }
    if (theirs.Contains(": Msg")) refused++;
    if (mine == theirs) same++; else bad.Add($"here {mine}\n  real {theirs}\n{Batch(i)}");
}
Console.WriteLine($"{same} the same ({refused} refused by real), {missing} real couldn't compile, {bad.Count} differ");
var show = args.Length > 3 ? int.Parse(args[3]) : 6; var crash = bad.Where(b => b.Contains("threw") && !b.Contains("SimulatedSqlException")).ToList();
foreach (var g in crash.GroupBy(b => b.Split('\n')[0].Split(": threw ")[1])) Console.WriteLine($"CRASH x{g.Count()} {g.Key}\n   {g.OrderBy(b => b.Length).First().Split('\n').First(l => l.StartsWith("begin try"))}");
foreach (var b in bad.Except(crash).OrderBy(b => b.Length).Take(show)) Console.WriteLine("\n" + string.Join('\n', b.Split('\n').Where(l => !l.StartsWith("select concat") && !l.StartsWith("declare") && !l.StartsWith("drop view"))));
