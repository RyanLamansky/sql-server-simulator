#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// scripts-wide.cs <first seed> <seeds> [show] [seconds to shrink]: as scripts.cs, with cascades, views, sequences, positioned writes and commands with parameters
using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var first = int.Parse(args[0]); var seeds = int.Parse(args[1]); var show = args.Length > 2 ? int.Parse(args[2]) : -1; var seconds = args.Length > 3 ? int.Parse(args[3]) : 60;
var cs = Reference.Database();
await using var listener = await new Simulation().ListenLocalAsync(0, default); var simulated = $"Server=127.0.0.1,{listener.Port};User Id=sa;Password=x;TrustServerCertificate=true;Encrypt=false;Pooling=false";
var gate = new object(); var kinds = new Dictionary<string, int>(); var found = new List<(string Kind, int Seed, List<List<Node>> Batches)>(); var ran = 0;
if (show >= 0)
{
    var b = new Gen(show).Script(); Console.WriteLine(Text(b)); var (x, y) = Both(b); Console.WriteLine("real\n  " + string.Join("\n  ", x) + "\nsim\n  " + string.Join("\n  ", y)); return;
}
Parallel.For(first, first + seeds, new ParallelOptions { MaxDegreeOfParallelism = 3 }, seed =>
{
    var batches = new Gen(seed).Script();
    var (a, b) = Both(batches);
    lock (gate)
    {
        ran++;
        if (Kind(a, b) is not { } kind) return;
        kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
        if (kinds[kind] <= 2) found.Add((kind, seed, batches));
    }
});
var limit = DateTime.UtcNow.AddSeconds(seconds);
Parallel.ForEach(found, new ParallelOptions { MaxDegreeOfParallelism = 3 }, f =>
{
    var now = f.Batches; var want = f.Kind;
    for (var again = true; again && DateTime.UtcNow < limit;)
    {
        again = false;
        foreach (var next in Smaller(now))
        {
            if (DateTime.UtcNow > limit) break;
            var (a, b) = Both(next);
            if (Kind(a, b) == want) { now = next; again = true; break; }
        }
    }
    var (x, y) = Both(now);
    var at = 0; while (at < x.Count && at < y.Count && x[at] == y[at]) at++;
    lock (gate) Console.WriteLine($"--- seed {f.Seed} [{f.Kind}]\n{Text(now)}\n  real: {string.Join(" ; ", x.Skip(Math.Max(0, at - 1)).Take(6))}\n  sim:  {string.Join(" ; ", y.Skip(Math.Max(0, at - 1)).Take(6))}");
});
Console.WriteLine($"ran {ran}, differ {kinds.Values.Sum()}");
foreach (var (k, n) in kinds.OrderByDescending(k => k.Value).Take(25)) Console.WriteLine($"  {n,5} {k}");

