#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// temporal.cs <first seed> <count> <show>: random writes to system-versioned tables, then FOR SYSTEM_TIME reads, compared with real by each version's place in time rather than its clock
using Microsoft.Data.SqlClient; using SqlServerSimulator; using System.Globalization; using System.Text;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
await using var listener = await new Simulation().ListenLocalAsync(0, default);
using var sim = new SqlConnection($"Server=127.0.0.1,{listener.Port};User Id=sa;Password=x;TrustServerCertificate=true;Encrypt=false;Pooling=false");
using var real = new SqlConnection(Reference.Database());
sim.Open(); real.Open();
// Tables a stopped run left behind.
const string Clear = "declare @s nvarchar(max) = ''; select @s += 'alter table [' + name + '] set (system_versioning = off); ' from sys.tables where name like 'tt[0-9]%' and temporal_type = 2; exec(@s); set @s = ''; select @s += 'drop table [' + name + ']; ' from sys.tables where name like 'tt[0-9]%' or name like 'MSSQL_TemporalHistoryFor%'; exec(@s)";
_ = Ask(real, Clear); var from = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]); var groups = new Dictionary<string, (int N, string First)>(); var differ = 0; var reads = 0;
for (var seed = from; seed < from + count; seed++)
{
    var r = new Random(seed); string Pick(params string[] a) => a[r.Next(a.Length)]; bool Chance(int n) => r.Next(n) == 0; var t = "tt" + seed; var script = new List<string>();
    var hidden = Chance(3) ? " hidden" : ""; var scale = "(7)"; var named = Chance(2);
    script.Add($"create table {t} (id int not null {(Chance(4) ? "identity " : "")}primary key, a int{Pick("", " default 5", " not null default 7")}, b varchar(20), c as a * 2, f datetime2{scale} generated always as row start{hidden} not null, u datetime2{scale} generated always as row end{hidden} not null, period for system_time (f, u)) with (system_versioning = on{(named ? $" (history_table = dbo.{t}h)" : "")})");
    script.Add("create table #m (n int identity, at datetime2(7))"); var identity = script[0].Contains("identity primary");
    var marks = 0; var depth = 0;
    void Mark() { script.Add("waitfor delay '00:00:00.020'; insert #m select sysutcdatetime(); waitfor delay '00:00:00.020'"); marks++; }
    string Write() => r.Next(12) switch
    {
        0 or 1 or 2 => identity ? $"insert {t} (a, b) values ({r.Next(9)}, '{Pick("x", "y", "")}')" : $"insert {t} (id, a, b) values ({r.Next(6)}, {r.Next(9)}, '{Pick("x", "y", "")}')", 3 or 4 => $"update {t} set a = a + {r.Next(2)} where id {Pick("=", ">", "<=")} {r.Next(6)}", 5 => $"update {t} set b = b where id = {r.Next(6)}", 6 => $"delete {t} where id = {r.Next(6)}",
        7 => identity ? $"insert {t} (a) select a from {t} where id < 3" : $"insert {t} (id, a) select id + 10, a from {t} where id < 3 and not exists (select 1 from {t} z where z.id = {t}.id + 10)", 8 => $"merge {t} using (values (1, 'm'), (7, 'n')) s (id, b) on {t}.id = s.id when matched then update set b = s.b{(identity ? "" : " when not matched then insert (id, b) values (s.id, s.b)")} when not matched by source and {t}.a > 6 then delete;", 9 => $"update {t} set a = 1, b = 'z' output deleted.a, inserted.a where a = {r.Next(9)}", 10 => $"delete top (1) {t} where a > {r.Next(9)}", _ => $"update {t} set a = null where id = {r.Next(6)}",
    };
    for (var i = 0; i < 6 + r.Next(10); i++)
    {
        if (depth == 0 && Chance(3)) Mark();
        if (depth == 0 && Chance(6)) { script.Add("begin tran"); depth = 1; } else if (depth == 1 && Chance(3)) { script.Add(Chance(3) ? "rollback" : "commit"); script.Add("waitfor delay '00:00:00.010'"); depth = 0; }
        if (depth == 1 && Chance(8)) script.Add("save tran s"); else if (depth == 1 && Chance(10)) script.Add("if @@trancount > 0 begin try rollback tran s end try begin catch end catch");
        if (depth == 0 && Chance(16)) script.Add($"alter table {t} set (system_versioning = off); alter table {t} set (system_versioning = on (history_table = dbo.{t}h))"); if (depth == 0 && Chance(14)) script.Add($"alter table {t} add d{i} int {Pick("null", "not null default 3")}");
        // A version shorter than a tick of real's clock is invisible there.
        script.Add(Write()); if (depth == 0) script.Add("waitfor delay '00:00:00.010'");
    }
    if (depth == 1) script.Add("commit"); Mark();
    string When() => $"(select at from #m where n = {1 + r.Next(marks)})";
    for (var i = 0; i < 6; i++)
    {
        var (p, q) = (1 + r.Next(marks), 1 + r.Next(marks)); if (p > q) (p, q) = (q, p);
        var span = r.Next(6) switch { 0 => "all", 1 => "as of @p", 2 => "from @p to @q", 3 => "between @p and @q", 4 => "contained in (@p, @q)", _ => "" };
        var cols = Pick("x.id, x.a, x.b, x.c", "x.id, x.a, x.c", "x.id, count(*) n, max(x.a) m", "x.id, x.a, case when x.u > '9999' then 'open' else 'shut' end s, (select count(*) from #m where at < x.f) f, (select count(*) from #m where at < x.u and x.u < '9999') u", "x.id, x.a, lag(x.a) over (partition by x.id order by x.f) p");
        var src = Chance(4) ? $"{t} for system_time {(span == "" ? "all" : span)} x join {t} y on y.id = x.id" : $"{t} {(span == "" ? "" : "for system_time " + span)} x"; var order = cols.Contains("count(*) n") ? " group by x.id order by x.id" : cols.Contains("over") ? " order by 1, 2, 3" : " order by 1, 2, 3";
        script.Add($"declare @p datetime2(7) = (select at from #m where n = {p}), @q datetime2(7) = (select at from #m where n = {q}); select {cols} from {src}{(Chance(3) ? " where x.a > 2" : "")}{order}");
    }
    script.Add($"select count(*) from {(named ? t + "h" : "(select 0 z) q")}");
    List<string> Play(SqlConnection c) { var o = new List<string>(); foreach (var s in script) o.Add(Ask(c, s)); return o; }
    var a = Task.Run(() => Play(real)); var b = Task.Run(() => Play(sim)); Task.WaitAll(a, b); reads += 6;
    foreach (var c in new[] { real, sim }) _ = Ask(c, $"if @@trancount > 0 rollback; begin try alter table {t} set (system_versioning = off) end try begin catch end catch; declare @h sysname = (select name from sys.tables where name = '{t}h' or name like 'MSSQL_TemporalHistoryFor_%' and object_id not in (select history_table_id from sys.tables where history_table_id is not null)); drop table if exists {t}; if @h is not null exec('drop table [' + @h + ']'); drop table if exists #m");
    for (var i = 0; i < script.Count; i++)
    {
        if (a.Result[i] == b.Result[i]) continue; differ++;
        var key = $"{string.Join(' ', script[i].Replace(t, "t").Split(' ').Take(3))} | {(a.Result[i].StartsWith('!') ? a.Result[i].Split(' ')[0] : "rows")} / {(b.Result[i].StartsWith('!') ? b.Result[i].Split(' ')[0] : "rows")}"; var first = $"seed {seed} step {i}\n        {string.Join("\n        ", script.Take(i + 1).Where((s, k) => k == i || !s.StartsWith("declare")))}\n      real {a.Result[i]}\n      sim  {b.Result[i]}";
        if (!groups.TryGetValue(key, out var g) || first.Length < g.First.Length) groups[key] = (g.N + 1, first); else groups[key] = (g.N + 1, g.First); break;
    }
}
foreach (var (k, g) in groups.OrderByDescending(z => z.Value.N).Take(show)) Console.WriteLine($"{g.N,4} {k}\n      {g.First}"); _ = Ask(real, Clear); Console.WriteLine($"played {count}, reads {reads}, differ {differ}, {groups.Count} groups");
static string Ask(SqlConnection c, string q)
{
    try { using var k = c.CreateCommand(); k.CommandText = q; k.CommandTimeout = 15; using var d = k.ExecuteReader(); var l = new StringBuilder(); do { while (d.Read()) { for (var i = 0; i < d.FieldCount; i++) _ = l.Append(d.IsDBNull(i) ? "~" : d.GetValue(i)).Append(','); _ = l.Append('|'); } } while (d.NextResult()); return l + " " + d.RecordsAffected; }
    catch (SqlException e) { if (c.State != System.Data.ConnectionState.Open) c.Open(); return $"!{e.Number}"; }
}
