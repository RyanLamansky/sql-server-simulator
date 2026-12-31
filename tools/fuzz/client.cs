#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
using System.Collections; using System.Data; using System.Data.Common; using System.Data.SqlTypes; using System.Globalization; using System.Reflection; using System.Text; using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient; using SqlServerSimulator;
// client.cs <par|get|schema|seq|tvp|bulk> <first seed> <count> [show]: the in-process client classes beside SqlClient's own
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var mode = args[0]; var first = int.Parse(args[1]); var count = int.Parse(args[2]); var show = args.Length > 3 ? int.Parse(args[3]) : 40;
if (mode == "bulk" && Environment.GetEnvironmentVariable("WIRE") != "1") { Console.Error.WriteLine("SqlBulkCopy takes SqlClient's own connection: bulk needs WIRE=1."); return; }
var mars = Environment.GetEnvironmentVariable("MARS") == "1" ? ";MultipleActiveResultSets=true" : "";
DbConnection Real() => new SqlConnection(Reference.Database() + mars);
var simulation = new Simulation();
using (var c = simulation.CreateDbConnection()) { c.Open(); Exec(c, "create database zz_fuzz"); }
await using var listener = await simulation.ListenLocalAsync(0, default);
var wire = Environment.GetEnvironmentVariable("WIRE") == "1";
DbConnection Sim() { if (wire) { var w = new SqlConnection($"Server=127.0.0.1,{listener.Port};User Id=sa;Password=x;TrustServerCertificate=true;Encrypt=false;Pooling=false;Database=zz_fuzz" + mars); w.Open(); return w; } var c = simulation.CreateDbConnection(); c.ConnectionString = "Data Source=x;Initial Catalog=zz_fuzz" + mars; c.Open(); return c; }
var groups = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
var asked = 0; var sources = new DbConnection?[2];
void Differ(string group, string text) { if (!groups.TryGetValue(group, out var l)) groups[group] = l = []; l.Add(text); }
var setup = new[] {
  "drop table if exists cl_line, cl_item, cl_bare, cl_two; drop view if exists cl_v, cl_w; drop procedure if exists cl_p, cl_o, cl_tp; drop type if exists cl_tt",
  "create table cl_item (Id int identity primary key, Name nvarchar(40) not null, Price decimal(9,2), Stamp rowversion, Total as (Price * 2), Doc xml, Blob varbinary(max), Note varchar(max), At datetime2(3), Code char(5) constraint cl_u3 unique, Flag bit not null default 1)",
  "create table cl_line (ItemId int not null references cl_item(Id), No smallint not null, Qty float, Txt text, Img image, G uniqueidentifier rowguidcol default newid(), V sql_variant, M money, primary key (ItemId, No))",
  "create table cl_bare (a int, b varchar(10), c time(0))",
  "create table cl_two (x int not null constraint cl_u1 unique, y bigint not null constraint cl_u2 unique, z real)",
  "drop synonym if exists cl_s, cl_sd, cl_sv", "create synonym cl_s for cl_item", "create synonym cl_sd for dbo.cl_line", "create view cl_w as select Id, Name, Price from cl_item", "create synonym cl_sv for cl_w", "create view cl_v as select i.Id, i.Name, l.No, l.Qty, i.Price + 1 as More from cl_item i join cl_line l on l.ItemId = i.Id",
  "create procedure cl_p @i int = 5, @s nvarchar(10) = N'd', @o int output, @t varchar(6) output, @d decimal(9,3) = null output as set @o = @i + 1; set @t = @s; set @d = 1.5; select @i i, @s s; return @i * 2",
  "insert cl_item (Name, Price, Doc, Blob, Note, At, Code) values (N'one', 1.25, '<a/>', 0x0102, 'nn', '2024-01-02 03:04:05.678', 'ab'), (N'two', null, null, null, null, null, 'cd'); insert cl_line (ItemId, No, Qty, Txt, Img, V, M) values (1, 1, 1.5, 'txt', 0x05, cast(7 as sql_variant), 3.5), (1, 2, null, null, null, cast(N'vv' as sql_variant), null); insert cl_bare values (1, 'x', '01:02:03'), (2, null, null), (3, 'zzz', null); insert cl_two values (1, 2, 3)" };
void Exec(DbConnection c, string sql) { using var k = c.CreateCommand(); k.CommandText = sql; k.ExecuteNonQuery(); }
string Err(Exception e) => e is TargetInvocationException { InnerException: { } inner } ? Err(inner) : e.GetType().Name.Replace("SimulatedSql", "Sql") + (e is DbException d && e.GetType().Name.EndsWith("SqlException") ? " " + Number(d) : "") + ": " + Clean(e.Message);
int Number(DbException e) => e is SqlException s ? s.Number : ((SimulatedSqlException)e).Number;
string Clean(string s) => Regex.Replace(Cleaned(s), "#[0-9A-F]{8}\\b", "#table");
string Cleaned(string s) => Regex.Replace(Environment.GetEnvironmentVariable("ASYNC") == "1" ? Regex.Replace(s, @"BeginExecute(NonQuery|Reader)(Async)?|Execute(NonQuery|Reader|Scalar)(Async)?|(Read|NextResult|GetFieldValue|IsDBNull|GetValue|CheckDataIsReady)(Async)?", "#") : s, "SimulatedDb(Connection|Command|DataReader|Transaction|Parameter)", "Sql$1").Replace("\r\n", "\n").Replace("zzz", "zzz").Split('\n')[0];
string Text(object? v) => v switch {
  null => "null", DBNull => "DBNull", byte[] b => $"byte[{b.Length}] {Convert.ToHexString(b.Length > 24 ? b[..24] : b)}", char[] c => $"char[{c.Length}] {new string(c)}",
  string s => $"string[{s.Length}] {(s.Length > 40 ? s[..40] : s)}", Stream m => "Stream " + Text(All(m)), TextReader r => "TextReader " + Text(r.ReadToEnd()), System.Xml.XmlReader x => "XmlReader " + Xml(x),
  DateTime t => $"DateTime {t:O} {t.Kind}", DateTimeOffset t => $"DateTimeOffset {t:O}", float f => "Single " + f.ToString("R"), double f => "Double " + f.ToString("R"), SqlXml x => "SqlXml " + (x.IsNull ? "Null" : x.Value), SqlBytes b => "SqlBytes " + (b.IsNull ? "Null" : Text(b.Value)), SqlBinary b => "SqlBinary " + (b.IsNull ? "Null" : Text(b.Value)), SqlDecimal d => $"SqlDecimal {d}" + (d.IsNull ? "" : $" ({d.Precision},{d.Scale})"), SqlString s => $"SqlString {s}" + (s.IsNull ? "" : $" {s.LCID} {s.SqlCompareOptions}"),
  decimal d => $"Decimal {d}", Type t => "Type " + t.Name, IFormattable f => $"{v.GetType().Name} {f.ToString(null, CultureInfo.InvariantCulture)}", _ => $"{v.GetType().Name} {v}" };
string Xml(System.Xml.XmlReader x) { try { x.MoveToContent(); return x.ReadOuterXml(); } catch (Exception e) { return e.GetType().Name; } }
byte[] All(Stream m) { using var o = new MemoryStream(); m.CopyTo(o); return o.ToArray(); }
string Try(Func<object?> f) { try { return Text(f()); } catch (Exception e) { return "! " + Err(e); } }