static string Text(List<List<Node>> batches) => string.Join("\ngo\n", batches.Select(b => Node.Render(b).Replace('\u0001', '¦')));
// The first line that differs, by its kind on each side.
static string? Kind(List<string> a, List<string> b)
{
    for (var i = 0; i < Math.Max(a.Count, b.Count); i++)
    {
        var x = i < a.Count ? a[i] : "end"; var y = i < b.Count ? b[i] : "end";
        if (x != y) return Short(x) + " / " + Short(y);
    }
    return null;
    static string Short(string s) => s.StartsWith("row") ? "row " + s.Split('|')[0].Split(' ').ElementAtOrDefault(1) : s.StartsWith("msg") ? string.Join(" ", s.Split(' ').Take(2)) : s.Split(' ')[0];
}
(List<string>, List<string>) Both(List<List<Node>> batches)
{
    using var real = new SqlConnection(cs) { FireInfoMessageEventOnUserErrors = true };
    using var sim = new SqlConnection(simulated) { FireInfoMessageEventOnUserErrors = true };
    var a = new List<string>(); var b = new List<string>();
    real.InfoMessage += (_, e) => { foreach (SqlError x in e.Errors) a.Add($"msg {x.Number} {x.Class} {x.State} line {x.LineNumber} {x.Procedure}: {x.Message}"); };
    sim.InfoMessage += (_, e) => { foreach (SqlError x in e.Errors) b.Add($"msg {x.Number} {x.Class} {x.State} line {x.LineNumber} {x.Procedure}: {x.Message}"); };
    real.Open(); sim.Open();
    var own = Guid.NewGuid().ToString("N")[..10];
    foreach (var s in Gen.Setup) { Run(real, s.Replace("§", own), a); Run(sim, s.Replace("§", own), b); }
    foreach (var batch in batches.Select(x => Node.Render(x)).Append(Gen.Dump).Append("if @@trancount > 0 rollback").Append(Gen.Dump)) { a.Add("batch"); b.Add("batch"); Run(real, batch.Replace("§", own), a); Run(sim, batch.Replace("§", own), b); }
    foreach (var s in Gen.Teardown) { Run(real, s.Replace("§", own), []); Run(sim, s.Replace("§", own), []); }
    a = [.. a.Select(l => l.Replace(own, "").Replace("scratch", "simulated"))]; b = [.. b.Select(l => l.Replace(own, ""))];
    return (Clean(a), Clean(b));
}
static List<string> Clean(List<string> lines) => [.. lines.Select(l => Regex.Replace(l, @"\b(PK|UQ|CK|DF)__zz_ft\w+", "$1")).Select(l => Regex.Replace(l, @"dbo\.#[0-9A-F]{8}\b", "dbo.#tv").Replace("table \"dbo.#t", "table \"#t")).Select(l => Regex.Replace(Regex.Replace(Regex.Replace(l, @"#p_{5,}[0-9A-F]+", "#p"), @"\b(PK|UQ|CK|DF)__\w*#[\w#]+", "$1"), @"(#\w+?)_{8,}[0-9A-F]+", "$1"))];
static void Run(DbConnection c, string sql, List<string> log)
{
    try
    {
        using var k = c.CreateCommand(); k.CommandText = sql; k.CommandTimeout = 10;
        List<SqlParameter> outs = [];
        if (sql[0] == '\u0001')
        {
            var parts = sql[2..].Split('\u0001'); k.CommandText = parts[0]; if (sql[1] == 'p') k.CommandType = System.Data.CommandType.StoredProcedure;
            foreach (var p in parts[1..])
            {
                var f = p.Split('=', 3); // name=direction=value
                object? v = f[2] == "~" ? DBNull.Value : f[2] == "" ? null : f[2][0] == '\'' ? f[2][1..] : int.Parse(f[2]);
                var q = new SqlParameter(f[0], v) { Direction = f[1] switch { "o" => System.Data.ParameterDirection.Output, "io" => System.Data.ParameterDirection.InputOutput, "r" => System.Data.ParameterDirection.ReturnValue, _ => System.Data.ParameterDirection.Input } };
                if (v is not string) q.SqlDbType = System.Data.SqlDbType.Int; else q.Size = 20;
                k.Parameters.Add(q); if (f[1] != "i") outs.Add(q);
            }
        }
        using var r = k.ExecuteReader();
        do
        {
            if (r.FieldCount == 0) continue;
            log.Add("result " + r.FieldCount);
            while (r.Read()) log.Add("row " + string.Join("|", Enumerable.Range(0, r.FieldCount).Select(i => r.IsDBNull(i) ? "~" : Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture))));
        }
        while (r.NextResult());
        log.Add("affected " + r.RecordsAffected);
        r.Close();
        foreach (var q in outs) log.Add($"out {q.ParameterName} {(q.Value is DBNull ? "~" : q.Value ?? "null")} {q.Value?.GetType().Name}");
    }
    catch (SqlException e) { foreach (SqlError x in e.Errors) log.Add($"err {x.Number} {x.Class} {x.State} line {x.LineNumber}: {x.Message}"); }
    catch (Exception e) { log.Add($"boom {e.GetType().Name} {e.Message.Split('\n')[0]}"); }
}
// Every script one step smaller: a statement gone, or a compound one for its body.
static IEnumerable<List<List<Node>>> Smaller(List<List<Node>> batches)
{
    if (batches.Count > 1)
        for (var b = 0; b < batches.Count; b++) yield return [.. batches.Where((_, i) => i != b)];
    for (var b = 0; b < batches.Count; b++)
        if (batches[b].Count > 1) foreach (var next in Lists([.. batches[b].Skip(1)])) yield return [.. batches.Select((x, i) => i == b ? [x[0], .. next] : x)];
    static IEnumerable<List<Node>> Lists(List<Node> list)
    {
        for (var size = list.Count / 2; size > 1; size /= 2)
            for (var i = 0; i + size <= list.Count; i += size) yield return [.. list.Take(i), .. list.Skip(i + size)];
        for (var i = 0; i < list.Count; i++)
        {
            yield return [.. list.Take(i), .. list.Skip(i + 1)];
            for (var k = 0; k < list[i].Bodies.Count; k++)
            {
                yield return [.. list.Take(i), .. list[i].Bodies[k], .. list.Skip(i + 1)];
                foreach (var body in Lists(list[i].Bodies[k])) if (body.Count > 0) yield return [.. list.Take(i), list[i].With(k, body), .. list.Skip(i + 1)];
            }
        }
    }
}

