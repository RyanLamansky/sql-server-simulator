using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A <c>WHERE</c> guards what an <c>APPLY</c> after its columns opens, and
/// how <c>OPENJSON</c>'s <c>WITH</c> clause names and converts what it finds.
/// Every expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class OpenJsonFilterTests
{
    private const string Setup = """
        create table t (id int primary key, doc nvarchar(max), s varchar(50));
        insert t values (1, N'[1,"x",{"a":5},[2]]', '1,2,x'), (2, N'not json', 'a,b'), (3, N'{"a":{"b":7},"c":1}', '5,6'), (4, null, null);
        create table n (k int primary key, v varchar(9)); insert n values (1, 'one'), (5, 'five'), (7, 'seven')
        """;

    private static string Rows(string query)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Setup);
        using var reader = sim.ExecuteReader(query);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount).Select(i => Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        return string.Join(", ", rows);
    }

    [TestMethod]
    [DataRow("select t.id, o.[key] from t cross apply openjson(t.doc) o where isjson(t.doc) = 1 order by 1, 2", "1 0, 1 1, 1 2, 1 3, 3 a, 3 c")]
    [DataRow("select t.id, o.[key] from t outer apply openjson(t.doc) o where isjson(t.doc) = 1 order by 1, 2", "1 0, 1 1, 1 2, 1 3, 3 a, 3 c")]
    [DataRow("select t.id, count(*) from t cross apply openjson(t.doc) o where isjson(t.doc) = 1 group by t.id order by 1", "1 4, 3 2")]
    [DataRow("select t.id, i.value from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where t.id <> 2 and o.type > 3 order by 1, 2", "1 2, 1 5, 3 7")]
    [DataRow("select t.id, i.value from t cross apply openjson(t.doc) o outer apply openjson(o.value) i where t.id <> 2 and (o.type = 4 or o.type = 5) order by 1, 2", "1 2, 1 5, 3 7")]
    [DataRow("select t.id, n.v from t cross apply openjson(t.doc) o join n on n.k = o.value where t.id <> 2 and isnumeric(o.value) = 1 order by 1, 2", "1 one, 3 one")]
    [DataRow("select t.id, x.value from t cross apply string_split(t.s, ',') x join n on n.k = x.value where isnumeric(x.value) = 1 order by 1, 2", "1 1, 3 5")]
    [DataRow("with q as (select t.id, o.value, o.type from t cross apply openjson(t.doc) o where isjson(t.doc) = 1) select q.id, i.value from q cross apply openjson(q.value) i where q.type = 4 order by 1, 2", "1 2")]
    [DataRow("select n.k, o.[key] from t cross apply openjson(t.doc) o right join n on n.k = o.value where t.id is null and n.k > 1 or o.type = 2 and t.id <> 2 order by 1, 2", null)]
    public void AWhere_GuardsWhatIsOpened(string query, string? expected)
    {
        if (expected is null)
            _ = Throws<SimulatedSqlException>(() => Rows(query));
        else
            AreEqual(expected, Rows(query));
    }

    [TestMethod]
    public void AJoinedWrite_IsGuardedToo()
        => AreEqual("1 2, 2 a,b, 4 ", Rows("""
            update t set s = i.value from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where isjson(t.doc) = 1 and o.type = 4;
            delete t from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where isjson(t.doc) = 1 and o.type = 5 and i.value = '7';
            select id, s from t order by id
            """));

    /// <summary>A condition that isn't true keeps an outer join's own rows out just the same.</summary>
    [TestMethod]
    public void AFilterAheadOfAnApply_ChangesNoRow()
        => AreEqual("1 0 one, 1 1 , 1 2 , 1 3 , 3 a , 3 c one", Rows("select t.id, o.[key], n.v from t cross apply openjson(iif(isjson(t.doc) = 1, t.doc, null)) o left join n on try_cast(o.value as int) = n.k where t.id < 9 and o.type >= 0 order by 1, 2"));

    [TestMethod]
    [DataRow("""{"b\"c":5,"d\\e":6,"f/g":7,"h\/i":8}""", "[b\"c] int, [d\\e] int, [f/g] int, [h/i] int", "5 6  8")]
    [DataRow("""{"Gr\u00F6\u00DFe":5}""", "[Größe] int", "")]
    [DataRow("""{"Größe":5}""", "[Größe] int", "5")]
    public void AColumnsOwnName_IsLookedForEscaped(string document, string columns, string expected)
        => AreEqual(expected, Rows($"select * from openjson(N'{document}') with ({columns})"));

    [TestMethod]
    [DataRow("$", "int", "1.5", "")]
    [DataRow("$", "int", "1e3", "")]
    [DataRow("$", "int", "true", "")]
    [DataRow("$", "bit", "1.5", "")]
    [DataRow("$", "smallint", "99999.5", "")]
    [DataRow("$", "int", "12", "12")]
    [DataRow("$", "varchar(5)", "123456", "*")]
    [DataRow("$", "varchar(5)", "\"123456\"", "12345")]
    [DataRow("$", "varchar(3)", "536870911", "*")]
    [DataRow("$", "varchar(3)", "536870912", "8115")]
    [DataRow("$", "varchar(3)", "-1000000000", "8115")]
    [DataRow("$", "decimal(9,2)", "1e3", "1000.00")]
    [DataRow("$", "int", "3000000000.5", "8115")]
    [DataRow("$", "int", "3000000000", "8115")]
    [DataRow("$", "tinyint", "300", "220")]
    [DataRow("$", "nvarchar(5)", "123456", "8115")]
    [DataRow("$", "varchar(5)", "1234.56", "8115")]
    [DataRow("$[0]", "int", "[1.5]", "245")]
    [DataRow("$[0]", "varbinary(8)", "[1]", "13665")]
    [DataRow("$[0]", "varchar(5)", "[1234.56]", "8115")]
    public void ANativeNumber_StaysANumber(string path, string type, string value, string expected)
    {
        string read;
        try
        {
            read = Rows($"select x from openjson(cast(N'[{value}]' as json)) with (x {type} '{path}')");
        }
        catch (SimulatedSqlException refused)
        {
            read = refused.Number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        AreEqual(expected, read);
    }

    [TestMethod]
    [DataRow("\"AQID\"", "0x41514944")]
    [DataRow("\"ż\"", "0xC5BC")]
    [DataRow("300", "0x333030")]
    [DataRow("true", "0x74727565")]
    public void ANativeElement_IsABinarysBytes(string value, string expected)
        => AreEqual(expected, Rows($"select convert(varchar(40), x, 1) from openjson(cast(N'[{value}]' as json)) with (x varbinary(8) '$')"));

    [TestMethod]
    public void AStrictRootOverAnObject_IsAMiss()
        => AreEqual(13608, Throws<SimulatedSqlException>(() => Rows("""select * from openjson(N'{"b":1}') with (c int 'strict $')""")).Number);
}
