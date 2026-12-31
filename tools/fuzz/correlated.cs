#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// correlated.cs <first seed> <count> [show]: subqueries fed by the outer row's own columns (OPENJSON, STRING_SPLIT, VALUES, nodes(), functions, tables) in IN, ANY, ALL, EXISTS and as values,
// in every clause, over tables of 5, 40 and 400 rows, on real and here. What goes wrong only past some number of rows shows here and nowhere else in this folder.
using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var (first, count, show) = (int.Parse(args[0]), int.Parse(args[1]), args.Length > 2 ? int.Parse(args[2]) : 5);
(string Body, string Value, bool Text)[] sources =
[
    ("openjson(t.js) with (value int '$')", "value", false), ("openjson(t.js)", "cast(value as int)", false), ("string_split(t.cs, ',')", "value", true), ("string_split(t.cs, ',') q where q.value <> ''", "q.value", true),
    ("(values (t.a), (t.b)) d(v)", "d.v", false), ("(select t.a v union all select t.b) d", "d.v", false), ("generate_series(t.a, t.b)", "value", false), ("(select u.v from u where u.k = t.a) d", "d.v", false),
    ("u where u.k = t.a", "u.v", false), ("u where u.k < t.a", "u.v", false), ("u where u.k = t.a and u.v > t.b", "u.v", false), ("u join t w on w.id = u.k where w.a = t.a", "u.v", false),
    ("u", "u.v", false), ("u where u.v is not null", "u.v", false), ("(select top 2 u.v from u where u.k = t.a order by u.v) d", "d.v", false), ("t.x.nodes('/r/i') n(c)", "n.c.value('.', 'int')", false),
    ("u cross apply (select u.v + t.b v) d where u.k = t.a", "d.v", false), ("dbo.inline_of(t.a) d", "d.v", false), ("dbo.table_of(t.a) d", "d.v", false),
];
using var real = new SqlConnection(Reference.Database());
using var here = new Simulation().CreateDbConnection();
real.Open();
here.Open();
var (asked, differ) = (0, 0);
foreach (var rows in new[] { 5, 40, 400 })
{
    foreach (var sql in Setup(rows))
        _ = (Ask(real, sql), Ask(here, sql));
    for (var seed = first; seed < first + count; seed++)
    {
        var sql = Statement(new Random(seed));
        var (theirs, ours) = (Ask(real, sql), Ask(here, sql));
        asked++;
        if (theirs == ours)
            continue;
        if (differ++ < show)
            Console.WriteLine($"{rows} rows, seed {seed}: {sql}\n   real {theirs}\n   here {ours}");
    }
}
foreach (var sql in Setup(0)[..1])
    _ = Ask(real, sql);
Console.WriteLine($"asked {asked}, differ {differ}");

static string[] Setup(int rows) =>
[
    "drop function if exists inline_of, table_of; drop table if exists t, u",
    "create table u (id int identity primary key, k int, v int); insert u (k, v) select value % 9, nullif(value % 7, 6) from generate_series(1, 60); create index ui on u (k)",
    $"create table t (id int primary key, a int, b int, js nvarchar(max), cs varchar(60), x xml); insert t select value, value % 5, value % 8, concat('[', value % 5, ',', value % 7, ']'), concat(value % 5, ',', value % 7), concat('<r><i>', value % 5, '</i><i>', value % 7, '</i></r>') from generate_series(1, {rows})",
    "create function inline_of (@p int) returns table as return select u.v from dbo.u where u.k = @p",
    "create function table_of (@p int) returns @r table (v int) as begin insert @r select u.v from dbo.u where u.k = @p; return end",
];

static string Ask(DbConnection connection, string sql)
{
    using var command = connection.CreateCommand();
    command.CommandText = sql;
    command.CommandTimeout = 20;
    var said = new List<string>();
    try
    {
        using var reader = command.ExecuteReader();
        do
        {
            while (reader.Read())
                said.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : reader.GetValue(i))));
        } while (reader.NextResult());
    }
    catch (DbException refused)
    {
        said.Add($"Msg {refused.Data["HelpLink.EvtID"] ?? (refused as SqlException)?.Number}");
    }
    return string.Join(" ; ", said);
}

string Predicate(Random random)
{
    string Of(params string[] any) => any[random.Next(any.Length)];
    var (body, value, text) = sources[random.Next(sources.Length)];
    var sought = text ? Of("'3'", "cast(t.b as varchar)", "'4'") : Of("3", "t.b", "4", "t.a + 1");
    return random.Next(9) switch
    {
        0 => $"{sought} in (select {value} from {body})",
        1 => $"{sought} not in (select {value} from {body})",
        2 => $"{sought} {Of("=", "<", ">=")} any (select {value} from {body})",
        3 => $"{sought} {Of("<>", "<", ">=")} all (select {value} from {body})",
        4 or 5 => $"{Of("", "not ")}exists (select 1 from {body}{(body.Contains(" where ") ? " and" : " where")} {value} = {sought})",
        6 => $"(select count(*) from {body}) {Of("=", ">")} {random.Next(4)}",
        7 => $"(select {Of("max", "min")}({value}) from {body}) = {sought}",
        _ => $"isnull((select top 1 {value} from {body} order by 1), {(text ? "''" : "-1")}) = {sought}",
    };
}

string Statement(Random random) => random.Next(10) switch
{
    < 4 => $"select count(*), sum(t.id) from t where {Predicate(random)}",
    4 => $"select count(*), sum(t.id) from t where {Predicate(random)} {(random.Next(2) == 0 ? "and" : "or")} {Predicate(random)}",
    5 => $"select count(*), sum(t.id) from t join t o on o.id = t.id + 1 where {Predicate(random)} and o.a > 1",
    6 => $"select sum(case when {Predicate(random)} then t.id else 0 end) from t",
    7 => $"begin tran; update t set a = a + 1 where {Predicate(random)}; select @@rowcount, sum(a) from t; rollback",
    8 => $"begin tran; delete t where {Predicate(random)}; select @@rowcount, sum(id) from t; rollback",
    _ => $"select t.a, count(*) from t where {Predicate(random)} group by t.a having count(*) > 1 order by t.a",
};