sealed class Node(string text, List<List<Node>> bodies, string[] seams)
{
    public readonly List<List<Node>> Bodies = bodies;
    public Node With(int k, List<Node> body) => new(text, [.. this.Bodies.Select((b, i) => i == k ? body : b)], seams);
    void Render(StringBuilder to)
    {
        _ = to.Append(text).Append('\n');
        for (var i = 0; i < this.Bodies.Count; i++) { foreach (var n in this.Bodies[i]) n.Render(to); _ = to.Append(seams[i]).Append('\n'); }
    }
    public static string Render(List<Node> nodes) { var b = new StringBuilder(); foreach (var n in nodes) n.Render(b); return b.ToString().TrimEnd('\n'); }
}

sealed class Gen(int seed)
{
    public static readonly string[] Setup =
    [
        "create table #t (id int not null primary key, n int null check (n < 100), s varchar(5) null, m tinyint not null default 1)",
        "create table #i (id int identity(1, 1) not null, t int null, w varchar(20) null)",
        "create table #u (k int null unique)",
        "insert #t (id, n, s) values (1, 10, 'a'), (2, 20, 'b'), (3, null, null); insert #i (t, w) values (1, 'x'); insert #u values (5)",
        "create proc #p @a int, @b int = 2 output as begin set nocount off; select @a a, @b b, @@trancount t; set @b = @a * 2; insert #i (t, w) values (@a, 'proc'); if @a = 3 return 7; if @a = 4 raiserror('from p', 16, 3); if @a = 5 select 1 / 0; if @a = 6 begin rollback; return 1 end; if @a = 7 begin tran; if @a = 8 begin; throw 50008, 'thrown', 4; end; insert #t (id, n) values (@a, @a); return @@error end",
        "create proc #q @a int as begin begin try if @a = 1 select 1 / 0; if @a = 2 exec #p 5; if @a = 3 throw 50003, 'q', 1; if @a = 4 raiserror('q', 16, 1); if @a = 5 select * from #nosuch; if @a = 6 insert #u values (5); if @a = 7 begin tran; insert #i (t, w) values (@a, 'q'); end try begin catch print concat('q caught ', error_number(), ' ', error_line(), ' ', isnull(error_procedure(), '-'), ' ', xact_state()); if @a < 4 throw; if @a = 4 rollback; if @a = 6 begin begin try throw end try begin catch print 'again'; throw end catch end end catch; select @@error e, @@trancount t end",
        "create proc #r @a int as begin select id, s from #t where id < 3 order by id; if @a = 1 select 1 / 0; if @a = 2 raiserror('r', 16, 1); if @a = 3 insert #u values (5); if @a = 4 return 4; if @a = 5 throw 50005, 'r', 1; select @a, 'r' end",
        "create table zz_ft§ (id int primary key, n int)",
        "create table zz_fp§ (id int constraint zz_pk§ primary key, name varchar(8) not null constraint zz_uq§ unique, n int null constraint zz_df§ default 5)",
        "create table zz_fc§ (id int identity(10, 5) constraint zz_pc§ primary key, pid int null constraint zz_fk§ references zz_fp§ (id) on delete cascade on update cascade, v int not null constraint zz_ck§ check (v <> 13), dbl as v * 2, d datetime2(0) null)",
        "create table zz_fs§ (id int not null, k int not null, val decimal(6, 2) null, constraint zz_ps§ primary key (id, k), constraint zz_f2§ foreign key (id) references zz_fp§ (id) on delete set null)".Replace("on delete set null", "on delete no action"),
        "create view zz_vf§ as select id, name, n from zz_fp§ where n < 50 with check option",
        "create view zz_vj§ as select p.id, p.name, c.v, c.id cid from zz_fp§ p join zz_fc§ c on c.pid = p.id",
        "create view zz_vi§ as select id, name from zz_fp§",
        "create trigger zz_ti§ on zz_vi§ instead of insert, update as begin set nocount on; if exists (select 1 from deleted) update p set name = left(i.name + 'u', 8) from zz_fp§ p join inserted i on i.id = p.id; else insert zz_fp§ (id, name) select id, name from inserted; end",
        "create trigger zz_tc§ on zz_fc§ after insert, update, delete as begin insert #i (t, w) select (select count(*) from inserted) * 10 + (select count(*) from deleted), 'c' + case when update(v) then 'v' else '-' end; if exists (select 1 from inserted where v = 7) begin raiserror('seven', 16, 1); rollback end end",
        "create sequence zz_sq§ as int start with 3 increment by 2",
        "insert zz_fp§ (id, name, n) values (1, 'one', 10), (2, 'two', 20), (3, 'three', null); insert zz_fc§ (pid, v) values (1, 1), (1, 2), (2, 3), (null, 4); insert zz_fs§ values (3, 1, 1.5), (3, 2, null)",
        "create proc #n @a int as begin select @a a into #tmp; insert #tmp values (@a + 1); exec #c @a; select count(*) c from #tmp; if @a = 2 begin create table #t (z int); insert #t values (99); select * from #t end end",
        "create proc #c @a int as begin update #tmp set a = a * 10; select a from #tmp order by a; if @a = 3 drop table #tmp; if @a = 4 select 1 / 0; if @a = 5 begin; throw 50020, 'child', 1; end end",
        "create proc #w @id int, @v int, @new int = null output as begin begin try begin tran; insert zz_fc§ (pid, v) values (@id, @v); set @new = scope_identity(); commit; end try begin catch if xact_state() <> 0 rollback; declare @m nvarchar(200) = error_message(); raiserror(@m, 16, 1); return -1 end catch end",
        "create function zz_fn§(@a int, @b int = 2) returns int as begin declare @x int = 3; declare @t table (k int primary key); if @a = 1 set @x = 1 / (@a - 1); if @a = 2 insert @t values (1), (@a - 1); if @a = 3 return 1 / (@a - 3); if @a = 4 return null; if @a = 5 exec @x = zz_fn§ 1; if @a = 6 set @x = dbo.zz_fn§(1, default); if @a = 7 select @x = count(*) from @t; if @a = 8 select @x = 'x'; if @a = 9 return 2147483647 + @b; while @a > 10 begin set @a -= 1; set @x += 1 end; return @x + @b end",
        "create function zz_fz§(@a varchar(5)) returns varchar(6) as begin return @a + '!' end",
        "create trigger zz_tr§ on zz_ft§ after insert, update as begin declare @k int = (select max(n) from inserted); print concat('trigger ', @@rowcount, ' ', @@nestlevel, ' ', @@trancount, ' ', @k); insert #i (t, w) select id, 'trg' from inserted; if @k = 1 select 1 / 0; if @k = 2 rollback; if @k = 3 raiserror('trg', 16, 1); if @k = 4 begin begin try select 1 / 0 end try begin catch print 'trigger caught' end catch end; if @k = 5 begin begin try select 1 / 0 end try begin catch throw end catch end; if @k = 6 return; if @k = 7 throw 50007, 'trg', 1; if @k = 8 begin set xact_abort off; begin try insert #u values (5) end try begin catch print concat('trigger caught ', xact_state()) end catch end; if @k = 9 begin tran; if @k = 10 save tran sv; select @k k, @@error e end",
    ];
    public static readonly string[] Teardown = ["if @@trancount > 0 rollback", "drop view zz_vf§, zz_vj§, zz_vi§", "drop table zz_ft§, zz_fs§, zz_fc§, zz_fp§", "drop sequence zz_sq§", "drop function zz_fn§, zz_fz§"];
    public const string Dump = "select * from zz_fp§ order by id; select id, pid, v, dbl from zz_fc§ order by id; select * from zz_fs§ order by id, k; select ident_current('zz_fc§') ic; select * from zz_ft§ order by id; select * from #t order by id; select id - id z, t, w from #i order by id; select * from #u order by k; select @@trancount tc, xact_state() xs, @@options & 16384 xa, @@options & 2 im, @@options & 512 nc";
    readonly Random r = new(seed);
    bool P(int p) => this.r.Next(100) < p;
    T Pick<T>(params T[] of) => of[this.r.Next(of.Length)];
    static Node N(string text) => new(text, [], []);