using var real = Real(); real.Open(); using var sim = Sim();
foreach (var s in setup) { Exec(real, s); Exec(sim, s); }
var clock = System.Diagnostics.Stopwatch.StartNew();
for (var seed = first; seed < first + count && clock.Elapsed.TotalSeconds < 110; seed++)
{
  switch (mode) { case "par": Par(seed); break; case "get": Get(seed); break; case "schema": Schema(seed); break; case "seq": Seq(seed); break; case "tvp": Tvp(seed); break; case "bulk": Bulk(seed); break; }
  asked++;
}
if (Environment.GetEnvironmentVariable("ALL") is { } all) File.WriteAllLines(all, groups.SelectMany(g => g.Value.Select(x => x.Replace("\n", "  |  "))));
foreach (var (g, l) in groups.OrderByDescending(p => p.Value.Count).Take(show)) { Console.WriteLine($"{l.Count,5} {g}"); Console.WriteLine("      " + l.MinBy(x => x.Length)!.Replace("\n", "\n      ")); }
Console.WriteLine($"asked {asked}, differ {groups.Sum(g => g.Value.Count)}, {groups.Count} groups, {clock.Elapsed.TotalSeconds:0} s");
if (mode is "seq" or "schema" or "par" or "get") { using var again = Real(); again.Open(); Exec(again, setup[0]); }

void Par(int seed)
{
  var r = new Random(seed);
  T Pick<T>(params T[] a) => a[r.Next(a.Length)];
  var values = new (string N, Func<object?> V)[] {
    ("5", () => 5), ("-7L", () => -7L), ("short", () => (short)-3), ("byte", () => (byte)200), ("sbyte", () => (sbyte)-5), ("uint", () => 7u), ("ulong", () => 8ul), ("ushort", () => (ushort)9), ("true", () => true), ("'c'", () => 'c'), ("char[]", () => "abc".ToCharArray()),
    ("\"abc\"", () => "abc"), ("\"\"", () => ""), ("\"ab  \"", () => "ab  "), ("s4000", () => new string('x', 4000)), ("s4001", () => new string('x', 4001)), ("\"ż\"", () => "ż"), ("\"12\"", () => "12"), ("\"1.5\"", () => "1.5"), ("\"2024-05-06\"", () => "2024-05-06"), ("\"true\"", () => "true"),
    ("b0", () => Array.Empty<byte>()), ("b3", () => new byte[] { 1, 2, 3 }), ("b8000", () => new byte[8000]), ("b8001", () => new byte[8001]), ("guid", () => new Guid("11112222-3333-4444-5555-666677778888")),
    ("dt", () => new DateTime(2024, 5, 6, 7, 8, 9, 123).AddTicks(4567)), ("dt0", () => DateTime.MinValue), ("dtMax", () => DateTime.MaxValue), ("dt1753", () => new DateTime(1753, 1, 1)), ("dto", () => new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.FromHours(3)).AddTicks(1234)), ("ts", () => new TimeSpan(0, 1, 2, 3, 456)), ("tsNeg", () => TimeSpan.FromHours(-1)), ("ts25", () => TimeSpan.FromHours(25)),
    ("dateonly", () => new DateOnly(2024, 5, 6)), ("timeonly", () => new TimeOnly(7, 8, 9, 10)), ("1.50m", () => 1.50m), ("0m", () => 0m), ("bigm", () => 12345678901234567890.123456m), ("maxm", () => decimal.MaxValue), ("-0.0001m", () => -0.0001m), ("1e10", () => 1e10), ("0.1", () => 0.1), ("0.1f", () => 0.1f), ("1e300", () => 1e300),
    ("DBNull", () => DBNull.Value), ("null", () => null), ("enum", () => DayOfWeek.Friday), ("SqlInt32", () => new SqlInt32(4)), ("SqlString", () => new SqlString("ss")), ("SqlDecimal", () => SqlDecimal.Parse("123.4500")), ("SqlInt32.Null", () => SqlInt32.Null), ("SqlString.Null", () => SqlString.Null), ("SqlMoney", () => new SqlMoney(2.5m)), ("SqlDateTime", () => new SqlDateTime(2024, 1, 2)), ("SqlBinary", () => new SqlBinary([9, 8])), ("SqlBytes", () => new SqlBytes([7, 6])), ("SqlChars", () => new SqlChars("chars")), ("SqlGuid", () => new SqlGuid("11112222-3333-4444-5555-666677778888")), ("SqlBoolean", () => SqlBoolean.True), ("SqlByte", () => new SqlByte(3)), ("SqlDouble", () => new SqlDouble(1.25)), ("SqlXml", () => new SqlXml(System.Xml.XmlReader.Create(new StringReader("<a>1</a>")))),
    ("Stream", () => new MemoryStream([1, 2, 3, 4])), ("StringReader", () => new StringReader("from reader")), ("Version", () => new Version(1, 2)), ("int[]", () => new[] { 1, 2 }), ("Int128", () => (Int128)3), ("Half", () => (Half)1.5) };
  var (vn, make) = Pick(values);
  var dbTypes = Enum.GetValues<DbType>(); DbType? type = r.Next(2) == 0 ? Pick(dbTypes) : null; var typeFirst = r.Next(2) == 0;
  int? size = r.Next(4) == 0 ? Pick(-1, 0, 1, 2, 5, 10, 4000, 8000, 8001) : null; byte? precision = r.Next(6) == 0 ? Pick<byte>(0, 5, 18, 38, 39) : null; byte? scale = r.Next(6) == 0 ? Pick<byte>(0, 2, 7, 10) : null;
  var direction = Pick(ParameterDirection.Input, ParameterDirection.Input, ParameterDirection.Input, ParameterDirection.InputOutput, ParameterDirection.Output);
  var texts = direction == ParameterDirection.Input ? new[] { "select @p v", "select @p v", "select @p v", "select case when @p is null then 1 else 0 end v", "select 1 v where @p = @p", "declare @x sql_variant = @p; select cast(sql_variant_property(@x, 'BaseType') as varchar(20)) + ':' + cast(sql_variant_property(@x, 'MaxLength') as varchar(9)) + ':' + cast(sql_variant_property(@x, 'Precision') as varchar(9)) + ':' + cast(sql_variant_property(@x, 'Scale') as varchar(9)) v", "select Name v from cl_item where Name = @p", "select a v from cl_bare where a = @p", "cl_p:@i", "cl_p:@s" }
    : ["set @p = 5; select 1 v", "set @p = 'abcdef'; select @p v", "set @p = null", "set @p = 1.23456", "set @p = '2024-05-06 07:08:09.1234567'", "select 1 v", "set @p = 0x010203040506", "cl_p:@o", "cl_p:@t", "cl_p:@d", "cl_p:@RETURN"];
  var text = Pick(texts);
  var label = $"{vn}{(type is { } t0 ? (typeFirst ? " after " : " then ") + "DbType." + t0 : "")}{(size is { } s0 ? " Size=" + s0 : "")}{(precision is { } p0 ? " Precision=" + p0 : "")}{(scale is { } c0 ? " Scale=" + c0 : "")} {direction} : {text}";
  List<string> Run(DbConnection c)
  {
    var o = new List<string>();
    using var k = c.CreateCommand(); var p = k.CreateParameter();
    var name = "@p"; if (text.StartsWith("cl_p:")) { name = text[5..]; k.CommandText = "cl_p"; k.CommandType = CommandType.StoredProcedure; } else k.CommandText = text;
    o.Add("set " + Try(() => {
      p.ParameterName = name == "@RETURN" ? "@r" : name; p.Direction = name == "@RETURN" ? ParameterDirection.ReturnValue : direction;
      if (typeFirst && type is { } t1) p.DbType = t1; p.Value = make(); if (!typeFirst && type is { } t2) p.DbType = t2;
      if (size is { } s) p.Size = s; if (precision is { } q) p.Precision = q; if (scale is { } e) p.Scale = e; return $"{p.DbType}"; }));
    o.Add("props " + Try(() => $"{p.DbType} {p.Size} {p.Precision} {p.Scale} {p.IsNullable}"));
    o.Add("add " + Try(() => k.Parameters.Add(p)));
    if (text.StartsWith("cl_p:") && name != "@o") { var q = k.CreateParameter(); q.ParameterName = "@o"; q.DbType = DbType.Int32; q.Direction = ParameterDirection.Output; k.Parameters.Add(q); }
    if (text.StartsWith("cl_p:") && name != "@t") { var q = k.CreateParameter(); q.ParameterName = "@t"; q.DbType = DbType.AnsiString; q.Size = 6; q.Direction = ParameterDirection.Output; k.Parameters.Add(q); }
    o.Add("run " + Try(() => {
      using var d = k.ExecuteReader(); var b = new StringBuilder();
      do { for (var i = 0; i < d.FieldCount; i++) b.Append(d.GetDataTypeName(i)).Append(' ').Append(d.GetFieldType(i).Name).Append(' '); if (d.FieldCount > 0) { var st = d.GetSchemaTable()!.Rows[0]; b.Append($"[{st["ColumnSize"]},{st["NumericPrecision"]},{st["NumericScale"]}] "); } while (d.Read()) b.Append(Text(d.GetValue(0))).Append(';'); } while (d.NextResult());
      return b.ToString(); }));
    o.Add("after " + Try(() => $"{Text(p.Value is Stream or TextReader ? "rd" : p.Value)} | {p.DbType} {p.Size}"));
    return o;
  }
  Compare("", label, Run(real), Run(sim), true);
}

