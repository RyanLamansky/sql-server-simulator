#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// value-pairs.cs <compare|unify|arith|convert|functions|aggregates|file path> [show]: every pair of types compared, unified, computed and converted, on real and here; each whose value, type or error number differs
using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
(string Type, string[] Values)[] types =
[
 ("tinyint", ["0", "1", "255"]), ("smallint", ["-1", "1", "32767"]), ("int", ["-1", "1", "16777217", "2147483647"]), ("bigint", ["1", "9007199254740993", "-9223372036854775808"]), ("bit", ["0", "1"]),
 ("decimal(5,2)", ["1.50", "-999.99", "0.10"]), ("decimal(38,0)", ["1", "99999999999999999999999999999999999999"]), ("decimal(38,20)", ["0.1", "123456789012345678.12345678901234567890"]), ("money", ["1.5", "-922337203685477.5808", "0.1"]), ("smallmoney", ["1.5", "214748.3647"]),
 ("float", ["1.5", "0.1", "1e30", "-1e-30"]), ("real", ["0.1", "1.5", "16777216", "3e38"]),
 ("date", ["'0001-01-01'", "'2020-01-01'"]), ("time(3)", ["'12:00:00.003'", "'00:00'"]), ("time(7)", ["'12:00:00.0030001'"]), ("smalldatetime", ["'2020-01-01'", "'2020-01-01T12:00:00'"]), ("datetime", ["'2020-01-01T00:00:00.003'", "'2020-01-01'", "'1753-01-01'"]),
 ("datetime2(7)", ["'2020-01-01T00:00:00.0033333'", "'0001-01-01'", "'2020-01-01'"]), ("datetime2(0)", ["'2020-01-01'"]), ("datetimeoffset(7)", ["'2020-01-01T00:00:00+00:00'", "'2020-01-01T02:00:00+02:00'", "'2020-01-01T00:00:00.0033333-01:00'"]),
 ("char(3)", ["'a'", "'1'"]), ("varchar(40)", ["''", "'1'", "'1.5'", "'2020-01-01'", "'1e1'", "'æ'", "' 1 '"]), ("nchar(3)", ["N'1'"]), ("nvarchar(40)", ["N''", "N'1'", "N'a'", "N'2020-01-01T00:00:00.003'", "N'ae'"]),
 ("binary(2)", ["0x0001", "0x3100"]), ("varbinary(16)", ["0x", "0x01", "0x31"]), ("uniqueidentifier", ["'00000001-0000-0000-0000-000000000000'"]), ("sql_variant", ["cast(1 as int)", "cast('1' as varchar(5))", "cast(1.5 as float)", "cast('2020-01-01' as date)"]),
];
var columns = types.SelectMany(t => t.Values.Select(v => (t.Type, Value: v))).Select((c, i) => (Name: $"c{i}", c.Type, c.Value)).ToArray();
var setup = $"create table v ({string.Join(", ", columns.Select(c => $"{c.Name} {c.Type} null"))}); insert v values ({string.Join(", ", columns.Select(c => $"cast({c.Value} as {c.Type})"))})";
string Const((string Name, string Type, string Value) c) => $"cast({c.Value} as {c.Type})";
IEnumerable<string> Pairs(Func<(string Name, string Type, string Value), (string Name, string Type, string Value), IEnumerable<string>> make) { foreach (var a in columns) foreach (var b in columns) if (a.Name != b.Name) foreach (var q in make(a, b)) yield return q; }
var queries = args[0] switch
{
    "compare" => Pairs((a, b) => [$"select case when {a.Name} = {b.Name} then 1 else 0 end, case when {a.Name} < {b.Name} then 1 else 0 end from v", $"select count(*) from v where {a.Name} >= {Const(b)}", $"select count(*) from v where {a.Name} in ({Const(b)}, {Const(columns[(Array.IndexOf(columns, b) + 7) % columns.Length])})"]),
    "unify" => Pairs((a, b) => [$"select coalesce({a.Name}, {b.Name}) x, isnull(cast(null as {a.Type}), {b.Name}) y from v", $"select x from (select {a.Name} x from v union all select {b.Name} from v) u", $"select nullif({a.Name}, {b.Name}) x, iif(1 = 0, {a.Name}, {b.Name}) y from v", $"select greatest({a.Name}, {b.Name}) x, least({a.Name}, {b.Name}) y from v"]),
    "arith" => Pairs((a, b) => new[] { "+", "-", "*", "/", "%" }.Select(op => $"select {a.Name} {op} {b.Name} x from v")),
    "convert" => columns.SelectMany(a => types.Select(t => t.Type).Concat(["varchar(5)", "nvarchar(10)", "char(30)", "decimal(10,4)", "datetime2(3)", "varbinary(4)"]).Distinct().SelectMany(t => new[] { $"select cast({a.Name} as {t}) x from v", $"select try_cast({a.Name} as {t}) x from v", $"declare @x {t} = (select {a.Name} from v); select @x x" })),
    "functions" => columns.SelectMany(a => new[] {
        "len({0})", "datalength({0})", "left({0}, 2)", "right({0}, 2)", "substring({0}, 2, 3)", "replace({0}, '1', 'x')", "charindex('1', {0})", "patindex('%1%', {0})", "stuff({0}, 1, 1, 'z')", "upper({0})", "lower({0})", "ltrim({0})", "rtrim({0})", "trim({0})", "reverse({0})", "concat({0}, '|')", "concat_ws(',', {0}, 1)", "replicate({0}, 2)", "quotename({0})", "ascii({0})", "unicode({0})", "soundex({0})", "space({0})", "str({0}, 12, 3)", "isnumeric({0})", "isdate({0})", "translate({0}, '1', '2')", "string_escape({0}, 'json')", "char({0})", "nchar({0})",
        "abs({0})", "round({0}, 1)", "round({0}, -1)", "round({0}, 1, 1)", "ceiling({0})", "floor({0})", "sign({0})", "power({0}, 2)", "square({0})", "sqrt({0})", "exp({0})", "log({0})", "log10({0})", "sin({0})", "degrees({0})", "radians({0})", "-{0}", "+{0}", "~{0}", "{0} & 1", "{0} | 1", "{0} ^ 1", "{0} << 1", "bit_count({0})", "get_bit({0}, 1)", "set_bit({0}, 1)",
        "year({0})", "month({0})", "day({0})", "datepart(hour, {0})", "datepart(nanosecond, {0})", "datepart(weekday, {0})", "datepart(iso_week, {0})", "datepart(tzoffset, {0})", "datename(month, {0})", "datename(millisecond, {0})", "dateadd(day, 1, {0})", "dateadd(month, -1, {0})", "dateadd(millisecond, 3, {0})", "dateadd(day, {0}, cast('2020-01-01' as datetime2))", "datediff(day, '2000-01-01', {0})", "datediff_big(second, '2000-01-01', {0})", "eomonth({0})", "datetrunc(month, {0})", "date_bucket(week, 1, {0})", "switchoffset({0}, '+01:00')", "todatetimeoffset({0}, 60)", "{0} at time zone 'UTC'", "format({0}, 'g')", "convert(varchar(40), {0}, 121)", "convert(varchar(40), {0}, 1)", "convert(varchar(40), {0}, 2)", "convert(nvarchar(40), {0})",
        "checksum({0})", "binary_checksum({0})", "hashbytes('MD5', {0})", "isnull({0}, 0)", "isnull({0}, '')", "coalesce({0}, 1)", "coalesce({0}, 1.5)", "choose({0}, 'a', 'b')", "iif({0} > 0, 1, 0)", "nullif({0}, 1)", "sql_variant_property({0}, 'BaseType')", "sql_variant_property({0}, 'Precision')", "try_parse(cast({0} as nvarchar(40)) as float using 'en-US')", "json_value(json_object('a': {0}), '$.a')", "json_array({0})", "case when {0} is distinct from null then 1 else 0 end", "case when {0} like '1%' then 1 else 0 end", "case {0} when 1 then 'one' when '1' then 'text' else 'none' end",
    }.Select(f => $"select {string.Format(CultureInfo.InvariantCulture, f, a.Name)} x from v")),
    "aggregates" => types.SelectMany(t => { var of = columns.Where(c => c.Type == t.Type).Select(c => c.Name).ToArray(); var rows = $"(select {string.Join(" x from v union all select ", of)} x from v union all select cast(null as {t.Type}) from v union all select {of[0]} from v) t"; return new[] {
        "sum(x)", "avg(x)", "min(x)", "max(x)", "count(x)", "count(distinct x)", "sum(distinct x)", "avg(distinct x)", "stdev(x)", "stdevp(x)", "var(x)", "varp(x)", "checksum_agg(x)", "string_agg(x, ',') within group (order by x)", "string_agg(cast(x as varchar(50)), ',') within group (order by x)", "approx_count_distinct(x)", "count_big(x)", "min(x) + min(x)", "product(x)", "json_arrayagg(x order by x)", "grouping(x)" }.Select(f => $"select {f} y from {rows}").Concat([
        $"select x, count(*) n from {rows} group by x order by x", $"select distinct x from {rows} order by x", $"select x, row_number() over (order by x) r, rank() over (order by x) k, dense_rank() over (order by x) d, ntile(2) over (order by x) n from {rows} order by r", $"select x, lag(x) over (order by x) l, lead(x, 1, x) over (order by x) e, first_value(x) over (order by x) f, last_value(x) over (order by x rows between unbounded preceding and unbounded following) z from {rows} order by x", $"select x, sum(x) over (order by x rows unbounded preceding) s from {rows} order by x", $"select x, avg(x) over () a, percent_rank() over (order by x) p, cume_dist() over (order by x) c from {rows} order by x", $"select distinct percentile_cont(0.5) within group (order by x) over () p, percentile_disc(0.5) within group (order by x) over () d from {rows}", $"select top (2) with ties x from {rows} order by x desc", $"select x from {rows} order by x offset 1 rows fetch next 2 rows only", $"select x, count(*) c from {rows} group by rollup (x) order by grouping(x), x" ]); }),
    _ => File.ReadAllText(args[0]).Split("\ngo\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
};
var list = (args[0].EndsWith(".seq.sql") ? queries : queries.Distinct()).ToArray();
string Show(object v) => v switch { DBNull => "NULL", byte[] b => "0x" + Convert.ToHexString(b), double d => d.ToString("R"), float f => f.ToString("R"), DateTime d => d.ToString("yyyy-MM-dd HH:mm:ss.fffffff"), DateTimeOffset d => d.ToString("yyyy-MM-dd HH:mm:ss.fffffff zzz"), IFormattable f => f.ToString(null, CultureInfo.InvariantCulture), _ => $"'{v}'" };
string Ask(DbConnection c, string sql)
{
    try
    {
        using var m = c.CreateCommand(); m.CommandText = sql; m.CommandTimeout = 10; using var r = m.ExecuteReader(); var parts = new List<string>();
        do { while (r.Read()) parts.Add(string.Join(" ", Enumerable.Range(0, r.FieldCount).Select(i => $"{r.GetDataTypeName(i)}:{Show(r.GetValue(i))}"))); } while (r.NextResult());
        return string.Join(" | ", parts);
    }
    catch (SqlException e) { return "Msg " + e.Number; }
    catch (SimulatedSqlException e) { return "Msg " + e.Number; }
    catch (Exception e) { return e.GetType().Name + " " + e.Message; }
}
var server = Reference.Database();
// One a process, so that several run at once.
var database = $"zz_valdiff{Environment.ProcessId}";
using (var c = new SqlConnection(server)) { c.Open(); using var m = c.CreateCommand(); m.CommandText = $"drop database if exists {database}; create database {database}"; m.ExecuteNonQuery(); }
var real = new string[list.Length]; var sim = new string[list.Length]; var db = server + ";Database=" + database;
using (var c = new SqlConnection(db)) { c.Open(); Console.WriteLine("setup " + Ask(c, setup)); }
Parallel.ForEach(Partitioner.Create(0, list.Length, Math.Max(1, list.Length / 64)), new ParallelOptions { MaxDegreeOfParallelism = args[0].EndsWith(".seq.sql") ? 1 : 6 }, range => { using var c = new SqlConnection(db); c.Open(); for (var i = range.Item1; i < range.Item2; i++) { real[i] = Ask(c, list[i]); if (c.State != System.Data.ConnectionState.Open) c.Open(); } });
SqlConnection.ClearAllPools(); using (var c = new SqlConnection(server)) { c.Open(); using var m = c.CreateCommand(); m.CommandText = $"drop database {database}"; m.ExecuteNonQuery(); }
var simulation = new Simulation(); using (var c = simulation.CreateDbConnection()) { c.Open(); var s = Ask(c, setup); if (s.Length != 0) Console.WriteLine("sim setup " + s); }
Parallel.ForEach(Partitioner.Create(0, list.Length, Math.Max(1, list.Length / 64)), new ParallelOptions { MaxDegreeOfParallelism = args[0].EndsWith(".seq.sql") ? 1 : 6 }, range => { using var c = simulation.CreateDbConnection(); c.Open(); for (var i = range.Item1; i < range.Item2; i++) sim[i] = Ask(c, list[i]); });
string Named(string q) => System.Text.RegularExpressions.Regex.Replace(q, @"\bc(\d+)\b", m => $"[{columns[int.Parse(m.Groups[1].Value)].Type}:{columns[int.Parse(m.Groups[1].Value)].Value}]");
var different = Enumerable.Range(0, list.Length).Where(i => real[i] != sim[i]).ToArray();
string Kind(string a) => a.StartsWith("Msg") ? a : "value";
Console.WriteLine($"{list.Length} queries, {different.Length} differ");
foreach (var g in different.GroupBy(i => $"real {Kind(real[i])}, here {(sim[i].Contains("Exception ") ? sim[i] : Kind(sim[i]))}").OrderByDescending(g => g.Count()))
{
    Console.WriteLine($"== {g.Key}: {g.Count()}");
    var show = args.Length > 1 ? int.Parse(args[1]) : 4;
    foreach (var i in g.Take(show)) Console.WriteLine($"   {Named(list[i])}\n      real {real[i]}\n      here {sim[i]}");
}
if (Environment.GetEnvironmentVariable("BOTH") is { } both) File.WriteAllLines(both, Enumerable.Range(0, list.Length).Select(i => $"{real[i]}\t{sim[i]}\t{list[i]}"));
if (Environment.GetEnvironmentVariable("ALL") is not null) for (var i = 0; i < list.Length; i++) Console.WriteLine($"{Named(list[i])}\n      {real[i]}");
if (Environment.GetEnvironmentVariable("OUT") is { } path) File.WriteAllLines(path, different.Select(i => $"{Named(list[i])}\t{real[i]}\t{sim[i]}"));