    public List<List<Node>> Script()
    {
        var batches = new List<List<Node>>();
        var count = this.r.Next(1, 4);
        for (var b = 0; b < count; b++)
        {
            if (P(25)) { batches.Add([N(this.Call())]); continue; }
            List<Node> batch = [N("declare @i int = 0, @j int, @s varchar(20) = 'q', @x decimal(5, 2) = 1.5\ndeclare @tv table (a int, b varchar(20))")];
            if (P(20)) batch.Add(N(this.Option()));
            batch.AddRange(this.Block(this.r.Next(3, 9), 0, false));
            batches.Add(batch);
        }
        return batches;
    }

    string Call()
    {
        string V() => P(12) ? "~" : P(6) ? "" : P(8) ? "'x" : this.r.Next(1, 12).ToString();
        const string S = "\u0001";
        return this.r.Next(8) switch
        {
            0 or 1 => $"{S}p{Pick("#p", "#p", "dbo.#p", "[#p]")}{S}@a=i={V()}{(P(60) ? $"{S}@b={Pick("io", "o", "i")}={V()}" : "")}{(P(60) ? $"{S}@r=r=0" : "")}{(P(12) ? $"{S}@c=i=1" : "")}{(P(6) ? $"{S}@d=i=1" : "")}",
            2 => $"{S}p#q{S}@a=i={V()}{(P(60) ? $"{S}@r=r=0" : "")}",
            3 => $"{S}p#r{S}@a=i={V()}{(P(60) ? $"{S}@r=r=0" : "")}",
            4 => $"{S}pzz_fn§{S}@a=i={V()}{(P(50) ? $"{S}@b=i={V()}" : "")}{(P(80) ? $"{S}@r=r=0" : "")}",
            5 => $"{S}p{Pick("dbo.zz_fz§", "zz_fz§", "nosuch", "#nosuch", "zz_ft§")}{S}@a=i='abcdefg{(P(80) ? $"{S}@r=r=0" : "")}",
            _ => $"{S}t{Node.Render(this.Block(this.r.Next(1, 5), 1, false)).Replace("@tv (a, b)", "#i (t, w)").Replace("select a, b from @tv", "select t, w from #i").Replace("insert @tv", "insert #i (t, w)").Replace("order by a, b", "order by id").Replace("@x", "1.5").Replace("set 1.5", "set @i")}{S}@i={Pick("i", "io")}={V()}{S}@j={Pick("i", "io")}={V()}{S}@s={Pick("i", "io")}='q",
        };
    }

