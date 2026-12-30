using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// An <c>IN</c> list's values, looked up rather than compared once some rows have
/// asked, answer as each comparison does. Every expectation was read off SQL
/// Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class InListProbeTests
{
    private static Simulation Seeded()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int primary key, i int, b bigint, s varchar(9), n nvarchar(9), c char(6), ci varchar(9) collate Latin1_General_CS_AS, d decimal(9, 1));
            insert t select value, nullif(value % 90, 7), value, nullif(cast(value % 90 as varchar(9)), '8'), cast(value % 95 as nvarchar(9)), cast(value % 50 as varchar(6)),
                iif(value % 2 = 0, 'ab', 'AB') + cast(value % 9 as varchar(3)), value % 60 + 0.5 from generate_series(1, 400)
            """);
        return sim;
    }

    [TestMethod]
    [DataRow("i in (1, 4, 7, 10, 13)", "20 3740")]
    [DataRow("i not in (1, 4, 7, 10, 13)", "375 75525")]
    [DataRow("i in (1, 4, 7, null)", "10 1825")]
    [DataRow("i not in (1, 4, 7, null)", "0 ")]
    [DataRow("i in (1, 4000000000, 7, 10)", "10 1855")]
    [DataRow("b in (1, 4, 7, 400)", "4 412")]
    [DataRow("i in ('1', '4', '10')", "15 2775")]
    [DataRow("i in (1, 4.0, '10', 13)", "20 3740")]
    [DataRow("s in ('1', '4', '8', '10   ')", "15 2775")]
    [DataRow("s not in ('1', '4', '8')", "385 77435")]
    [DataRow("s in ('1', N'4', '10')", "15 2775")]
    [DataRow("s in (1, 4, 10)", "15 2775")]
    [DataRow("n in ('1', '4', '94')", "14 2871")]
    [DataRow("n not in (N'1', N'4', N'94')", "386 77329")]
    [DataRow("c in ('1', '4 ', '10')", "24 4320")]
    [DataRow("ci in ('AB1', 'ab2', 'Ab3')", "46 9177")]
    [DataRow("s in ('1', '4' collate Latin1_General_BIN, '10')", "15 2775")]
    [DataRow("d in (1, 1.5, 2.5, 4.50)", "21 3829")]
    [DataRow("i in (@a, @b, @c, 13)", "20 3740")]
    [DataRow("i not in (@a, @b, @c, @null)", "0 ")]
    [DataRow("s in (@s, '4', '10')", "15 2775")]
    public void AList_AnswersAsItsComparisons(string condition, string expected) => AreEqual(expected, Seeded().ExecuteScalar(
        $"declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where {condition}"));

    [TestMethod]
    public void AVariable_IsReadAnewByEachStatement() => AreEqual("16 22 21 ", Seeded().ExecuteScalar(
        "declare @k int = 0, @r varchar(99) = ''; while @k < 3 begin set @r += concat((select count(*) from t where i in (@k * 40, 88, 89) or i in (@k, 87)), ' '); set @k += 1 end; select @r"));

    [TestMethod]
    public void AColumn_IsReadAnewByEachRow() => AreEqual("10 10 15 15 15", Seeded().ExecuteScalar(
        "select string_agg(cast(n as varchar(9)), ' ') within group (order by id) from (select a.id, (select count(*) from t b where b.i in (1, 2, a.i)) n from t a where a.id < 6) x"));

    /// <summary>A thousand strings beside 50,000 rows: 50 million comparisons, or a lookup a row.</summary>
    [TestMethod]
    [Timeout(60000)]
    public void AThousandParameters()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (s nvarchar(20)); insert t select concat(N'n', value % 5000) from generate_series(1, 50000)");
        using var connection = sim.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        for (var i = 0; i < 1000; i++)
        {
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value) = ($"@p{i}", string.Create(CultureInfo.InvariantCulture, $"n{i * 2}"));
            _ = command.Parameters.Add(parameter);
        }

        command.CommandText = $"select count(*) from t where s in ({string.Join(", ", Enumerable.Range(0, 1000).Select(static i => $"@p{i}"))})";
        AreEqual(10000, command.ExecuteScalar());
    }
}
