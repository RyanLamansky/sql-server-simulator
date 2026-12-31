#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
using System.Text;
using SqlServerSimulator;

// SEED=<one seed> or FROM=<first seed>, SECS=<seconds>: random DDL, some of it rolled back, against a model of the schema; what results has to behave as one built fresh from the model.
var from = int.Parse(Environment.GetEnvironmentVariable("SEED") ?? "1"); var seconds = int.Parse(Environment.GetEnvironmentVariable("SECS") ?? "40"); var verbose = Environment.GetEnvironmentVariable("SEED") is not null; if (Environment.GetEnvironmentVariable("FROM") is { } f) from = int.Parse(f);
var until = DateTime.UtcNow.AddSeconds(seconds); var seen = new Dictionary<string, (int Seed, string Text, int Count)>(); var runs = 0; var stepsRun = 0;
for (var seed = from; DateTime.UtcNow < until && (!verbose || seed == from); seed++)
{
    runs++;
    var w = new World(seed); var text = w.Run(); stepsRun += w.Log.Count;
    if (text is null) continue;
    var key = System.Text.RegularExpressions.Regex.Replace(text.Split('\n')[0], @"\d+", "#");
    seen[key] = seen.TryGetValue(key, out var had) ? (w.Log.Count < had.Text.Split('\n').Length ? seed : had.Seed, had.Text, had.Count + 1) : (seed, text + "\n" + string.Join("\n", w.Log), 1);
}
Console.WriteLine($"{runs} runs, {stepsRun} changes, {seen.Values.Sum(v => v.Count)} differ in {seen.Count} ways");
foreach (var (k, v) in seen.OrderByDescending(e => e.Value.Count).Take(verbose ? 1 : 14)) Console.WriteLine($"--- x{v.Count} seed {v.Seed}: {(verbose ? v.Text : string.Join("\n", v.Text.Split('\n').Take(3)))}");

sealed class Col { public required string Name; public required string Type; public bool NotNull; public string? Computed; public bool Persisted; public string? Default; public Col Copy() => (Col)MemberwiseClone(); }
sealed class Idx { public required string Name; public required string Kind; public bool Off; public List<string> Keys = []; public List<bool> Desc = []; public List<string> Include = []; public bool Unique; public bool Clustered; public Idx Copy() { var c = (Idx)MemberwiseClone(); c.Keys = [.. Keys]; c.Desc = [.. Desc]; c.Include = [.. Include]; return c; } }
sealed class Tab { public required string Name; public List<Col> Cols = []; public List<Idx> Keys = []; public List<(string Name, string Col, string Text)> Checks = []; public List<string> Granted = [];
    public Tab Copy() => new() { Name = Name, Cols = [.. Cols.Select(c => c.Copy())], Keys = [.. Keys.Select(k => k.Copy())], Checks = [.. Checks], Granted = [.. Granted] }; }
sealed class Model { public Tab P = null!, C = null!; public (string Child, string Parent)? Fk; public List<string> View = [];
    public Model Copy() => new() { P = P.Copy(), C = C.Copy(), Fk = Fk, View = [.. View] }; }

