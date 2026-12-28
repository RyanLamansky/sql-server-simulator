using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlClient.DataClassification;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The classifications of the columns a result reads, as SqlClient's
/// <c>SqlDataReader.SensitivityClassification</c> gives them (captured
/// 2026-12-28 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class DataClassificationWireTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Schema = """
        create table t (id int, a varchar(10), b int, c varchar(10), d varchar(10), k as a + 'x');
        create table t2 (id int, x xml, j json);
        insert t values (1, 'a', 2, 'c', 'd'); insert t2 values (1, '<r>1</r>', '[1]');
        exec('create function i() returns table as return select a, id from t');
        add sensitivity classification to t.a, t.d with (label = 'L1', label_id = 'I1', information_type = 'T1', information_type_id = 'J1', rank = high);
        add sensitivity classification to t.b with (label = 'L1', label_id = 'I1', information_type = 'T2');
        add sensitivity classification to t.c with (rank = low);
        add sensitivity classification to t2.x, t2.j with (label = 'X');
        exec('create view v as select id, a, b * 2 as bb from t');
        exec('create procedure p as select a from t');
        exec('create function f(@i int) returns varchar(10) as begin return (select top 1 a from t) end');
        exec('create function m(@i int) returns @t table (a varchar(10)) as begin insert @t select a from t; return end');
        """;

    /// <summary>Each column's classifications as label/type/rank, <c>.</c> for a column with none, behind the highest rank.</summary>
    private static string Describe(SqlDataReader reader)
    {
        if (reader.SensitivityClassification is not { } given)
            return "none";
        HasCount(reader.VisibleFieldCount, given.ColumnSensitivities);
        static string Rank(SensitivityRank rank) => rank == SensitivityRank.NOT_DEFINED ? "-" : rank.ToString();
        static string One(SensitivityProperty property) => $"{property.Label?.Name ?? "-"}/{property.InformationType?.Name ?? "-"}/{Rank(property.SensitivityRank)}";
        return $"{Rank(given.SensitivityRank)}: " + string.Join(" | ", given.ColumnSensitivities.Select(static column =>
            column.SensitivityProperties.Count == 0 ? "." : string.Join(' ', column.SensitivityProperties.Select(One))));
    }

    [TestMethod]
    [DataRow("select id, a, b, c from t", "HIGH: . | L1/T1/HIGH | L1/T2/- | -/-/LOW")]
    [DataRow("select id from t where a = 'a' order by b", "none")]
    [DataRow("select a + c + a, concat(b, a), a + d from t", "HIGH: L1/T1/HIGH -/-/LOW | L1/T2/- L1/T1/HIGH | L1/T1/HIGH")]
    [DataRow("select k, len(c), cast(b as varchar(9)) from t", "HIGH: L1/T1/HIGH | -/-/LOW | L1/T2/-")]
    [DataRow("select count(*), count(a), max(b), sum(b) over (partition by a) from t group by a, b", "HIGH: . | L1/T1/HIGH | L1/T2/- | L1/T2/-")]
    [DataRow("select grouping(a), row_number() over (order by a) from t group by rollup (a)", "none")]
    [DataRow("select case when a = 'a' then 1 else 2 end, case a when 'a' then b end, iif(b = 1, c, 'x'), nullif('x', a), nullif(c, a) from t", "LOW: . | L1/T2/- | -/-/LOW | . | -/-/LOW")]
    [DataRow("select * from v", "HIGH: . | L1/T1/HIGH | L1/T2/-")]
    [DataRow("select * from i()", "HIGH: L1/T1/HIGH | .")]
    [DataRow("select * from m(1)", "none")]
    [DataRow("select m.a from t cross apply m(t.b) m", "-: L1/T2/-")]
    [DataRow("select dbo.f(1)", "HIGH: L1/T1/HIGH")]
    [DataRow("exec p", "HIGH: L1/T1/HIGH")]
    [DataRow("exec p with result sets ((q varchar(10)))", "HIGH: L1/T1/HIGH")]
    [DataRow("exec('select b from t')", "-: L1/T2/-")]
    [DataRow("select id from t union select b from t", "-: L1/T2/-")]
    [DataRow("select b from t intersect select id from t", "-: L1/T2/-")]
    [DataRow("select id from t except select b from t", "none")]
    [DataRow("with r as (select a as n, cast('q' as varchar(10)) as v, 0 as l from t union all select a, r.n, l + 1 from r cross join t where l < 2) select n, v, l from r", "HIGH: L1/T1/HIGH | . | .")]
    [DataRow("select v, n from (select a, c from t) p unpivot (v for n in (a, c)) u", "HIGH: L1/T1/HIGH -/-/LOW | L1/T1/HIGH -/-/LOW")]
    [DataRow("select * from (select id, a, b from t) p pivot (max(b) for a in ([q])) u", "-: . | L1/T2/-")]
    [DataRow("select x.value('/r[1]', 'int'), x.exist('/r'), json_value(j, '$[0]') from t2", "-: X/-/- | . | X/-/-")]
    [DataRow("select value from t cross apply string_split(a, ',')", "HIGH: L1/T1/HIGH")]
    [DataRow("select a, b from t for json path", "HIGH: L1/T1/HIGH L1/T2/-")]
    [DataRow("select (select a from t for xml raw)", "HIGH: L1/T1/HIGH")]
    [DataRow("update t set b = 3 output inserted.a, deleted.b, inserted.id", "HIGH: L1/T1/HIGH | L1/T2/- | .")]
    [DataRow("merge t2 using t on 1 = 0 when not matched then insert (id) values (t.id) output t.a, inserted.id;", "HIGH: L1/T1/HIGH | .")]
    [DataRow("declare c cursor for select a, id from t; open c; fetch c", "HIGH: L1/T1/HIGH | .")]
    [DataRow("declare @t table (a varchar(10)); insert @t select a from t; select a from @t", "none")]
    [DataRow("select a into #t from t; select a from #t", "none")]
    [DataRow("declare @a varchar(10) = (select a from t); select @a", "none")]
    [DataRow("set fmtonly on; select a from t; set fmtonly off", "HIGH: L1/T1/HIGH")]
    public async Task AResultSaysWhatItsColumnsRead(string sql, string expected)
    {
        var token = this.TestContext.CancellationToken;
        await using var listener = await new Simulation().ListenLocalAsync(0, token);
        await using var connection = await Wire.OpenAsync(listener, token);
        await using (var setup = new SqlCommand(Schema, connection))
            _ = await setup.ExecuteNonQueryAsync(token);
#pragma warning disable CA2100 // the row's own statement
        await using var command = new SqlCommand(sql, connection);
#pragma warning restore CA2100
        await using var reader = await command.ExecuteReaderAsync(token);
        AreEqual(expected, Describe(reader));
        while (await reader.ReadAsync(token))
        {
        }
        IsFalse(await reader.NextResultAsync(token));
    }

    /// <summary>Each of a batch's results has its own, a cached plan's follows the classification, and a prepared command's result has it.</summary>
    [TestMethod]
    public async Task EachResultHasItsOwn()
    {
        var token = this.TestContext.CancellationToken;
        await using var listener = await new Simulation().ListenLocalAsync(0, token);
        await using var connection = await Wire.OpenAsync(listener, token);
        async Task<string> RunAsync(SqlCommand command)
        {
            await using var reader = await command.ExecuteReaderAsync(token);
            var results = new List<string>();
            do
                results.Add(Describe(reader));
            while (await reader.NextResultAsync(token));
            return string.Join("; ", results);
        }
        await using (var setup = new SqlCommand("create table t (a int, b int); insert t values (1, 2)", connection))
            _ = await setup.ExecuteNonQueryAsync(token);
        await using var both = new SqlCommand("select a from t; select b from t; select a, b from t where a = @p", connection);
        both.Parameters.Add("@p", System.Data.SqlDbType.Int).Value = 1;
        await both.PrepareAsync(token);
        AreEqual("none; none; none", await RunAsync(both));
        await using (var add = new SqlCommand("add sensitivity classification to t.b with (label = 'L')", connection))
            _ = await add.ExecuteNonQueryAsync(token);
        AreEqual("none; -: L/-/-; -: . | L/-/-", await RunAsync(both));
        AreEqual("none; -: L/-/-; -: . | L/-/-", await RunAsync(both));
        await using (var drop = new SqlCommand("drop sensitivity classification from t.b", connection))
            _ = await drop.ExecuteNonQueryAsync(token);
        AreEqual("none; none; none", await RunAsync(both));
    }
}
