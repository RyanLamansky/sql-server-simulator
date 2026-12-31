#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// for-clauses.cs <first seed> <count> <show>: random FOR JSON / FOR XML queries over joined tables, the text or the error compared with real
using Microsoft.Data.SqlClient; using SqlServerSimulator; using System.Globalization; using System.Text;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
await using var listener = await new Simulation().ListenLocalAsync(0, default);
using var sim = new SqlConnection($"Server=127.0.0.1,{listener.Port};User Id=sa;Password=x;TrustServerCertificate=true;Encrypt=false;Pooling=false");
using var real = new SqlConnection(Reference.Database());
sim.Open(); real.Open();
const string Setup = """
    drop table if exists fjc, fjo, fjl;
    create table fjc (cid int primary key, name nvarchar(30), vip bit, bal money, born date, x xml, note varchar(max));
    create table fjo (oid int primary key, cid int, total decimal(9, 2), at datetime, f float, r real, code char(6), g uniqueidentifier, bin varbinary(8));
    create table fjl (oid int, line smallint, sku varchar(12), qty bigint, d2 datetime2(3), dof datetimeoffset(1), tm time(2), primary key (oid, line));
    insert fjc values (1, N'Ann <&> "q"', 1, 12.5, '1980-02-29', '<a b="1">t<c/></a>', 'line1' + char(10) + 'tab' + char(9) + '\ / ' + char(39)), (2, N'Žoë 😀', 0, -0.01, null, null, ''), (3, null, null, null, '2024-12-31', '<r/><s/>', null), (4, N' sp ', 1, 1000000, '0001-01-01', '', 'x');
    insert fjo values (10, 1, 9.99, '2020-01-02T03:04:05.123', 1.5, 2.25, 'ab', '6F9619FF-8B86-D011-B42D-00C04FC964FF', 0x0102FF), (11, 1, null, '2020-01-02', 1e20, 1e-5, 'a<b', null, 0x), (12, 2, 0, null, -0.1, null, '', '00000000-0000-0000-0000-000000000000', null), (13, null, 100, '1999-12-31T23:59:59.997', 0, 0, null, null, 0x41424344);
    insert fjl values (10, 1, 'A-1', 5, '2020-01-02T03:04:05.120', '2020-01-02 03:04:05.1 +02:00', '10:11:12.13'), (10, 2, 'B&2', null, '2021-01-01', null, '00:00'), (11, 1, null, 9223372036854775807, null, '2020-01-02 00:00 -05:30', null), (12, 1, 'C', 0, '0001-01-01', '0001-01-01 00:00 +00:00', '23:59:59.99');
    """;