sealed class World(int seed)
{
    readonly Random r = new(seed); public readonly List<string> Log = []; Model m = new(); int n;
    readonly Simulation a = new(); SimulatedDbConnection con = null!;
    static string? Exec(SimulatedDbConnection c, string sql)
    {
        try { using var k = c.CreateCommand(); k.CommandText = sql; using var d = k.ExecuteReader(); do { while (d.Read()) { } } while (d.NextResult()); return null; }
        catch (SimulatedSqlException e) { return $"Msg {e.Number}: {e.Message.Split('\n')[0]}"; }
        catch (Exception e) { return $"{e.GetType().Name}: {e.Message.Split('\n')[0]} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("SqlServerSimulator."))?.Trim()}"; }
    }
    static string Ask(SimulatedDbConnection c, string sql)
    {
        try { using var k = c.CreateCommand(); k.CommandText = sql; using var d = k.ExecuteReader(); var o = new List<string>(); do { while (d.Read()) o.Add(string.Join(":", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "~" : Convert.ToString(d[i], System.Globalization.CultureInfo.InvariantCulture)))); } while (d.NextResult()); return string.Join(" ", o); }
        catch (SimulatedSqlException e) { return $"Msg {e.Number}: {e.Message.Split('\n')[0]}"; }
        catch (Exception e) { return $"{e.GetType().Name}: {e.Message.Split('\n')[0]} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("SqlServerSimulator."))?.Trim()}"; }
    }
    static string Def(Col c) => c.Computed is { } e ? $"{c.Name} as ({e}){(c.Persisted ? " persisted" : "")}" : $"{c.Name} {c.Type} {(c.NotNull ? "not null" : "null")}{(c.Default is { } d ? $" constraint df_{c.Name} default {d}" : "")}";
    static string KeyText(Idx k) => string.Join(", ", k.Keys.Select((c, i) => c + (k.Desc[i] ? " desc" : "")));
    static string Create(Tab t, Idx k) => k.Kind == "index" ? $"create {(k.Unique ? "unique " : "")}{(k.Clustered ? "clustered " : "")}index {k.Name} on {t.Name} ({KeyText(k)}){(k.Include.Count != 0 ? $" include ({string.Join(", ", k.Include)})" : "")}"
        : $"alter table {t.Name} add constraint {k.Name} {(k.Kind == "pk" ? "primary key" : "unique")} {(k.Clustered ? "clustered" : "nonclustered")} ({KeyText(k)})";
    string New(string p) => p + ++n;
    T One<T>(IReadOnlyList<T> of) => of[r.Next(of.Count)];

    public string? Run()
    {
        con = a.CreateDbConnection(); con.Open();
        Tab T(string name) { var t = new Tab { Name = name }; for (var i = r.Next(3); i > 0; i--) t.Cols.Add(new() { Name = New("z"), Type = "int" }); t.Cols.Add(new() { Name = New("id"), Type = "int", NotNull = true }); for (var i = 1 + r.Next(3); i > 0; i--) t.Cols.Add(new() { Name = New("v"), Type = "int", NotNull = r.Next(3) == 0 }); return t; }
        m.P = T("p"); m.C = T("c");
        var id = m.P.Cols.First(c => c.Name.StartsWith("id")).Name; m.P.Keys.Add(new() { Name = "pk_p", Kind = "pk", Keys = [id], Desc = [false], Clustered = r.Next(2) == 0 });
        foreach (var s in Script(m)) if (Do(s) is { } e) return e;
        foreach (var t in new[] { m.P, m.C }) for (var i = 1; i <= 4; i++) { var cs = t.Cols; if (Do($"insert {t.Name} ({string.Join(", ", cs.Select(c => c.Name))}) values ({string.Join(", ", cs.Select((c, j) => (i * 10 + j).ToString()))})") is { } e) return e; }
        if (Do("create user u without login") is { } u) return u;
        for (var step = 0; step < 3 + r.Next(8); step++)
        {
            var kept = m.Copy(); var tran = r.Next(3); if (tran != 0 && Do("begin tran") is { } b) return b;
            if (tran == 2 && Do("save tran s") is { } sv) return sv;
            for (var k = tran == 0 ? 1 : 1 + r.Next(3); k > 0; k--)
            {
                // Reads and writes in between, so that caches are built on what stands.
                if (r.Next(3) == 0) foreach (var q in new[] { "set transaction isolation level serializable", $"select * from {One(new[] { "p", "c" })}", "set transaction isolation level read committed" }) _ = Do(q);
                if (Change() is { } sql && Do(sql) is { } e) return e;
                if (tran == 0 && r.Next(4) == 0 && Refused() is { } wrong) return wrong;
                if (tran == 0 && r.Next(3) == 0 && RefusedList() is { } undone) return undone;
            }
            if (tran == 0) continue;
            var back = r.Next(5) < 3;
            if (Do(!back ? "commit" : tran == 2 && r.Next(2) == 0 ? "rollback tran s; commit" : "rollback") is { } end) return end;
            if (back) m = kept;
        }
        return Compare();
    }
    string? Do(string sql) { Log.Add(sql); return Exec(con, sql) is { } e ? $"{e} <- {System.Text.RegularExpressions.Regex.Replace(sql, @"[a-z]+\d+", "x")}" : null; }

    bool Used(Tab t, string c, bool computedToo = true) => t.Keys.Exists(k => k.Keys.Contains(c) || k.Include.Contains(c)) || t.Checks.Exists(k => k.Col == c) || (m.Fk is var (ch, pa) && ((t == m.C && ch == c) || (t == m.P && pa == c))) || (computedToo && t.Cols.Exists(x => x.Computed is { } e && e.Contains(c + " ")));

    // A column something depends on isn't dropped.
    string? Refused()
    {
        var t = One(new[] { m.P, m.C }); var held = t.Cols.FindAll(c => t.Keys.Exists(k => k.Keys.Contains(c.Name) || k.Include.Contains(c.Name)) || t.Checks.Exists(k => k.Col == c.Name)); if (held.Count == 0) return null;
        var c = One(held); var sql = $"alter table {t.Name} drop column {c.Name}"; Log.Add("-- refused: " + sql);
        return Exec(con, sql) is { } e && e.StartsWith("Msg 5074") ? null : $"DROPPED a {(c.Computed is null ? "" : c.Persisted ? "persisted " : "computed ")}column in use: {Exec(con, sql)}";
    }

    // A list of columns and constraints to drop, each once what it depends on has gone ahead of it, taken out of the model.
    List<string> DropList(Tab t, int most)
    {
        var list = new List<string>();
        for (var i = 1 + r.Next(most); i > 0; i--)
        {
            var free = t.Cols.FindAll(c => !Used(t, c.Name) && !(t == m.P && m.View.Contains(c.Name)) && c.Default is null && (c.Computed is not null || t.Cols.Count(x => x.Computed is null) > 1));
            var keys = t.Keys.FindAll(k => k.Kind != "index" && !(t == m.P && m.Fk is var (_, pa) && k.Keys is [var only] && only == pa));
            switch (r.Next(4))
            {
                case 0 when t.Checks.Count != 0: { var k = One(t.Checks); _ = t.Checks.Remove(k); list.Add($"constraint {(r.Next(3) == 0 ? "if exists " : "")}{k.Name}"); break; }
                case 1 when keys.Count != 0: { var k = One(keys); _ = t.Keys.Remove(k); list.Add($"constraint {k.Name}"); break; }
                case 2: list.Add($"{(r.Next(2) == 0 ? "column" : "constraint")} if exists {New("no")}"); break;
                default: if (free.Count != 0) { var c = One(free); t.Cols.Remove(c); _ = t.Granted.Remove(c.Name); list.Add($"column {(r.Next(3) == 0 ? "if exists " : "")}{c.Name}"); } break;
            }
        }
        return list;
    }

    // One whose last name isn't there undoes the ones before it.
    string? RefusedList()
    {
        var kept = m.Copy(); var t = r.Next(2) == 0 ? m.P : m.C; var list = DropList(t, 3); m = kept; if (list.Count == 0) return null;
        var column = r.Next(2) == 0; var sql = $"alter table {t.Name} drop {string.Join(", ", list)}, {(column ? "column" : "constraint")} {New("no")}"; Log.Add("-- refused: " + sql);
        return Exec(con, sql) is { } e && e.StartsWith(column ? "Msg 4924" : "Msg 3728") ? null : $"RAN a list naming nothing: {Exec(con, sql)} <- {System.Text.RegularExpressions.Regex.Replace(sql, @"[a-z]+\d+", "x")}";
    }

    // One change that has to work, made to the model too.
    string? Change()
    {
        var t = r.Next(2) == 0 ? m.P : m.C; var plain = t.Cols.FindAll(c => c.Computed is null);
        switch (r.Next(29))
        {
            case 26 or 27 or 28: { var list = DropList(t, 4); return list.Count == 0 ? null : $"alter table {t.Name} drop {string.Join(", ", list)}"; }
            case 0: { var c = new Col { Name = New("a"), Type = One(new[] { "int", "bigint" }) }; if (r.Next(2) == 0) { c.NotNull = r.Next(2) == 0; c.Default = "7"; } t.Cols.Add(c); return $"alter table {t.Name} add {Def(c)}{(c.Default is not null && !c.NotNull ? " with values" : "")}"; }
            case 1: { var c = new Col { Name = New("k"), Type = "int", Computed = $"{One(plain.FindAll(x => !x.Type.StartsWith('v'))).Name} * 2", Persisted = r.Next(2) == 0 }; t.Cols.Add(c); return $"alter table {t.Name} add {Def(c)}"; }
            case 2 or 3 or 4 or 5:
            {
                var free = t.Cols.FindAll(c => !Used(t, c.Name) && !(t == m.P && m.View.Contains(c.Name)) && c.Default is null && (c.Computed is not null || plain.Count > 1));
                if (free.Count == 0) return null; var c = One(free); t.Cols.Remove(c); _ = t.Granted.Remove(c.Name); return $"alter table {t.Name} drop column {c.Name}";
            }
            case 6:
            {
                var c = One(plain); if (Used(t, c.Name)) return null; if (c.Default is not null) return null;
                if (c.Type == "int" && r.Next(2) == 0) c.Type = "bigint"; else c.NotNull = !c.NotNull && c.Type == "int" && !c.Name.StartsWith("a");
                return $"alter table {t.Name} alter column {c.Name} {c.Type} {(c.NotNull ? "not null" : "null")}";
            }
            case 7: { var cs = t.Cols.FindAll(c => c.Computed is not null && !t.Keys.Exists(k => k.Keys.Contains(c.Name) || k.Include.Contains(c.Name))); if (cs.Count == 0) return null; var c = One(cs); c.Persisted = !c.Persisted; return $"alter table {t.Name} alter column {c.Name} {(c.Persisted ? "add" : "drop")} persisted"; }
            case 8 or 9 or 10:
            {
                var ks = t.Cols.OrderBy(_ => r.Next()).Take(1 + r.Next(Math.Min(3, t.Cols.Count))).Select(c => c.Name).ToList();
                var i = new Idx { Name = New("ix"), Kind = r.Next(3) == 0 ? "uq" : "index", Keys = ks, Desc = [.. ks.Select(_ => r.Next(3) == 0)] };
                if (i.Kind == "index") i.Include = [.. t.Cols.Where(c => !ks.Contains(c.Name)).OrderBy(_ => r.Next()).Take(r.Next(3)).Select(c => c.Name)];
                if (!t.Keys.Exists(k => k.Clustered) && r.Next(2) == 0) { i.Clustered = true; i.Include = []; }
                if (i.Kind == "uq" || r.Next(4) == 0) { var tells = ks.FirstOrDefault(c => t.Cols.First(x => x.Name == c) is { Computed: null } x && !x.Name.StartsWith("a") && !x.Name.StartsWith("s")); if (tells is null) { if (i.Kind == "uq") return null; } else i.Unique = true; }
                t.Keys.Add(i); return Create(t, i);
            }
            case 11:
            {
                var ks = t.Keys.FindAll(k => !(t == m.P && m.Fk is var (_, pa) && k.Keys is [var only] && only == pa)); if (ks.Count == 0) return null; var k = One(ks); _ = t.Keys.Remove(k);
                return k.Kind == "index" ? $"drop index {k.Name} on {t.Name}" : $"alter table {t.Name} drop constraint {k.Name}";
            }
            case 12:
            {
                if (m.Fk is not null) { m.Fk = null; return "alter table c drop constraint fk"; }
                var pk = m.P.Keys.FindAll(k => k.Keys.Count == 1 && (k.Kind != "index" || k.Unique) && m.P.Cols.First(c => c.Name == k.Keys[0]) is { Computed: null, Type: "int" }); var ch = m.C.Cols.FindAll(c => c.Computed is null && c.Type == "int" && !c.NotNull && !c.Name.StartsWith("a"));
                if (pk.Count == 0 || ch.Count == 0) return null; m.Fk = (One(ch).Name, One(pk).Keys[0]); return $"alter table c with nocheck add constraint fk foreign key ({m.Fk.Value.Child}) references p ({m.Fk.Value.Parent})";
            }
            case 13: { var c = One(plain); if (c.Type.StartsWith('v')) return null; var k = (New("ck"), c.Name, $"{c.Name} <> 999"); t.Checks.Add(k); return $"alter table {t.Name} add constraint {k.Item1} check ({k.Item3})"; }
            case 14: { if (t.Checks.Count == 0) return null; var k = One(t.Checks); _ = t.Checks.Remove(k); return $"alter table {t.Name} drop constraint {k.Name}"; }
            case 15: { var c = One(t.Cols); if (t.Granted.Contains(c.Name)) return null; t.Granted.Add(c.Name); return $"grant select on {t.Name} ({c.Name}) to u"; }
            case 16:
            {
                var c = One(plain); if (Used(t, c.Name) || c.Default is not null || (t == m.P && m.View.Contains(c.Name))) return null; var to = New(c.Name.TrimEnd("0123456789".ToCharArray()));
                if (t.Granted.Remove(c.Name)) t.Granted.Add(to); var was = c.Name; c.Name = to; return $"exec sp_rename '{t.Name}.{was}', '{to}', 'column'";
            }
            case 17: { if (t.Keys.Count == 0) return null; var k = One(t.Keys); var was = k.Name; k.Name = New("nm"); return k.Kind == "index" ? $"exec sp_rename '{t.Name}.{was}', '{k.Name}', 'index'" : $"exec sp_rename '{was}', '{k.Name}', 'object'"; }
            case 18: { var ks = t.Keys.FindAll(k => k.Kind == "index" && !k.Clustered && !(m.Fk is var (_, pa) && t == m.P && k.Keys is [var only] && only == pa)); if (ks.Count == 0) return null; var k = One(ks); k.Off = !k.Off; return $"alter index {k.Name} on {t.Name} {(k.Off ? "disable" : "rebuild")}"; }
            case 19: { var k = t.Keys.Find(k => k.Clustered && k.Kind == "index"); if (k is null) return null; return $"alter index {k.Name} on {t.Name} rebuild"; }
            case 20:
            {
                if (m.Fk is not null) return null; var names = string.Join(", ", plain.Select(c => c.Name));
                return $"select {names} into #keep from {t.Name}; truncate table {t.Name}; insert {t.Name} ({names}) select {names} from #keep; drop table #keep";
            }
            // Dropped and made again as it was, the rows with it.
            case 21 or 22:
            {
                if (t == m.P && (m.Fk is not null || m.View.Count != 0)) return null; var names = string.Join(", ", plain.Select(c => c.Name)); if (t == m.C) m.Fk = null; t.Granted.Clear(); t.Keys.ForEach(k => k.Off = false);
                return $"select {names} into #keep from {t.Name}; drop table {t.Name}; create table {t.Name} ({string.Join(", ", t.Cols.Select(Def))}); {string.Join("; ", t.Keys.Select(k => Create(t, k)))}; {string.Join("; ", t.Checks.Select(k => $"alter table {t.Name} add constraint {k.Name} check ({k.Text})"))}; insert {t.Name} ({names}) select {names} from #keep; drop table #keep";
            }
            case 23:
            {
                if (m.View.Count != 0) { m.View = []; return "drop view vw"; }
                m.View = [.. m.P.Cols.OrderBy(_ => r.Next()).Take(1 + r.Next(3)).Select(c => c.Name)]; return $"exec('create view vw as select {string.Join(", ", m.View)} from p')";
            }
            case 24: { var c = new Col { Name = New("s"), Type = $"varchar({r.Next(5, 20)})", NotNull = r.Next(2) == 0, Default = "'q'" }; t.Cols.Add(c); return $"alter table {t.Name} add {Def(c)}{(c.NotNull ? "" : " with values")}"; }
            default:
            {
                // A text column widens under an index, not under a key.
                var cs = t.Cols.FindAll(c => c.Type.StartsWith("varchar") && !t.Keys.Exists(k => k.Kind != "index" && k.Keys.Contains(c.Name)) && !t.Checks.Exists(k => k.Col == c.Name)); if (cs.Count == 0) return null;
                var c = One(cs); c.Type = $"varchar({int.Parse(c.Type[8..^1]) + 5})"; return $"alter table {t.Name} alter column {c.Name} {c.Type} {(c.NotNull ? "not null" : "null")}";
            }
        }
    }

    static IEnumerable<string> Script(Model m)
    {
        foreach (var t in new[] { m.P, m.C })
        {
            yield return $"create table {t.Name} ({string.Join(", ", t.Cols.Select(Def))})";
            foreach (var k in t.Keys) { yield return Create(t, k); if (k.Off) yield return $"alter index {k.Name} on {t.Name} disable"; }
            foreach (var k in t.Checks) yield return $"alter table {t.Name} add constraint {k.Name} check ({k.Text})";
        }
        if (m.Fk is var (ch, pa)) yield return $"alter table c with nocheck add constraint fk foreign key ({ch}) references p ({pa})";
        if (m.View.Count != 0) yield return $"exec('create view vw as select {string.Join(", ", m.View)} from p')";
    }

    string? Compare()
    {
        var b = new Simulation(); using var fresh = b.CreateDbConnection(); fresh.Open();
        foreach (var s in Script(m)) if (Exec(fresh, s) is { } e) return $"FRESH {e} <- {s}";
        _ = Exec(fresh, "create user u without login");
        foreach (var t in new[] { m.P, m.C })
        {
            foreach (var g in t.Granted) if (Exec(fresh, $"grant select on {t.Name} ({g}) to u") is { } e) return "FRESH " + e;
            var cs = t.Cols.FindAll(c => c.Computed is null); var list = string.Join(", ", cs.Select(c => c.Name));
            foreach (var row in Ask(con, $"select {list} from {t.Name}").Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (Exec(fresh, $"alter table {t.Name} nocheck constraint all; insert {t.Name} ({list}) values ({string.Join(", ", row.Split(':').Select((v, i) => v == "~" ? "null" : cs[i].Type.StartsWith('v') ? $"'{v}'" : v))}); alter table {t.Name} check constraint all") is { } e) return $"FRESH ROW {e} <- {row}";
        }
        foreach (var t in new[] { m.P, m.C })
        {
            var want = string.Join(" ", t.Keys.OrderBy(k => k.Name, StringComparer.Ordinal).Select(k => $"{k.Name}:{string.Join(",", k.Keys)}:{string.Join(",", k.Include.Order(StringComparer.Ordinal))}"));
            var have = Ask(con, $"select i.name, isnull((select string_agg(col_name(c.object_id, c.column_id), ',') within group (order by c.key_ordinal) from sys.index_columns c where c.object_id = i.object_id and c.index_id = i.index_id and c.is_included_column = 0), ''), isnull((select string_agg(col_name(c.object_id, c.column_id), ',') within group (order by col_name(c.object_id, c.column_id) collate Latin1_General_BIN2) from sys.index_columns c where c.object_id = i.object_id and c.index_id = i.index_id and c.is_included_column = 1), '') from sys.indexes i where i.object_id = object_id('{t.Name}') and i.index_id > 0 order by i.name collate Latin1_General_BIN2");
            if (want != have) { Log.Add($"  model: {want}\n  has:   {have}"); return "MODEL index columns"; }
            var usage = string.Join(" ", t.Keys.Where(k => k.Kind != "index").OrderBy(k => k.Name, StringComparer.Ordinal).SelectMany(k => k.Keys.Select((c, i) => $"{k.Name}:{c}:{i + 1}")));
            var used = Ask(con, $"select constraint_name, column_name, ordinal_position from information_schema.key_column_usage where table_name = '{t.Name}' and constraint_name <> 'fk' order by constraint_name collate Latin1_General_BIN2, ordinal_position");
            if (usage != used) { Log.Add($"  model: {usage}\n  has:   {used}"); return "MODEL key column usage " + (used.Contains("Exception") ? used : ""); }
        }
        foreach (var q in Questions())
        {
            var (x, y) = (Ask(con, q), Ask(fresh, q));
            if (x != y) { Log.Add($"ASK {q}\n  changed: {x}\n  fresh:   {y}"); return $"{System.Text.RegularExpressions.Regex.Replace(q.Length > 90 ? q[..90] : q, @"[a-z]+\d+", "x")} | {(x.StartsWith("Msg") || x.Contains("Exception") ? x[..Math.Min(150, x.Length)] : "rows")} | {(y.StartsWith("Msg") ? y[..Math.Min(60, y.Length)] : "rows")}"; }
        }
        return null;
    }

    IEnumerable<string> Questions()
    {
        foreach (var t in new[] { m.P, m.C })
        {
            var cs = t.Cols; var plain = cs.FindAll(c => c.Computed is null); var all = string.Join(", ", cs.Select(c => c.Name)); var order = string.Join(", ", cs.Select(c => c.Name));
            yield return $"select * from {t.Name} order by {order}";
            yield return $"select c.name, type_name(c.system_type_id), c.is_nullable, c.is_computed from sys.columns c where c.object_id = object_id('{t.Name}') order by row_number() over (order by c.column_id)";
            yield return $"select i.name, i.type, i.is_unique, c.key_ordinal, c.is_descending_key, c.is_included_column, col_name(c.object_id, c.column_id) from sys.indexes i join sys.index_columns c on c.object_id = i.object_id and c.index_id = i.index_id where i.object_id = object_id('{t.Name}') order by i.name, c.key_ordinal, 7";
            yield return $"exec sp_helpindex '{t.Name}'";
            foreach (var c in cs)
            {
                yield return $"select {c.Name}, count(*) from {t.Name} group by {c.Name} order by {c.Name}";
                yield return $"select {all} from {t.Name} where {c.Name} = (select max({c.Name}) from {t.Name}) order by {order}";
                yield return $"select {c.Name} from {t.Name} order by {c.Name}";
                yield return $"select has_perms_by_name('{t.Name}', 'object', 'select', '{c.Name}', 'column') from sys.database_principals where name = 'dbo'";
                yield return $"execute as user = 'u'; select has_perms_by_name('{t.Name}', 'object', 'select', '{c.Name}', 'column'); revert";
            }
            // A row like each standing one but for one column of another's, and one all new.
            var names = string.Join(", ", plain.Select(c => c.Name));
            foreach (var own in plain)
                yield return $"begin tran; insert {t.Name} ({names}) select top 1 {string.Join(", ", plain.Select((c, i) => c == own ? c.Name : $"{5000 + i}"))} from {t.Name} order by {order}; select {all} from {t.Name} order by {order}; if @@trancount > 0 rollback";
            yield return $"begin tran; insert {t.Name} ({names}) values ({string.Join(", ", plain.Select((_, i) => 6000 + i))}); select {all} from {t.Name} order by {order}; rollback";
            yield return $"begin tran; insert {t.Name} ({names}) values ({string.Join(", ", plain.Select(_ => "999"))}); rollback";
            foreach (var c in plain)
            {
                yield return $"begin tran; update {t.Name} set {c.Name} = {(c.NotNull ? "88" : "null")} where {c.Name} = (select min({c.Name}) from {t.Name}); select {all} from {t.Name} order by {order}; if @@trancount > 0 rollback";
                yield return $"begin tran; delete {t.Name} where {c.Name} = (select max({c.Name}) from {t.Name}); select {all} from {t.Name} order by {order}; if @@trancount > 0 rollback";
            }
        }
        if (m.View.Count != 0)
        {
            var all = string.Join(", ", m.View);
            yield return $"select {all} from vw order by {all}";
            foreach (var c in m.View.Where(v => m.P.Cols.First(c => c.Name == v).Computed is null))
                yield return $"begin tran; update vw set {c} = '77' where {c} = (select max({c}) from vw); select {all} from vw order by {all}; select {string.Join(", ", m.P.Cols.Select(x => x.Name))} from p order by {string.Join(", ", m.P.Cols.Select(x => x.Name))}; if @@trancount > 0 rollback";
        }
        yield return "select f.name, col_name(parent_object_id, parent_column_id), col_name(referenced_object_id, referenced_column_id) from sys.foreign_key_columns c join sys.foreign_keys f on f.object_id = c.constraint_object_id";
        yield return "select @@trancount";
    }
}
