#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
using System.Data.Common; using System.Globalization; using System.Text; using Microsoft.Data.SqlClient; using SqlServerSimulator;
// Views over views, inline and multi-statement functions, scalar functions with bodies and procedures, each built over those before it,
// and queries through them: what each answers on real (database zz_fuzz_…) and here. Every row source has the columns a int, b int, c varchar, d decimal.
// modules.cs <first seed> <seeds> <show>; ONLY=<n> asks one query of a seed, PRINT=1 prints the seed's modules. WIDE=1 adds recursive CTEs, PIVOT, UNPIVOT, the rowset
// functions, XML, temp tables and table variables in bodies, and MERGE.
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var first = int.Parse(args[0]); var count = int.Parse(args[1]); var show = int.Parse(args[2]);
var only = Environment.GetEnvironmentVariable("ONLY") is { } o1 ? int.Parse(o1) : -1; var wide = Environment.GetEnvironmentVariable("WIDE") == "1"; var print = Environment.GetEnvironmentVariable("PRINT") == "1";
using var real = new SqlConnection(Reference.Database()); real.Open();
using var sim = new Simulation().CreateDbConnection(); sim.Open();
const string Clear = """
    declare @s nvarchar(max) = N'';
    select @s += N'drop ' + case when type = 'V' then N'view ' when type = 'P' then N'procedure ' else N'function ' end + name + N';' from sys.objects where name like 'mw[_][vtmfp]%' order by object_id desc;
    exec (@s)
    """;
string[] setup = [Clear + "; drop table if exists mw_0, mw_1, mw_2",
    "create table mw_0 (a int primary key, b int, c varchar(20), d decimal(9, 2)); create table mw_1 (a int not null, b int not null, c varchar(20), d decimal(9, 2), primary key (a, b)); create table mw_2 (a int, b int, c varchar(20) not null, d decimal(9, 2) not null); create index mw_i on mw_2 (a)",
    "insert mw_0 values (0, 1, 'zero', 0), (1, 2, 'one', 1.5), (2, null, 'two', null), (3, 0, null, -3.25), (4, 1, 'Four', 4), (5, 5, 'five ', 5.05), (6, null, null, null)",
    "insert mw_1 select a.value, b.value, nullif(concat('k', a.value * b.value), 'k0'), nullif(a.value - b.value, 0) * 1.25 from generate_series(0, 3) a cross join generate_series(0, 2) b",
    "insert mw_2 values (0, 0, 'x', 1), (0, 0, 'x', 1), (1, null, 'one', 2.5), (null, 1, 'y', 3), (null, null, '', 0), (4, 2, 'Four', -1), (9, 9, 'nine', 9.99)"];
