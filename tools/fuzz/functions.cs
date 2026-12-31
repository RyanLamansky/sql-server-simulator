#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// functions.cs <first seed> <count> <show>: random nested built-in calls over typed columns, values, result types and errors compared with real
using Microsoft.Data.SqlClient; using SqlServerSimulator; using System.Globalization; using System.Text;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
await using var listener = await new Simulation().ListenLocalAsync(0, default);
using var sim = new SqlConnection($"Server=127.0.0.1,{listener.Port};User Id=sa;Password=x;TrustServerCertificate=true;Encrypt=false;Pooling=false");
using var real = new SqlConnection(Reference.Database());
sim.Open(); real.Open();
const string Setup = """
    drop table if exists ff;
    create table ff (id int not null, i int, bi bigint, si smallint, ti tinyint, b bit, dc decimal(9, 2), d3 decimal(20, 6), m money, sm smallmoney, f float, r real, vc varchar(20), nv nvarchar(20), ch char(6), nc nchar(5), vm varchar(max), vb varbinary(10), dt datetime, d2 datetime2(3), da date, tm time(2), sd smalldatetime, dof datetimeoffset(1), g uniqueidentifier);
    insert ff values (1, 5, 5000000000, -7, 200, 1, 12.34, -0.000123, 1234.5678, -1.5, 1.5e0, 2.5, 'Hello World', N'Žluťoučký', 'ab', N'xyz', 'lorem ipsum', 0x0102FF, '2020-02-29T13:14:15.123', '2021-12-31T23:59:59.999', '1999-01-01', '08:09:10.12', '2022-06-15T10:30:00', '2020-01-01 00:00:00.5 +02:00', '6F9619FF-8B86-D011-B42D-00C04FC964FF'),
     (2, -12, -3, 0, 0, 0, -99999.99, 123456.654321, 0, 0, -0.1, -3.25, '', N'', '', N'', '', 0x, '1900-01-01', '0001-01-01', '0001-01-01', '00:00:00', '1900-01-01', '9999-12-31 23:59:59.9 +00:00', '00000000-0000-0000-0000-000000000000'),
     (3, 0, 1, 1, 1, null, 0.5, 1, 0.01, 1, 1e10, 1e5, ' a,b;c ', N'  ß ', 'a b ', N' é', ' x ', 0x41424344, '2024-12-31T23:59:59.997', '2024-03-10T02:30:00', '2024-02-29', '23:59:59.99', '2024-02-29T23:59:00', '2024-06-30 12:00:00 -05:30', null),
     (4, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null),
     (5, 2147483647, 9223372036854775807, 32767, 255, 1, 9999999.99, 99999999999999.999999, 922337203685477.5807, 214748.3647, 0, 0, '123', N'-4.5', '7', N'12', '2020-01-02', 0x00, '9999-12-31T23:59:59.997', '9999-12-31T23:59:59.999', '9999-12-31', '12:00:00', '2079-06-06T23:59:00', '0001-01-01 00:00:00 +00:00', 'FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF');
    """;