void Compare(string prefix, string label, List<string> a, List<string> b, bool one)
{
  for (var i = 0; i < Math.Max(a.Count, b.Count); i++)
  {
    var x = i < a.Count ? a[i] : "-"; var y = i < b.Count ? b[i] : "-"; if (x == y) continue;
    string K(string s) => s.Contains("! ") ? Regex.Replace(s[..Math.Min(s.Length, 90)], @"[0-9]+(?=[^0-9])|'[^']*'", "#") : Regex.Replace(s, @"[^ A-Za-z\[\]].*$", "");
    Differ(prefix + K(x) + "  <>  " + K(y), $"{label}\nreal {x[..Math.Min(330, x.Length)]}\nsim  {y[..Math.Min(330, y.Length)]}"); if (one) return;
  }
}

void Get(int seed)
{
  var r = new Random(seed); T Pick<T>(params T[] a) => a[r.Next(a.Length)];
  var exprs = new[] { "cast(5 as int)", "cast(300 as smallint)", "cast(200 as tinyint)", "cast(5000000000 as bigint)", "cast(1 as bit)", "cast(0 as bit)", "cast(1.50 as decimal(9,2))", "cast(3 as decimal(9,0))", "cast(12345678901234567890.123456789 as decimal(38,9))", "cast(1.5 as numeric(5,1))", "cast(2.5 as money)", "cast(2.5 as smallmoney)", "cast(1.25 as float)", "cast(0.1 as real)", "cast('ab' as varchar(10))", "cast('ab' as char(4))", "cast(N'żó' as nvarchar(10))", "cast(N'żó' as nchar(4))", "cast('' as varchar(5))", "cast('abc' as varchar(max))", "cast(N'abc' as nvarchar(max))", "cast('txt' as text)", "cast(N'txt' as ntext)", "cast(0x0102 as image)", "cast(0x010203 as varbinary(10))", "cast(0x0102 as binary(4))", "cast(0x010203 as varbinary(max))", "cast(0x as varbinary(5))", "cast('2024-05-06' as date)", "cast('2024-05-06 07:08:09.123' as datetime)", "cast('2024-05-06 07:08' as smalldatetime)", "cast('2024-05-06 07:08:09.1234567' as datetime2)", "cast('2024-05-06 07:08:09.12' as datetime2(2))", "cast('07:08:09.1234567' as time)", "cast('07:08:09' as time(0))", "cast('2024-05-06 07:08:09.1234567 +03:00' as datetimeoffset)", "cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)", "cast('<a>1</a>' as xml)", "cast(cast(5 as int) as sql_variant)", "cast(N'v' as sql_variant)", "cast(cast('2024-05-06' as date) as sql_variant)", "cast(cast(1.5 as decimal(5,2)) as sql_variant)", "cast(0x01 as sql_variant)", "cast(cast(2.5 as money) as sql_variant)", "cast('12' as varchar(5))", "cast('true' as varchar(5))" }; if (Environment.GetEnvironmentVariable("NEW") == "1") exprs = ["cast('[1,2]' as vector(2))", "cast('{\"a\":1}' as json)"];
  var e = Pick(exprs); if (r.Next(5) == 0) e = Regex.Replace(e, @"^cast\(.* as ([^ ]+)\)$", "cast(null as $1)");
  var behavior = Pick(CommandBehavior.Default, CommandBehavior.Default, CommandBehavior.SequentialAccess);
  var getters = new (string N, Func<DbDataReader, object?> F)[] {
    ("GetValue", d => d.GetValue(0)), ("IsDBNull", d => d.IsDBNull(0)), ("GetBoolean", d => d.GetBoolean(0)), ("GetByte", d => d.GetByte(0)), ("GetInt16", d => d.GetInt16(0)), ("GetInt32", d => d.GetInt32(0)), ("GetInt64", d => d.GetInt64(0)), ("GetFloat", d => d.GetFloat(0)), ("GetDouble", d => d.GetDouble(0)), ("GetDecimal", d => d.GetDecimal(0)), ("GetString", d => d.GetString(0)), ("GetChar", d => d.GetChar(0)), ("GetGuid", d => d.GetGuid(0)), ("GetDateTime", d => d.GetDateTime(0)),
    ("GetStream", d => d.GetStream(0)), ("GetTextReader", d => d.GetTextReader(0)), ("GetProviderSpecificValue", d => d.GetProviderSpecificValue(0)), ("GetFieldType", d => d.GetFieldType(0)), ("GetProviderSpecificFieldType", d => d.GetProviderSpecificFieldType(0)), ("GetDataTypeName", d => d.GetDataTypeName(0)),
    ("GetBytes(null)", d => d.GetBytes(0, 0, null, 0, 0)), ("GetBytes(0,3)", d => { var b = new byte[4]; var n = d.GetBytes(0, 0, b, 0, 3); return n + " " + Convert.ToHexString(b); }), ("GetBytes(1,2)@1", d => { var b = new byte[4]; var n = d.GetBytes(0, 1, b, 1, 2); return n + " " + Convert.ToHexString(b); }), ("GetBytes(9)", d => { var b = new byte[4]; return d.GetBytes(0, 9, b, 0, 4); }), ("GetBytes(small)", d => { var b = new byte[1]; return d.GetBytes(0, 0, b, 0, 4); }), ("GetBytes(-1)", d => { var b = new byte[1]; return d.GetBytes(0, -1, b, 0, 1); }),
    ("GetChars(null)", d => d.GetChars(0, 0, null, 0, 0)), ("GetChars(0,2)", d => { var b = new char[3]; var n = d.GetChars(0, 0, b, 0, 2); return n + " " + new string(b).Replace('\0', '.'); }), ("GetChars(1,2)@1", d => { var b = new char[4]; var n = d.GetChars(0, 1, b, 1, 2); return n + " " + new string(b).Replace('\0', '.'); }), ("GetChars(9)", d => { var b = new char[3]; return d.GetChars(0, 9, b, 0, 2); }), ("GetChars(small)", d => { var b = new char[1]; return d.GetChars(0, 0, b, 0, 3); }),
    ("FV<int>", d => d.GetFieldValue<int>(0)), ("FV<int?>", d => d.GetFieldValue<int?>(0)), ("FV<long>", d => d.GetFieldValue<long>(0)), ("FV<short>", d => d.GetFieldValue<short>(0)), ("FV<byte>", d => d.GetFieldValue<byte>(0)), ("FV<bool>", d => d.GetFieldValue<bool>(0)), ("FV<bool?>", d => d.GetFieldValue<bool?>(0)), ("FV<string>", d => d.GetFieldValue<string>(0)), ("FV<object>", d => d.GetFieldValue<object>(0)), ("FV<decimal>", d => d.GetFieldValue<decimal>(0)), ("FV<double>", d => d.GetFieldValue<double>(0)), ("FV<float>", d => d.GetFieldValue<float>(0)), ("FV<DateTime>", d => d.GetFieldValue<DateTime>(0)), ("FV<DateTime?>", d => d.GetFieldValue<DateTime?>(0)), ("FV<DateTimeOffset>", d => d.GetFieldValue<DateTimeOffset>(0)), ("FV<TimeSpan>", d => d.GetFieldValue<TimeSpan>(0)), ("FV<DateOnly>", d => d.GetFieldValue<DateOnly>(0)), ("FV<TimeOnly>", d => d.GetFieldValue<TimeOnly>(0)), ("FV<Guid>", d => d.GetFieldValue<Guid>(0)), ("FV<byte[]>", d => d.GetFieldValue<byte[]>(0)), ("FV<char[]>", d => d.GetFieldValue<char[]>(0)), ("FV<char>", d => d.GetFieldValue<char>(0)), ("FV<Stream>", d => d.GetFieldValue<Stream>(0)), ("FV<TextReader>", d => d.GetFieldValue<TextReader>(0)), ("FV<XmlReader>", d => d.GetFieldValue<System.Xml.XmlReader>(0)), ("FV<DBNull>", d => d.GetFieldValue<DBNull>(0)), ("FV<DayOfWeek>", d => d.GetFieldValue<DayOfWeek>(0)),
    ("FV<SqlInt32>", d => d.GetFieldValue<SqlInt32>(0)), ("FV<SqlString>", d => d.GetFieldValue<SqlString>(0)), ("FV<SqlDecimal>", d => d.GetFieldValue<SqlDecimal>(0)), ("FV<SqlDateTime>", d => d.GetFieldValue<SqlDateTime>(0)), ("FV<SqlBinary>", d => d.GetFieldValue<SqlBinary>(0)), ("FV<SqlBytes>", d => d.GetFieldValue<SqlBytes>(0)), ("FV<SqlXml>", d => d.GetFieldValue<SqlXml>(0)), ("FV<SqlMoney>", d => d.GetFieldValue<SqlMoney>(0)), ("FV<SqlGuid>", d => d.GetFieldValue<SqlGuid>(0)), ("FV<SqlBoolean>", d => d.GetFieldValue<SqlBoolean>(0)), ("FV<SqlByte>", d => d.GetFieldValue<SqlByte>(0)), ("FV<SqlDouble>", d => d.GetFieldValue<SqlDouble>(0)), ("FV<SqlChars>", d => d.GetFieldValue<SqlChars>(0)), ("FV<INullable>", d => d.GetFieldValue<INullable>(0)) };
  var picks = Enumerable.Range(0, behavior == CommandBehavior.Default ? 12 : 1).Select(_ => Pick(getters)).ToArray();
  List<string> Run(DbConnection c)
  {
    var o = new List<string>(); using var k = c.CreateCommand(); k.CommandText = "select " + e;
    try { using var d = k.ExecuteReader(behavior); if (!d.Read()) return ["no row"]; foreach (var g in picks) o.Add(Try(() => g.F(d))); } catch (Exception x) { o.Add("run ! " + Err(x)); }
    return o;
  }
  var a = Run(real); var b = Run(sim);
  for (var i = 0; i < Math.Max(a.Count, b.Count); i++) { var x = i < a.Count ? a[i] : "-"; var y = i < b.Count ? b[i] : "-"; if (x != y) { var g = i < picks.Length ? picks[i].N : "?"; string K(string s) => s.StartsWith("! ") ? s.Split(':')[0] : s.Split(' ')[0]; Differ($"{g}{(behavior == default ? "" : " seq")} {K(x)}  <>  {K(y)}", $"{e}\nreal {x[..Math.Min(300, x.Length)]}\nsim  {y[..Math.Min(300, y.Length)]}"); } }
}