    string Option() => Pick("set xact_abort on", "set xact_abort on", "set xact_abort off", "set nocount on", "set nocount off", "set implicit_transactions on", "set implicit_transactions off", "set rowcount 2", "set rowcount 0", "set ansi_warnings off", "set ansi_warnings on", "set arithabort off", "set arithabort on");

    List<Node> Block(int n, int depth, bool loop)
    {
        var list = new List<Node>();
        for (var i = 0; i < n; i++)
        {
            list.Add(this.Statement(depth, loop));
            if (P(35)) list.Add(N(Pick("select 'after' w, @@rowcount r, @@error e, @@trancount t, xact_state() x", "select @@rowcount r", "select @@error e, @i i, @j j, @s s, @x x", "print concat('at ', @i, ' ', @@trancount, ' ', @@rowcount)", "select @@identity a, scope_identity() b")));
        }
        return list;
    }

    string Int(int d = 1)
    {
        if (d > 0 && P(25)) return Pick($"{this.Int(d - 1)} + {this.Int(d - 1)}", $"{this.Int(d - 1)} * {this.Int(d - 1)}", $"{this.Int(d - 1)} / {this.Int(d - 1)}", $"isnull({this.Int(d - 1)}, 7)", $"(select max(n) from #t where id > {this.r.Next(0, 5)})", "(select count(*) from #i)", $"convert(int, {this.Str()})", $"(select n from #t where id = {this.r.Next(1, 5)})", "@@rowcount", "len(@s)", $"case when {this.Cond()} then {this.Int(d - 1)} else {this.Int(d - 1)} end");
        return P(45) ? Pick("@i", "@i", "@j") : P(6) ? "null" : P(4) ? "2147483647" : this.r.Next(0, 9).ToString();
    }

    string Str() => Pick("'a'", "'bc'", "'12'", "@s", "'toolong'", "null", "''", "cast(@i as varchar(5))", "@s + 'z'");
    string Cond() => Pick($"@i < {this.r.Next(0, 6)}", "@j is null", $"{this.Int(0)} = {this.Int(0)}", "@@trancount > 0", "@@trancount = 0", "xact_state() = -1", "@@error <> 0", "@@rowcount > 0", "exists (select 1 from #t where n > 15)", $"@s = {this.Str()}", "not exists (select 1 from #u)", "object_id('tempdb..#z') is not null");

    string Dml() => this.r.Next(16) switch
    {
        0 => $"insert #t (id, n, s) values ({this.Int()}, {this.Int()}, {this.Str()})",
        1 => $"insert #t (id, n) values ({this.r.Next(4, 12)}, {this.Int(0)}), ({this.r.Next(4, 12)}, {this.r.Next(90, 110)})",
        2 => $"insert #i (t, w) values ({this.Int()}, {this.Str()})",
        3 => $"insert #u values ({this.Int()})",
        4 => $"update #t set n = n {Pick("+", "*", "/", "-")} {this.Int()} where id {Pick("=", ">", "<")} {this.r.Next(0, 5)}",
        5 => $"update #t set s = {this.Str()}, m = {Pick("1", "255", "256", "@i", "-1", "null", "m + 1")} where id <= {this.r.Next(0, 4)}",
        6 => $"delete #t where id = {this.Int()}",
        7 => $"delete #i where t is null or t > {this.Int(0)}",
        8 => $"insert #i (t, w) select id, s from #t where n {Pick("<", ">", "is null or n <>")} {this.r.Next(0, 30)}",
        9 => $"insert @tv (a, b) values ({this.Int()}, {this.Str()})",
        10 => $"insert @tv (a, b) select id, s from #t; select a, b from @tv order by a, b",
        11 => $"update #t set @j = n, n = isnull(n, 0) + 1 where id = {this.r.Next(1, 5)}",
        12 => $"insert #t (id, n, s) output inserted.id, inserted.s values ({this.r.Next(1, 12)}, {this.Int(0)}, {this.Str()})",
        13 => $"delete #i output deleted.t where id = (select min(id) from #i)",
        14 => $"merge #t t using (select {this.Int(0)} k) s on t.id = s.k when matched then update set n = {this.Int(0)} when not matched then insert (id, n) values (s.k, {this.Int(0)});",
        _ => $"truncate table #u",
    };

