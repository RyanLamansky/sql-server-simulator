using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Under <c>SET ANSI_NULLS OFF</c> the equality of an <c>IN</c>, of a
/// quantified comparison and of a simple <c>CASE</c> takes a NULL for a value
/// whatever it compares, where a plain <c>=</c> does so beside a written NULL or
/// a variable alone. Every expectation was read off SQL Server 2025 on
/// 2026-12-30.
/// </summary>
[TestClass]
public sealed class AnsiNullsOffComparisonTests
{
    private static string Ids(string condition, bool ansiNulls = false, bool indexed = false)
    {
        var sim = new Simulation();
        using var connection = sim.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            create table t (id int primary key, k int, s varchar(9)); insert t values (1, 1, 'a'), (2, null, null), (3, 3, 'c'), (4, 9, 'a');
            create table u (id int primary key, v int not null, w int); insert u values (1, 1, 1), (2, 2, null), (3, 9, 9);
            {(indexed ? "create index ix on t (k)" : "")}
            """;
        _ = command.ExecuteNonQuery();
        command.CommandText = ansiNulls ? "set ansi_nulls on" : "set ansi_nulls off";
        _ = command.ExecuteNonQuery();
        command.CommandText = $"declare @n int, @one int = 1; select id from t where {condition} order by id";
        using var reader = command.ExecuteReader();
        var ids = new List<string>();
        while (reader.Read())
            ids.Add(reader.GetInt32(0).ToString(CultureInfo.InvariantCulture));
        return string.Join(' ', ids);
    }

    [TestMethod]
    [DataRow("id not in (k)", "2 4")]
    [DataRow("id not in (k, 9)", "2 4")]
    [DataRow("k in (k)", "1 2 3 4")]
    [DataRow("k in (1, 3)", "1 3")]
    [DataRow("k in (1, null)", "1 2")]
    [DataRow("k in (null + 1)", "2")]
    [DataRow("k not in (1, 3)", "2 4")]
    [DataRow("not k in (1, 3)", "2 4")]
    [DataRow("k not in (1, null)", "3 4")]
    [DataRow("k not in (cast(null as int), 1)", "3 4")]
    [DataRow("abs(k) not in (1, 3)", "2 4")]
    [DataRow("s not in ('a')", "2 3")]
    [DataRow("k in (@n, 1)", "1 2")]
    [DataRow("k not in (@one)", "2 3 4")]
    [DataRow("k <> 1", "3 4")]
    [DataRow("id <> k", "4")]
    [DataRow("k = k", "1 3 4")]
    [DataRow("k = null", "2")]
    [DataRow("k <> @n", "1 3 4")]
    public void AList(string condition, string expected)
    {
        AreEqual(expected, Ids(condition));
        AreEqual(expected, Ids(condition, indexed: true));
    }

    [TestMethod]
    [DataRow("k in (select w from u)", "1 2 4")]
    [DataRow("k not in (select w from u)", "3")]
    [DataRow("k not in (select v from u)", "2 3")]
    [DataRow("id not in (select w from u where w is null)", "1 2 3 4")]
    [DataRow("k in (select w from u where w is null)", "2")]
    [DataRow("k in (select w from u where u.id = t.id)", "1 2")]
    [DataRow("k not in (select w from u where u.id = t.id)", "3 4")]
    [DataRow("k not in (select w from u where 1 = 0)", "1 2 3 4")]
    [DataRow("@n in (select w from u)", "1 2 3 4")]
    [DataRow("@n in (select v from u)", "")]
    [DataRow("k = any (select w from u)", "1 2 4")]
    [DataRow("k <> any (select w from u)", "1 2 3 4")]
    [DataRow("k = all (select w from u where w is null)", "2")]
    [DataRow("k <> all (select w from u)", "3")]
    [DataRow("k > all (select w from u)", "")]
    [DataRow("k = (select w from u where id = 2)", "")]
    public void ASubquery(string condition, string expected)
    {
        AreEqual(expected, Ids(condition));
        AreEqual(expected, Ids(condition, indexed: true));
    }

    [TestMethod]
    [DataRow("case k when null then 1 else 0 end = 1", "2")]
    [DataRow("case s when s then 1 else 0 end = 1", "1 2 3 4")]
    [DataRow("case @n when null then 1 else 0 end = 1", "1 2 3 4")]
    [DataRow("case @n when 1 then 1 else 0 end = 1", "")]
    [DataRow("case when k not in (1) then 1 else 0 end = 1", "2 3 4")]
    public void ACase(string condition, string expected) => AreEqual(expected, Ids(condition));

    [TestMethod]
    [DataRow("id not in (k, 9)", "4")]
    [DataRow("k in (1, null)", "1")]
    [DataRow("k not in (1, 3)", "4")]
    [DataRow("k not in (select w from u)", "")]
    [DataRow("k <> all (select w from u)", "")]
    [DataRow("case k when null then 1 else 0 end = 1", "")]
    public void AnsiNullsOn_IsUnknown(string condition, string expected) => AreEqual(expected, Ids(condition, ansiNulls: true).Replace("  ", " ", StringComparison.Ordinal));
}