void Tvp(int seed)
{
  var r = new Random(seed); T Pick<T>(params T[] a) => a[r.Next(a.Length)];
  var kinds = new (string Sql, object[] Values)[] {
    ("int", [1, -5, 7L, (short)3, (byte)4, "12", "x", 1.6, 2.5m, true, DateTime.Today, int.MaxValue, 3000000000L]), ("bigint", [1L, 5, "77", 1e3, 9.9m]), ("smallint", [(short)5, 70000, "3"]), ("tinyint", [(byte)5, 300, -1]), ("bit", [true, 1, 0, 5, "true", "x"]),
    ("decimal(9,2)", [1.25m, 1.999m, 5, 1.5, "2.75", 12345678901m, 0m, -0.001m]), ("decimal(38,10)", [1.25m, decimal.MaxValue, 5]), ("money", [1.25m, 1.23456m, 5, "3.5"]), ("smallmoney", [1.25m, 300000m]), ("float", [1.5, 1.5f, 5, "2.5", double.NaN, 2.25m]), ("real", [1.5f, 0.1, 5, 1e300]),
    ("varchar(5)", ["abc", "abcdef", "ż", "", 5, 'c', 1.5, "ab   ", "abcde  "]), ("nvarchar(5)", ["abc", "abcdef", "żó", "", 5, DayOfWeek.Friday, Guid.Empty, true]), ("char(4)", ["ab", "abcde", ""]), ("nchar(4)", ["ab", "żó"]), ("varchar(max)", ["abc", new string('x', 9000)]), ("nvarchar(max)", ["abc", new string('x', 5000), 5]),
    ("varbinary(4)", [new byte[] { 1, 2 }, new byte[] { 1, 2, 3, 4, 5 }, Array.Empty<byte>(), "ab"]), ("binary(4)", [new byte[] { 1, 2 }]), ("varbinary(max)", [new byte[9000]]), ("uniqueidentifier", [new Guid("11112222-3333-4444-5555-666677778888"), "11112222-3333-4444-5555-666677778888", "x"]),
    ("date", [new DateTime(2024, 5, 6, 7, 8, 9), "2024-05-06", new DateOnly(2024, 5, 6), DateTime.MinValue]), ("datetime", [new DateTime(2024, 5, 6, 7, 8, 9, 123), DateTime.MinValue, "2024-05-06 07:08", new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.FromHours(3))]), ("datetime2(3)", [new DateTime(2024, 5, 6, 7, 8, 9).AddTicks(1234567), DateTime.MaxValue]), ("smalldatetime", [new DateTime(2024, 5, 6, 7, 8, 40), DateTime.MinValue]),
    ("time(2)", [new TimeSpan(0, 7, 8, 9, 126), TimeSpan.FromHours(25), new TimeOnly(1, 2, 3), "07:08"]), ("datetimeoffset", [new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.FromHours(3)), new DateTime(2024, 5, 6)]), ("sql_variant", [5, "abc", 1.5m, new DateTime(2024, 5, 6), new byte[] { 1 }, Guid.Empty, true]), ("xml", ["<a>1</a>", "<a", "text"]) };
  var width = r.Next(1, 4); var cols = Enumerable.Range(0, width).Select(i => { var k = Pick(kinds); return (Name: "c" + i, k.Sql, k.Values, NotNull: r.Next(5) == 0); }).ToArray();
  var typeSql = "create type cl_tt as table (" + string.Join(", ", cols.Select(c => $"{c.Name} {c.Sql}{(c.NotNull ? " not null" : "")}")) + ")";
  var extra = r.Next(12); var dataCols = cols.Select(c => (c.Name, c.Values)).ToList(); if (extra == 0) dataCols.RemoveAt(0); if (extra == 1) dataCols.Add(("more", [1])); if (extra == 2) dataCols.Reverse();
  var typedAs = dataCols.Select(c => { var v = Pick(c.Values); return r.Next(5) == 0 ? typeof(object) : v.GetType(); }).ToArray(); if (dataCols.Count == 0) return;
  var rows = Enumerable.Range(0, r.Next(0, 4)).Select(_ => dataCols.Select((c, i) => { if (r.Next(6) == 0) return DBNull.Value; var fits = c.Values.Where(v => typedAs[i] == typeof(object) || v.GetType() == typedAs[i]).ToArray(); return Pick(fits); }).ToArray()).ToArray();
  var how = r.Next(3); var proc = r.Next(3) == 0;
  DataTable Make() { var d = new DataTable(); for (var i = 0; i < dataCols.Count; i++) d.Columns.Add(dataCols[i].Name, typedAs[i]); foreach (var row in rows) d.Rows.Add(row); return d; }
  var label = $"{typeSql}\n{(proc ? "procedure" : "text")} {(how == 0 ? "reader" : "table")} [{string.Join(", ", dataCols.Select((c, i) => c.Name + ":" + typedAs[i].Name))}] {string.Join(" ", rows.Select(x => "(" + string.Join(", ", x.Select(Text)) + ")"))}";
  List<string> Run(DbConnection c)
  {
    var o = new List<string>();
    try { Exec(c, "drop procedure if exists cl_tp; drop type if exists cl_tt"); Exec(c, typeSql); Exec(c, "create procedure cl_tp @t cl_tt readonly as select * from @t"); } catch (Exception e) { return ["setup " + Err(e)]; }
    using var k = c.CreateCommand(); var p = k.CreateParameter(); p.ParameterName = "@t"; dynamic y = p; if (p is SqlParameter q) q.SqlDbType = SqlDbType.Structured; y.TypeName = "cl_tt"; p.Value = how == 0 ? Make().CreateDataReader() : Make(); k.Parameters.Add(p);
    k.CommandText = proc ? "cl_tp" : "select * from @t"; if (proc) k.CommandType = CommandType.StoredProcedure;
    o.Add(Try(() => { using var d = k.ExecuteReader(); var b = new StringBuilder(); while (d.Read()) b.Append('(').Append(string.Join(", ", Enumerable.Range(0, d.FieldCount).Select(i => Text(d.GetValue(i))))).Append(") "); return b.ToString(); }));
    o.Add(Try(() => { Exec(c, "select 1"); return c.State; }));
    return o;
  }
  Compare("", label, Run(real), Run(sim), true); if (real.State != ConnectionState.Open) real.Open(); if (sim.State != ConnectionState.Open) sim.Open();
}

