using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>+=</c> and the other compound operators in a MERGE's SET list, over a
/// column and over a variable. Every expectation was read off SQL Server 2025 on
/// 2026-12-30.
/// </summary>
[TestClass]
public sealed class MergeCompoundAssignmentTests
{
    private const string Setup = "create table t (a int primary key, b int, c varchar(20), d decimal(9, 2)); insert t values (1, 2, 'x', 1), (2, 1, 'y', 2)";

    private const string Merge = "declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update ";

    [TestMethod]
    [DataRow("set b += u.v", "1,7,x,1.00 / 2,7,y,2.00 / 7,100,")]
    [DataRow("set b += 1, d -= u.v", "1,3,x,-4.00 / 2,2,y,-4.00 / 7,100,")]
    [DataRow("set t.b *= u.v", "1,10,x,1.00 / 2,6,y,2.00 / 7,100,")]
    [DataRow("set b /= 2, d %= 2", "1,1,x,1.00 / 2,0,y,0.00 / 7,100,")]
    [DataRow("set b |= 4", "1,6,x,1.00 / 2,5,y,2.00 / 7,100,")]
    [DataRow("set b &= 1", "1,0,x,1.00 / 2,1,y,2.00 / 7,100,")]
    [DataRow("set b ^= 1", "1,3,x,1.00 / 2,0,y,2.00 / 7,100,")]
    [DataRow("set c += '!'", "1,2,x!,1.00 / 2,1,y!,2.00 / 7,100,")]
    [DataRow("set a += 0", "1,2,x,1.00 / 2,1,y,2.00 / 7,100,")]
    [DataRow("set b += b, d += b", "1,4,x,3.00 / 2,2,y,3.00 / 7,100,")]
    [DataRow("set d += u.v * 1.5", "1,2,x,8.50 / 2,1,y,11.00 / 7,100,")]
    [DataRow("set b += '5'", "1,7,x,1.00 / 2,6,y,2.00 / 7,100,")]
    [DataRow("set b += null", "1,~,x,1.00 / 2,~,y,2.00 / 7,100,")]
    [DataRow("set @r = @r + b, b += @r", "1,11,x,1.00 / 2,11,y,2.00 / 10,100,")]
    [DataRow("set @r += u.v, @r2 -= u.v", "1,2,x,1.00 / 2,1,y,2.00 / 18,89,")]
    [DataRow("set @r += (select max(a) from t)", "1,2,x,1.00 / 2,1,y,2.00 / 11,100,")]
    [DataRow("set @s += t.c", "1,2,x,1.00 / 2,1,y,2.00 / 7,100,xy")]
    public void Applies(string set, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Setup);
        using var reader = sim.ExecuteReader($"{Merge}{set}; select a, b, c, d from t; select @r, @r2, @s");
        var rows = new List<string>();
        do
        {
            while (reader.Read())
                rows.Add(string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "~" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))));
        } while (reader.NextResult());
        AreEqual(expected, string.Join(" / ", rows));
    }

    [TestMethod]
    [DataRow("set b += default", 10708)]
    [DataRow("set b += u.v, b = 1", 264)]
    [DataRow("set u.b += 1", 4104)]
    [DataRow("set b + = 1", 102)]
    [DataRow("set @r += 1, @R = 2", 264)]
    [DataRow("set @r += b = 5", 10723)]
    public void IsRefused(string set, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Setup);
        _ = sim.AssertSqlError($"{Merge}{set};", number);
    }
}
