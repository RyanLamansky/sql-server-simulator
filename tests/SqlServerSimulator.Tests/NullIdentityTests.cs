using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A NULL is the same as any other to DISTINCT, a partition, a set operation
/// and a group, whether a CASE's arm wrote it or an expression of another type
/// came to it (probed 2026-12-29 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class NullIdentityTests
{
    private const string Seed = "create table t (id int not null primary key, n int, s varchar(10)); insert t values (1, 2, 'a'), (2, 1, 'b'), (3, null, 'c'); ";

    [TestMethod]
    [DataRow("select distinct case when id = 1 then null else nullif(s, s) end from t", "NULL")]
    [DataRow("select distinct iif(n = 1, null, nullif(s, 'a')) from t", "NULL;c")]
    [DataRow("select distinct top 5 case when id = 1 then null else nullif(s, s) end r from t order by r", "NULL")]
    [DataRow("select distinct case when id = 1 then null else cast(null as date) end, 1 from t", "NULL|1")]
    [DataRow("select id, count(*) over (partition by case when id = 1 then null else nullif(s, s) end) from t order by id", "1|3;2|3;3|3")]
    [DataRow("select r, row_number() over (partition by r order by id) from (select id, case when id = 1 then null else nullif(s, s) end r from t) x", "NULL|1;NULL|2;NULL|3")]
    [DataRow("select first_value(id) over (partition by iif(id = 1, null, nullif(s, s)) order by id) from t", "1;1;1")]
    [DataRow("select case when id = 1 then null else nullif(s, s) end from t union select null", "NULL")]
    [DataRow("select case when id = 1 then null else nullif(s, s) end, count(*) from t group by case when id = 1 then null else nullif(s, s) end", "NULL|3")]
    public void Nulls_OfWhateverType_AreTheSame(string sql, string expected)
    {
        using var reader = new Simulation().ExecuteReader(Seed + sql);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "NULL" : reader.GetValue(i).ToString())));
        AreEqual(expected, string.Join(';', rows));
    }
}
