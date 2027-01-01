#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// view-writes.cs <first seed> <count>: random joined writes through views, CTEs and derived tables, on real and here; compares error, count and the rows left
using System.Data.Common; using System.Text; using SqlServerSimulator; using Microsoft.Data.SqlClient;
var rnd = new Random(int.Parse(args[0])); var count = int.Parse(args[1]); T P<T>(params T[] o) => o[rnd.Next(o.Length)];
var sim = new Simulation(); DbConnection real = new SqlConnection(Reference.Database()); DbConnection here = sim.CreateDbConnection(); real.Open(); here.Open();
string Q(DbConnection c, string sql) { using var m = c.CreateCommand(); m.CommandText = sql; m.CommandTimeout = 30; var s = new StringBuilder(); try { using var r = m.ExecuteReader(); do { while (r.Read()) { for (var i = 0; i < r.FieldCount; i++) s.Append(r.IsDBNull(i) ? "~" : r.GetValue(i)).Append(','); s.Append(';'); } } while (r.NextResult()); s.Append($"({r.RecordsAffected})"); } catch (SqlException e) { s.Append("E" + e.Number); } catch (SimulatedSqlException e) { s.Append("E" + e.Number); } return s.ToString(); }
void Both(string sql) { foreach (var c in new[] { real, here }) { var a = Q(c, sql); if (a.StartsWith("E")) Console.WriteLine($"setup {a} {sql[..Math.Min(90, sql.Length)]}"); } }
const string drop = "drop view if exists zz_fl, zz_fx, zz_fy, zz_fu, zz_fw, zz_fg, zz_fn, zz_ft, zz_fr, zz_fj, zz_fo, zz_fe, zz_f1; drop table if exists zz_fa, zz_fb, zz_fc";
Q(real, drop);
Both("create table zz_fa (id int not null primary key, a int null, b int not null, c varchar(10) null, z int not null default 0, index ia (a), index ib (b, a)); create table zz_fb (k int not null, w int null, n int not null, index iw (w)); create table zz_fc (id int not null primary key, g int not null)");
Both("create view zz_f1 as select id, a, b, c, z from zz_fa where b < 8"); Both("create view zz_fe as select id as key1, a + 1 as a1, b, c, z, isnull(a, -1) as an from zz_fa where a is not null or b > 2"); Both("create view zz_fn as select id, a, b, z from zz_f1 where b > 0");
Both("create view zz_fj as select x.id, x.a, x.b, x.z, y.g from zz_fa x join zz_fc y on y.id = x.b"); Both("create view zz_fo as select x.id, x.a, x.b, x.z, y.g from zz_fa x left join zz_fc y on y.id = x.a"); Both("create view zz_ft as select top (6) id, a, b, c, z from zz_fa order by b, id"); Both("create view zz_fr as select id, a, b, z, row_number() over (partition by b order by id) rn from zz_fa");
// Joins that limit their rows, and one computing beside its only table.
Both("create view zz_fl as select top (7) x.id, x.a, x.b, x.z, y.g from zz_fa x left join zz_fc y on y.id = x.a order by x.a, x.id desc"); Both("create view zz_fx as select x.id, x.a, x.b, x.z, s.k2 from zz_fa x cross apply (values (x.b % 3)) s (k2) where s.k2 > 0");
// Joins to bodies nothing reads, which a read of the view goes without.
Both("create view zz_fu as select x.id, x.a, x.b, x.z from zz_fa x left join (select id, g from zz_fc) y on y.id = x.a"); Both("create view zz_fw as select x.id, x.a, x.b, x.z from zz_f1 y right join zz_fa x on y.id = x.b"); Both("create view zz_fg as select x.id, x.a, x.b, x.z from zz_fa x left join (select w, count(*) n from zz_fb group by w) y on y.w = x.a left join zz_fc q on q.id = x.b"); Both("create view zz_fy as select id, a, b, z from zz_fu where b < 9");
var bad = 0; var errors = 0; var touched = 0;
for (var i = 0; i < count; i++)
{
    if (i % 40 == 0)
    {
        var n = P(12, 30, 80, 400); var sb = new StringBuilder("delete zz_fa; delete zz_fb; delete zz_fc; insert zz_fa (id, a, b, c) select v.* from (values ");
        sb.Append(string.Join(",", Enumerable.Range(1, n).Select(k => $"({k},{(rnd.Next(5) == 0 ? "null" : rnd.Next(12).ToString())},{rnd.Next(10)},{(rnd.Next(4) == 0 ? "null" : $"'{rnd.Next(12)}'")})"))).Append(") v (a, b, c, d); insert zz_fb values ");
        sb.Append(string.Join(",", Enumerable.Range(1, P(3, 10, 200)).Select(k => $"({rnd.Next(n * 2) + 1},{(rnd.Next(5) == 0 ? "null" : rnd.Next(12).ToString())},{rnd.Next(5)})"))).Append("; insert zz_fc select value, value % 4 from generate_series(0, 9)");
        Both(sb.ToString());
    }
    var (body, cols, key) = P(("zz_f1", "id a b z", "id"), ("zz_f1", "id a b z", "id"), ("zz_fe", "key1 a1 b z an", "key1"), ("zz_fn", "id a b z", "id"), ("zz_fj", "id a b z g", "id"), ("zz_fo", "id a b z g", "id"), ("zz_fu", "id a b z", "id"), ("zz_fw", "id a b z", "id"), ("zz_fg", "id a b z", "id"), ("zz_fy", "id a b z", "id"), ("(select x.id, x.a, x.b, x.z from zz_fa x left join (select id, isnull(g, 0) g from zz_fc) y on y.id = x.a)", "id a b z", "id"), ("zz_ft", "id a b z", "id"), ("zz_fr", "id a b z rn", "id"), ("zz_fr", "id a b z rn", "id"), ("(select id, a, b, z, row_number() over (partition by b order by a, id desc) rn from zz_fa where b < 8)", "id a b z rn", "id"), ("(select id, a, b, z, row_number() over (order by b desc, id) rn from zz_fa)", "id a b z rn", "id"),
        ("zz_fl", "id a b z g", "id"), ("zz_fx", "id a b z k2", "id"), ("(select top (4) x.id, x.a, x.b, x.z, y.g from zz_fa x join zz_fc y on y.id = x.b order by x.b desc, x.id)", "id a b z g", "id"), ("(select x.id, x.a, x.b, x.z, y.g, row_number() over (partition by y.g order by x.id) rn from zz_fa x join zz_fc y on y.id = x.b)", "id a b z g rn", "id"),
        ("(select t.id, t.a, t.b, t.z, y.g from (select top (5) * from zz_fa order by b, id) t join zz_fc y on y.id = t.b)", "id a b z g", "id"), ("(select x.id, x.a, x.b, x.z from zz_fa x join zz_fc y on y.id = x.b order by x.id offset 3 rows fetch next 4 rows only)", "id a b z", "id"), ("(select top (3) id, a, b, z, k2 from zz_fx order by id desc)", "id a b z k2", "id"),
        ("(select * from zz_fa where b < 6)", "id a b z", "id"), ("(select id, b, z, a, b * 2 as bb from zz_fa where a > 2)", "id a b z bb", "id"), ("(select top (5) * from zz_fa where a is not null order by a desc, id)", "id a b z", "id"), ("(select id, a, b, z, dense_rank() over (order by b) rk from zz_fa)", "id a b z rk", "id"), ("(select x.id, x.a, x.b, x.z, y.g from zz_fa x join zz_fc y on y.id = x.b and y.g > 0)", "id a b z g", "id"));
    var cl = cols.Split(' '); string C() => "v." + P(cl);
    string Pred() => P($"{C()} = {rnd.Next(12)}", $"{C()} in ({rnd.Next(12)}, {rnd.Next(12)})", $"{C()} > {rnd.Next(12)}", $"{C()} between 2 and {rnd.Next(12)}", $"{C()} is null", $"{C()} is not null", $"v.{key} = {rnd.Next(30)}", $"v.{key} < {rnd.Next(40)}", $"{C()} + 1 = {rnd.Next(12)}", $"({C()} = 3 or {C()} = 4)", $"{C()} <> {rnd.Next(12)}", $"{C()} = @p", $"10 / nullif({C()}, 3) > 1");
    var from = $"{(body[0] == '(' || rnd.Next(3) != 0 ? "@B v" : "@B v")}"; var outer = false;
    if (rnd.Next(4) != 0)
    {
        var partner = P("zz_fb x", "zz_fb x", "(values (1, 1, 1), (5, null, 2), (9, 3, 3)) x (k, w, n)", "(select w as k, max(n) w, count(*) n from zz_fb group by w) x", "(select k, w, n from zz_fb where n > 2) x", "(select cast(value as int) k, 1 w, 2 n from string_split('3,4,5', ',')) x", "zz_f1 xx join zz_fb x on x.w = xx.b");
        var on = P($"x.k = v.{key}", $"x.k = v.{key}", $"x.w = {C()}", $"x.k = v.{key} and x.n > 1", $"x.w = {C()} and {Pred()}", $"x.k > v.{key}", $"x.k = v.{key} + 1");
        var kind = P("join", "join", "join", "join", "left join", "cross apply"); outer = kind == "left join";
        if (partner.Contains(" join ")) from = P($"{partner} join {from} on {on}", $"{from} join zz_fb x on {on}"); else if (kind == "cross apply") from += $" cross apply (select top (1) k, w, n from zz_fb where {P($"k = v.{key}", $"w = {C()}")} order by k, w, n) x"; else from = kind == "join" && rnd.Next(2) == 0 ? $"{partner} join {from} on {on}" : $"{from} {kind} {partner} on {on}";
        if (rnd.Next(6) == 0) from += " join zz_fc q on q.id = v.b";
    }
    var where = rnd.Next(5) == 0 ? "" : " where " + Pred() + (rnd.Next(3) == 0 ? " and " + Pred() : "") + (from.Contains(") x") || from.Contains(" x ") ? P("", "", " and x.n >= 2", outer ? " and x.k is null" : "") : "");
    var top = rnd.Next(12) == 0 ? "top (1000) " : "";
    var verb = rnd.Next(3) == 0 ? $"delete {top}v" : $"update {top}v set z = v.z + {P("1", "v." + key + " + 1", "len('abc')")}";
    var viaCte = body[0] == '(' && rnd.Next(2) == 0; var stmt = $"{verb} from {from.Replace("@B", viaCte ? "cc" : body)}{where}"; if (viaCte) stmt = $"with cc as {body} {stmt}";
    if (rnd.Next(3) == 0)
    {
        var plainName = body[0] == '(' ? "cc" : body; string Own(string x) => rnd.Next(2) == 0 ? x.Replace("v.", "") : x.Replace("v.", plainName + ".");
        var w2 = rnd.Next(6) == 0 ? "" : " where " + Own(Pred()) + (rnd.Next(2) == 0 ? " and " + Own(P(Pred(), cl[^1] is "rn" or "rk" ? $"v.{cl[^1]} {P("<=", "=", "<", ">")} {rnd.Next(1, 5)}" : Pred())) : "");
        stmt = (rnd.Next(3) == 0 ? $"delete {plainName}" : $"update {plainName} set z = z + {P("1", key + " + 1")}") + w2; if (body[0] == '(') stmt = $"with cc as {body} {stmt}";
    }
    var sql = $"declare @p int = {rnd.Next(12)}; begin tran; {stmt}; select @@rowcount; select id, a, b, z from zz_fa order by id; rollback";
    var r = Q(real, sql); if (r.StartsWith("E")) Q(real, "if @@trancount > 0 rollback"); var h = Q(here, sql); if (h.StartsWith("E")) Q(here, "if @@trancount > 0 rollback");
    if (r.StartsWith("E")) errors++; else if (!r.StartsWith("0,;")) touched++;
    if (r != h) { bad++; if (!(r + h).Contains("E8134")) Console.WriteLine($"{stmt}\n   real {r[..Math.Min(60, r.Length)]}\n   here {h[..Math.Min(60, h.Length)]}"); }
}
Q(real, drop); Console.WriteLine($"{count} writes, {touched} touched rows, {errors} refused by real, {bad} differ");