void Schema(int seed)
{
  var r = new Random(seed); T Pick<T>(params T[] a) => a[r.Next(a.Length)];
  string Cols(string alias, string[] c) { var n = r.Next(1, 5); return string.Join(", ", Enumerable.Range(0, n).Select(_ => { var x = alias + Pick(c); return r.Next(6) switch { 0 => x + " as r" + r.Next(3), 1 when !Regex.IsMatch(x, "Doc|Blob|Txt|Img|Note|Stamp|V$|G$") => $"isnull({x}, {x}) as e" + r.Next(3), _ => x }; })); }
  string[] item = ["Id", "Name", "Price", "Stamp", "Total", "Doc", "Blob", "Note", "At", "Code", "Flag"], line = ["ItemId", "No", "Qty", "Txt", "Img", "G", "V", "M"], bare = ["a", "b", "c"], two = ["x", "y", "z"], v = ["Id", "Name", "No", "Qty", "More"];
  var q = r.Next(24) switch { 14 => $"select {Cols("", item)} from cl_s", 15 => $"select {Cols("", line)} from cl_sd", 16 => "select Name from cl_sv", 17 => "select Name, Price from cl_w", 18 => "declare @t table (Id int primary key, N int, R rowversion); select N from @t", 19 => "update cl_bare set a = a output inserted.a, deleted.b, 5 as q, inserted.a + 1 as z", 20 => "insert cl_item (Name) output inserted.Id, inserted.Name, inserted.Stamp, inserted.Total values (N'x')", 21 => $"select {Cols("i.", item)} from dbo.cl_item i", 22 => $"select {Cols("i.", item)} from zz_fuzz.dbo.cl_item i", 23 => "create table #t (Id int primary key, N int); select N from #t; drop table #t",
    0 => "select * from cl_item", 1 => "select * from cl_line", 2 => $"select {Cols("", item)} from cl_item", 3 => $"select {Cols("", line)} from cl_line", 4 => $"select {Cols("i.", item)}, {Cols("l.", line)} from cl_item i {Pick("left ", "", "right ", "full ")}join cl_line l on l.ItemId = i.Id", 5 => $"select {Cols("", bare)} from cl_bare", 6 => $"select {Cols("", two)} from cl_two", 7 => $"select {Cols("", v)} from cl_v",
    8 => $"select d.* from (select {string.Join(", ", item.OrderBy(_ => r.Next()).Take(3))} from cl_item) d", 9 => "select count(*) n, max(Price) m, Code from cl_item group by Code", 10 => $"select {Cols("", bare)} from cl_bare union all select {Cols("", bare)} from cl_bare", 11 => "select 1 a, 'x' b, N'y' c, null d, 1.5 e, 1e0 f, getdate() g, newid() h, @@version i, cast(1 as sql_variant) j, 0x01 k", 12 => $"with q as (select {string.Join(", ", item.OrderBy(_ => r.Next()).Take(3))} from cl_item) select * from q", _ => $"select top 1 {Cols("", item)} from cl_item order by Id" };
  if (r.Next(8) == 0) q += "; select 1 z"; if (r.Next(10) == 0) q = "update cl_bare set a = a; " + q; if (r.Next(12) == 0) q = "set nocount on; " + q;
  var behavior = Pick(CommandBehavior.Default, CommandBehavior.KeyInfo, CommandBehavior.KeyInfo, CommandBehavior.SchemaOnly, CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo, CommandBehavior.SingleRow, CommandBehavior.SingleResult, CommandBehavior.SequentialAccess);
  List<string> Run(DbConnection c)
  {
    var o = new List<string>(); using var k = c.CreateCommand(); k.CommandText = q;
    try
    {
      using var d = k.ExecuteReader(behavior);
      do
      {
        o.Add($"fields {d.FieldCount} visible {Try(() => d.VisibleFieldCount)} rows {d.HasRows} affected {d.RecordsAffected}");
        var t = d.GetSchemaTable(); if (t is null) o.Add("no table"); else foreach (DataRow row in t.Rows) foreach (DataColumn col in t.Columns) o.Add($"{col.ColumnName} of {row["ColumnName"]} = {(row[col] is Type ty ? ty.Name : Text(row[col]))}");
        try { foreach (var col in d.GetColumnSchema()) o.Add($"cs {col.ColumnName}: {col.AllowDBNull} {col.BaseCatalogName} {col.BaseColumnName} {col.BaseSchemaName} {col.BaseServerName} {col.BaseTableName} {col.ColumnOrdinal} {col.ColumnSize} {col.DataType?.Name} {col.DataTypeName} {col.IsAliased} {col.IsAutoIncrement} {col.IsExpression} {col.IsHidden} {col.IsIdentity} {col.IsKey} {col.IsLong} {col.IsReadOnly} {col.IsUnique} {col.NumericPrecision} {col.NumericScale} {col.UdtAssemblyQualifiedName}"); } catch (Exception x) { o.Add("cs ! " + Err(x)); }
        var n = 0; while (d.Read()) n++; o.Add("rows " + n);
      } while (d.NextResult());
      d.Close(); o.Add("closed affected " + d.RecordsAffected);
    } catch (Exception x) { o.Add("run ! " + Err(x)); }
    return o;
  }
  var a = Run(real); var b = Run(sim);
  for (var i = 0; i < Math.Max(a.Count, b.Count); i++) { var x = i < a.Count ? a[i] : "-"; var y = i < b.Count ? b[i] : "-"; if (x != y) { Differ($"{behavior}: {Regex.Replace(x, " of .* = .*| .*$", "")}", $"{q}\nreal {x}\nsim  {y}"); if (a.Count != b.Count) break; } }
}