foreach (var c in new[] { sim, real }) { using var k = c.CreateCommand(); k.CommandText = Setup; k.ExecuteNonQuery(); }
var where = Environment.GetEnvironmentVariable("CTX") == "1"; var from = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]);
var groups = new Dictionary<string, (int N, string First)>(); var differ = 0; var errors = 0; var values = 0; var types = 0;
for (var seed = from; seed < from + count; seed++)
{
    var r = new Random(seed); string Pick(params string[] a) => a[r.Next(a.Length)]; var used = new List<string>();
    string F(string name, params string[] a) { used.Add(name); return $"{name}({string.Join(", ", a)})"; }
    string Int(int d) => d <= 0 || r.Next(3) == 0 ? Pick("i", "si", "ti", "bi", "b", "id", "0", "1", "2", "3", "-1", "5", "10", "null", "i", "2147483647") : r.Next(26) switch
    {
        0 => F("len", Str(d - 1)), 1 => F("datalength", Any(d - 1)), 2 => F("charindex", Str(d - 1), Str(d - 1)), 3 => F("charindex", Str(d - 1), Str(d - 1), Int(d - 1)), 4 => F("patindex", Pick("'%a%'", "'%[0-9]%'", "N'%[^a-z]%'", "'x%'"), Str(d - 1)), 5 => F("ascii", Str(d - 1)), 6 => F("unicode", Str(d - 1)),
        7 => F("datediff", Part(), Date(d - 1), Date(d - 1)), 8 => F("datepart", Part(), Date(d - 1)), 9 => F(Pick("year", "month", "day"), Date(d - 1)), 10 => F("abs", Int(d - 1)), 11 => F("sign", Num(d - 1)), 12 => $"({Int(d - 1)} {Pick("+", "-", "*", "/", "%", "&", "|", "^")} {Int(d - 1)})", 13 => F("isnumeric", Any(d - 1)), 14 => F("isdate", Str(d - 1)),
        15 => F("difference", Str(d - 1), Str(d - 1)), 16 => F("checksum", Any(d - 1)), 17 => F("isnull", Int(d - 1), Int(d - 1)), 18 => F("coalesce", Int(d - 1), Int(d - 1)), 19 => F("nullif", Int(d - 1), Int(d - 1)), 20 => F("iif", Bool(d - 1), Int(d - 1), Int(d - 1)), 21 => F(Pick("convert", "try_convert"), Pick("int", "bigint", "smallint", "tinyint", "bit"), Any(d - 1)), 22 => F("choose", Int(d - 1), Int(d - 1), Int(d - 1)), 23 => F("datediff_big", Part(), Date(d - 1), Date(d - 1)), 24 => F("bit_count", Int(d - 1)), _ => "(-" + Int(d - 1) + ")",
    };
    string Num(int d) => d <= 0 || r.Next(3) == 0 ? Pick("dc", "d3", "m", "sm", "f", "r", "i", "1.5", "0.1", "-2.25", "1e2", "$3.5", "null", "100") : r.Next(22) switch
    {
        0 => F("abs", Num(d - 1)), 1 => F(Pick("ceiling", "floor"), Num(d - 1)), 2 => F("round", Num(d - 1), Int(0)), 3 => F("round", Num(d - 1), Pick("0", "1", "-1", "2"), Pick("0", "1")), 4 => F("power", Num(d - 1), Int(0)), 5 => F("sqrt", Num(d - 1)), 6 => F("square", Num(d - 1)), 7 => F(Pick("exp", "log", "log10", "sin", "cos", "tan", "atan", "asin", "acos", "cot"), Num(d - 1)),
        8 => $"({Num(d - 1)} {Pick("+", "-", "*", "/", "%")} {Num(d - 1)})", 9 => F("isnull", Num(d - 1), Num(d - 1)), 10 => F("coalesce", Num(d - 1), Num(d - 1)), 11 => F("nullif", Num(d - 1), Num(d - 1)), 12 => F("iif", Bool(d - 1), Num(d - 1), Num(d - 1)), 13 => F(Pick("convert", "try_convert"), Pick("decimal(10, 3)", "money", "float", "real", "numeric(18, 0)", "smallmoney"), Any(d - 1)), 14 => F("degrees", Num(d - 1)), 15 => F("radians", Num(d - 1)), 16 => F("atn2", Num(d - 1), Num(d - 1)),
        17 => F("greatest", Num(d - 1), Num(d - 1)), 18 => F("least", Num(d - 1), Num(d - 1)), 19 => F("log", Num(d - 1), Num(0)), 20 => F("sign", Num(d - 1)), _ => Int(d - 1),
    };
    string Str(int d) => d <= 0 || r.Next(3) == 0 ? Pick("vc", "nv", "ch", "nc", "vm", "'a'", "N'b'", "' '", "''", "'abc def'", "'12'", "null", "N'é'", "vc", "nv") : r.Next(38) switch
    {
        0 => F("left", Str(d - 1), Int(d - 1)), 1 => F("right", Str(d - 1), Int(d - 1)), 2 => F("substring", Str(d - 1), Int(d - 1), Int(d - 1)), 3 => F(Pick("upper", "lower"), Str(d - 1)), 4 => F(Pick("ltrim", "rtrim", "trim"), Str(d - 1)), 5 => F("replace", Str(d - 1), Str(d - 1), Str(d - 1)), 6 => F("stuff", Str(d - 1), Int(d - 1), Int(d - 1), Str(d - 1)), 7 => F("replicate", Str(d - 1), Pick("0", "1", "2", "3", "ti", "-1", "id")),
        8 => F("reverse", Str(d - 1)), 9 => F("space", Pick("0", "1", "3", "id", "-1")), 10 => F("concat", Any(d - 1), Any(d - 1)), 11 => F("concat_ws", Str(d - 1), Any(d - 1), Any(d - 1)), 12 => F("quotename", Str(d - 1)), 13 => F("quotename", Str(d - 1), Pick("'\"'", "'('", "''''", "'<'", "'x'")), 14 => F("char", Int(d - 1)), 15 => F("nchar", Int(d - 1)), 16 => F("str", Num(d - 1)), 17 => F("str", Num(d - 1), Pick("5", "10", "3", "id"), Pick("0", "2", "1")),
        18 => F("soundex", Str(d - 1)), 19 => F("translate", Str(d - 1), Pick("'ab'", "N'lo'"), Pick("'xy'", "N'12'")), 20 => $"({Str(d - 1)} + {Str(d - 1)})", 21 => F("isnull", Str(d - 1), Str(d - 1)), 22 => F("coalesce", Str(d - 1), Str(d - 1)), 23 => F("nullif", Str(d - 1), Str(d - 1)), 24 => F("iif", Bool(d - 1), Str(d - 1), Str(d - 1)), 25 or 26 => F(Pick("convert", "try_convert"), Pick("varchar(10)", "nvarchar(30)", "char(8)", "varchar", "nvarchar(max)", "varchar(30)", "nchar(12)"), Any(d - 1)),
        27 => F("convert", Pick("varchar(30)", "nvarchar(40)", "char(10)"), Date(d - 1), Pick("0", "1", "101", "103", "112", "120", "121", "126", "127", "130", "131", "8", "14", "9", "13", "3", "106", "107", "109")), 28 => F("format", Num(d - 1), Pick("'N2'", "'0.00'", "'C'", "'D4'", "'#,##0'", "'P1'", "'E2'")), 29 => F("format", Date(d - 1), Pick("'yyyy-MM-dd'", "'d'", "'MMM dd'", "'HH:mm:ss'", "'dddd'", "'g'")), 30 => F("datename", Part(), Date(d - 1)), 31 => F("string_escape", Str(d - 1), "'json'"), 32 => F("choose", Int(d - 1), Str(d - 1), Str(d - 1)), 33 => F("greatest", Str(d - 1), Str(d - 1)), 34 => F("convert", "varchar(20)", Pick("f", "r", "m", "dc", "vb"), Pick("0", "1", "2", "3")), 35 => F("ltrim", Str(d - 1), Str(0)), 36 => F("least", Str(d - 1), Str(d - 1)), _ => F("trim", Str(0) + " from " + Str(d - 1)).Replace("(,", "("),
    };
    string Part() => Pick("year", "quarter", "month", "dayofyear", "day", "week", "weekday", "hour", "minute", "second", "millisecond", "iso_week", "microsecond", "nanosecond", "tzoffset");
    string Date(int d) => d <= 0 || r.Next(3) == 0 ? Pick("dt", "d2", "da", "tm", "sd", "dof", "'2020-05-06'", "'2021-01-31 10:11:12'", "null", "dt", "d2", "da") : r.Next(15) switch
    {
        0 or 1 => F("dateadd", Part(), Int(0), Date(d - 1)), 2 => F("eomonth", Date(d - 1)), 3 => F("eomonth", Date(d - 1), Int(0)), 4 => F("datetrunc", Part(), Date(d - 1)), 5 => F("switchoffset", "dof", Pick("'+03:00'", "'-08:00'", "60")), 6 => F("todatetimeoffset", Pick("dt", "d2", "da"), Pick("'+03:00'", "-120")), 7 => F(Pick("convert", "try_convert"), Pick("date", "datetime", "datetime2(1)", "time(0)", "smalldatetime", "datetimeoffset(3)", "datetime2"), Any(d - 1)), 8 => F("isnull", Date(d - 1), Date(d - 1)), 9 => F("coalesce", Date(d - 1), Date(d - 1)), 10 => F("nullif", Date(d - 1), Date(d - 1)), 11 => F("iif", Bool(d - 1), Date(d - 1), Date(d - 1)), 12 => F("datefromparts", Pick("2020", "i", "1999"), Pick("1", "2", "ti"), Pick("1", "30", "id")), 13 => F("datetime2fromparts", "2020", "id", "5", "6", "7", "8", "id", Pick("3", "7", "0")), _ => F("date_bucket", Pick("day", "week", "month", "hour"), Pick("1", "3", "id"), Pick("d2", "dt", "da", "dof")),
    };
    string Bin(int d) => d <= 0 ? Pick("vb", "0x", "0x41", "0x0102") : r.Next(5) switch { 0 => F("convert", Pick("varbinary(8)", "binary(4)", "varbinary(max)"), Any(d - 1)), 1 => F("hashbytes", Pick("'MD5'", "'SHA2_256'"), Pick(Str(d - 1), "vb")), 2 => F("substring", Bin(d - 1), Int(0), Int(0)), 3 => $"({Bin(d - 1)} + {Bin(d - 1)})", _ => F("isnull", Bin(d - 1), Bin(d - 1)) };
    string Any(int d) => r.Next(9) switch { 0 or 1 => Int(d), 2 or 3 => Num(d), 4 or 5 or 6 => Str(d), 7 => Date(d), _ => r.Next(3) == 0 ? Pick("g", "b") : Bin(d) };
    string Bool(int d) => r.Next(6) switch { 0 => $"{Int(d)} > {Int(d)}", 1 => $"{Str(d)} = {Str(d)}", 2 => $"{Num(d)} <= {Num(d)}", 3 => $"{Any(d)} is null", 4 => $"{Str(d)} like {Pick("'%a%'", "'_b%'", "N'%'")}", _ => $"{Date(d)} < {Date(d)}" };
    var depth = 1 + r.Next(3); var expr = r.Next(7) switch { 0 => Int(depth), 1 => Num(depth), 2 or 3 => Str(depth), 4 => Date(depth), 5 => Bin(depth), _ => Any(depth) };
    if (used.Count == 0) continue;
    var q = $"select {expr} v from ff order by id";
    if (where)
    {
        string Mixed(int d) => r.Next(14) switch
        {
            0 or 1 => $"{Any(d)} {Pick("=", "<>", "<", ">", "<=", ">=")} {Any(d)}", 2 => $"{Str(d)} {Pick("=", "<>", "<")} {Int(d)}", 3 => $"{Num(d)} {Pick("=", ">", "<>")} {Str(d)}", 4 => $"{Date(d)} {Pick("=", ">", "<>")} {Str(d)}", 5 => $"{Any(d)} in ({Any(d)}, {Any(d)})", 6 => $"{Str(d)} in ({Str(d)}, {Str(d)}, null)", 7 => $"{Any(d)} between {Any(d)} and {Any(d)}",
            8 => $"{Str(d)} + case when {Bool(d)} then {Str(d)} else null end = {Str(d)}", 9 => $"case {Any(d)} when {Any(d)} then 1 when {Any(d)} then 2 else 3 end = {Int(d)}", 10 => $"{Any(d)} is {Pick("", "not ")}null", 11 => $"({Mixed(d)} {Pick("and", "or")} {Mixed(d)})", 12 => $"not ({Mixed(d)})", _ => $"{Str(d)} {Pick("", "not ")}like {Str(d)}",
        };
        var predicate = Mixed(r.Next(3)); used.Insert(0, "where"); expr = predicate;
        q = r.Next(6) switch
        {
            0 => $"select count(*) v from ff having count(case when {predicate} then 1 end) >= 0", 1 => $"select a.id v from ff a cross apply (select {Any(1)} z from ff b where b.id = a.id) x where a.id in (select id from ff where {predicate}) order by a.id",
            2 => $"update ff set vc = {Str(1)} where {predicate}; select count(*) v from ff where vc is null", 3 => $"declare @t table (id int, v varchar(max)); insert @t select id, {Str(1)} from ff where {predicate}; select v from @t order by id", _ => $"select id v from ff where {predicate} order by id",
        };
        if (q.StartsWith("update")) q = $"begin tran; {q}; rollback";
        expr = q;
    }
    var (x, y) = (Ask(real, q), Ask(sim, q));
    if (x.Error) errors++;
    if (x.Text == y.Text && x.Type == y.Type) continue;
    differ++; var kind = x.Error && y.Error ? "err/err" : x.Error ? "real err" : y.Error ? "sim err" : x.Text != y.Text ? "value" : "type"; if (kind == "value") values++; if (kind == "type") types++;
    var key = kind == "err/err" ? $"err {x.Text.Split(' ')[0]} / {y.Text.Split(' ')[0]}" : kind.EndsWith("err") ? $"{kind} {(x.Error ? x.Text : y.Text).Split(' ')[0]} {used[0]}" : $"{kind} {used[0]}";
    var line = $"seed {seed}: {expr}\n      real {x.Type} {Cut(x.Text, y.Text)}\n      sim  {y.Type} {Cut(y.Text, x.Text)}"; 
    if (!groups.TryGetValue(key, out var g) || line.Length < g.First.Length) groups[key] = (g.N + 1, line); else groups[key] = (g.N + 1, g.First);
}
foreach (var (k, g) in groups.OrderBy(z => z.Key.StartsWith("err")).ThenByDescending(z => z.Value.N).Take(show)) Console.WriteLine($"{g.N,4} {k}\n      {g.First}");
Console.WriteLine($"asked {count}, real refused {errors}, differ {differ} (values {values}, types {types}), {groups.Count} groups");
static string Cut(string a, string b) { var i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++; i = Math.Max(0, i - 25); return (i > 0 ? "…" : "") + a.Substring(i, Math.Min(90, a.Length - i)); }
static (string Text, string Type, bool Error) Ask(SqlConnection c, string q)
{
    var type = "";
    try
    {
        using var k = c.CreateCommand(); k.CommandText = q; using var d = k.ExecuteReader(); var s = d.GetColumnSchema()[0]; type = $"{s.DataTypeName}({s.ColumnSize},{s.NumericPrecision},{s.NumericScale}){(s.AllowDBNull == true ? "?" : "")}";
        var l = new List<string>(); while (d.Read()) l.Add(d.IsDBNull(0) ? "~" : s.DataTypeName is "decimal" or "numeric" ? d.GetSqlDecimal(0).ToString() : d.GetValue(0) switch { byte[] b => Convert.ToHexString(b), double f => f.ToString("R"), float f => f.ToString("R"), DateTime t => t.ToString("O"), DateTimeOffset t => t.ToString("O"), TimeSpan t => t.ToString("c"), var v => v.ToString() }); return (string.Join("|", l), type, false);
    }
    catch (SqlException e) { if (c.State != System.Data.ConnectionState.Open) c.Open(); if (c.State == System.Data.ConnectionState.Open) try { using var k = c.CreateCommand(); k.CommandText = "if @@trancount > 0 rollback"; k.ExecuteNonQuery(); } catch (SqlException) { } return ($"!{e.Number} {e.State} {e.Message.Split('\n')[0]}", type, true); }
}
