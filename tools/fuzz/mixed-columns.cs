#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// mixed-columns.cs <first seed> <count> <show>: tables of every column kind in any order, their rows moved by every feature that moves rows, each answer and the table after it compared with real
using Microsoft.Data.SqlClient; using SqlServerSimulator; using System.Data; using System.Globalization; using System.Text;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
await using var listener = await new Simulation().ListenLocalAsync(0, default);
using var sim = new SqlConnection($"Server=127.0.0.1,{listener.Port};User Id=sa;Password=x;TrustServerCertificate=true;Encrypt=false;Pooling=false");
using var real = new SqlConnection(Reference.Database());
sim.Open(); real.Open();
const string Clear = "declare @s nvarchar(max) = ''; select @s += 'drop view [' + name + ']; ' from sys.views where name like 'wt[0-9]%'; select @s += 'drop table [' + name + ']; ' from sys.tables where name like 'wt[0-9]%'; select @s += 'drop type [' + name + ']; ' from sys.types where name like 'wt[0-9]%'; exec(@s)";
_ = Ask(real, Clear); var from = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]); var groups = new Dictionary<string, (int N, string First)>(); var differ = 0; var steps = 0; var refused = 0;
for (var seed = from; seed < from + count; seed++)
{
    var r = new Random(seed); string Pick(params string[] a) => a[r.Next(a.Length)]; bool Chance(int n) => r.Next(n) == 0; var t = "wt" + seed; var script = new List<string>();
    var cols = new List<(string Name, string Type, string Decl, string Kind)>(); var letters = 0; string Name() => ((char)('a' + letters++)).ToString();
    (string, string, string, string) Column()
    {
        var n = Name(); var nums = cols.Where(c => c.Kind == "int").Select(c => c.Name).ToList(); var texts = cols.Where(c => c.Kind == "text").Select(c => c.Name).ToList();
        switch (r.Next(16))
        {
            case 0 or 1: return (n, "int", $"{n} int{Pick("", " null", " not null default 4", " default 9", " sparse null")}", "int");
            case 2: return (n, "smallint", $"{n} smallint{Pick("", " not null default -1")}", "int");
            case 3 or 4: { var ty = Pick("varchar(10)", "nvarchar(8)", "varchar(max)", "char(4)", "nvarchar(max)", "nchar(3)"); return (n, ty, $"{n} {ty}{Pick("", "", " not null default 'd'", " collate Latin1_General_CS_AS")}", "text"); }
            case 5: return (n, "decimal(9, 2)", $"{n} decimal(9, 2){Pick("", " not null default 1.25")}", "num");
            case 6: return (n, "datetime2(3)", $"{n} {Pick("datetime2(3)", "date", "datetime")}", "date");
            case 7: return (n, "xml", $"{n} xml", "xml");
            case 8: return (n, "varbinary(8)", $"{n} {Pick("varbinary(8)", "binary(3)", "varbinary(max)")}", "bin");
            case 9: return (n, "bit", $"{n} bit{Pick("", " not null default 1")}", "bit");
            case 10 or 11 or 12 when nums.Count > 0: return (n, "", $"{n} as ({nums[r.Next(nums.Count)]} {Pick("+ 1", "* 2", "- 3")}){Pick("", "", " persisted")}", "computed");
            case 13 when texts.Count > 0: return (n, "", $"{n} as (left({texts[r.Next(texts.Count)]}, 2)){Pick("", " persisted")}", "computed");
            case 14 when !cols.Any(c => c.Kind == "rv"): return (n, "rowversion", $"{n} rowversion", "rv");
            default: return (n, "float", $"{n} {Pick("float", "real", "money", "bigint")}", "num");
        }
    }
    for (var i = 0; i < 2 + r.Next(7); i++) cols.Add(Column());
    var at = r.Next(cols.Count + 1); var ident = Chance(4); string Decls(bool key, string pk) { var l = cols.Select(c => c.Decl).ToList(); l.Insert(Math.Min(at, l.Count), $"id int not null{(ident && key ? " identity" : "")}"); if (key) l.Add(pk); return string.Join(", ", l); }
    var pk = Pick("primary key (id)", "primary key nonclustered (id)", "unique clustered (id)", "check (id > -100)");
    script.Add($"create table {t} ({Decls(true, pk)})");
    List<(string Name, string Type, string Decl, string Kind)> W() => cols.Where(c => c.Kind is not ("computed" or "rv")).ToList();
    string Lit((string Name, string Type, string Decl, string Kind) c) => Chance(7) ? "null" : Chance(12) ? "default" : c.Kind switch { "int" => Pick("1", "2", "3", "-5", "0"), "text" => Pick("'x'", "'yy'", "N'é'", "''", "'q r'"), "num" => Pick("1.5", "2", "-3.25", "0"), "date" => Pick("'2020-01-02'", "'1999-12-31'", "'2024-02-29'"), "xml" => Pick("'<r/>'", "'<a>1</a>'"), "bin" => Pick("0x01", "0x0203", "0x"), _ => Pick("0", "1") };
    string NoDefault(string s) => s == "default" ? "null" : s; var next = 1;
    string Shown() => string.Join(", ", new[] { "id" }.Concat(cols.Where(c => c.Kind != "rv").Select(c => c.Kind == "xml" ? $"cast({c.Name} as varchar(99)) {c.Name}" : c.Name)));
    string OutCols(string p) => string.Join(", ", new[] { p + ".id" }.Concat(cols.Where(c => c.Kind is not ("rv" or "xml") && !(c.Decl.Contains(" as (") && !c.Decl.Contains("persisted") && c.Decl.Contains("left("))).Where(_ => !Chance(3)).Select(c => p + "." + c.Name)));
    List<(string Name, string Type, string Decl, string Kind)> Some(int atLeast = 1) { var w = W(); var l = w.Where(_ => !Chance(3)).ToList(); return l.Count < atLeast ? w.Take(atLeast).ToList() : l; }
    string Set() { var l = Some().Where(c => c.Name != "").Take(3).ToList(); if (l.Count == 0) return "id = id"; return string.Join(", ", l.Select(c => $"{c.Name} = {(Chance(3) ? c.Kind switch { "int" => $"isnull({c.Name}, 0) + 1", "text" => $"concat({c.Name}, 'z')", _ => c.Name } : Lit(c))}")); }
    string Where() => r.Next(5) switch { 0 => "", 1 => $" where id = {1 + r.Next(6)}", 2 => $" where id > {r.Next(5)}", 3 when cols.Any(c => c.Kind == "computed") => $" where {cols.First(c => c.Kind == "computed").Name} is not null", _ => $" where id % 2 = {r.Next(2)}" };
    string Insert(string output = "") { var l = Some(ident ? 1 : 0); var names = l.Select(c => c.Name).ToList(); if (!ident) names.Insert(0, "id"); var rows = Enumerable.Range(0, 1 + r.Next(3)).Select(_ => "(" + string.Join(", ", (ident ? [] : new[] { (Chance(9) ? 1 : next++).ToString() }).Concat(l.Select(Lit))) + ")"); return $"insert {t} ({string.Join(", ", names)}){output} values {string.Join(", ", rows)}"; }
    var trigger = false; var view = false; var type = false; var ownedIndex = 0; var logs = false;
    var typed = "id int, " + string.Join(", ", W().Select(c => $"{c.Name} {c.Type}"));
    for (var i = 0; i < 9 + r.Next(9); i++)
    {
        var w = W(); var all = string.Join("", w.Select(c => ", " + c.Name)); string s;
        switch (r.Next(27))
        {
            case 0 or 1 or 2 or 3: s = Insert(!trigger && Chance(3) ? $" output {OutCols("inserted")}" : ""); break;
            case 4 or 5: s = $"update {t} set {Set()}{(!trigger && Chance(2) ? $" output {OutCols("deleted")}, {OutCols("inserted")}" : "")}{Where()}"; break;
            case 6: s = $"delete {t}{(!trigger && Chance(2) ? $" output {OutCols("deleted")}" : "")}{Where()}"; break;
            case 7: s = $"declare @o table ({typed}); update {t} set {Set()} output inserted.id{string.Join("", w.Select(c => ", inserted." + c.Name))} into @o{Where()}; select id{string.Join("", w.Where(c => c.Kind != "xml").Select(c => ", " + c.Name))} from @o order by id"; break;
            case 8: s = $"declare @o table ({typed}); delete {t} output deleted.id{string.Join("", w.Select(c => ", deleted." + c.Name))} into @o{Where()}; select id{string.Join("", w.Where(c => c.Kind != "xml").Select(c => ", " + c.Name))} from @o order by id"; break;
            case 9 when !ident: s = $"insert {t} (id{all}) select id + {next += 10}{all} from {t}{Where()}"; next += 20; break;
            case 10 when !ident: { var l = Some(); s = $"merge {t} using (values ({r.Next(4)}{string.Join("", l.Select(c => ", " + NoDefault(Lit(c))))}), ({next += 3}{string.Join("", l.Select(c => ", " + NoDefault(Lit(c))))})) s (id{string.Join("", l.Select(c => ", " + c.Name))}) on {t}.id = s.id when matched then update set {string.Join(", ", l.Select(c => $"{c.Name} = s.{c.Name}"))} when not matched then insert (id{string.Join("", l.Select(c => ", " + c.Name))}) values (s.id{string.Join("", l.Select(c => ", s." + c.Name))}){(trigger ? "" : $" output $action, {OutCols("inserted")}, {OutCols("deleted")}")};"; break; }
            case 11: s = $"drop table if exists {t}c; select * into {t}c from {t}; select {Shown()} from {t}c order by id; select name, is_nullable, is_identity, is_computed, max_length from sys.columns where object_id = object_id('{t}c') order by column_id"; break;
            case 12 when !type: type = true; s = $"create type {t}y as table ({Decls(false, "")})"; break;
            case 13 when type && !ident: s = $"declare @y {t}y; insert @y (id{all}) select id{all} from {t}; update @y set {Set()}; select {Shown()} from @y order by id"; break;
            case 14 when !logs: logs = true; s = $"create table {t}l (n int identity, w char(1), {string.Join(", ", new[] { "id int" }.Concat(cols.Where(c => c.Kind is not "rv" and not "xml").Select(c => c.Name + " sql_variant").Where(z => true)))})"; break;
            case 15 when logs && !trigger && !cols.Any(c => c.Decl.Contains("max)") || c.Decl.Contains("left(")): { trigger = true; var lc = string.Join(", ", new[] { "id" }.Concat(cols.Where(c => c.Kind is not "rv" and not "xml").Select(c => c.Name))); s = $"create trigger {t}g on {t} after insert, update, delete as begin insert {t}l (w, {lc}) select 'd', {lc} from deleted order by id; insert {t}l (w, {lc}) select 'i', {lc} from inserted order by id end"; break; }
            case 16 when !view: view = true; s = $"create view {t}v as select * from {t}"; break;
            case 17 when view: s = Chance(2) ? $"update {t}v set {Set()}{Where()}" : $"delete {t}v where id = {r.Next(5)}"; break;
            case 18: s = $"declare @c cursor; set @c = cursor {Pick("local", "local static", "local keyset", "local forward_only")} for select id from {t} order by id; declare @i int; open @c; fetch next from @c into @i; if @@fetch_status = 0 update {t} set {Set()} where id = @i; fetch next from @c into @i; close @c; select @i"; break;
            case 19: { var c = Column(); if (c.Item4 is "xml" && trigger) c = (c.Item1, "int", $"{c.Item1} int", "int"); cols.Add(c); s = $"alter table {t} add {c.Item3}"; view = false; if (type) type = false; if (trigger) trigger = false; script.Add($"drop trigger if exists {t}g; drop view if exists {t}v; drop table if exists {t}l; drop type if exists {t}y"); logs = false; break; }
            case 20 when cols.Count > 2: { var k = r.Next(cols.Count); var c = cols[k]; if (cols.Any(z => z.Kind == "computed" && z.Decl.Contains("(" + c.Name + " ") || z.Decl.Contains("left(" + c.Name))) continue; script.Add($"drop trigger if exists {t}g; drop view if exists {t}v; drop table if exists {t}l; drop type if exists {t}y; declare @d sysname = (select name from sys.default_constraints where parent_object_id = object_id('{t}') and col_name(parent_object_id, parent_column_id) = '{c.Name}'); if @d is not null exec('alter table {t} drop constraint ' + @d)"); logs = trigger = view = type = false; script.Add($"drop index if exists {t}x{ownedIndex} on {t}"); cols.RemoveAt(k); s = $"alter table {t} drop column {c.Name}"; break; }
            case 21: { var c = cols[r.Next(cols.Count)]; if (c.Kind is "xml" or "rv" || c.Decl.Contains("max)")) continue; s = $"create index {t}x{++ownedIndex} on {t} ({c.Name}){Pick("", " include (id)", $" where id > 2")}"; break; }
            case 22: s = $"begin tran; {Insert()}; update {t} set {Set()}{Where()}; {Pick("rollback", "commit", "save tran s; delete " + t + "; rollback tran s; commit")}"; break;
            case 23: s = $"with q as (select *, row_number() over (order by id desc) rn from {t}) {Pick($"delete q where rn = 1", $"update q set {Set()} where rn <= 2")}"; break;
            case 24: s = $"drop table if exists {t}s; create table {t}s ({Decls(true, pk)}); alter table {t} switch to {t}s; select count(*) from {t}s; alter table {t}s switch to {t}"; break;
            case 25: s = $"select {OutCols("x")} from {t} x left join {t} y on y.id = x.id + 1 order by x.id for json path"; break;
            default: s = $"bulk"; break;
        }
        script.Add(s); 
    }
    string State() => $"select {Shown()} from {t} order by id{string.Join("", cols.Where(c => c.Kind is not "rv" and not "xml").Select(c => ", " + c.Name))}";
    var steady = script.Select(s => s).ToList(); var finals = State();
    string Play(SqlConnection c, string s) => s == "bulk" ? Bulk(c, t, ident) : Ask(c, s);
    for (var i = 0; i < steady.Count; i++)
    {
        steps++; var (x, y) = (Play(real, steady[i]), Play(sim, steady[i])); if (x.StartsWith('!')) refused++; var what = steady[i];
        if (x == y) { var read = $"select * from {t}"; (x, y) = (Table(real, read), Table(sim, read)); what += "\n        " + read; }
        if (x == y) continue; differ++;
        var key = $"{string.Join(' ', steady[i].Replace(t, "t").Split(' ').Take(3))} | {(x.StartsWith('!') ? x : "rows")} / {(y.StartsWith('!') ? y : "rows")}"; var first = $"seed {seed} step {i}\n        {string.Join("\n        ", steady.Take(i))}\n        {what}\n      real {Cut(x, y)}\n      sim  {Cut(y, x)}";
        if (!groups.TryGetValue(key, out var g) || first.Length < g.First.Length) groups[key] = (g.N + 1, first); else groups[key] = (g.N + 1, g.First); break;
    }
    foreach (var c in new[] { real, sim }) _ = Ask(c, $"if @@trancount > 0 rollback; drop view if exists {t}v; drop table if exists {t}, {t}c, {t}l, {t}s; drop type if exists {t}y");
}
_ = Ask(real, Clear); foreach (var (k, g) in groups.OrderByDescending(z => z.Value.N).Take(show)) Console.WriteLine($"{g.N,4} {k}\n      {g.First}"); Console.WriteLine($"played {count}, steps {steps}, refused {refused}, differ {differ}, {groups.Count} groups");
static string Cut(string a, string b) { var i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; i = Math.Max(0, i - 40); return (i > 0 ? "…" : "") + a.Substring(i, Math.Min(220, a.Length - i)); }
static string Show(object v) => v switch { byte[] b => "0x" + Convert.ToHexString(b), DateTime d => d.ToString("s"), double f => f.ToString("R"), float f => f.ToString("R"), _ => v.ToString()! };
static string Table(SqlConnection c, string q)
{
    try { using var k = c.CreateCommand(); k.CommandText = q; using var d = k.ExecuteReader(); var skip = Enumerable.Range(0, d.FieldCount).Where(i => d.GetDataTypeName(i) == "timestamp").ToHashSet(); var l = new List<string>(); while (d.Read()) l.Add(string.Join(",", Enumerable.Range(0, d.FieldCount).Where(i => !skip.Contains(i)).Select(i => d.IsDBNull(i) ? "~" : Show(d.GetValue(i))))); l.Sort(StringComparer.Ordinal); return string.Join("|", l); }
    catch (SqlException e) { if (c.State != ConnectionState.Open) c.Open(); return $"!{e.Number}"; }
}
static string Ask(SqlConnection c, string q)
{
    try { using var k = c.CreateCommand(); k.CommandText = q; k.CommandTimeout = 15; using var d = k.ExecuteReader(); var l = new StringBuilder(); do { var rows = new List<string>(); while (d.Read()) rows.Add(string.Join(",", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "~" : Show(d.GetValue(i))))); if (!q.Contains(" order by ")) rows.Sort(StringComparer.Ordinal); _ = l.Append(string.Join("|", rows)).Append(';'); } while (d.NextResult()); return l + " " + d.RecordsAffected; }
    catch (SqlException e) { if (c.State != ConnectionState.Open) c.Open(); try { using var k = c.CreateCommand(); k.CommandText = "if @@trancount > 0 rollback"; k.ExecuteNonQuery(); } catch (SqlException) { } return $"!{e.Number}"; }
}
static string Bulk(SqlConnection c, string t, bool ident)
{
    try
    {
        var table = new DataTable(); using (var a = new SqlDataAdapter($"select * from {t}", c)) _ = a.Fill(table); using var b = new SqlBulkCopy(c, SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.FireTriggers, null) { DestinationTableName = t };
        using (var k = c.CreateCommand()) { k.CommandText = $"select name from sys.columns where object_id = object_id('{t}') and is_computed = 0 and system_type_id <> 189 and is_identity = 0"; using var d = k.ExecuteReader(); while (d.Read()) _ = b.ColumnMappings.Add(d.GetString(0), d.GetString(0)); }
        if (!ident) foreach (DataRow row in table.Rows) row["id"] = (int)row["id"] + 1000; b.WriteToServer(table); return "bulk " + b.RowsCopied;
    }
    catch (SqlException e) { if (c.State != ConnectionState.Open) c.Open(); return $"!{e.Number}"; }
    catch (InvalidOperationException e) { return "!client " + e.Message; }
}