    string Id() => this.r.Next(0, 7).ToString();
    string Nm() => Pick("'one'", "'two'", "'new'", "'x' + @s", "'n' + cast(@i as varchar(5))", "null", "'waytoolongname'", "'z'");
    string V() => Pick("1", "7", "13", "@i", "@j", "5", "null", "@i + 4", "2147483647");
    string Wide() => this.r.Next(38) switch
    {
        0 => $"insert zz_fp§ (id, name, n) values ({this.Id()}, {this.Nm()}, {this.Int(0)})",
        1 => $"insert zz_fp§ (id, name) values ({this.Id()}, {this.Nm()})",
        2 or 3 => $"insert zz_fc§ (pid, v) values ({Pick(this.Id(), "null", "@i")}, {this.V()})",
        4 => $"insert zz_fc§ (pid, v) output inserted.id, inserted.dbl into @tv (a, b) values ({this.Id()}, {this.V()}); select * from @tv order by a, b",
        5 => $"delete zz_fp§ where id {Pick("=", ">", "<=")} {this.Id()}",
        6 => $"update zz_fp§ set id = id {Pick("+ 10", "+ 1", "* 2")} where id {Pick("=", ">=", "<")} {this.Id()}",
        7 => $"update zz_fc§ set v = {this.V()} where pid {Pick("=", ">", "is null or pid <>")} {this.Id()}",
        8 => $"insert zz_vf§ values ({this.Id()}, {this.Nm()}, {Pick("10", "60", "null", "@i")})",
        9 => $"update zz_vf§ set n = {Pick("n + 30", "49", "50", "null")} where id < {this.Id()}",
        10 => $"update zz_vj§ set {Pick("v = v + 1", "name = 'vj'", "v = 7", "v = 1, name = 'q'")} where id = {this.Id()}",
        11 => $"insert zz_vi§ values ({this.Id()}, {this.Nm()})",
        12 => $"update zz_vi§ set name = {this.Nm()} where id <= {this.Id()}",
        13 => $"delete zz_vf§ where id = {this.Id()}",
        14 => "declare @sq int = next value for zz_sq§; select @sq q".Replace("@sq", $"@sq{++this.marks}"),
        15 => "select next value for zz_sq§ over (order by id) q, id from zz_fp§ order by id",
        16 => $"insert zz_fs§ values ({this.Id()}, next value for zz_sq§, {Pick("1.234", "9999.99", "10000", "@x", "null")})",
        17 => $"set identity_insert zz_fc§ {Pick("on", "off")}",
        18 => $"insert zz_fc§ (id, pid, v) values ({this.r.Next(1, 40)}, {this.Id()}, {this.V()})",
        19 => $"exec #n {this.r.Next(1, 7)}",
        20 or 21 => $"exec {(P(40) ? "@j = " : "")}#w {this.Id()}, {this.V().Replace("@i + 4", "6")}{(P(50) ? ", @i output" : "")}",
        22 => $"merge zz_fp§ p using (values ({this.Id()}, {this.Nm()}), ({this.Id()}, 'm')) s (id, name) on s.id = p.id when matched {Pick("", "and p.n is null ")}then {Pick("update set name = s.name", "delete", "update set n = 1")} when not matched then insert (id, name) values (s.id, s.name) {Pick("", "when not matched by source and p.id > 2 then delete ")}output $action, inserted.id, deleted.id;",
        23 => $"update top (1) zz_fc§ set v = v - 1 output deleted.v, inserted.v",
        24 => $"delete zz_fs§ where val is null or val > {this.Int(0)}",
        25 => "select p.id, c.v, s.k from zz_fp§ p left join zz_fc§ c on c.pid = p.id full join zz_fs§ s on s.id = p.id order by 1, 2, 3",
        26 => $"select id, name into #n{++this.marks} from zz_vf§; select @@rowcount r, count(*) c from #n{this.marks}",
        27 => "alter table zz_fc§ nocheck constraint zz_ck§",
        28 => "alter table zz_fc§ with check check constraint zz_ck§",
        29 => $";{Pick("disable", "enable")} trigger zz_tc§ on zz_fc§",
        30 => $"declare cu{++this.marks} cursor local for select id, v from zz_fc§ order by id for update of v; open cu{this.marks}; fetch cu{this.marks} into @i, @j; if @@fetch_status = 0 {Pick($"update zz_fc§ set v = v + 100 where current of cu{this.marks}", $"delete zz_fc§ where current of cu{this.marks}")}; fetch cu{this.marks} into @i, @j; select @@fetch_status f, @i i, @j j; close cu{this.marks}; deallocate cu{this.marks}",
        31 => $";with q as (select *, row_number() over (order by id) rn from zz_fc§) {Pick("delete q where rn = 1", "update q set v = rn where rn > 1", "select id, rn from q where rn < 3 order by id")}",
        32 => "select name, n from zz_fp§ order by id for json path",
        33 => "select @i = count(*), @j = max(v) from zz_vj§",
        34 => $"insert zz_fs§ (id, k, val) select id, {this.r.Next(1, 4)}, n from zz_fp§ where id > {this.Id()}",
        35 => $"alter table zz_fp§ add x{++this.marks} int {Pick("null", "not null default 3", "not null")}",
        36 => $"insert zz_fc§ (pid, v) select id, {Pick("n", "id", "7 + id")} from zz_fp§",
        _ => $"truncate table {Pick("zz_fs§", "zz_fc§", "zz_fp§")}",
    };

