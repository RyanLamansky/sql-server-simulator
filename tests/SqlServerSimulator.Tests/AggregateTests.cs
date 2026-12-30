using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for SQL aggregate functions: COUNT/COUNT_BIG/SUM/AVG/MAX/MIN,
/// the statistical family (STDEV, STDEVP, VAR, VARP), STRING_AGG, CHECKSUM_AGG,
/// APPROX_COUNT_DISTINCT — both standalone and with GROUP BY / HAVING.
/// </summary>
[TestClass]
public sealed class AggregateTests
{
    private static DbConnection Seeded(string schema, string values)
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand($"create table t ({schema})").ExecuteNonQuery();
        if (!string.IsNullOrEmpty(values))
            _ = connection.CreateCommand($"insert t values {values}").ExecuteNonQuery();
        return connection;
    }

    [TestMethod]
    public void Count_Star_CountsRowsIncludingNullColumns()
    {
        using var connection = Seeded("a int", "(1), (2), (null), (3)");
        AreEqual(4, connection.CreateCommand("select count(*) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Count_Column_SkipsNulls()
    {
        using var connection = Seeded("a int", "(1), (2), (null), (3)");
        AreEqual(3, connection.CreateCommand("select count(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Count_Distinct_DedupsAndSkipsNulls()
    {
        using var connection = Seeded("a int", "(1), (2), (1), (null), (2)");
        AreEqual(2, connection.CreateCommand("select count(distinct a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Count_AllQualifier_IsDefaultNoDedup()
    {
        // ALL is the grammar's explicit spelling of the default; DacFx's
        // permission probe reads COUNT(ALL [p].[state]).
        using var connection = Seeded("a int", "(1), (2), (1), (null), (2)");
        AreEqual(4, connection.CreateCommand("select count(all a) from t").ExecuteScalar());
        AreEqual(6, connection.CreateCommand("select sum(all a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Count_EmptyInput_ReturnsZero()
    {
        // Only aggregate that doesn't return NULL on empty input.
        using var connection = Seeded("a int", "");
        AreEqual(0, connection.CreateCommand("select count(*) from t").ExecuteScalar());
    }

    [TestMethod]
    public void CountBig_StarAlias_ReturnsBigInt()
    {
        using var connection = Seeded("a int", "(1), (2), (3)");
        AreEqual(3L, connection.CreateCommand("select count_big(*) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Sum_Int_TracksTotalSkippingNulls()
    {
        using var connection = Seeded("a int", "(10), (20), (null), (30)");
        AreEqual(60, connection.CreateCommand("select sum(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Sum_Decimal_PreservesScale()
    {
        using var connection = Seeded("p decimal(10, 2)", "(1.50), (2.50), (3.00)");
        AreEqual(7.00m, connection.CreateCommand("select sum(p) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Sum_EmptyInput_ReturnsNull()
    {
        using var connection = Seeded("a int", "");
        AreEqual(DBNull.Value, connection.CreateCommand("select sum(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Sum_AllNullInput_ReturnsNull()
    {
        using var connection = Seeded("a int", "(null), (null)");
        AreEqual(DBNull.Value, connection.CreateCommand("select sum(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Sum_IntOverflow_RaisesMsg8115()
    {
        using var connection = Seeded("a int", "(2147483647), (1)");
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("select sum(a) from t").ExecuteScalar());
        AreEqual(8115, ex.Number);
    }

    [TestMethod]
    public void Sum_Float_AccumulatesViaDouble()
    {
        using var connection = Seeded("a float", "(1.5), (2.25), (0.25)");
        AreEqual(4.0, connection.CreateCommand("select sum(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Sum_Real_AccumulatesAndReportsAsFloat()
    {
        // SUM widens real to float — probe-confirmed against SQL Server 2025
        // (MIN / MAX keep real; see RealTypePromotionTests).
        using var connection = Seeded("a real", "(1.5), (2.25), (0.25)");
        AreEqual(4.0, connection.CreateCommand("select sum(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Avg_Int_TruncatesByIntegerDivision()
    {
        using var connection = Seeded("a int", "(1), (2), (2)");
        AreEqual(1, connection.CreateCommand("select avg(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Avg_Decimal_WidensToDecimal38_6()
    {
        using var connection = Seeded("p decimal(10, 2)", "(1.50), (2.50), (3.00)");
        AreEqual(2.333333m, connection.CreateCommand("select avg(p) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Max_OnInt()
    {
        using var connection = Seeded("a int", "(10), (5), (20), (null)");
        AreEqual(20, connection.CreateCommand("select max(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Min_OnInt()
    {
        using var connection = Seeded("a int", "(10), (5), (20), (null)");
        AreEqual(5, connection.CreateCommand("select min(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void MaxMin_OnString_ByCollationOrder()
    {
        using var connection = Seeded("s nvarchar(20)", "('alpha'), ('gamma'), ('beta')");
        AreEqual("gamma", connection.CreateCommand("select max(s) from t").ExecuteScalar());
        AreEqual("alpha", connection.CreateCommand("select min(s) from t").ExecuteScalar());
    }

    [TestMethod]
    public void MaxMin_EmptyInput_ReturnsNull()
    {
        using var connection = Seeded("a int", "");
        AreEqual(DBNull.Value, connection.CreateCommand("select max(a) from t").ExecuteScalar());
        AreEqual(DBNull.Value, connection.CreateCommand("select min(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Max_OnText_RaisesMsg8117()
    {
        using var connection = Seeded("t text", "('x')");
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("select max(t) from t").ExecuteScalar());
        AreEqual(8117, ex.Number);
    }

    [TestMethod]
    public void Stdev_SingleRow_ReturnsNull()
    {
        // Sample stddev needs n > 1.
        using var connection = Seeded("a int", "(5)");
        AreEqual(DBNull.Value, connection.CreateCommand("select stdev(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void StdevP_SingleRow_ReturnsZero()
    {
        using var connection = Seeded("a int", "(5)");
        AreEqual(0d, connection.CreateCommand("select stdevp(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void Var_VarP_OverIntegerColumn()
    {
        // 10, 20, 30: mean=20, sample var = ((10-20)² + 0 + (30-20)²) / 2 = 100. Population var = 200/3 ≈ 66.67.
        using var connection = Seeded("a int", "(10), (20), (30)");
        AreEqual(100d, connection.CreateCommand("select var(a) from t").ExecuteScalar());
        var pop = (double)connection.CreateCommand("select varp(a) from t").ExecuteScalar()!;
        IsLessThan(1e-5, Math.Abs(pop - 66.6666666));
    }

    /// <summary>
    /// The statistical family's moments combine as real's do —
    /// <c>(Σx² − (Σx)² / n) / divisor</c> — which is visible in the last bit:
    /// over 1, 2, 3, -1, 5, 7 real's sample variance is 8.166666666666668 where
    /// <c>Σx² − n·mean²</c> gives 8.166666666666666 (probed 2026-10-01 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("var", 8.166666666666668)]
    [DataRow("varp", 6.805555555555556)]
    [DataRow("stdev", 2.8577380332470415)]
    [DataRow("stdevp", 2.608745973749755)]
    public void Statistical_MomentsMatchRealsLastBit(string function, double expected)
    {
        using var connection = Seeded("a smallint", "(1), (2), (3), (-1), (5), (7), (null)");
        AreEqual(expected, connection.CreateCommand($"select {function}(a) from t").ExecuteScalar());
    }

    /// <summary>
    /// <c>DISTINCT</c> folds each value once before the moments accumulate,
    /// where it used to be ignored (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("var", 109.30000000000001)]
    [DataRow("varp", 87.44000000000001)]
    [DataRow("stdev", 10.454664030948102)]
    [DataRow("stdevp", 9.350935782048769)]
    public void Statistical_Distinct_FoldsDuplicates(string function, double expected)
    {
        using var connection = Seeded("a int", "(10), (20), (null), (30), (30), (5), (7)");
        AreEqual(expected, connection.CreateCommand($"select {function}(distinct a) from t").ExecuteScalar());
    }

    /// <summary>
    /// A zero variance computed in floating point can land a hair below zero;
    /// real answers 0 there, and its small positive residues stand.
    /// </summary>
    [TestMethod]
    public void Statistical_EqualValues_ClampAtZero()
    {
        using var connection = Seeded("a float", "(0.1), (0.1), (0.1)");
        AreEqual(0d, connection.CreateCommand("select var(a) from t").ExecuteScalar());
        AreEqual(0d, connection.CreateCommand("select stdev(a) from t").ExecuteScalar());
    }

    /// <summary>
    /// A select-list refusal names a <c>numeric</c> column's type as declared
    /// (probed 2026-10-01 against SQL Server 2025), where it read
    /// <c>decimal</c>.
    /// </summary>
    [TestMethod]
    public void ChecksumAgg_OverNumericColumn_NamesNumeric()
    {
        using var connection = Seeded("a numeric(5, 0)", "");
        var ex = Throws<SimulatedSqlException>(() => connection.CreateCommand("select checksum_agg(a) from t").ExecuteScalar());
        AreEqual("Operand data type numeric is invalid for checksum_agg operator.", ex.Message);
    }

    [TestMethod]
    public void StringAgg_ConcatsWithSeparator()
    {
        using var connection = Seeded("s nvarchar(20)", "('a'), ('b'), ('c')");
        AreEqual("a,b,c", connection.CreateCommand("select string_agg(s, ',') from t").ExecuteScalar());
    }

    [TestMethod]
    public void StringAgg_SkipsNulls()
    {
        using var connection = Seeded("s nvarchar(20)", "('a'), (null), ('b')");
        AreEqual("a,b", connection.CreateCommand("select string_agg(s, ',') from t").ExecuteScalar());
    }

    [TestMethod]
    public void StringAgg_EmptyInput_ReturnsNull()
    {
        using var connection = Seeded("s nvarchar(20)", "");
        AreEqual(DBNull.Value, connection.CreateCommand("select string_agg(s, ',') from t").ExecuteScalar());
    }

    /// <summary>
    /// A non-string operand converts to <c>nvarchar</c> the way a default-style
    /// <c>CAST</c> would, ordered by its own value under <c>WITHIN GROUP</c>.
    /// </summary>
    [TestMethod]
    [DataRow("(1), (2)", "1-2")]
    [DataRow("(cast(1e10 as float))", "1e+010")]
    [DataRow("(cast('2024-01-02 03:04:05' as datetime))", "Jan  2 2024  3:04AM")]
    [DataRow("(cast(5 as smallmoney))", "5.00")]
    [DataRow("(cast('03:04:05' as time))", "03:04:05.0000000")]
    [DataRow("(cast('2024-01-02 03:04:05 +02:00' as datetimeoffset))", "2024-01-02 03:04:05.0000000 +02:00")]
    public void StringAgg_NonStringOperand_ConvertsLikeCast(string rows, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select string_agg(a, '-') from (values {rows}) v(a)"));

    [TestMethod]
    public void StringAgg_WithinGroup_NonStringOperand_OrdersByValue()
        => AreEqual("20,3,1", new Simulation().ExecuteScalar("select string_agg(a, ',') within group (order by a desc) from (values (1), (20), (3)) v(a)"));

    /// <summary>
    /// The result widens to the family maximum — <c>varchar(8000)</c> for the
    /// ANSI family, <c>nvarchar(4000)</c> (8000 bytes) for the national family
    /// and for every converted operand — rather than keeping the operand's own
    /// declared type.
    /// </summary>
    [TestMethod]
    [DataRow("cast('x' as char(3))", "varchar")]
    [DataRow("cast('x' as varchar(10))", "varchar")]
    [DataRow("cast(N'x' as nchar(2))", "nvarchar")]
    [DataRow("1", "nvarchar")]
    public void StringAgg_ResultTypeWidensToTheFamilyMaximum(string operand, string baseType)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var reader = connection.CreateCommand($"""
            select sql_variant_property(string_agg(a, ','), 'BaseType'), sql_variant_property(string_agg(a, ','), 'MaxLength')
            from (values ({operand})) v(a)
            """).ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(baseType, reader.GetValue(0));
        AreEqual(8000, reader.GetValue(1));
    }

    [TestMethod]
    [DataRow("cast('6F9619FF-8B86-D011-B42D-00C04FC964FF' as uniqueidentifier)", "uniqueidentifier")]
    [DataRow("cast(0x61 as varbinary(10))", "varbinary")]
    [DataRow("cast('<a/>' as xml)", "xml")]
    [DataRow("cast(1 as sql_variant)", "sql_variant")]
    public void StringAgg_UnconvertibleOperand_RaisesMsg8116(string operand, string typeName)
        => new Simulation().AssertSqlError(
            $"select string_agg(a, ',') from (values ({operand})) v(a)",
            8116,
            $"Argument data type {typeName} is invalid for argument 1 of string_agg function.");

    /// <summary>
    /// A bounded (non-MAX) STRING_AGG operand whose concatenation exceeds 8000
    /// bytes raises Msg 9829 on real SQL Server (probe-confirmed against SQL
    /// Server 2025) rather than truncating — 200 rows × 100 nvarchar chars is
    /// 40,000 bytes.
    /// </summary>
    [TestMethod]
    public void StringAgg_BoundedOperandOverflow_Raises9829()
        => new Simulation().AssertSqlError("""
            create table t (v nvarchar(100));
            insert t (v) select replicate(N'a', 100) from generate_series(1, 200);
            select string_agg(v, N',') from t
            """, 9829);

    /// <summary>
    /// A MAX-typed STRING_AGG operand streams unbounded (no 8000-byte limit),
    /// so a large multi-row concatenation materializes intact — and, retyped
    /// through the operand's <c>nvarchar(max)</c>, rides PLP over the wire.
    /// </summary>
    [TestMethod]
    public void StringAgg_MaxOperand_NoLimitEnforced()
        => AreEqual(120002, ((string)new Simulation().ExecuteScalar("""
            create table t (v nvarchar(max));
            insert t (v) select replicate(cast(N'a' as nvarchar(max)), 40000) from generate_series(1, 3);
            select string_agg(v, N',') from t
            """)!).Length);

    [TestMethod]
    public void StringAgg_WithinGroup_OrderByAsc_ReordersConcatenation()
        => AreEqual("alice,bob,charlie", Seeded("s nvarchar(20)", "('charlie'), ('alice'), ('bob')")
            .CreateCommand("select string_agg(s, ',') within group (order by s) from t").ExecuteScalar());

    [TestMethod]
    public void StringAgg_WithinGroup_OrderByDesc_ReverseConcatenation()
        => AreEqual("charlie,bob,alice", Seeded("s nvarchar(20)", "('charlie'), ('alice'), ('bob')")
            .CreateCommand("select string_agg(s, ',') within group (order by s desc) from t").ExecuteScalar());

    // ORDER BY a column that's NOT the aggregate operand — sort key and aggregated value differ.
    [TestMethod]
    public void StringAgg_WithinGroup_OrderByDifferentColumn()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t (name nvarchar(20), score int);
            insert t values ('charlie', 30), ('alice', 10), ('bob', 20)
            """).ExecuteNonQuery();
        AreEqual("alice,bob,charlie",
            connection.CreateCommand("select string_agg(name, ',') within group (order by score) from t").ExecuteScalar());
    }

    [TestMethod]
    public void StringAgg_WithinGroup_OrderByExpression()
    {
        using var connection = Seeded("s nvarchar(20)", "('charlie'), ('alice'), ('bob')");
        // LEN DESC → 'charlie' (7), 'alice' (5), 'bob' (3).
        AreEqual("charlie,alice,bob",
            connection.CreateCommand("select string_agg(s, ',') within group (order by len(s) desc) from t").ExecuteScalar());
    }

    [TestMethod]
    public void StringAgg_WithinGroup_MultiColumnOrderBy()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t (name nvarchar(20), score int);
            insert t values ('alpha', 10), ('beta', 20), ('gamma', 20), ('delta', 10)
            """).ExecuteNonQuery();
        // ORDER BY score DESC, name ASC: (beta, gamma) tied at 20 → alphabetical, then (alpha, delta) at 10 → alphabetical.
        AreEqual("beta,gamma,alpha,delta",
            connection.CreateCommand("select string_agg(name, ',') within group (order by score desc, name) from t").ExecuteScalar());
    }

    [TestMethod]
    public void StringAgg_WithinGroup_PerGroup_OrdersWithinEachGroup()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t (g int, name nvarchar(20));
            insert t values (1, 'charlie'), (1, 'alice'), (1, 'bob'), (2, 'echo'), (2, 'delta')
            """).ExecuteNonQuery();
        using var reader = connection.CreateCommand(
            "select g, string_agg(name, ',') within group (order by name) from t group by g order by g").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        AreEqual("alice,bob,charlie", reader.GetString(1));
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
        AreEqual("delta,echo", reader.GetString(1));
        IsFalse(reader.Read());
    }

    // NULL operand rows are skipped from the input set; ORDER BY runs over the remaining values.
    [TestMethod]
    public void StringAgg_WithinGroup_SkipsNulls()
        => AreEqual("alice,bob,charlie", Seeded("s nvarchar(20)", "('charlie'), (null), ('alice'), ('bob')")
            .CreateCommand("select string_agg(s, ',') within group (order by s) from t").ExecuteScalar());

    [TestMethod]
    public void StringAgg_WithinGroup_EmptyInput_ReturnsNull()
        => AreEqual(DBNull.Value, Seeded("s nvarchar(20)", "")
            .CreateCommand("select string_agg(s, ',') within group (order by s) from t").ExecuteScalar());

    [TestMethod]
    public void StringAgg_WithinGroup_SingleRow_ReturnsValue()
        => AreEqual("only", Seeded("s nvarchar(20)", "('only')")
            .CreateCommand("select string_agg(s, ',') within group (order by s) from t").ExecuteScalar());

    [TestMethod]
    public void Max_WithinGroup_RaisesMsg10757()
        => new Simulation().AssertSqlError("""
            create table t (s nvarchar(20));
            insert t values ('a');
            select max(s) within group (order by s) from t
            """, 10757,
            "The function 'max' may not have a WITHIN GROUP clause.");

    [TestMethod]
    public void Sum_WithinGroup_RaisesMsg10757()
        => new Simulation().AssertSqlError("""
            create table t (a int);
            insert t values (1);
            select sum(a) within group (order by a) from t
            """, 10757,
            "The function 'sum' may not have a WITHIN GROUP clause.");

    [TestMethod]
    public void StringAgg_WithinGroup_OrderByOrdinal_RaisesMsg5308()
        => new Simulation().AssertSqlError("""
            create table t (s nvarchar(20));
            insert t values ('a');
            select string_agg(s, ',') within group (order by 1) from t
            """, 5308,
            "Windowed functions, aggregates and NEXT VALUE FOR functions do not support integer indices as ORDER BY clause expressions.");

    [TestMethod]
    public void StringAgg_WithinGroup_OrderByConstant_RaisesMsg5309()
        => new Simulation().AssertSqlError("""
            create table t (s nvarchar(20));
            insert t values ('a');
            select string_agg(s, ',') within group (order by 'x') from t
            """, 5309,
            "Windowed functions, aggregates and NEXT VALUE FOR functions do not support constants as ORDER BY clause expressions.");

    /// <summary>
    /// The WITHIN GROUP gate folds like the OVER one: a call real folds over
    /// literal arguments is rejected by the value it folds to (Msg 5308 for an
    /// index-shaped <c>int</c>), while a variable or subquery sorts.
    /// </summary>
    [TestMethod]
    public void StringAgg_WithinGroup_OrderByFoldedCall_RaisesMsg5308()
        => _ = new Simulation().AssertSqlError("""
            create table t (s nvarchar(20));
            insert t values ('a');
            select string_agg(s, ',') within group (order by abs(-1)) from t
            """, 5308);

    [TestMethod]
    public void StringAgg_WithinGroup_OrderByVariable_Sorts()
        => AreEqual("b,a", new Simulation().ExecuteScalar("""
            create table t (s nvarchar(20), k int);
            insert t values ('a', 2), ('b', 1);
            declare @p int = 1;
            select string_agg(s, ',') within group (order by k * @p) from t
            """));

    [TestMethod]
    public void StringAgg_WithinGroup_NoParens_RaisesSyntaxError()
        => _ = new Simulation().AssertSqlError("""
            create table t (s nvarchar(20));
            select string_agg(s, ',') within group from t
            """, 156);

    [TestMethod]
    public void StringAgg_WithinGroup_EmptyParens_RaisesSyntaxError()
        => _ = new Simulation().AssertSqlError("""
            create table t (s nvarchar(20));
            select string_agg(s, ',') within group () from t
            """, 102);

    // Contextual `within`: the parser must not reserve the identifier — column / alias use must still work.
    [TestMethod]
    public void Within_AsColumnName_StillParses()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table t (within int);
            insert t values (1), (2)
            """).ExecuteNonQuery();
        using var reader = connection.CreateCommand("select within from t order by within").ExecuteReader();
        IsTrue(reader.Read()); AreEqual(1, reader.GetInt32(0));
        IsTrue(reader.Read()); AreEqual(2, reader.GetInt32(0));
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void ChecksumAgg_OrderIndependentFold()
    {
        // Semantic guarantee: same multiset → same checksum (exact bit pattern not pinned).
        using var ascending = Seeded("a int", "(1), (2), (3)");
        using var reversed = Seeded("a int", "(3), (2), (1)");
        AreEqual(
            ascending.CreateCommand("select checksum_agg(a) from t").ExecuteScalar(),
            reversed.CreateCommand("select checksum_agg(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void ApproxCountDistinct_BehavesLikeCountDistinct()
    {
        // Simulator implements as exact COUNT(DISTINCT). Returns bigint.
        using var connection = Seeded("a int", "(1), (2), (1), (null), (3)");
        AreEqual(3L, connection.CreateCommand("select approx_count_distinct(a) from t").ExecuteScalar());
    }

    [TestMethod]
    public void GroupBy_PartitionsByKey()
    {
        using var connection = Seeded("s nvarchar(20), a int", "('alpha', 1), ('alpha', 2), ('beta', 5), ('beta', 7)");
        using var reader = connection.CreateCommand("select s, sum(a) from t group by s").ExecuteReader();
        var totals = new Dictionary<string, int>();
        while (reader.Read())
            totals[(string)reader[0]] = (int)reader[1];
        AreEqual(3, totals["alpha"]);
        AreEqual(12, totals["beta"]);
    }

    [TestMethod]
    public void GroupBy_NullKey_OneBucketForNulls()
    {
        // SQL Server: NULL is a valid group key with exactly one bucket.
        using var connection = Seeded("a int, b int", "(null, 1), (null, 2), (1, 5)");
        using var reader = connection.CreateCommand("select a, sum(b) from t group by a").ExecuteReader();
        var seen = new List<(object key, int sum)>();
        while (reader.Read())
            seen.Add((reader[0], (int)reader[1]));
        HasCount(2, seen);
    }

    [TestMethod]
    public void GroupBy_Having_FiltersByAggregatePredicate()
    {
        using var connection = Seeded("s nvarchar(20)", "('alpha'), ('alpha'), ('beta'), ('gamma')");
        using var reader = connection.CreateCommand("select s, count(*) from t group by s having count(*) > 1").ExecuteReader();
        var rows = 0;
        while (reader.Read())
        {
            AreEqual("alpha", reader[0]);
            AreEqual(2, reader[1]);
            rows++;
        }
        AreEqual(1, rows);
    }

    [TestMethod]
    public void Min_BitColumn_RaisesMsg8117()
        => new Simulation().AssertSqlError(
            "create table t (b bit not null); insert t values (1), (0); select min(b) from t",
            8117,
            "Operand data type bit is invalid for min operator.");

    [TestMethod]
    public void Max_BitColumn_RaisesMsg8117()
        => new Simulation().AssertSqlError(
            "create table t (b bit not null); insert t values (1), (0); select max(b) from t",
            8117,
            "Operand data type bit is invalid for max operator.");

    /// <summary>
    /// Probe-confirmed against SQL Server 2025: every recognized collation
    /// (SQL_*, Windows-style, locale) applies <c>IgnoreSymbols</c> in sort
    /// — apostrophe / hyphen drop out of the primary sort key, so MIN of
    /// ('Aaronsburg', "'Aiea") returns 'Aaronsburg' because apostrophe is
    /// stripped from "'Aiea" leaving "Aiea" > "Aaronsburg". Equality keeps
    /// symbols significant; <see cref="Equality_String_DistinguishesApostrophe"/>
    /// pins that asymmetry.
    /// </summary>
    [TestMethod]
    public void Min_String_DefaultCollation_ApostropheIsIgnoredInSort()
        => AreEqual("Aaronsburg", new Simulation().ExecuteScalar(
            "create table t (s nvarchar(40) not null); insert t values (N'Aaronsburg'), (N'''Aiea'); select min(s) from t"));

    /// <summary>
    /// Equality (=) on the default <c>SQL_Latin1_General_CP1_CI_AS</c> is
    /// strict about apostrophe — the leading 0x27 distinguishes 'O''Brien'
    /// from 'OBrien'. Real SQL Server's Windows-style CI_AS family also
    /// keeps equality strict about symbols (the primary-weight-zero rule
    /// is sort-only); the direct probe of that asymmetry lives in
    /// <c>SqlServerSimulator.Tests.Internal/CollationTests.cs</c>.
    /// </summary>
    [TestMethod]
    public void Equality_String_DistinguishesApostrophe()
        => AreEqual(0, new Simulation().ExecuteScalar(
            "select case when N'OBrien' = N'O''Brien' then 1 else 0 end"));

    [TestMethod]
    public void Sum_Distinct_DedupesDuplicates()
        => AreEqual(6, new Simulation().ExecuteScalar(
            "create table t (v int); insert t values (1), (2), (3), (2), (1); select sum(distinct v) from t"));

    [TestMethod]
    public void Avg_Distinct_DedupesDuplicates()
        => AreEqual(2, new Simulation().ExecuteScalar(
            "create table t (v int); insert t values (1), (2), (3), (2), (1); select avg(distinct v) from t"));

    /// <summary>
    /// Real computes <c>AVG</c> as <c>SUM</c> / <c>COUNT</c>, so it inherits
    /// division's own digit rule: the quotient truncates toward zero at the
    /// result scale instead of rounding. Seven values summing to 4.00 average
    /// to 0.571428 on SQL Server 2025 (probed 2026-08-04), not 0.571429 — and
    /// the explicit <c>SUM(v) / COUNT(*)</c> spelling agrees, as it does there.
    /// </summary>
    [TestMethod]
    [DataRow("decimal(18, 2)", "(1.00), (1.00), (1.00), (0.25), (0.25), (0.25), (0.25)", "avg(v)", "0.571428")]
    [DataRow("decimal(18, 2)", "(1.00), (1.00), (1.00), (0.25), (0.25), (0.25), (0.25)", "sum(v) / count(*)", "0.571428")]
    [DataRow("decimal(5, 2)", "(1.00), (1.00), (1.00), (0.25), (0.25), (0.25), (0.25)", "avg(v)", "0.571428")]
    [DataRow("decimal(18, 2)", "(-1.00), (-1.00), (-1.00), (-0.25), (-0.25), (-0.25), (-0.25)", "avg(v)", "-0.571428")]
    // An exact half at the cut drops rather than rounding up.
    [DataRow("decimal(18, 6)", "(1.000001), (1.000002)", "avg(v)", "1.000001")]
    [DataRow("decimal(18, 6)", "(-1.000001), (-1.000002)", "avg(v)", "-1.000001")]
    // A column scale above 6 keeps its own scale and truncates there.
    [DataRow("decimal(38, 10)", "(5.0), (0), (0), (0), (0), (0), (0)", "avg(v)", "0.7142857142")]
    // money truncates at its scale of 4.
    [DataRow("money", "(1.00), (0), (0), (0), (0), (0), (0)", "avg(v)", "0.1428")]
    [DataRow("money", "(-1.00), (0), (0), (0), (0), (0), (0)", "avg(v)", "-0.1428")]
    public void Avg_Decimal_TruncatesTheQuotientTowardZero(string columnType, string values, string expression, string expected) =>
        AreEqual(expected, new Simulation().ExecuteScalar<decimal>($"""
            create table t (v {columnType});
            insert t values {values};
            select {expression} from t
            """).ToString(System.Globalization.CultureInfo.InvariantCulture));

    [TestMethod]
    public void Avg_Decimal_WidensScaleTo6()
    {
        // AVG(decimal(p, s)) → decimal(38, max(s, 6)) per DeriveAvgResultType.
        var result = (decimal)new Simulation().ExecuteScalar("""
            create table t (v decimal(10, 2));
            insert t values (1.0), (2.0);
            select avg(v) from t
            """)!;
        AreEqual(1.500000m, result);
    }

    [TestMethod]
    public void Sum_VarcharOperand_RaisesMsg8117()
        => new Simulation().AssertSqlError(
            "create table t (v varchar(5)); insert t values ('a'); select sum(v) from t",
            8117,
            "Operand data type varchar is invalid for sum operator.");

    [TestMethod]
    public void Avg_DateOperand_RaisesMsg8117()
        => new Simulation().AssertSqlError(
            "create table t (v date); insert t values ('2020-01-01'); select avg(v) from t",
            8117,
            "Operand data type date is invalid for avg operator.");

    [TestMethod]
    public void Sum_BitOperand_RaisesMsg8117()
        => new Simulation().AssertSqlError(
            "create table t (v bit); insert t values (1); select sum(v) from t",
            8117,
            "Operand data type bit is invalid for sum operator.");

    [TestMethod]
    public void Avg_Datetime2Operand_RaisesMsg8117FamilyRoot()
        => new Simulation().AssertSqlError(
            "create table t (v datetime2(7)); insert t values (getdate()); select avg(v) from t",
            8117,
            "Operand data type datetime2 is invalid for avg operator.");

    [TestMethod]
    [DataRow("(1), (2), (4)", 7)]
    [DataRow("(1), (1)", 0)]
    [DataRow("(-1), (5)", -6)]
    [DataRow("(1), (null)", 1)]
    public void ChecksumAgg_XorsItsIntegers(string rows, int expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"select checksum_agg(x) from (values {rows}) v(x)"));

    [TestMethod]
    public void ChecksumAgg_OfNothing_IsNull()
        => AreEqual("|3", new Simulation().ExecuteScalar("select concat((select checksum_agg(x) from (select 1 x where 1 = 0) v), '|', (select checksum_agg(distinct x) from (values (1), (1), (2)) v(x)))"));

    [TestMethod]
    [DataRow("checksum_agg", "cast(1 as bigint)", "bigint", 1)]
    [DataRow("checksum_agg", "cast(1 as bit)", "bit", 1)]
    [DataRow("stdev", "cast(1 as bit)", "bit", 1)]
    [DataRow("var", "'1'", "varchar", 1)]
    [DataRow("stdevp", "getdate()", "datetime", 1)]
    [DataRow("varp", "cast(1 as sql_variant)", "sql_variant", 1)]
    [DataRow("approx_count_distinct", "cast(1 as sql_variant)", "sql_variant", 1)]
    [DataRow("approx_count_distinct", "cast('<a/>' as xml)", "xml", 2)]
    [DataRow("stdev", "distinct cast('<a/>' as xml)", "xml", 2)]
    [DataRow("sum", "distinct cast('<a/>' as xml)", "xml", 2)]
    public void Aggregate_OfARefusedOperandType_RaisesMsg8117(string aggregate, string operand, string type, int state)
    {
        var error = new Simulation().AssertSqlError($"create table t (id int); select {aggregate}({operand}) from t", 8117);
        AreEqual($"Operand data type {type} is invalid for {aggregate} operator.", error.Errors[0].Message);
        AreEqual((byte)state, error.Errors[0].State);
    }

    /// <summary>
    /// SQL Server 2025's PRODUCT: SUM's result types, a fractional decimal at
    /// decimal(38, 6), NULL over no values, DISTINCT and OVER alike, and an
    /// overflow naming the result type (probed 2026-09-26 against SQL Server
    /// 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select product(v) from (values (2), (3)) t (v)", "6")]
    [DataRow("select sql_variant_property(product(v), 'BaseType') from (values (cast(2 as tinyint))) t (v)", "int")]
    [DataRow("select product(v) from (values (cast(1.5 as decimal(5, 2))), (2.0)) t (v)", "3.000000")]
    [DataRow("select product(v) from (values (cast(1.123456789 as decimal(20, 10))), (cast(1.5 as decimal(20, 10)))) t (v)", "1.685186")]
    [DataRow("select product(v) from (values (cast(2 as money)), (3)) t (v)", "6.0000")]
    [DataRow("select product(v) from (values (2e0), (3e0)) t (v)", "6")]
    [DataRow("select product(distinct v) from (values (2), (2), (3)) t (v)", "6")]
    [DataRow("select isnull(cast(product(v) as varchar), 'NULL') from (values (1)) t (v) where 1 = 0", "NULL")]
    [DataRow("select string_agg(cast(p as varchar), ',') within group (order by v) from (select v, product(v) over (order by v) p from (values (1), (2), (3)) t (v)) x", "1,2,6")]
    public void Product_AnswersAsRealDoes(string sql, string expected)
        => AreEqual(expected, Convert.ToString(new Simulation().ExecuteScalar(sql), System.Globalization.CultureInfo.InvariantCulture));

    [TestMethod]
    [DataRow("select product(v) from (values (100000), (100000)) t (v)", 8115)]
    [DataRow("select product(v) from (values (cast(9223372036854775807 as bigint)), (2)) t (v)", 8115)]
    [DataRow("select product(v) from (values ('a')) t (v)", 8117)]
    [DataRow("select product(v) from (values (cast(1 as bit))) t (v)", 8117)]
    public void Product_RefusesAsRealDoes(string sql, int number)
        => new Simulation().AssertSqlError(sql, number);

    /// <summary>
    /// APPROX_PERCENTILE_CONT / _DISC answer the exact percentile over sets
    /// this small, as real's sketch does; DESC reads the ascending values at
    /// 1 - p (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("approx_percentile_cont(0.25) within group (order by v)", "1.75")]
    [DataRow("approx_percentile_disc(0.25) within group (order by v)", "1")]
    [DataRow("approx_percentile_cont(0.25) within group (order by v desc)", "3.25")]
    [DataRow("approx_percentile_disc(0.25) within group (order by v desc)", "3")]
    public void ApproxPercentile_AnswersAsRealDoes(string expression, string expected)
        => AreEqual(expected, Convert.ToString(new Simulation().ExecuteScalar($"select {expression} from (values (1), (2), (3), (4), (null)) t (v)"), System.Globalization.CultureInfo.InvariantCulture));

    [TestMethod]
    [DataRow("select approx_percentile_disc(0.5) within group (order by v) from (values (cast(1 as decimal(5, 2)))) t (v)", 402)]
    [DataRow("select approx_percentile_cont(0.5) within group (order by v) from (values ('a')) t (v)", 402)]
    [DataRow("select approx_percentile_cont(1.5) within group (order by v) from (values (1)) t (v)", 8727)]
    [DataRow("select approx_percentile_cont(0.5) within group (order by v) over () from (values (1)) t (v)", 4113)]
    [DataRow("select approx_percentile_cont(0.5) within group (order by v, v) from (values (1)) t (v)", 10751)]
    public void ApproxPercentile_RefusesAsRealDoes(string sql, int number)
        => new Simulation().AssertSqlError(sql, number);

    /// <summary>A statistical aggregate's moment past float's range is Msg 8115 (probed 2026-09-26 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("stdev")]
    [DataRow("varp")]
    public void AStatisticalAggregatePastFloatsRange_IsMsg8115(string aggregate)
        => new Simulation().AssertSqlError($"select {aggregate}(f) from (values (1e300), (-1e300)) v(f)", 8115, "Arithmetic overflow error converting expression to data type float.");

    /// <summary>
    /// A float SUM or AVG whose running total passes float's range is Msg 8115
    /// at the row that takes it there, so the same values in another order
    /// answer (probed 2026-10-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select sum(f) from (values (1e308), (1e308)) v(f)")]
    [DataRow("select avg(f) from (values (1e308), (1e308)) v(f)")]
    [DataRow("select sum(f) over () from (values (1e308), (1e308)) v(f)")]
    [DataRow("select sum(f) from (values (1e308), (1e308), (-1e308)) v(f)")]
    [DataRow("select * from (values (1, 'b', 1e308), (1, 'b', 1e308)) v(k, c, f) pivot (sum(f) for c in ([b])) p")]
    public void AFloatTotalPastFloatsRange_IsMsg8115(string sql)
        => new Simulation().AssertSqlError(sql, 8115, "Arithmetic overflow error converting expression to data type float.");

    [TestMethod]
    public void AFloatTotalThatComesBackInRange_Answers()
        => AreEqual(1e308, new Simulation().ExecuteScalar("select sum(f) from (values (1e308), (-1e308), (1e308)) v(f)"));

    /// <summary>
    /// A <c>DISTINCT</c> / <c>ALL</c> quantifier makes any call an aggregate
    /// call to real's grammar, so the name's own grammar never sees it and the
    /// refusal follows from what the name turns out to be.
    /// </summary>
    [TestMethod]
    [DataRow("group_concat(distinct a, ':')", 102, "Incorrect syntax near ','.")]
    [DataRow("abs(distinct a)", 195, "'abs' is not a recognized aggregate function.")]
    [DataRow("Frog(all a) over (partition by a)", 195, "'Frog' is not a recognized aggregate function.")]
    [DataRow("abs(distinct a) within group (order by a)", 102, "Incorrect syntax near 'within'.")]
    [DataRow("cast(distinct a as int)", 156, "Incorrect syntax near the keyword 'as'.")]
    [DataRow("coalesce(distinct a, 1)", 156, "Incorrect syntax near the keyword 'distinct'.")]
    [DataRow("string_agg(distinct a, ',')", 102, "Incorrect syntax near ','.")]
    [DataRow("STRING_AGG(all a)", 313, "An insufficient number of arguments were supplied for the procedure or function string_agg.")]
    [DataRow("json_objectagg(distinct 'k':a)", 102, "Incorrect syntax near ':'.")]
    [DataRow("json_arrayagg(distinct a) over ()", 10759, "Use of DISTINCT is not allowed with the OVER clause.")]
    [DataRow("approx_count_distinct(distinct a)", 16200, "The statement failed because 'APPROX_COUNT_DISTINCT' does not support DISTINCT <column-name> parameters. Consider using 'APPROX_COUNT_DISTINCT' without DISTINCT, or COUNT or COUNT_BIG with DISTINCT.")]
    [DataRow("approx_percentile_cont(distinct 0.5)", 8726, "Input parameter of APPROX_PERCENTILE_CONT function must be a constant.")]
    [DataRow("dbo.frog(distinct a, 1)", 208, "Invalid object name 'dbo.frog'.")]
    [DataRow("dbo.frog(distinct a) over ()", 102, "Incorrect syntax near 'distinct'.")]
    [DataRow("[count](distinct a)", 156, "Incorrect syntax near the keyword 'distinct'.")]
    public void AQuantifiedCall_IsRefusedByWhatItsNameIs(string call, int number, string message)
        => new Simulation().AssertSqlError($"select {call} from (values (1)) t(a)", number, message);

    [TestMethod]
    public void AQuantifiedCallsBindingRefusal_YieldsToALaterSyntaxError()
    {
        var simulation = new Simulation();
        simulation.AssertSqlError("select string_agg(distinct a) from (values ('x')) t(a) where (", 102, "Incorrect syntax near '('.");
        simulation.AssertSqlError("select dbo.frog(distinct a) from nosuch", 208, "Invalid object name 'nosuch'.");
    }

    [TestMethod]
    public void AQuantifiedCallToAMissingAggregate_BindsWhenItRuns()
    {
        using var connection = new Simulation().CreateOpenConnection();
        AreEqual(1, connection.CreateCommand("if 1 = 0 select dbo.frog(distinct a) from (values (1)) t(a); select 1").ExecuteScalar());
    }

    /// <summary>
    /// A refused quantified call's <c>OVER</c> clause is read for its grammar
    /// before the refusal, so a syntax error inside it wins, while what binding
    /// would settle there doesn't (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("foo(distinct 1) over (order by a a)", 102, "Incorrect syntax near 'a'.")]
    [DataRow("foo(all 1) over (rows unbounded preceding)", 102, "Incorrect syntax near 'rows'.")]
    [DataRow("foo(all 1) over (partition by)", 102, "Incorrect syntax near ')'.")]
    [DataRow("foo(all 1) over (order by (select 1 +))", 102, "Incorrect syntax near ')'.")]
    [DataRow("foo(all 1) over (w)", 102, "Incorrect syntax near ')'.")]
    [DataRow("foo(all 1) over (order by a rows between unbounded following and current row)", 102, "Incorrect syntax near 'following'.")]
    [DataRow("foo(all 1) over (order by a rows 1.5 preceding)", 102, "Incorrect syntax near '1.5'.")]
    [DataRow("dbo.foo(distinct 1) over (order by a a)", 102, "Incorrect syntax near 'a'.")]
    [DataRow("string_agg(all a) over (order by a a)", 102, "Incorrect syntax near 'a'.")]
    [DataRow("string_agg(distinct a) over (order by a a)", 102, "Incorrect syntax near 'a'.")]
    [DataRow("approx_percentile_cont(all 0.5) over (order by a a)", 102, "Incorrect syntax near 'a'.")]
    [DataRow("foo(all 1) over (order by nosuch)", 195, "'foo' is not a recognized aggregate function.")]
    [DataRow("foo(all 1) over (partition by a rows unbounded preceding)", 195, "'foo' is not a recognized aggregate function.")]
    [DataRow("foo(all 1) over (order by a rows between 1 following and 1 preceding)", 195, "'foo' is not a recognized aggregate function.")]
    [DataRow("foo(all 1) over (order by next value for nosuch)", 195, "'foo' is not a recognized aggregate function.")]
    [DataRow("foo(all 1) over (w partition by a)", 195, "'foo' is not a recognized aggregate function.")]
    [DataRow("string_agg(distinct a) over (order by a)", 10759, "Use of DISTINCT is not allowed with the OVER clause.")]
    public void AQuantifiedCallsOverClause_IsReadForItsGrammar(string call, int number, string message)
        => new Simulation().AssertSqlError($"select {call} from (values (1)) t(a)", number, message);

    /// <summary>
    /// A quantified <c>STRING_AGG</c>'s Msg 313 joins the statement's binder
    /// report where its call ends, and only while nothing ahead of it in the
    /// binder's order failed, its own operand included (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select string_agg(distinct s), x1 from (values ('a')) v(s)", "313, 207")]
    [DataRow("select x1, string_agg(distinct s) from (values ('a')) v(s)", "207")]
    [DataRow("select count(*), string_agg(distinct s), x1, x2 from (values ('a')) v(s)", "313, 207, 207")]
    [DataRow("select string_agg(distinct s), sum(x1) from (values ('a')) v(s)", "313, 207")]
    [DataRow("select string_agg(distinct s), q.x from (values ('a')) v(s)", "313, 4104")]
    [DataRow("select string_agg(distinct s) from (values ('a')) v(s) order by x1", "313, 207")]
    [DataRow("select string_agg(distinct s) from (values ('a')) v(s) group by s having x1 = 1", "207")]
    [DataRow("select string_agg(distinct x1) from (values ('a')) v(s)", "207")]
    [DataRow("select string_agg(distinct s), string_agg(distinct x1) from (values ('a')) v(s)", "313, 207")]
    [DataRow("select string_agg(distinct s), json_arrayagg(distinct s) from (values ('a')) v(s)", "313")]
    public void AHeldMsg313_JoinsTheBinderReport(string select, string expected)
    {
        var error = new Simulation().AssertSqlError(select, int.Parse(expected.Split(',')[0], System.Globalization.CultureInfo.InvariantCulture));
        AreEqual(expected, string.Join(", ", error.Errors.Select(static e => e.Number.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    /// <summary>
    /// Msg 9829's state tells the result family apart: 0 for a varchar
    /// aggregate, 1 for an nvarchar one.
    /// </summary>
    [TestMethod]
    [DataRow("'a'", "','", 0)]
    [DataRow("N'a'", "N','", 1)]
    public void StringAgg_Overflow_StateByFamily(string unit, string separator, int state)
        => AreEqual(state, new Simulation().AssertSqlError($"""
            select string_agg(v, {separator}) from (values (replicate({unit}, 3000)), (replicate({unit}, 3000)), (replicate({unit}, 3000))) t(v)
            """, 9829).State);

    /// <summary>
    /// A running total is held in the result's own type, so one that goes past
    /// its range and comes back is Msg 8115 (compared 2026-12-30 with SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("sum", "int", "2147483647")]
    [DataRow("avg", "int", "2147483647")]
    [DataRow("sum", "bigint", "9223372036854775807")]
    [DataRow("sum", "money", "922337203685477.58")]
    [DataRow("avg", "money", "922337203685477.58")]
    public void Total_PastItsTypeAndBack_Overflows(string function, string type, string most)
    {
        var simulation = new Simulation();
        var rows = $"from (values (cast({most} as {type})), (cast(10 as {type})), (cast(-{most} as {type}))) t (v)";
        _ = simulation.AssertSqlError($"select {function}(v) {rows}", 8115);
        _ = simulation.AssertSqlError($"select {function}(v) over () {rows}", 8115);
        Assert.AreEqual(DBNull.Value, simulation.ExecuteScalar($"set ansi_warnings off; set arithabort off; select {function}(v) {rows}"));
        Assert.AreEqual("10", simulation.ExecuteScalar($"select convert(varchar(9), cast(sum(distinct v) as int)) from (values (cast(20 as {type})), (-10), (20)) t (v)"));
    }

    /// <summary>smallmoney totals in money, and a mean is cut rather than rounded at its fourth digit.</summary>
    [TestMethod]
    public void SmallMoney_TotalsInMoney() =>
        Assert.AreEqual("429496.7294 143165.5764", new Simulation().ExecuteScalar("select concat(convert(varchar(30), sum(v), 2), ' ', convert(varchar(30), avg(v), 2)) from (values (cast(214748.3647 as smallmoney)), (cast(214748.3647 as smallmoney)), (0)) t (v)"));
}