foreach (var c in new DbConnection[] { real, sim }) foreach (var s in setup) Act(c, s);
var groups = new SortedDictionary<string, List<string>>(StringComparer.Ordinal); int asked = 0, same = 0, refused = 0, made = 0, unmade = 0, empty = 0; double realMs = 0, simMs = 0; var slow = new List<(double Sim, double Real, string Text)>();
var clock = System.Diagnostics.Stopwatch.StartNew(); var seed = first;
for (; seed < first + count && clock.Elapsed.TotalSeconds < 80; seed++)
{
    foreach (var c in new DbConnection[] { real, sim }) if (Act(c, Clear) is { } left) Report("CLEAR " + left, $"[{seed}]");
    var r = new Random(seed); string Pick(params string[] a) => a[r.Next(a.Length)]; bool One(int n) => r.Next(n) == 0;
    var rows = new List<string>(); var tables = new List<string>(); var scalars = new List<(string Name, char Type)>(); var procedures = new List<string>(); var bound = false; var depth = 0; var local = new List<string>();
    string Lit(char t) => t switch { 'i' => r.Next(-1, 6).ToString(), 'c' => Pick("'one'", "'x'", "'Four'", "'k2'", "''", "'five'"), _ => Pick("1.5", "0", "2", "-1.25") };
    // A value of a type, over the sources in scope and, in a module, its parameters.
    string Val(string[] from, bool parameters, char t, int deep)
    {
        string V(char x) => Val(from, parameters, x, deep - 1);
        if (deep <= 0 || One(3))
            return parameters && t != 'd' && One(3) ? t == 'i' ? "@x" : "@y" : from.Length == 0 || One(8) ? Lit(t) : $"{from[r.Next(from.Length)]}.{(t == 'i' ? Pick("a", "b") : t == 'c' ? "c" : "d")}";
        var calls = scalars.Where(s => s.Type == t).ToList();
        if (calls.Count > 0 && One(4)) return $"dbo.{calls[r.Next(calls.Count)].Name}({V('i')}, {(One(6) && !bound ? "default" : V('c'))})";
        if (One(9) && depth < 3) return $"(select {(t == 'c' ? $"max({Val(["s"], parameters, 'c', 0)})" : t == 'i' ? Pick("count(*)", "max(s.a)", "count(distinct s.c)", "sum(s.b)") : "sum(s.d)")} from {Source(["s"], from, parameters)} s where {Test(["s", .. from], parameters, 1)})";
        return t switch
        {
            'i' => r.Next(9) switch { 0 => $"{V('i')} + {V('i')}", 1 => $"isnull({V('i')}, {Lit('i')})", 2 => $"len({V('c')})", 3 => $"case when {Test(from, parameters, 1)} then {V('i')} else {V('i')} end", 4 => $"nullif({V('i')}, {Lit('i')})", 5 => $"coalesce({V('i')}, {V('i')}, 0)", 6 => $"iif({Test(from, parameters, 0)}, 1, 0)", 7 => $"abs({V('i')}) % 4", _ => $"cast({V('d')} as int)" },
            'c' => r.Next(8) switch { 0 => $"concat({V('c')}, '-', {V('i')})", 1 => $"isnull({V('c')}, 'none')", 2 => $"left({V('c')}, 3)", 3 => $"upper({V('c')})", 4 => $"cast({V('i')} as varchar(12))", 5 => $"case when {Test(from, parameters, 1)} then {V('c')} end", 6 => $"replace({V('c')}, 'o', '0')", _ => $"coalesce({V('c')}, cast({V('d')} as varchar(30)), '?')" },
            _ => r.Next(6) switch { 0 => $"{V('d')} + {V('i')}", 1 => $"isnull({V('d')}, 0)", 2 => $"cast({V('i')} as decimal(9, 2))", 3 => $"round({V('d')}, 1)", 4 => $"{V('d')} / nullif({V('i')}, 0)", _ => $"case when {Test(from, parameters, 0)} then {V('d')} else {Lit('d')} end" },
        };
    }
    string Test(string[] from, bool parameters, int deep)
    {
        string V(char x) => Val(from, parameters, x, deep); var t = "iiicd"[r.Next(5)];
        if (deep > 0 && One(4)) return $"({Test(from, parameters, deep - 1)} {Pick("and", "or")} {Test(from, parameters, deep - 1)})";
        return r.Next(9) switch
        {
            0 => $"{V(t)} is {Pick("", "not ")}null", 1 => $"{V('i')} in ({Lit('i')}, {Lit('i')}, {Lit('i')})", 2 => $"{V('c')} like {Pick("'%o%'", "'k%'", "'_'", "'f%'")}", 3 => $"{V(t)} between {V(t)} and {V(t)}",
            4 when depth < 3 => $"{Pick("", "not ")}exists (select 1 from {Source(["e"], from, parameters)} e where e.a = {V('i')})", 5 when depth < 3 => $"{V('i')} {Pick("", "not ")}in (select n.a from {Source(["n"], from, parameters)} n where n.a is not null)",
            _ => $"{V(t)} {Pick("=", "=", "=", "<>", ">", "<=")} {V(t)}",
        };
    }
    // A row source; a function's arguments may read the sources before it only under APPLY.
    string Source(string[] alias, string[] outer, bool parameters, bool lateral = true)
    {
        if (local.Count > 0 && One(3)) return local[r.Next(local.Count)];
        if (wide && !bound && depth < 4 && One(7))
        {
            depth++;
            try
            {
                string[] seen = lateral ? outer : []; string W(char x) => Val(seen, parameters, x, 0); var from = One(3) ? $"(select a, b, c, d from {Source(["w"], [], parameters, false)} w)" : "dbo." + Pick("mw_0", "mw_1", "mw_2");
                return r.Next(8) switch
                {
                    0 => $"(select value a, value % 3 b, concat('g', value) c, value * 0.5 d from generate_series({r.Next(3)}, {(One(2) ? "4" : $"isnull(abs({W('i')}) % 5, 1)")}))",
                    1 => $"(select cast(j.[key] as int) a, try_cast(j.value as int) b, j.value c, cast(null as decimal(9, 2)) d from openjson(concat('[', isnull({W('i')}, 7), ',\"', {W('c')}, '\"]')) j)",
                    2 => $"(select row_number() over (order by value) a, len(value) b, value c, 1.5 d from string_split({W('c')}, '{Pick("o", "e", ",")}'))",
                    3 => $"(select p.b a, cast(p.[1] as int) b, concat('p', p.[2]) c, p.[0] d from (select a, b, d from {from} f) q pivot ({Pick("sum", "max", "count")}(d) for a in ([0], [1], [2])) p)",
                    4 => $"(select u.a, u.v b, u.k c, 0.25 d from (select a, b, isnull(a, 0) + 1 e from {from} f) q unpivot (v for k in (b, e)) u)",
                    5 => $"(select n.x.value('@a', 'int') a, n.x.value('(b)[1]', 'int') b, n.x.value('.', 'varchar(20)') c, n.x.value('@d', 'decimal(9, 2)') d from (select cast('<r a=\"1\" d=\"2.5\"><b>4</b></r><r a=\"2\">x</r><r><b>3</b></r>' as xml) x) q cross apply q.x.nodes('/r{Pick("", "[b]", "[@a=1]")}') n(x))",
                    6 => $"(select f.a, f.b, json_value((select f.a x, f.c y for json path, without_array_wrapper), '$.{Pick("x", "y")}') c, f.d from {from} f)",
                    _ => $"(select g.a, g.b, g.c, g.d from (values ({W('i')}, 1, {W('c')}, 0.5), (2, {W('i')}, 'v', {W('d')})) g(a, b, c, d))",
                };
            }
            finally { depth--; }
        }
        if (tables.Count > 0 && One(3)) return $"dbo.{tables[r.Next(tables.Count)]}({(lateral || !One(2) ? Val(lateral ? outer : [], parameters, 'i', 1) : Lit('i'))}, {(One(6) && !bound ? "default" : Val(lateral ? outer : [], parameters, 'c', 0))})";
        if (rows.Count > 0 && One(2)) return "dbo." + rows[r.Next(rows.Count)];
        return "dbo." + Pick("mw_0", "mw_0", "mw_1", "mw_2");
    }
    string[] Joined(bool parameters, out string text)
    {
        var n = r.Next(1, depth > 0 ? 3 : 4); var made = new List<string> { "t0" }; var b = new StringBuilder(Source(["t0"], [], parameters, false) + " t0");
        for (var i = 1; i < n; i++)
        {
            var me = "t" + i; string[] before = [.. made];
            if (One(3)) b.Append($" {Pick("cross", "outer")} apply {(One(2) && tables.Count > 0 ? $"dbo.{tables[r.Next(tables.Count)]}({Val(before, parameters, 'i', 0)}, {Val(before, parameters, 'c', 0)})" : $"({Select(parameters, before)})")} {me}");
            else b.Append($" {Pick("join", "left join", "left join", "full join", "right join")} {Source([me], [], parameters, false)} {me} on {me}.{Pick("a", "a", "b")} = {before[r.Next(before.Length)]}.{Pick("a", "a", "b")}{(One(3) ? " and " + Test([.. before, me], parameters, 0) : "")}");
            made.Add(me);
        }
        text = b.ToString(); return [.. made];
    }
    string Select(bool parameters, string[] outer)
    {
        depth++;
        try
        {
            if (outer.Length > 0)
            {
                var s = Source(["i"], outer, parameters); string[] all = ["i", .. outer];
                return One(3) ? $"select max(i.a) a, count(*) b, max({Val(all, parameters, 'c', 1)}) c, sum(i.d) d from {s} i where {Test(all, parameters, 1)}" : $"select {(One(2) ? "top (2) " : "")}{Val(all, parameters, 'i', 1)} a, {Val(all, parameters, 'i', 1)} b, {Val(all, parameters, 'c', 1)} c, {Val(all, parameters, 'd', 1)} d from {s} i where {Test(all, parameters, 1)}" + " order by 1, 2, 3, 4".Substring(0, 0);
            }
            if (One(6)) return Plain(parameters) + " union all " + Plain(parameters);
            if (One(9)) return Plain(parameters) + Pick(" except ", " intersect ", " union ") + Plain(parameters);
            if (One(9)) return $"select x.a, x.b, x.c, x.d from (select y.*, row_number() over (partition by y.{Pick("a", "b", "c")} order by y.a, y.b, y.c, y.d) n from ({Plain(parameters)}) y) x where x.n = 1";
            if (One(9)) return $"select top ({(parameters && One(2) ? "isnull(abs(@x), 1)" : "3")}) x.a, x.b, x.c, x.d from ({Plain(parameters)}) x order by x.a, x.b, x.c, x.d";
            return Plain(parameters);
        }
        finally { depth--; }
    }
    string Plain(bool parameters)
    {
        var at = Joined(parameters, out var from); var where = One(2) ? " where " + Test(at, parameters, 1) : "";
        if (One(4)) { var k = $"{at[r.Next(at.Length)]}.{Pick("a", "b")}"; var m = at[r.Next(at.Length)]; return $"select {k} a, {Pick("count(*)", $"sum({m}.b)", $"count(distinct {m}.c)", $"max({m}.a)")} b, {Pick($"max({m}.c)", $"min({Val(at, parameters, 'c', 1)})", $"string_agg({m}.c, ',') within group (order by {m}.c)")} c, {Pick($"sum({m}.d)", $"max({Val(at, parameters, 'd', 1)})", $"avg({m}.d)")} d from {from}{where} group by {k}{(One(4) ? $" having count(*) > {r.Next(3)}" : "")}"; }
        return $"select {(One(8) ? "distinct " : "")}{Val(at, parameters, 'i', 2)} a, {Val(at, parameters, 'i', 2)} b, {Val(at, parameters, 'c', 2)} c, {Val(at, parameters, 'd', 1)} d from {from}{where}";
    }
    string Columns(string body) => $"select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from ({body}) x";
    // The statements of a body over the variables @i int, @s varchar(200) and @n decimal, which a scalar function or a procedure declares.
    string Steps(int n, bool more)
    {
        var b = new StringBuilder();
        for (var i = 0; i < n; i++)
            b.Append(r.Next(more ? wide ? 12 : 7 : 6) switch
            {
                7 when procedures.Count > 0 => $"exec {(One(2) ? "@k = " : "")}dbo.{procedures[r.Next(procedures.Count)]} {Pick("@x", "@i", "3")}, {Pick("@y", "@s", "default")}{Pick("", ", @i output")}; ",
                8 => $"set @k = 0; declare cu{i} cursor local {Pick("static", "fast_forward", "keyset", "forward_only", "dynamic")} for select a, c from ({Plain(true)}) cu order by a, c, b, d; open cu{i}; fetch next from cu{i} into @i, @s; while @@fetch_status = 0 and @k < 5 begin set @k += 1; {(One(2) ? $"if {Test([], true, 0)} set @n = isnull(@n, 0) + 1; " : "")}fetch next from cu{i} into @i, @s end; close cu{i}; deallocate cu{i}; ",
                9 => $"exec sp_executesql N'select @r = {Pick("count(*)", "max(a)", "sum(b)")} from dbo.{Pick("mw_0", "mw_1", "mw_2")} where a {Pick("=", "<>", ">")} @p', N'@p int, @r int output', @p = {Pick("@x", "@i", "2")}, @r = @i output; ",
                10 => $"declare @w{i} table (a int, b int, c varchar(200), d decimal(18, 4)); insert @w{i} {Columns(Select(true, []))}; if @@rowcount > 2 set @i = @@rowcount; select @s = max(c), @n = min(d) from @w{i} where {Test([$"[@w{i}]"], true, 0)}; ",
                11 => $"begin try {(One(2) ? "throw 50001, 'x', 1" : $"set @i = cast({Val([], true, 'c', 0)} as int)")}; end try begin catch select @i = error_number(), @s = left(error_message(), 20); end catch; ",
                0 => $"set @i = {Val([], true, 'i', 2)}; ", 1 => $"set @s = {Val([], true, 'c', 2)}; ", 2 => $"if {Test([], true, 1)} set @i = {Val([], true, 'i', 1)}; else set @n = {Val([], true, 'd', 1)}; ",
                3 => $"select @i = count(*), @n = sum(q.d) from {Source(["q"], [], true, false)} q where {Test(["q"], true, 1)}; ", 4 => $"select @i = isnull(@i, 0) + 1, @n = isnull(@n, 0) + isnull(q.d, 1) from {Source(["q"], [], true, false)} q where {Test(["q"], true, 1)}; ",
                5 => $"set @k = 0; while @k < {r.Next(1, 4)} begin set @k += 1; {(One(2) ? $"if {Test([], true, 0)} {Pick("break", "continue")}; " : "")}set @i = isnull(@i, 0) + {Val([], true, 'i', 1)} end; ",
                _ => $"begin try set @i = 1 / isnull({Val([], true, 'i', 1)}, 1) end try begin catch set @s = concat('caught ', error_number()) end catch; ",
            });
        return b.ToString().Replace("isnull(@i, 0) + 1, ", "isnull(@i, 0) + 1, ");
    }
    // A temp table or table variable the rest of the body reads.
    string Kept(string name, int odds)
    {
        if (!wide || !One(odds)) return "";
        var columns = $"(a int, b int, c varchar(200), d decimal(18, 4){Pick("", ", index ix (a)", ", id int identity primary key")}); "; var body = Columns(Select(true, []));
        local.Add(name); return $"{(name[0] == '#' ? $"create table {name}" : $"declare {name} table")} {columns}insert {name} (a, b, c, d) {body}; {(One(2) ? $"update {name} set b = {Val([], true, 'i', 1)} where {Test([$"{(name[0] == '#' ? name : "[@q]")}"], true, 0)}; " : "")}";
    }
    const string Locals = "declare @i int, @s varchar(200), @n decimal(18, 4), @k int; ";
    var modules = new List<string>();
    for (var m = 0; m < 9; m++)
    {
        bound = One(5); var with = bound ? " with schemabinding" : ""; string name, text; const string P = "@x int = 2, @y varchar(20) = 'one'"; Action add;
        switch (r.Next(9))
        {
            case 0 when wide && One(2):
                name = $"mw_v{m}"; var (anchor, step) = (Source([], [], false, false), Source([], [], false, false));
                text = $"create or alter view dbo.{name}{with} as with r as (select f.a, f.b, cast(f.c as varchar(200)) c, cast(f.d as decimal(18, 4)) d, 0 n from {anchor} f where f.a {Pick("= 0", "is null", "in (1, 2)")} union all select s.a, r.b, cast(concat(r.c, '/', s.c) as varchar(200)), cast(s.d as decimal(18, 4)), r.n + 1 from {step} s join r on s.b = r.a where r.n < {r.Next(1, 4)}) select r.a, r.b, r.c, r.d from r";
                add = () => rows.Add(name); break;
            case 0: case 1: name = $"mw_v{m}"; text = $"create or alter view dbo.{name}{with} as {Columns(Select(false, []))}"; add = () => rows.Add(name); break;
            case 2: case 3: name = $"mw_t{m}"; text = $"create or alter function dbo.{name}({P}) returns table{with} as return {Columns(Select(true, []))}"; add = () => tables.Add(name); break;
            case 4:
                name = $"mw_m{m}"; text = $"create or alter function dbo.{name}({P}) returns @r table (a int, b int, c varchar(200), d decimal(18, 4){Pick("", ", id int identity primary key", ", index ix (a)")}){with} as begin {Locals}{Kept("@q", 3)}{Steps(r.Next(3), false)}insert @r (a, b, c, d) {Columns(Select(true, []))}; ";
                text += r.Next(4) switch { 0 => $"update @r set b = {Val(["[@r]"], true, 'i', 1)} where {Test(["[@r]"], true, 0)}; ", 1 => $"delete @r where {Test(["[@r]"], true, 0)}; ", 2 => $"declare @t table (a int, b int, c varchar(200), d decimal(18, 4)); insert @t select a, b, c, d from @r; insert @r (a, b, c, d) select max(a), count(*), max(c), sum(d) from @t; ", _ => "" } + "return end";
                add = () => tables.Add(name); break;
            case 5: case 6: case 7:
                var t = "icd"[r.Next(3)]; name = $"mw_f{m}"; var options = Pick("", "", "", " with returns null on null input", " with inline = off"); if (bound) options = with;
                text = $"create or alter function dbo.{name}({P}) returns {(t == 'i' ? "int" : t == 'c' ? "varchar(200)" : "decimal(18, 4)")}{options} as begin ";
                text += r.Next(3) switch { 0 => $"return {Val([], true, t, 3)} end", 1 => $"return (select {(t == 'i' ? Pick("count(*)", "max(q.a)", "sum(q.b)") : t == 'c' ? "max(q.c)" : "sum(q.d)")} from {Source(["q"], [], true, false)} q where {Test(["q"], true, 1)}) end", _ => $"{Locals}{Steps(r.Next(1, 4), false)}{(One(3) ? $"if {Test([], true, 0)} return {Val([], true, t, 1)}; " : "")}return {(t == 'i' ? "@i" : t == 'c' ? "isnull(@s, cast(@i as varchar(20)))" : "@n")} end" };
                add = () => scalars.Add((name, t)); break;
            default:
                name = $"mw_p{m}"; text = $"create or alter procedure dbo.{name} {P}, @o int = null output as set nocount on; {Locals}{Kept(Pick("@q", "#q"), 2)}{Steps(r.Next(3), true)}" + r.Next(4) switch
                {
                    0 => $"{Select(true, [])}; ", 1 => $"create table #p (a int, b int, c varchar(200), d decimal(18, 4)); insert #p {Columns(Select(true, []))}; update #p set b = a where {Test(["#p"], true, 0)}; select * from #p; ",
                    2 => $"if {Test([], true, 1)} begin {Select(true, [])} end else {Select(true, [])}; ", _ => $"with w as ({Select(true, [])}) select w.b, count(*) n, max(w.c) c from w group by w.b; ",
                } + $"set @o = isnull(@i, {Val([], true, 'i', 1)}); return {r.Next(3)}"; add = () => procedures.Add(name); break;
        }
        text = text.Replace("[@r].", "").Replace("[@q].", ""); text = System.Text.RegularExpressions.Regex.Replace(text, @"\[(@w\d)\]\.", ""); local.Clear(); if (bound) text = text.Replace(", default)", ", 'one')");
        var (x, y) = (Act(real, text), Act(sim, text)); made++;
        if (x is null && y is null) { add(); modules.Add(text); continue; }
        unmade++; if (x == y) continue;
        Report($"CREATE real {x ?? "ok"}, here {y ?? "ok"}", $"[{seed}] {text}"); if (x is null || y is null) { Act(real, $"drop {(name[3] == 'v' ? "view" : name[3] == 'p' ? "procedure" : "function")} if exists dbo.{name}"); }
    }
    if (print) foreach (var m in modules) Console.WriteLine(m + "\ngo");
    bound = false;
    for (var q = 0; q < 14; q++)
    {
        string text;
        if (procedures.Count > 0 && One(4)) { var p = procedures[r.Next(procedures.Count)]; text = One(3) ? $"declare @rc int, @o int; exec @rc = dbo.{p} {Lit('i')}, {Pick("null", Lit('c'))}, @o output; select @rc, @o" : $"declare @o int; exec dbo.{p} @y = {Pick("default", Lit('c'))}, @o = @o output, @x = {Pick("default", "null", Lit('i'))}; select @o"; }
        else if (One(6)) text = $"declare @x int = {Lit('i')}, @y varchar(20) = {Lit('c')}; {Select(true, [])}";
        else if (wide && One(9)) text = $"begin tran; merge dbo.mw_0 z using (select a, max(b) b, max(c) c, sum(d) d from ({Select(false, [])}) x where a is not null group by a) y on y.a = z.a when matched{(One(2) ? " and " + Test(["y", "z"], false, 1) : "")} then update set b = {Val(["y", "z"], false, 'i', 1)}, d {Pick("=", "+=", "-=")} {Val(["y", "z"], false, 'd', 0)} when not matched{(One(3) ? " and " + Test(["y"], false, 1) : "")} then insert (a, b, c, d) values (y.a, {Val(["y"], false, 'i', 1)}, left(y.c, 20), y.d){(One(3) ? " when not matched by source and " + Test(["z"], false, 1) + " then delete" : "")} output $action, inserted.a, deleted.b, inserted.b, inserted.d; select * from dbo.mw_0; rollback";
        else if (One(7)) text = $"begin tran; {r.Next(3) switch { 0 => $"update z set b = {Val(["z"], false, 'i', 2)}, d = {Val(["z"], false, 'd', 1)} from dbo.mw_0 z where {Test(["z"], false, 1)}", 1 => $"delete z from dbo.mw_2 z where {Test(["z"], false, 1)}", _ => $"insert dbo.mw_2 select x.a, x.b, isnull(left(x.c, 20), 'n'), isnull(x.d, 0) from ({Select(false, [])}) x" }}; select @@rowcount; select * from dbo.mw_0; select * from dbo.mw_2; rollback";
        else text = Select(false, []);
        if (only >= 0 && q != only) continue;
        var before = clock.Elapsed.TotalMilliseconds; var x = Run(real, text); var middle = clock.Elapsed.TotalMilliseconds; var y = Run(sim, text); asked++; var took = clock.Elapsed.TotalMilliseconds - middle; realMs += middle - before; simMs += took; if (took > 200 && took > 4 * (middle - before)) slow.Add((took, middle - before, $"[{seed} q{q}] {text}"));
        if (print) Console.WriteLine($"{q}: {text}\nreal {x}\nsim  {y}");
        if (x == y) { same++; if (x[0] == '!') refused++; else if (x.Length == 0) empty++; continue; }
        Report(x[0] == '!' ? y[0] == '!' ? $"both raise, real {x[2..]}, here {y[2..]}" : "real raises " + x[2..] : y[0] == '!' ? "SIM RAISES " + y[2..] : "ROWS", $"[{seed} q{q}] {text}\n   real {x[..Math.Min(300, x.Length)]}\n   sim  {y[..Math.Min(300, y.Length)]}");
    }
}
foreach (var (g, l) in groups.OrderByDescending(p => p.Value.Count)) { Console.WriteLine($"{l.Count,5} {g}"); foreach (var e in l.OrderBy(x => x.Length).Take(show)) Console.WriteLine("  " + e[..Math.Min(e.Length, 1500)]); }
foreach (var (s, m, e) in slow.OrderByDescending(s => s.Sim).Take(show * 3)) Console.WriteLine($"SLOW here {s:0} ms, real {m:0} ms {e[..Math.Min(700, e.Length)]}");
Console.WriteLine($"seeds {seed - first}, modules {made} ({unmade} refused), asked {asked}, same {same} ({refused} refused by both), differ {asked - same}, real {realMs:0} ms, here {simMs:0} ms, {clock.Elapsed.TotalSeconds:0} s");
void Report(string group, string text) { if (!groups.TryGetValue(group, out var list)) groups[group] = list = []; list.Add(text); }
static string? Act(DbConnection c, string s) { try { using var k = c.CreateCommand(); k.CommandText = s; k.CommandTimeout = 10; k.ExecuteNonQuery(); return null; } catch (DbException e) { return Number(e); } catch (Exception e) { return e.GetType().Name + " " + e.Message[..Math.Min(60, e.Message.Length)]; } }
static string Number(DbException e) => (e is SqlException s ? s.Number : e.Data["HelpLink.EvtID"])?.ToString() ?? e.GetType().Name;
static string Run(DbConnection c, string text)
{
    var sets = new List<string>();
    try
    {
        using var k = c.CreateCommand(); k.CommandText = text; k.CommandTimeout = 8; using var d = k.ExecuteReader();
        do
        {
            var l = new List<string>();
            while (d.Read()) l.Add("(" + string.Join(",", Enumerable.Range(0, d.FieldCount).Select(i => d.IsDBNull(i) ? "-" : d.GetValue(i).ToString())) + ")");
            l.Sort(StringComparer.Ordinal); sets.Add(string.Concat(l));
        } while (d.NextResult());
        return string.Join(" ; ", sets) is { Length: > 0 } t ? t : " ";
    }
    catch (DbException e) { try { using var k = c.CreateCommand(); k.CommandText = "if @@trancount > 0 rollback"; k.ExecuteNonQuery(); } catch (DbException) { } return "! " + Number(e); }
    catch (Exception e) { if (Environment.GetEnvironmentVariable("STACK") == "1") Console.WriteLine(e.StackTrace); return "! " + e.GetType().Name + " " + e.Message[..Math.Min(400, e.Message.Length)]; }
}