    int inCatch, marks;
    string Simple(int depth) => this.inCatch > 0 && P(12) ? ";throw" : P(22) ? this.r.Next(8) switch
    {
        0 or 1 => $"insert zz_ft§ (id, n) values ({this.r.Next(1, 9)}, {this.r.Next(0, 12)})",
        2 => $"update zz_ft§ set n = {this.r.Next(0, 12)} where id > {this.r.Next(0, 5)}",
        3 => $"merge zz_ft§ t using (select {this.r.Next(1, 5)} k) s on t.id = s.k when matched then update set n = {this.r.Next(0, 12)} when not matched then insert (id, n) values (s.k, {this.r.Next(0, 12)});",
        4 => $"exec {(P(30) ? "@j = " : "")}#q {this.r.Next(1, 9)}",
        5 => $"insert #i (t, w) exec #r {this.r.Next(0, 7)}",
        6 => Pick("insert #i (t, w) exec ('select id, s from #t; select 1 / 0')", "insert #i (t, w) exec ('select 1')", "insert @tv exec ('select id, s from #t where id < 3')", "insert #i (t, w) exec ('select 1, ''x''; throw 50009, ''ie'', 1')"),
        _ => Pick("raiserror('bad %d', 16, 1, 'x')", "raiserror('bad %d', 5, 1, 'x')", "raiserror(60001, 5, 1)", "raiserror(60001, 16, 1) with seterror", "raiserror('bad %z', 16, 1)"),
    }
    : P(55) ? this.Wide() : P(8) ? this.r.Next(8) switch
    {
        0 or 1 => $"exec {(P(70) ? Pick("@j = ", "@i = ", "@s = ", "@x = ") : "")}{Pick("", "dbo.")}zz_fn§ {this.r.Next(1, 14)}{Pick("", "", ", 5", ", default", ", @b = @i")}",
        2 => $"select dbo.zz_fn§({this.r.Next(1, 14)}, default) f",
        3 => $"set @i = dbo.zz_fn§({this.r.Next(1, 14)}, @i)",
        4 => $"insert #i (t, w) exec zz_fn§ {this.r.Next(1, 12)}",
        5 => $"exec @s = zz_fz§ {this.Str().Replace("cast(@i as varchar(5))", "@s").Replace("@s + 'z'", "@s")}",
        6 => $"update #t set n = dbo.zz_fn§(id, 1) where id < {this.r.Next(2, 5)}",
        _ => Pick("declare @nm sysname = '#p'; exec @j = @nm 1", "declare @nm sysname = 'zz_fn§'; exec @j = @nm 2", "exec #p 1, @i", "exec #p @i, @x output", "exec #p @b = @i output, @a = 2", "exec nodb.dbo.p", "exec #p", "exec #p 1, 2, 3", "exec #p @c = 1").Replace("declare @nm", $"declare @nm{++this.marks}").Replace("= @nm ", $"= @nm{this.marks} "),
    }
    : this.r.Next(30) switch
    {
        < 11 => this.Dml(),
        11 => $"set @i = {this.Int(2)}",
        12 => $"select @j = {this.Int(2)}, @s = {this.Str()}",
        13 => $"select @j = n, @i = id from #t where id < {this.r.Next(0, 5)} order by id",
        14 => $"set @x = {Pick("@i", "@x * 100", "@x / 3", "'1.25'", "'x'", "1000", "@x + 0.005")}",
        15 => $"set @s = {this.Str()}",
        16 or 17 => "begin tran" + (P(15) ? " a" : ""),
        18 => Pick("commit", "commit", "if @@trancount > 0 commit", "if @@trancount > 0 commit"),
        19 => Pick("rollback", "if @@trancount > 0 rollback", "if @@trancount > 0 rollback", "rollback tran a"),
        20 => "save tran sv",
        21 => Pick("rollback tran sv", "if xact_state() = 1 rollback tran sv"),
        22 => Pick("raiserror('low', 5, 1)", "raiserror('oops %d', 16, 2, @i)", "raiserror('oops', 16, 2) with seterror", "raiserror(50001, 16, 1)", "raiserror('low', 5, 1) with seterror", "raiserror('mid', 11, 4)"),
        23 => Pick(";throw 50100, 'thrown', 3", ";throw 60000, 'again', 1"),
        24 => $"exec {(P(30) ? "@j = " : "")}#p {this.r.Next(1, 10)}{(P(50) ? ", @i output" : "")}",
        25 => $"exec ('{this.Dml().Replace("'", "''").Replace("@tv (a, b)", "#i (t, w)").Replace("@tv", "#i").Replace("select a, b from #i order by a, b", "select t, w from #i order by id").Replace("@j = n, ", "").Replace("@i", "3").Replace("@j", "null").Replace("@s", "''d''")}')",
        26 => Pick($"exec sp_executesql N'set @o = @o + 1; select @o o', N'@o int output', @i output", "exec sp_executesql N'begin tran; select 1 / @o', N'@o int', @i", "exec sp_executesql N'raiserror(''dyn'', 16, 5)'", "exec sp_executesql N'set xact_abort on; select 1'", "exec ('select * from nosuch')", "exec ('selec 1')", "exec nosuchproc"),
        27 => this.Option(),
        28 => Pick("select id, n from #t order by id", $"select {this.Int(2)} e", "select top (2) id, 10 / n q from #t order by id", $"select convert(int, s) c from #t where id < {this.r.Next(1, 4)}", "select * from #nosuch", "create table #z (a int)", "drop table #z", "drop table if exists #z", "create table #z (a int); insert #z values (@i); select * from #z", "alter table #u add extra int null", "waitfor delay '00:00:00'", "select cast(@i as tinyint) t, @x * 1000 y"),
        _ => Pick("return", "print 'hello'", "print @s", "set @i += 1", "set @i += 1", "set @i -= 1", "select @i i, @j j"),
    };

    Node Statement(int depth, bool loop)
    {
        var roll = this.r.Next(100);
        if (depth < 3 && roll < 10)
        {
            var other = P(40);
            return other
                ? new($"if {this.Cond()} begin", [this.Block(this.r.Next(1, 4), depth + 1, loop), this.Block(this.r.Next(1, 3), depth + 1, loop)], ["end else begin", "end"])
                : new($"if {this.Cond()} begin", [this.Block(this.r.Next(1, 4), depth + 1, loop)], ["end"]);
        }
        if (depth < 3 && roll < 25)
        {
            var handler = new List<Node> { N("select 'caught' c, error_number() n, error_severity() v, error_state() s, error_line() l, error_procedure() p, error_message() m, xact_state() x, @@trancount t") };
            if (P(35)) handler.Add(N(Pick("if xact_state() = -1 rollback", "if @@trancount > 0 rollback")));
            this.inCatch++;
            handler.AddRange(this.Block(this.r.Next(0, 3), depth + 1, loop));
            this.inCatch--;
            if (P(20)) handler.Add(N(";throw"));
            return new("begin try", [this.Block(this.r.Next(1, 5), depth + 1, loop), handler], ["end try\nbegin catch", "end catch"]);
        }
        if (depth < 2 && !loop && roll < 31)
        {
            var turns = $"@lp{this.r.Next(1000000)}";
            var body = this.Block(this.r.Next(1, 4), depth + 1, true);
            if (P(30)) body.Add(N($"if {this.Cond()} {Pick("break", "continue")}"));
            return new($"declare {turns} int = 0; while {turns} < {this.r.Next(1, 4)} begin set {turns} += 1", [body], ["end"]);
        }
        if (depth < 2 && roll < 34)
        {
            var label = $"L{++this.marks}";
            return new($"if {this.Cond()} goto {label}", [this.Block(this.r.Next(1, 4), depth + 1, loop)], [$"{label}: print '{label}'"]);
        }
        if (depth < 2 && !loop && roll < 37)
        {
            var c = $"@c{++this.marks}";
            return new($"declare {c} cursor; set {c} = cursor local {Pick("static", "forward_only", "keyset", "fast_forward")} for select id from #t order by id; open {c}; while 1 = 1 begin fetch {c} into @i; if @@fetch_status <> 0 break", [this.Block(this.r.Next(1, 3), depth + 1, true)], [$"end; close {c}; deallocate {c}"]);
        }
        return N(this.Simple(depth));
    }
}
