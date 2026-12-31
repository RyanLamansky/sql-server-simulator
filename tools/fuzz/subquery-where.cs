#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// subquery-where.cs <first seed> <databases>: random WHERE trees over a keyed table and an unindexed copy; ids read, rows written and rows left must agree
using System.Data.Common; using System.Text; using SqlServerSimulator;
var (n, bad, errs, hits) = (0, 0, 0, 0);
for (var seed = int.Parse(args[0]); seed < int.Parse(args[0]) + int.Parse(args[1]); seed++)
{
    var rnd = new Random(seed); T P<T>(params T[] o) => o[rnd.Next(o.Length)]; var sim = new Simulation(); using var c = sim.CreateDbConnection(); c.Open();
    string Q(string sql) { using var m = c.CreateCommand(); m.CommandText = sql; var s = new StringBuilder(); try { using var r = m.ExecuteReader(); do { while (r.Read()) for (var i = 0; i < r.FieldCount; i++) s.Append(r.IsDBNull(i) ? "~" : r.GetValue(i)).Append(','); } while (r.NextResult()); s.Append($"({r.RecordsAffected})"); } catch (SimulatedSqlException e) { s.Clear().Append("E" + e.Number); } return s.ToString(); }
    var rows = P(70, 200, 200, 900); var vals = P(8, 40, 400);
    foreach (var t in new[] { "t", "h" }) { Q($"create table {t} (id int not null{(t == "t" ? " primary key" : "")}, a int null, b int not null, c varchar(9) null, z int not null default 0)"); }
    Q($"insert t (id, a, b, c) select value, nullif(value * 7 % {vals}, 3), value * 13 % {vals}, nullif(cast(value % {vals} as varchar(9)), '5') from generate_series(1, {rows}); insert h select * from t; create index ia on t (a); create index ib on t (b, a); create index ic on t (c)");
    Q($"create table s (k int null, v int not null, c varchar(9) null{P("", ", index ik (k)", ", index iv (v)")}); insert s select nullif(value * 3 % {rows}, 6), value % 5, cast(value % {vals} as varchar(9)) from generate_series(1, {P(0, 1, 3, 30, 200)}); {P("", "insert s values (null, 7, null)", "insert s values (null, 1, null), (2, 1, '2')")}");
    Q($"create table u (k int not null, v int not null, c varchar(9) not null, index uk ({P("k", "k, v", "k desc")}){P("", ", index uc (c)")}); insert u select value * {P(1, 2, 3)} % {rows + 40}, value % 6, cast(value % {vals} as varchar(9)) from generate_series(1, {P(40, 300, 300, 2000)})");
    string Leaf() => rnd.Next(16) switch
    {
        13 or 14 or 15 => $"{P("@t.id", "@t.a", "@t.b", "@t.b + 1", $"{rnd.Next(rows)}", "@t.c", "cast(@t.a as bigint)")} {P("", "not ")}in (select {P("k", "k", "k", "c")} from u{P("", "", " where v = 3", " where v = 9", " where v < @t.b", " where k > 20")})",
        0 => $"@t.id = {rnd.Next(rows)}", 1 => $"@t.a = {rnd.Next(vals)}", 2 => $"@t.b between {rnd.Next(vals)} and {rnd.Next(vals)}", 3 => $"@t.id {P("<", ">", "<=", ">=")} {rnd.Next(rows)}", 4 => $"@t.a is {P("", "not ")}null", 5 => $"@t.{P("id", "a", "b")} in ({rnd.Next(vals)}, {rnd.Next(vals)})",
        6 or 7 or 8 => $"@t.{P("id", "a", "b")} {P("", "", "", "not ")}in (select {P("k", "k", "k + 1", "v")} from s where {P("v = 9", "v < 9", "v = 1", $"k < {rnd.Next(rows)}", "v = 7", "k is not null", "1 = 0")})",
        9 or 10 or 11 => $"{P("", "", "", "not ")}exists (select {P("1", "*", "top (1) k")} from s where s.{P("k = @t.id", "k = @t.id", "k = @t.a", "v = @t.b", "k + 1 = @t.id", "c = @t.c")}{P("", " and s.v = 9", " and s.v = 1", " and s.v = 7", " and s.k > 5", " and @t.b > 2")})", _ => $"@t.c = '{rnd.Next(vals)}'",
    };
    string Tree(int depth) => depth == 0 || rnd.Next(3) == 0 ? Leaf() : rnd.Next(5) == 0 ? $"not ({Tree(depth - 1)})" : $"({Tree(depth - 1)} {P("or", "or", "and")} {Tree(depth - 1)})";
    for (var q = 0; q < 60; q++)
    {
        var where = Tree(P(0, 1, 2)) + (rnd.Next(2) == 0 ? " and " + Tree(1) : ""); var kind = rnd.Next(8); if (kind > 5) where = $"@t.{P("a", "b", "c")} = {P($"'{rnd.Next(vals)}'", $"{rnd.Next(vals)}")}" + P("", "", "", $" and @t.id {P("<", ">")} {rnd.Next(rows)}", " and @t.b > 2", " and @t.a = 4"); var level = P("", "", "with (updlock) ", "with (holdlock) ");
        var page = rnd.Next(4) == 0; var tops = page ? "" : $"top ({P(1, 1, 2, 5)})"; var orders = P("id", "id desc", "b, id", "b desc, id desc", "a desc, id desc", "b, a, id") + (page ? " offset 1 rows fetch next 3 rows only" : "");
        string Sql(string t) => (kind switch { 0 => $"begin tran; update {t} set z = z + 1 where {where}; select count(*), sum(z), sum(cast(z as bigint) * id) from {t}; rollback", 1 => $"begin tran; delete {t} where {where}; select count(*), sum(id) from {t}; rollback", >= 6 => $"select {tops} id, a, b from {t} {level}where {where} order by {orders}", 2 => $"select top (3) id from {t} {level}where {where} order by id", 3 => $"select count(*), sum(id), max(b) from {t} {level}where {where}", 4 => $"select {t}.id, x.v from {t} {level}join s x on x.k = {t}.id where {where} order by 1, 2", _ => $"select id from {t} {level}where {where} order by id" }).Replace("@t", t);
        var x = Q(Sql("h")); Q("if @@trancount > 0 rollback"); var y = Q(Sql("t")); Q("if @@trancount > 0 rollback"); n++; if (x.StartsWith("E")) errs++; if (x.Length > 6) hits++;
        if (x != y) { bad++; if (bad <= 5) Console.WriteLine($"seed {seed} rows {rows}: {Sql("t")}\n   heap {x[..Math.Min(140, x.Length)]}\n   keyed {y[..Math.Min(140, y.Length)]}"); }
    }
}
Console.WriteLine($"{n} compared, {hits} with rows, {errs} errors, {bad} differ");