void Seq(int seed)
{
  var r = new Random(seed); T Pick<T>(params T[] a) => a[r.Next(a.Length)];
  string[] texts = ["select 1", "select a, b from cl_bare", "select a from cl_bare; select b, c from cl_bare", "update cl_bare set a = a", "update cl_bare set a = a; select 5", "select 1; update cl_bare set a = a where a = 1; update cl_bare set a = a", "select 1/0", "select 1; select 1/0; select 2", "select * from missing_table", "print 'x'", "", "raiserror('low', 5, 1)", "raiserror('high', 16, 1); select 3", "select a from cl_bare where 1 = 0", "begin tran", "commit", "rollback", "set nocount on; update cl_bare set a = a", "select @@trancount", "throw 50001, 'thrown', 1", "select null", "declare @x int = 3", "save tran s", "insert cl_bare values (9, 'q', null)", "delete cl_bare where a = 9", "select a from cl_bare order by a; throw 50002, 'after', 1", "set xact_abort on; insert cl_two values (1, 1, 1)", "insert cl_two values (1, 1, 1); select 4"];
  var ops = new List<(string N, Func<State, object?> F)>();
  for (var i = r.Next(3, 14); i > 0; i--)
  {
    var t = Pick(texts); var beh = Pick(CommandBehavior.Default, CommandBehavior.Default, CommandBehavior.CloseConnection, CommandBehavior.SingleRow, CommandBehavior.SchemaOnly, CommandBehavior.SingleResult); var iso = Pick(IsolationLevel.Unspecified, IsolationLevel.ReadCommitted, IsolationLevel.Serializable, IsolationLevel.Snapshot, IsolationLevel.Chaos, IsolationLevel.ReadUncommitted, IsolationLevel.RepeatableRead); var o = r.Next(3); var timeout = Pick(0, 5, 30, -1);
    ops.Add((Environment.GetEnvironmentVariable("TX") == "1" && r.Next(3) > 0 ? r.Next(4, 20) : r.Next(46)) switch {
      0 => ("c.Open()", s => { s.C.Open(); return null; }), 1 => ("c.Close()", s => { s.C.Close(); return null; }), 2 => ("c.State", s => s.C.State), 3 => ("c.Dispose()", s => { s.C.Dispose(); return null; }),
      4 or 5 => ($"t = c.BeginTransaction({iso})", s => { s.T = s.C.BeginTransaction(iso); return s.T.IsolationLevel; }), 6 => ("t.Commit()", s => { s.T!.Commit(); return null; }), 7 => ("t.Rollback()", s => { s.T!.Rollback(); return null; }), 8 => ("t.Dispose()", s => { s.T!.Dispose(); return null; }), 9 => ("t.Save(\"a\")", s => { s.T!.Save("a"); return null; }), 10 => ("t.Rollback(\"a\")", s => { s.T!.Rollback("a"); return null; }), 11 => ("t.IsolationLevel", s => s.T!.IsolationLevel), 12 => ("t.Connection", s => s.T!.Connection is null),
      13 or 14 => ("k.Transaction = t", s => { s.K.Transaction = s.T; return null; }), 15 => ("k.Transaction = null", s => { s.K.Transaction = null; return null; }), 16 => ("k.Transaction", s => s.K.Transaction is null),
      17 or 18 => ($"k.ExecuteNonQuery(\"{t}\")", s => { s.K.CommandText = t; return s.K.ExecuteNonQuery(); }), 19 or 20 => ($"k.ExecuteScalar(\"{t}\")", s => { s.K.CommandText = t; return s.K.ExecuteScalar(); }),
      21 or 22 or 23 or 24 or 25 => ($"d = k.ExecuteReader(\"{t}\", {beh})", s => { s.K.CommandText = t; s.D = s.K.ExecuteReader(beh); return s.D.FieldCount; }),
      26 or 27 or 28 => ("d.Read()", s => s.D!.Read()), 29 or 30 => ("d.NextResult()", s => s.D!.NextResult()), 31 => ("d.Close()", s => { s.D!.Close(); return null; }), 32 => ("d.Dispose()", s => { s.D!.Dispose(); return null; }), 33 => ("d.RecordsAffected", s => s.D!.RecordsAffected), 34 => ("d.HasRows", s => s.D!.HasRows), 35 => ("d.FieldCount", s => s.D!.FieldCount), 36 => ($"d.GetValue({o})", s => s.D!.GetValue(o)), 37 => ("d.IsClosed", s => s.D!.IsClosed), 38 => ($"d.GetName({o})", s => s.D!.GetName(o)), 39 => ("d.GetOrdinal(\"A\")", s => s.D!.GetOrdinal("A")),
      40 => ("k.Connection = null", s => { s.K.Connection = null; return null; }), 41 => ("k.Connection = c", s => { s.K.Connection = s.C; return null; }), 42 => ("k.Cancel()", s => { s.K.Cancel(); return null; }), 43 => ("k.Prepare()", s => { s.K.Prepare(); return null; }), 44 => ("k.Dispose()", s => { s.K.Dispose(); return null; }), _ => ($"k.CommandTimeout = {timeout}", s => { s.K.CommandTimeout = timeout; return null; }) });
  }
  if (Environment.GetEnvironmentVariable("ASYNC") == "1")
    for (var i = 0; i < ops.Count; i++)
    {
      var (n, f) = ops[i]; var stop = r.Next(7) == 0; var token = stop ? new CancellationToken(true) : CancellationToken.None; var text = n.Contains('"') ? n[(n.IndexOf('"') + 1)..n.LastIndexOf('"')] : ""; Func<State, Task<object?>>? g = null;
      async Task<object?> V(Task k) { await k; return null; } async Task<object?> R<T>(Task<T> k) => await k;
      var level = n.StartsWith("t = ") ? Enum.Parse<IsolationLevel>(n[(n.IndexOf('(') + 1)..^1]) : default; var behaves = n.StartsWith("d = ") ? Enum.Parse<CommandBehavior>(n[(n.LastIndexOf(", ") + 2)..^1]) : default; var ordinal = n.StartsWith("d.GetValue(") ? int.Parse(n[11..^1]) : 0;
      if (n == "c.Open()") g = s => V(s.C.OpenAsync(token)); else if (n == "c.Close()") g = s => V(s.C.CloseAsync()); else if (n.StartsWith("t = ")) g = s => { var k = s.C.BeginTransactionAsync(level, token).AsTask(); async Task<object?> W() { s.T = await k; return s.T.IsolationLevel; } return W(); };
      else if (n == "t.Commit()") g = s => V(s.T!.CommitAsync(token)); else if (n == "t.Rollback()") g = s => V(s.T!.RollbackAsync(token)); else if (n == "t.Dispose()") g = s => V(s.T!.DisposeAsync().AsTask()); else if (n == "t.Save(\"a\")") g = s => V(s.T!.SaveAsync("a", token)); else if (n == "t.Rollback(\"a\")") g = s => V(s.T!.RollbackAsync("a", token));
      else if (n.StartsWith("k.ExecuteNonQuery(")) g = s => { s.K.CommandText = text; return R(s.K.ExecuteNonQueryAsync(token)); }; else if (n.StartsWith("k.ExecuteScalar(")) g = s => { s.K.CommandText = text; return R(s.K.ExecuteScalarAsync(token)); };
      else if (n.StartsWith("d = ")) g = s => { s.K.CommandText = text; var k = s.K.ExecuteReaderAsync(behaves, token); async Task<object?> W() { s.D = await k; return s.D.FieldCount; } return W(); };
      else if (n == "d.Read()") g = s => R(s.D!.ReadAsync(token)); else if (n == "d.NextResult()") g = s => R(s.D!.NextResultAsync(token)); else if (n == "d.Close()") g = s => V(s.D!.CloseAsync()); else if (n == "d.Dispose()") g = s => V(s.D!.DisposeAsync().AsTask());
      else if (n.StartsWith("d.GetValue(")) g = r.Next(2) == 0 ? s => R(s.D!.GetFieldValueAsync<object>(ordinal, token)) : s => R(s.D!.IsDBNullAsync(ordinal, token)); else if (n == "k.Prepare()") g = s => V(s.K.PrepareAsync(token));
      if (g is not null) ops[i] = (n + ".Async" + (stop ? "(cancelled)" : ""), s => { Task<object?> k; try { k = g(s); } catch (Exception e) { return "at once " + Err(e); } try { return k.GetAwaiter().GetResult(); } catch (Exception e) { return k.Status + " " + Err(e); } });
    }
  List<string> Run(bool onReal, List<(string N, Func<State, object?> F)> list)
  {
    using var c = onReal ? Real() : Sim(); if (onReal) c.Open(); using var k = c.CreateCommand(); var s = new State { C = c, K = k }; k.CommandTimeout = 10; var o = new List<string>();
    foreach (var op in list) o.Add(Try(() => op.F(s)));
    try { s.D?.Dispose(); } catch { } return o;
  }
  bool Same(List<(string N, Func<State, object?> F)> list, out List<string> a, out List<string> b) { a = Run(true, list); b = Run(false, list); return a.SequenceEqual(b); }
  if (Same(ops, out var ra, out var rb)) return;
  for (var again = true; again;) { again = false; for (var i = ops.Count - 1; i >= 0 && ops.Count > 1; i--) { var less = ops.ToList(); less.RemoveAt(i); if (!Same(less, out var xa, out var xb)) { ops = less; (ra, rb) = (xa, xb); again = true; } } }
  var at = Enumerable.Range(0, ra.Count).First(i => ra[i] != rb[i]);
  string S(string x) => Regex.Replace(x.Split('\n')[0], "[0-9]+", "#"); 
  Differ($"{Regex.Replace(ops[at].N, "\".*\"", "…")}: {S(ra[at])[..Math.Min(70, S(ra[at]).Length)]}  <>  {S(rb[at])[..Math.Min(70, S(rb[at]).Length)]}", string.Join("\n", ops.Select((o, i) => ra[i] == rb[i] ? $"{o.N}  -> {ra[i]}" : $"{o.N}\n   real {ra[i]}\n   sim  {rb[i]}")));
}