foreach (var c in new[] { sim, real }) { using var k = c.CreateCommand(); k.CommandText = Setup; k.ExecuteNonQuery(); }
var from = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]);
var groups = new Dictionary<string, (int N, string First)>(); var differ = 0; var errors = 0;
for (var seed = from; seed < from + count; seed++)
{
    var r = new Random(seed); string Pick(params string[] a) => a[r.Next(a.Length)]; bool Chance(int n) => r.Next(n) == 0;
    string[] C = ["name", "vip", "bal", "born", "note", "cid"], O = ["oid", "total", "at", "f", "r", "code", "g", "bin", "cid"], L = ["line", "sku", "qty", "d2", "dof", "tm"];
    var json = Chance(2); var kind = "";
    string For(bool nested)
    {
        if (json)
        {
            var mode = Pick("path", "path", "auto"); kind = nested ? kind : "json " + mode; var s = " for json " + mode;
            if (Chance(3)) s += ", root" + (Chance(2) ? $"({Pick("'r'", "'a b'", "'é\"'", "''")})" : ""); if (Chance(3)) s += ", include_null_values"; if (Chance(5)) s += ", without_array_wrapper"; return s;
        }
        else
        {
            var mode = Pick("path", "path", "auto", "raw"); kind = nested ? kind : "xml " + mode; var s = " for xml " + mode;
            if (mode != "auto" && Chance(2)) s += $"({Pick("'row'", "''", "'it'", "'a b'", "'é'")})"; if (Chance(2)) s += ", elements" + Pick("", "", " xsinil", " absent"); if (mode != "path" && Chance(6)) s += ", binary base64"; if (Chance(2)) s += ", type"; if (Chance(3)) s += ", root" + (Chance(2) ? $"({Pick("'r'", "'a b'", "'x'")})" : ""); if (mode == "raw" && Chance(12)) s += ", xmldata"; return s;
        }
    }
    string Alias() => json ? Pick("a", "b", "a.b", "a.c", "a.b.c", "x", "y", "x.y", "[a b]", "[a b.c]", "[é]", "[$q]", "z", "w") : Pick("a", "b", "@a", "@b", "a/b", "a/c", "a/@d", "a/b/@e", "text()", "data()", "*", "[a b]", "node()", "z", "w", "é", "comment()", "x/text()", "processing-instruction(p)");
    string Named(string e) { if (Chance(2)) return e; var a = Alias(); return e + " as [" + a.Trim('[', ']') + "]"; }
    string Value(int tables)
    {
        var t = r.Next(tables); var col = t == 0 ? "c." + Pick(C) : t == 1 ? "o." + Pick(O) : "l." + Pick(L);
        return r.Next(12) switch { 0 => Named(Pick("1", "'s'", "N'é'", "null", "1.50", "1e0", "cast(null as xml)", "getdate() - getdate()", "0x01")), 1 => Named($"case when {col} is null then 'n' else 'v' end"), 2 => Named($"isnull({col}, {col})"), 3 when tables > 0 => Named("c.x"), 4 => Named($"concat({col}, '<', 1)"), 5 => Named(json ? $"json_query('{Pick("{\"k\":[1,2]}", "[]", "[1,{\"a\":null}]")}')" : $"convert(xml, '{Pick("<k>1</k>", "<k a=\"1\"/>t", "")}')"), 6 when tables > 1 => Named($"(select {Named("i.sku")}, {Named("i.qty")} from fjl i where i.oid = o.oid order by i.line{For(true)})"), 7 => Named($"(select {Named("i.oid")}, {Named("i.total")} from fjo i where i.cid = c.cid order by i.oid{For(true)})"), 8 => Named($"count(*) over ()"), _ => Named(col) };
    }
    var n = 1 + r.Next(3); var cols = string.Join(", ", Enumerable.Range(0, 1 + r.Next(5)).Select(_ => Value(n)));
    var join = Pick("join", "left join"); var where = Chance(6) ? " where 1 = 0" : Chance(3) ? " where c.cid < 3" : "";
    var tablesText = "fjc c" + (n > 1 ? $" {join} fjo o on o.cid = c.cid" : "") + (n > 2 ? $" {join} fjl l on l.oid = o.oid" : "");
    var order = " order by c.cid" + (n > 1 ? ", o.oid" : "") + (n > 2 ? ", l.line" : "");
    var ns = !json && Chance(8) ? "with xmlnamespaces (" + Pick("'urn:d' as p", "default 'urn:x'", "'urn:d' as p, default 'urn:x'") + ") " : "";
    var q = $"{ns}select {cols} from {tablesText}{where}{order}{For(false)}";
    var (x, y) = (Ask(real, q), Ask(sim, q));
    if (x[0] == '!') errors++;
    if (x == y) continue;
    differ++; var both = x[0] == '!' && y[0] == '!'; var key = $"{kind} {(both ? $"err {x.Split(' ')[0]}/{y.Split(' ')[0]}" : x[0] == '!' ? "real err " + x.Split(' ')[0] : y[0] == '!' ? "sim err " + y.Split(' ')[0] : "value")}";
    var line = $"seed {seed}: {q}\n      real {Cut(x, y)}\n      sim  {Cut(y, x)}";
    if (!groups.TryGetValue(key, out var g) || line.Length < g.First.Length) groups[key] = (g.N + 1, line); else groups[key] = (g.N + 1, g.First);
}
foreach (var (k, g) in groups.OrderBy(z => z.Key.Contains(" err !") && z.Key.Contains('/')).ThenByDescending(z => z.Value.N).Take(show)) Console.WriteLine($"{g.N,4} {k}\n      {g.First}");
Console.WriteLine($"asked {count}, real refused {errors}, differ {differ}, {groups.Count} groups");
static string Cut(string a, string b) { var i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; i = Math.Max(0, i - 60); return (i > 0 ? "…" : "") + a.Substring(i, Math.Min(200, a.Length - i)).Replace("\n", "\\n"); }
static string Ask(SqlConnection c, string q)
{
    try
    {
        using var k = c.CreateCommand(); k.CommandText = q; using var d = k.ExecuteReader(); var type = d.GetDataTypeName(0); var l = new StringBuilder(type).Append(": ");
        while (d.Read()) _ = l.Append(d.IsDBNull(0) ? "~" : d.GetValue(0).ToString()); return l.ToString();
    }
    catch (SqlException e) { if (c.State != System.Data.ConnectionState.Open) c.Open(); return $"!{e.Number}/{e.State} {e.Message.Split('\n')[0]}"; }
    catch (System.Xml.XmlException e) { return "xml unreadable: " + e.Message; }
}
