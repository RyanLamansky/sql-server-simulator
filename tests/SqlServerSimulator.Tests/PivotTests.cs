using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for the <c>PIVOT</c> / <c>UNPIVOT</c> table operators.
/// PIVOT desugars to grouped conditional aggregation (grouping key = every
/// inner column except the FOR column and the aggregate argument), each IN
/// value becoming <c>agg(CASE forCol WHEN value THEN argCol END)</c>; UNPIVOT
/// unfolds each row into one row per non-NULL IN column. Both attach as a
/// postfix to a FROM source and behave like a derived table downstream.
/// Behavior probed against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class PivotTests
{
    private static DbConnection SeededSales()
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand(
            "create table sales (Region varchar(10), Yr int, Amount decimal(10,2), Note varchar(20))").ExecuteNonQuery();
        _ = connection.CreateCommand(
            "insert sales values " +
            "('East', 2020, 100.00, 'a'), ('East', 2020, 50.00, 'a'), " +
            "('East', 2021, 200.00, 'b'), ('West', 2020, 10.00, 'a'), " +
            "('West', 2021, 20.00, 'b'), ('West', 2022, 5.00, 'c')").ExecuteNonQuery();
        return connection;
    }

    // === PIVOT ===

    [TestMethod]
    public void Pivot_DerivedTable_GroupsByRemainingColumn()
    {
        // Inner projection drops Note, so the grouping key is Region alone:
        // one row per region, each year folded into its own column.
        using var connection = SeededSales();
        const string pivot =
            "(select Region, Yr, Amount from sales) src " +
            "pivot (sum(Amount) for Yr in ([2020],[2021],[2022])) as p";
        AreEqual(2, connection.CreateCommand($"select count(*) from {pivot}").ExecuteScalar());
        AreEqual(150.00m, connection.CreateCommand($"select [2020] from {pivot} where Region = 'East'").ExecuteScalar());
        AreEqual(200.00m, connection.CreateCommand($"select [2021] from {pivot} where Region = 'East'").ExecuteScalar());
        AreEqual(5.00m, connection.CreateCommand($"select [2022] from {pivot} where Region = 'West'").ExecuteScalar());
    }

    [TestMethod]
    public void Pivot_StrayColumn_SplitsGroups()
    {
        // SELECT * over the bare table keeps Note, so (Region, Note) is the
        // implicit grouping key — East splits into the 'a' and 'b' groups.
        using var connection = SeededSales();
        AreEqual(5, connection.CreateCommand(
            "select count(*) from " +
            "(select Region, Note, Yr, Amount from sales) src " +
            "pivot (sum(Amount) for Yr in ([2020],[2021],[2022])) as p").ExecuteScalar());
    }

    [TestMethod]
    public void Pivot_EmptyGroup_SumIsNullCountIsZero()
    {
        using var connection = SeededSales();
        // East has no 2022 row for SUM → NULL...
        AreEqual(DBNull.Value, connection.CreateCommand(
            "select [2022] from (select Region, Yr, Amount from sales) src " +
            "pivot (sum(Amount) for Yr in ([2022])) as p where Region = 'East'").ExecuteScalar());
        // ...but COUNT over an empty group is 0, not NULL.
        AreEqual(0, connection.CreateCommand(
            "select [2022] from (select Region, Yr from sales) src " +
            "pivot (count(Yr) for Yr in ([2022])) as p where Region = 'East'").ExecuteScalar());
    }

    [TestMethod]
    public void Pivot_ValueNotInSource_ColumnOfNulls()
    {
        using var connection = SeededSales();
        AreEqual(DBNull.Value, connection.CreateCommand(
            "select [2099] from (select Region, Yr, Amount from sales) src " +
            "pivot (sum(Amount) for Yr in ([2099])) as p where Region = 'East'").ExecuteScalar());
    }

    [TestMethod]
    public void Pivot_StringForColumn()
    {
        using var connection = SeededSales();
        AreEqual(150.00m, connection.CreateCommand(
            "select [East] from (select Yr, Region, Amount from sales) src " +
            "pivot (sum(Amount) for Region in ([East],[West])) as p where Yr = 2020").ExecuteScalar());
    }

    [TestMethod]
    public void Pivot_AvgAggregate_WidensScale()
    {
        // AVG(decimal(10,2)) → decimal(38,6): East's 2020 avg of 100 and 50.
        using var connection = SeededSales();
        AreEqual(75.000000m, connection.CreateCommand(
            "select [2020] from (select Region, Yr, Amount from sales) src " +
            "pivot (avg(Amount) for Yr in ([2020])) as p where Region = 'East'").ExecuteScalar());
    }

    [TestMethod]
    public void Pivot_WhereAndOrderByApplyToOutput()
    {
        using var connection = SeededSales();
        using var reader = connection.CreateCommand(
            "select Region from (select Region, Yr, Amount from sales) src " +
            "pivot (sum(Amount) for Yr in ([2020],[2021])) as p " +
            "where [2020] > 50 order by [2020] desc").ExecuteReader();
        var regions = new List<string>();
        while (reader.Read()) regions.Add(reader.GetString(0));
        CollectionAssert.AreEqual(new[] { "East" }, regions);
    }

    [TestMethod]
    public void Pivot_ComputedForColumn_AdventureWorksShape()
    {
        // The shape of Sales.vSalesPersonSalesByFiscalYears: a derived table
        // projects YEAR(OrderDate) as the FOR column plus passthrough name
        // columns, pivoting SUM(SubTotal) across fiscal years.
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand(
            "create table orders (SalesPersonId int, FullName varchar(20), OrderDate date, SubTotal decimal(10,2))").ExecuteNonQuery();
        _ = connection.CreateCommand(
            "insert orders values " +
            "(1, 'Amy', '2002-03-01', 100.00), (1, 'Amy', '2002-09-01', 50.00), " +
            "(1, 'Amy', '2003-01-01', 200.00), (2, 'Bob', '2004-06-01', 7.00)").ExecuteNonQuery();
        const string pivot =
            "(select SalesPersonId, FullName, year(OrderDate) as FiscalYear, SubTotal from orders) soh " +
            "pivot (sum(SubTotal) for FiscalYear in ([2002],[2003],[2004])) as pvt";
        AreEqual(150.00m, connection.CreateCommand(
            $"select [2002] from {pivot} where SalesPersonId = 1").ExecuteScalar());
        AreEqual(7.00m, connection.CreateCommand(
            $"select [2004] from {pivot} where FullName = 'Bob'").ExecuteScalar());
        AreEqual(DBNull.Value, connection.CreateCommand(
            $"select [2003] from {pivot} where FullName = 'Bob'").ExecuteScalar());
        connection.Dispose();
    }

    // === PIVOT error paths ===

    [TestMethod]
    public void Pivot_CountStar_Rejected()
        => _ = new Simulation().AssertSqlError(
            "create table t (a int, b int); " +
            "select * from (select a, b from t) s pivot (count(*) for b in ([1])) p", 102);

    [TestMethod]
    public void Pivot_TwoAggregates_Rejected()
        => _ = new Simulation().AssertSqlError(
            "create table t (a int, b int, c int); " +
            "select * from (select a, b, c from t) s pivot (sum(c), count(c) for b in ([1])) p", 102);

    [TestMethod]
    public void Pivot_MissingAlias_Rejected()
        => _ = new Simulation().AssertSqlError(
            "create table t (a int, b int, c int); " +
            "select * from (select a, b, c from t) s pivot (sum(c) for b in ([1]))", 102);

    [TestMethod]
    public void Pivot_UnknownForColumn_Msg207()
        => _ = new Simulation().AssertSqlError(
            "create table t (a int, b int, c int); " +
            "select * from (select a, b, c from t) s pivot (sum(c) for nope in ([1])) p", 207);

    [TestMethod]
    public void Pivot_DuplicateInValue_Msg8156()
    {
        var ex = new Simulation().AssertSqlError(
            "create table t (a int, b int, c int); " +
            "select * from (select a, b, c from t) s pivot (sum(c) for b in ([1],[1])) p", 8156);
        Contains("was specified multiple times for 'p'", ex.Message);
    }

    // === UNPIVOT ===

    private static DbConnection SeededQuarters()
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand(
            "create table q (ProductId int, Q1 int, Q2 int, Q3 int, Q4 int)").ExecuteNonQuery();
        _ = connection.CreateCommand(
            "insert q values (1, 10, 20, null, 40), (2, null, null, null, null), (3, 5, 6, 7, 8)").ExecuteNonQuery();
        return connection;
    }

    [TestMethod]
    public void Unpivot_ExcludesNullsAndAllNullRows()
    {
        using var connection = SeededQuarters();
        using var reader = connection.CreateCommand(
            "select ProductId, Quarter, Sales from q " +
            "unpivot (Sales for Quarter in (Q1, Q2, Q3, Q4)) as u " +
            "order by ProductId, Quarter").ExecuteReader();
        var rows = new List<(int, string, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetString(1), reader.GetInt32(2)));
        // Product 2 is all-NULL (vanishes); Product 1 drops its Q3 NULL.
        CollectionAssert.AreEqual(
            new[]
            {
                (1, "Q1", 10), (1, "Q2", 20), (1, "Q4", 40),
                (3, "Q1", 5), (3, "Q2", 6), (3, "Q3", 7), (3, "Q4", 8),
            },
            rows);
    }

    [TestMethod]
    public void Unpivot_SelectStar_ValueThenNameColumn()
    {
        // SELECT * order: passthrough, then value column, then name column.
        using var connection = SeededQuarters();
        using var reader = connection.CreateCommand(
            "select * from q unpivot (Sales for Quarter in (Q1, Q2, Q3, Q4)) as u").ExecuteReader();
        AreEqual("ProductId", reader.GetName(0));
        AreEqual("Sales", reader.GetName(1));
        AreEqual("Quarter", reader.GetName(2));
    }

    /// <summary>
    /// An untyped NULL column has no type to share with a typed one, so it
    /// conflicts in the UNPIVOT list, reported at the later column; two
    /// untyped NULLs agree (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select * from (values (1, null, 3)) v (id, x, y) unpivot (val for col in (x, y)) u")]
    [DataRow("select * from (values (1, 3, null)) v (id, x, y) unpivot (val for col in (x, y)) u")]
    [DataRow("select * from (select 1 id, null x, 3 y) v unpivot (val for col in (x, y)) u")]
    public void Unpivot_UntypedNullBesideATypedColumn_RaisesMsg8167(string sql)
        => new Simulation().AssertSqlError(sql, 8167, "The type of column \"y\" conflicts with the type of other columns specified in the UNPIVOT list.");

    [TestMethod]
    [DataRow("select count(*) from (values (1, null, null)) v (id, x, y) unpivot (val for col in (x, y)) u", 0)]
    [DataRow("select count(*) from (select 1 id, cast(null as int) x, 3 y) v unpivot (val for col in (x, y)) u", 1)]
    public void Unpivot_UntypedNullsTogetherOrATypedNull_Unfold(string sql, int rows)
        => AreEqual(rows, new Simulation().ExecuteScalar(sql));

    /// <summary>Strings of one length and collation are of one type, whichever came from a number or a literal; numeric isn't decimal (probed 2026-12-28 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("cast(n as varchar(40)) as a, cast(s as varchar(40)) as b", "5,y")]
    [DataRow("cast(s as varchar(40)) as a, cast('l' as varchar(40)) as b", "y,l")]
    [DataRow("cast(n as decimal(9, 2)) as a, cast(n as numeric(9, 2)) as b", null)]
    [DataRow("cast(s as varchar(40)) as a, cast(s as varchar(40)) collate Latin1_General_BIN2 as b", null)]
    public void Unpivot_CastColumns(string columns, string? expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int, n int, s varchar(20)); insert t values (1, 5, 'y')");
        var sql = $"select string_agg(cast(v as varchar(40)), ',') within group (order by k) from (select id, {columns} from t) p unpivot (v for k in (a, b)) u";
        if (expected is null)
            _ = simulation.AssertSqlError(sql, 8167);
        else
            AreEqual(expected, simulation.ExecuteScalar(sql));
    }

    [TestMethod]
    public void Unpivot_TypeConflict_Msg8167()
    {
        var ex = new Simulation().AssertSqlError(
            "create table m (Id int, A bigint, B int); insert m values (1, 100, 2); " +
            "select Id, Col, Val from m unpivot (Val for Col in (A, B)) as u", 8167);
        Contains("conflicts with the type of other columns", ex.Message);
    }

    /// <summary>
    /// A column the UNPIVOT list names twice, in any spelling its name answers
    /// to, is Msg 277 naming the first, after the list's other refusals
    /// (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("a, a")]
    [DataRow("a, b, a")]
    [DataRow("a, A")]
    [DataRow("[a], a")]
    public void Unpivot_RepeatedColumn_Msg277(string list)
        => new Simulation().AssertSqlError(
            $"create table w (id int, a int, b int); select * from w unpivot (val for col in ({list})) u",
            277,
            "The column \"a\" is specified multiple times in the column list of the UNPIVOT operator.");

    [TestMethod]
    public void Unpivot_RepeatedColumn_ReportsAfterAMissingOne()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table w (id int, a int, b int)");
        var ex = Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery("select * from w unpivot (val for col in (a, nosuch, a)) u"));
        AreEqual("207 277", string.Join(" ", ex.Errors.Select(error => error.Number)));
    }

    [TestMethod]
    public void Unpivot_MissingAlias_Rejected()
        => _ = new Simulation().AssertSqlError(
            "create table q (ProductId int, Q1 int, Q2 int); " +
            "select * from q unpivot (Sales for Quarter in (Q1, Q2))", 102);

    [TestMethod]
    public void Unpivot_UnknownColumn_Msg207()
        => _ = new Simulation().AssertSqlError(
            "create table q (ProductId int, Q1 int, Q2 int); " +
            "select * from q unpivot (Sales for Quarter in (Q1, Nope)) as u", 207);

    /// <summary>
    /// An IN value that doesn't convert to the FOR column's type is Msg 8114
    /// naming <c>nvarchar</c>, then Msg 473 naming the value (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Pivot_InValueNotConvertible_RaisesMsg8114Then473()
    {
        using var connection = SeededSales();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "select * from (select Region, Yr, Amount from sales) s pivot (sum(Amount) for Yr in ([2020], [x])) p").ExecuteScalar());
        AreEqual("8114,473", string.Join(",", ex.Errors.Cast<SimulatedError>().Select(error => error.Number)));
        AreEqual("Error converting data type nvarchar to int.", ex.Errors[0].Message);
        AreEqual("The incorrect value \"x\" is supplied in the PIVOT operator.", ex.Errors[1].Message);
    }

    /// <summary>
    /// A rotated output column named after one the operator passes through is
    /// Msg 265 then Msg 8156 — for a PIVOT IN value and an UNPIVOT value column
    /// alike — and two IN values differing only in case or trailing spaces
    /// repeat one name (probed 2026-10-01 against SQL Server 2025). One the
    /// operator takes up is Msg 265 alone, and each has its own report (probed
    /// 2026-12-28).
    /// </summary>
    [TestMethod]
    [DataRow("select * from (select Region, Yr, Amount from sales) s pivot (sum(Amount) for Yr in ([2020], [Region])) p", "265,8156")]
    [DataRow("select * from (select Region, Yr, Amount from sales) s pivot (sum(Amount) for Yr in ([2020], [Amount])) p", "265")]
    [DataRow("select * from (select Region, Note, Amount from sales) s pivot (sum(Amount) for Note in ([a], [note], [region], [a])) p", "265,265,8156")]
    [DataRow("select * from (select Region, Yr, Amount from sales) s unpivot (Yr for Amount in (Yr)) u", "265,265,8156")]
    [DataRow("select * from (select Region, Yr, Amount from sales) s unpivot (Yr for n in (Yr)) u", "265")]
    [DataRow("select * from (select Region, Yr, Amount from sales) s unpivot (v for v in (Yr)) u", "8156")]
    [DataRow("select * from (select Region, Yr, Amount from sales) s unpivot (Region for Col in (Yr)) u", "265,8156")]
    [DataRow("select * from (select Region, Note, Amount from sales) s pivot (sum(Amount) for Note in ([a], [a ])) p", "8156")]
    [DataRow("select * from (select Region, Note, Amount from sales) s pivot (sum(Amount) for Note in ([a], [A])) p", "8156")]
    public void Pivot_OutputColumnCollisions(string sql, string numbers)
    {
        using var connection = SeededSales();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(sql).ExecuteScalar());
        AreEqual(numbers, string.Join(",", ex.Errors.Cast<SimulatedError>().Select(error => error.Number)));
    }

    /// <summary>
    /// CHECKSUM_AGG can't tell an empty cell from one whose values were NULL,
    /// so PIVOT refuses it with Msg 406; STRING_AGG's separator is the syntax
    /// error at its comma.
    /// </summary>
    [TestMethod]
    public void Pivot_AggregateRefusals()
    {
        using var connection = SeededSales();
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "select * from (select Region, Yr, Amount from sales) s pivot (checksum_agg(Amount) for Yr in ([2020])) p").ExecuteScalar());
        AreEqual(406, ex.Number);
        AreEqual("checksum_agg cannot be used in the PIVOT operator because it is not invariant to NULLs.", ex.Message);
        ex = Throws<SimulatedSqlException>(() => connection.CreateCommand(
            "select * from (select Region, Yr, Note from sales) s pivot (string_agg(Note, ',') for Yr in ([2020])) p").ExecuteScalar());
        AreEqual("Incorrect syntax near ','.", ex.Message);
    }

    /// <summary>
    /// A rotated source keeps its passthrough columns' nullability, and an
    /// UNPIVOT value column is NOT NULL when every column it folds is (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Rotation_KeepsPassthroughNullability()
    {
        const string seed = "create table rn (id int not null, k varchar(5) not null, a int not null, b int not null, c int null); insert rn values (1, 'x', 1, 2, 3); ";
        CollectionAssert.AreEqual(
            new[] { false, true },
            new Simulation().ColumnNullability(seed + "select * from (select id, k, a from rn) s pivot (sum(a) for k in ([x])) p"));
        CollectionAssert.AreEqual(
            new[] { false, false, true },
            new Simulation().ColumnNullability(seed + "select * from (select id, a, b from rn) s unpivot (v for col in (a, b)) u"));
        CollectionAssert.AreEqual(
            new[] { false, true, true },
            new Simulation().ColumnNullability(seed + "select * from (select id, a, c from rn) s unpivot (v for col in (a, c)) u"));
    }

    /// <summary>
    /// UNPIVOT's columns must match exactly: real refuses two lengths of one
    /// string type with Msg 8167 rather than widening (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Unpivot_DifferingLengths_RaiseMsg8167()
        => _ = new Simulation().AssertSqlError(
            "select * from (select 1 id, cast('a' as varchar(10)) a, cast('b' as varchar(5)) b) s unpivot (v for col in (a, b)) u", 8167);
}