DbConnection Source(bool ofReal) { ref var held = ref (ofReal ? ref sources[0] : ref sources[1]); if (held is not { State: ConnectionState.Open }) { held = ofReal ? Real() : Sim(); if (held.State != ConnectionState.Open) held.Open(); } return held; }
void Bulk(int seed)
{
  var r = new Random(seed); T Pick<T>(params T[] a) => a[r.Next(a.Length)];
  var kinds = new (string Sql, string Source, object[] Values)[] {
    ("int", "int", [1, -5, 7L, (short)3, (byte)4, "12", "x", " 7 ", 1.6, 2.5m, true, int.MaxValue, 3000000000L]), ("bigint", "bigint", [1L, 5, "77", 1e3, 9.9m]), ("smallint", "int", [(short)5, 70000, "3"]), ("tinyint", "smallint", [(byte)5, (short)300, -1]), ("bit", "bit", [true, 1, 0, 5, "true", "x"]),
    ("decimal(9,2)", "decimal(12,4)", [1.25m, 1.999m, 5, 1.5, "2.75", 12345678901m, 0m, -0.001m]), ("decimal(38,10)", "decimal(38,10)", [1.25m, decimal.MaxValue, 5]), ("money", "money", [1.25m, 1.23456m, 5, "3.5"]), ("smallmoney", "money", [1.25m, 300000m]), ("float", "float", [1.5, 1.5f, 5, "2.5", 2.25m]), ("real", "float", [1.5f, 0.1, 1e300, 3]),
    ("varchar(5)", "varchar(9)", ["abc", "abcdef", "ż", "", 5, 'c', 1.5, "ab   ", "abcde  "]), ("nvarchar(5)", "nvarchar(9)", ["abc", "abcdef", "żó", "", 5, Guid.Empty, true]), ("char(4)", "char(4)", ["ab", "abcde", ""]), ("nchar(4)", "nvarchar(5)", ["ab", "żó"]), ("varchar(max)", "varchar(max)", ["abc", new string('x', 9000), ""]), ("nvarchar(max)", "nvarchar(max)", ["abc", new string('ż', 5000)]), ("text", "varchar(max)", ["abc", ""]), ("ntext", "nvarchar(max)", ["abż"]), ("image", "varbinary(max)", [new byte[] { 1, 2 }]),
    ("varbinary(4)", "varbinary(9)", [new byte[] { 1, 2 }, new byte[] { 1, 2, 3, 4, 5 }, Array.Empty<byte>()]), ("binary(4)", "binary(3)", [new byte[] { 1, 2 }]), ("varbinary(max)", "varbinary(max)", [new byte[9000]]), ("uniqueidentifier", "uniqueidentifier", [new Guid("11112222-3333-4444-5555-666677778888"), "11112222-3333-4444-5555-666677778888"]),
    ("date", "datetime", [new DateTime(2024, 5, 6, 7, 8, 9), "2024-05-06", DateTime.MinValue]), ("datetime", "datetime2(3)", [new DateTime(2024, 5, 6, 7, 8, 9, 123), DateTime.MinValue, "2024-05-06 07:08"]), ("smalldatetime", "datetime", [new DateTime(2024, 5, 6, 7, 8, 39)]), ("datetime2(3)", "datetime2(7)", [new DateTime(2024, 5, 6, 7, 8, 9).AddTicks(1234567)]),
    ("time(2)", "time(7)", [new TimeSpan(0, 7, 8, 9, 126), "07:08"]), ("datetimeoffset", "datetimeoffset(3)", [new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.FromHours(3)), new DateTime(2024, 5, 6)]), ("sql_variant", "sql_variant", [5, "abc", 1.5m, new DateTime(2024, 5, 6)]), ("xml", "xml", ["<a>1</a>", "text", "<a"]), ("json", "json", ["{\"a\":1}", "x"]), ("hierarchyid", "hierarchyid", ["/1/"]) };
  var width = r.Next(1, 4); var cols = Enumerable.Range(0, width).Select(i => { var k = Pick(kinds); return (Name: Pick("c" + i, "c" + i, "C " + i, "c]" + i), k.Sql, k.Source, k.Values, Tail: Pick("", "", "", " not null", " default null")); }).ToArray();
  var idy = r.Next(3); var extras = new List<string>(); if (r.Next(5) == 0) extras.Add("x as 1 + 1"); if (r.Next(6) == 0) extras.Add("d int default 42"); if (r.Next(8) == 0) extras.Add("v rowversion"); if (idy == 0) extras.Insert(r.Next(extras.Count + 1), "id int identity(10, 5)" + Pick("", " primary key")); if (r.Next(8) == 0) extras.Add("check (1 = 0 or 1 = " + r.Next(2) + ")");
  string Q(string n) => "[" + n.Replace("]", "]]") + "]";
  var temp = r.Next(6) == 0; var table = temp ? "#cl_bk" : "cl_bk"; var create = $"create table {table} ({string.Join(", ", (r.Next(2) == 0 ? extras : []).Concat(cols.Select(c => $"{Q(c.Name)} {c.Sql}{c.Tail}")).Concat([.. extras]).Distinct())})";
  var trigger = !temp && r.Next(6) == 0 ? "create trigger cl_btr on cl_bk after insert as insert cl_log select count(*) from inserted" : null;
  var src = cols.Select(c => (c.Name, c.Source, c.Values)).ToList(); var shape = r.Next(9); if (shape == 0 && src.Count > 1) src.RemoveAt(0); if (shape == 1) src.Add(("more", "int", [1])); if (shape == 2) src.Reverse(); if (idy == 0 && r.Next(2) == 0) src.Insert(0, ("id", "int", [3, 4, 5]));
  var typedAs = src.Select(c => r.Next(4) == 0 ? typeof(object) : Pick(c.Values).GetType()).ToArray(); var how = Pick("table", "table", "reader", "query", "query", "rows");
  var rows = Enumerable.Range(0, r.Next(0, 6)).Select(_ => src.Select((c, i) => r.Next(6) == 0 ? DBNull.Value : Pick(c.Values.Where(v => typedAs[i] == typeof(object) || v.GetType() == typedAs[i]).ToArray())).ToArray()).ToArray();
  var options = (SqlBulkCopyOptions)0; foreach (var f in new[] { SqlBulkCopyOptions.KeepIdentity, SqlBulkCopyOptions.CheckConstraints, SqlBulkCopyOptions.TableLock, SqlBulkCopyOptions.KeepNulls, SqlBulkCopyOptions.FireTriggers, SqlBulkCopyOptions.UseInternalTransaction }) if (r.Next(4) == 0) options |= f;
  var mapping = Pick("none", "none", "name", "name", "ordinal", "mixed", "wrong", "case", "partial"); var batch = Pick(0, 0, 0, 1, 2, 100); var notify = Pick(0, 0, 0, 1, 2, 3); var streaming = r.Next(3) == 0; var tran = r.Next(4) == 0 && (options & SqlBulkCopyOptions.UseInternalTransaction) == 0; var target = temp ? Pick("#cl_bk", "[#cl_bk]", "tempdb..#cl_bk") : Pick("cl_bk", "cl_bk", "dbo.cl_bk", "[dbo].[cl_bk]", "CL_BK", " cl_bk ", "nope"); var order = r.Next(6) == 0 ? Pick(cols).Name : null;
  DataTable Make() { var d = new DataTable(); for (var i = 0; i < src.Count; i++) d.Columns.Add(src[i].Name, typedAs[i]); foreach (var row in rows) d.Rows.Add(row); return d; }
  var literal = string.Join(" union all ", Enumerable.Range(0, r.Next(1, 4)).Select(n => "select " + string.Join(", ", src.Select(c => { var number = Regex.IsMatch(c.Source, "int|decimal|money|float|bit|variant"); var fits = c.Values.Where(v => number ? v is int or decimal or double : v is string).ToArray(); var v = fits.Length > 0 ? "" + Convert.ToString(Pick(fits), CultureInfo.InvariantCulture) : c.Source.Contains("binary") ? null : "2024-05-06T07:08:09.123"; return (r.Next(6) == 0 ? $"cast(null as {c.Source})" : v is null ? $"cast(0x010203 as {c.Source})" : $"cast({(number ? v : "N'" + v + "'")} as {c.Source})") + (n == 0 ? " " + Q(c.Name) : ""); }))));
  var label = $"{create}\n{target} {options} batch {batch} notify {notify} {(streaming ? "streaming " : "")}{(tran ? "in transaction " : "")}{(order is null ? "" : "order " + order + " ")}map {mapping}{(trigger is null ? "" : " trigger")}\n{how} " + (how == "query" ? literal : $"[{string.Join(", ", src.Select((c, i) => c.Name + ":" + typedAs[i].Name))}] {string.Join(" ", rows.Select(x => "(" + string.Join(", ", x.Select(Text)) + ")"))}");
  if (label.Length > 9000) return;
  List<string> Run(DbConnection c)
  {
    var o = new List<string>(); var s = (SqlConnection)c;
    try { Exec(c, "if @@trancount > 0 rollback; drop table if exists cl_bk, #cl_bk, cl_log; create table cl_log (n int)"); Exec(c, create); if (trigger is not null) Exec(c, trigger); } catch (Exception e) { return ["setup " + Err(e)]; }
    var t = tran ? s.BeginTransaction() : null; var events = new List<long>();
    o.Add("copy " + Regex.Replace(Try(() => {
      using var b = new SqlBulkCopy(s, options, t) { DestinationTableName = target, BatchSize = batch, NotifyAfter = notify, EnableStreaming = streaming, BulkCopyTimeout = 10 }; b.SqlRowsCopied += (_, e) => events.Add(e.RowsCopied);
      foreach (var (n, i) in src.Select((x, i) => (x.Name, i))) switch (mapping) { case "name": b.ColumnMappings.Add(n, n); break; case "ordinal": b.ColumnMappings.Add(i, i); break; case "mixed": b.ColumnMappings.Add(i, n); break; case "wrong": b.ColumnMappings.Add(n, i == 0 ? "nope" : n); break; case "case": b.ColumnMappings.Add(n.ToUpperInvariant(), n.ToUpperInvariant()); break; case "partial": if (i == 0) b.ColumnMappings.Add(n, n); break; }
      if (order is not null) b.ColumnOrderHints.Add(order, SortOrder.Ascending);
      if (how == "query") { var other = Source(c == real); using var k = other.CreateCommand(); k.CommandText = literal; using var d = k.ExecuteReader(streaming ? CommandBehavior.SequentialAccess : CommandBehavior.Default); b.WriteToServer(d); }
      else if (how == "reader") b.WriteToServer(Make().CreateDataReader()); else if (how == "rows") b.WriteToServer(Make().Select()); else b.WriteToServer(Make());
      return b.RowsCopied; }), "__[0-9A-F]{8,}|#[0-9A-F]{8}", "__#"));
    o.Add("events " + string.Join(",", events)); o.Add("state " + s.State);
    if (s.State != ConnectionState.Open) s.Open();
    o.Add("tran " + Try(() => { if (t is null) return Scalar(c, "select @@trancount", null); var n = Scalar(c, "select @@trancount", t); t.Commit(); return n; }));
    if (!temp) o.Add("log " + Try(() => Scalar(c, "select string_agg(n, ',') from cl_log", null)));
    o.Add("rows " + Try(() => { using var k = c.CreateCommand(); k.CommandText = "select * from " + table; using var d = k.ExecuteReader(); var l = new List<string>(); while (d.Read()) l.Add("(" + string.Join(", ", Enumerable.Range(0, d.FieldCount).Where(i => d.GetName(i) != "v").Select(i => Text(d.GetValue(i)))) + ")"); l.Sort(StringComparer.Ordinal); return string.Join(" ", l); }));
    if (idy == 0) o.Add("next " + Try(() => Scalar(c, $"select ident_current('{(temp ? "tempdb.." : "")}{table}')", null)));
    return o;
  }
  Compare("", label, Run(real), Run(sim), true);
}
object? Scalar(DbConnection c, string sql, DbTransaction? t) { using var k = c.CreateCommand(); k.CommandText = sql; k.Transaction = t; return k.ExecuteScalar(); }

class State { public required DbConnection C; public required DbCommand K; public DbTransaction? T; public DbDataReader? D; }
