using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A condition that reads one table keeps its other rows from a join's
/// conversions, wherever in the <c>WHERE</c> or the <c>ON</c> it is written and
/// whatever it costs. Every expectation was read off SQL Server 2025 on
/// 2026-12-30.
/// </summary>
[TestClass]
public sealed class JoinGuardTests
{
    private const string Setup = """
        create table t (id int primary key, s varchar(20), kind char(1), d varchar(20));
        insert t values (1, '1', 'n', '2024-01-02'), (2, 'x', 't', 'nope'), (3, '5', 'n', '2024-05-06'), (4, null, 't', null), (5, '1,5', 't', '20240101');
        create table n (k int primary key, v varchar(9), at date);
        insert n values (1, 'one', '2024-01-02'), (5, 'five', '2024-05-06'), (7, 'seven', null)
        """;

    private static string Rows(string query)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Setup);
        try
        {
            using var reader = sim.ExecuteReader(query);
            var rows = new List<string>();
            while (reader.Read())
                rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
            return string.Join(", ", rows);
        }
        catch (SimulatedSqlException refused)
        {
            return refused.Number.ToString(CultureInfo.InvariantCulture);
        }
    }

    [TestMethod]
    [DataRow("select t.id, n.v from t join n on n.k = cast(t.s as int) where isnumeric(t.s) = 1 and t.s not like '%,%' order by 1")]
    [DataRow("select t.id, n.v from t join n on n.k = t.s where t.s not like '%[^0-9]%' order by 1")]
    [DataRow("select t.id, n.v from t join n on n.k = t.s where t.kind + '' = 'n' order by 1")]
    [DataRow("select t.id, n.v from t join n on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1")]
    [DataRow("select t.id, n.v from t join n on n.k = cast(t.s as int) where t.kind in ('n', 'm') order by 1")]
    [DataRow("select t.id, n.v from t join n on n.k = cast(t.s as int) where t.kind = 'n' or t.id = 3 order by 1")]
    [DataRow("select t.id, n.v from t left join n on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1")]
    [DataRow("select t.id, n.v from n join t on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1")]
    [DataRow("select t.id, n.v from n right join t on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1")]
    [DataRow("select t.id, n.v from t, n where n.k = cast(t.s as int) and upper(t.kind) = 'N' order by 1")]
    [DataRow("select t.id, n.v from t join n on n.at = cast(t.d as date) where isdate(t.d) = 1 order by 1")]
    [DataRow("select t.id, n.v from n join t on n.k = cast(t.s as int) and upper(t.kind) = 'N' order by n.k")]
    [DataRow("select t.id, n.v from n join t on t.s = n.k and len(t.s) = 1 and t.s < 'a' order by 1, 2")]
    [DataRow("select t.id, n.v from n cross join t where t.s = n.k and len(t.s) = 1 and t.s < 'a' order by 1, 2")]
    [DataRow("select t.id, n.v from t join t a on a.id = t.id join n on n.k = cast(a.s as int) where upper(a.kind) = 'N' order by 1")]
    [DataRow("select t.id, n.v from n join t on n.k = t.s or n.v = t.s where upper(t.kind) = 'N' order by 1, 2")]
    public void AGuardedConversion_IsMadeOfTheRowsItLeaves(string query) => AreEqual("1 one, 3 five", Rows(query));

    [TestMethod]
    [DataRow("select t.id, n.v from n left join t on n.k = cast(t.s as int) and upper(t.kind) = 'N' order by n.k", "1 one, 3 five, ~ seven")]
    [DataRow("select n.k from n join t on n.k = 10 / (t.id - 2) where t.id % 2 = 1 order by 1", "")]
    [DataRow("select n.k, t.id from n join t on n.k > 10 / (t.id - 2) where t.id <> 2 order by 1, 2", "1 1, 5 1, 5 5, 7 1, 7 4, 7 5")]
    [DataRow("select count(*) from t join n on n.k = cast(t.s as int) where len(t.s) = 1 and t.s <> 'x'", "2")]
    [DataRow("select t.id, a.id from t join t a on cast(a.s as int) = cast(t.s as int) + 4 where upper(t.kind) = 'N' and upper(a.kind) = 'N' order by 1", "1 3")]
    [DataRow("update t set s = n.v from t join n on n.k = cast(t.s as int) where upper(t.kind) = 'N'; select id, s from t order by id", "1 one, 2 x, 3 five, 4 ~, 5 1,5")]
    [DataRow("delete t from n join t on n.k = cast(t.s as int) where upper(t.kind) = 'N'; select id from t order by id", "2, 4, 5")]
    public void AGuard_InEveryStatement(string query, string expected) => AreEqual(expected, Rows(query));

    /// <summary>The ON's conditions and the WHERE's are one filter's, the cheapest first and the ON's ahead of what costs the same.</summary>
    [TestMethod]
    [DataRow("select t.id from t join n on n.k = 1 and t.s < 'a' and len(t.s) = 1 where cast(t.s as int) > 0 order by 1", "1, 3")]
    [DataRow("select t.id from n join t on n.k = 1 and t.s < 'a' and len(t.s) = 1 where cast(t.s as int) > 0 order by 1", "1, 3")]
    [DataRow("select t.id from t join n on n.k = 1 and isnumeric(t.s) = 1 where cast(t.s as int) > 0 and t.id < 5 order by 1", "1, 3")]
    [DataRow("select t.id from t join n on n.k = 1 and t.id <> 2 where 100 / (t.id - 2) > 40 order by 1", "3, 4")]
    [DataRow("select t.id from t join n on n.k = 1 join n m on m.k = 5 and t.id <> 2 where 100 / (t.id - 2) > 40 order by 1", "3, 4")]
    [DataRow("select t.id from t join n on n.k = cast(t.s as int) join n m on m.k = 1 and upper(t.kind) = 'N' order by 1", "1, 3")]
    [DataRow("select t.id from t join n on n.k = 1 and cast(t.s as int) > 1 where isnumeric(t.s) = 1 order by 1", "245")]
    [DataRow("select t.id from t join n on n.k = 1 and exists (select 1 where t.kind = 'n') where cast(t.s as int) > 0 order by 1", "1, 3")]
    [DataRow("select t.id from n join t on n.k = 1 and t.kind = (select 'n') where cast(t.s as int) > 0 order by 1", "1, 3")]
    [DataRow("select t.id from n join t on n.k = 1 and 100 / (t.id - 2) > 0 join n m on m.k = 5 and exists (select 1 from n z where z.k = m.k) where upper(t.kind) = 'N' order by 1", "3")]
    public void AnOnsConditions_GuardTheWheres(string query, string expected) => AreEqual(expected, Rows(query));

    /// <summary>A condition no NULL answers makes an outer join keep fewer unmatched rows, and guards as an inner join's does; a function's isn't taken for one.</summary>
    [TestMethod]
    [DataRow("select n.k, t.id from n left join t on n.k = cast(t.s as int) where t.kind = 'n' order by 1", "1 1, 5 3")]
    [DataRow("select n.k, t.id from n left join t on n.k = cast(t.s as int) where t.id % 2 = 1 and t.id < 5 order by 1", "1 1, 5 3")]
    [DataRow("select n.k, t.id from n full join t on n.k = cast(t.s as int) where t.id % 2 = 1 and t.id < 5 order by 2", "1 1, 5 3")]
    [DataRow("select t.id, n.v from n left join t on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1", "245")]
    public void AnOuterJoin_WhoseNullsTheWhereRejects(string query, string expected) => AreEqual(expected, Rows(query));

    /// <summary>What outer joins return is the same whichever conditions go ahead of them, NULL tests and all.</summary>
    [TestMethod]
    [DataRow("select n.k, a.id from n full join (select id, try_cast(s as int) i, kind from t) a on n.k = a.i + 0 where a.id is null or n.k is null order by a.id, n.k", "7 ~, ~ 2, ~ 4, ~ 5")]
    [DataRow("select t.id, n.k from t left join n on n.k = try_cast(t.s as int) + 0 where n.k is null and t.id > 2 order by 1", "4 ~, 5 ~")]
    [DataRow("select t.id, n.k from t right join n on n.k = try_cast(t.s as int) + 0 where t.id is null or n.k = 1 order by n.k", "1 1, ~ 7")]
    public void AnUnmatchedRow_StaysWhereItIsAskedFor(string query, string expected) => AreEqual(expected, Rows(query));
}
