using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for the built-in <c>GENERATE_SERIES(start, stop [, step])</c>
/// rowset function. Validates the output schema, type-inference rules
/// (integer-subtype distinctness, decimal-family collapse), default-step
/// direction (probe-confirmed against SQL Server 2025), NULL handling
/// (empty rowset), and error paths (Msg 313 / 4199 / 5373 / 8116 / 8144).
/// </summary>
[TestClass]
public sealed class GenerateSeriesTests
{
    private static List<long> ReadAllLong(DbDataReader reader)
    {
        var rows = new List<long>();
        while (reader.Read())
            rows.Add(reader.GetInt64(0));
        return rows;
    }

    [TestMethod]
    public void Basic_TwoArg_AscendingSequence()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(1, 5)").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read()) rows.Add(reader.GetInt32(0));
        HasCount(5, rows);
        AreEqual(1, rows[0]);
        AreEqual(5, rows[4]);
    }

    [TestMethod]
    public void OutputColumn_NamedValue()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select * from GENERATE_SERIES(1, 1)").ExecuteReader();
        AreEqual(1, reader.FieldCount);
        AreEqual("value", reader.GetName(0));
    }

    [TestMethod]
    public void ThreeArg_PositiveStep()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(1, 10, 2)").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read()) rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 1, 3, 5, 7, 9 }, rows);
    }

    [TestMethod]
    public void DefaultStep_Descending_WhenStartGreaterThanStop()
    {
        // Default step direction follows start vs stop: -1 when start > stop,
        // 1 otherwise (matches Microsoft's docs and live SQL Server 2025).
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(5, 1)").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read()) rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 5, 4, 3, 2, 1 }, rows);
    }

    [TestMethod]
    public void ExplicitNegativeStep_Descending()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(5, 1, -1)").ExecuteReader();
        var rows = new List<int>();
        while (reader.Read()) rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 5, 4, 3, 2, 1 }, rows);
    }

    [TestMethod]
    public void WrongDirectionStep_PositiveStartGreaterThanStop_Empty()
    {
        // Probe: explicit positive step with start>stop → empty rowset, no error.
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(5, 1, 1)").ExecuteReader();
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void WrongDirectionStep_NegativeStartLessThanStop_Empty()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(1, 5, -1)").ExecuteReader();
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void StartEqualsStop_SingleRow()
    {
        using var conn = new Simulation().CreateOpenConnection();
        AreEqual(1, conn.CreateCommand("select count(*) from GENERATE_SERIES(5, 5)").ExecuteScalar());
        AreEqual(5, conn.CreateCommand("select value from GENERATE_SERIES(5, 5)").ExecuteScalar());
    }

    [TestMethod]
    public void StepLandsExactlyOnStop_IncludesStop()
    {
        using var conn = new Simulation().CreateOpenConnection();
        var rows = new List<int>();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(0, 10, 5)").ExecuteReader();
        while (reader.Read()) rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 0, 5, 10 }, rows);
    }

    [TestMethod]
    public void StepUndershootsStop_StopsBefore()
    {
        using var conn = new Simulation().CreateOpenConnection();
        var rows = new List<int>();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(0, 9, 5)").ExecuteReader();
        while (reader.Read()) rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 0, 5 }, rows);
    }

    [TestMethod]
    public void NegativeRange()
    {
        using var conn = new Simulation().CreateOpenConnection();
        var rows = new List<int>();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(-3, 3)").ExecuteReader();
        while (reader.Read()) rows.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { -3, -2, -1, 0, 1, 2, 3 }, rows);
    }

    // === Type preservation ===

    [TestMethod]
    public void TinyInt_PreservesType()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(cast(1 as tinyint), cast(3 as tinyint))").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(typeof(byte), reader.GetFieldType(0));
        AreEqual((byte)1, reader.GetByte(0));
    }

    [TestMethod]
    public void SmallInt_PreservesType()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(cast(1 as smallint), cast(3 as smallint))").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(typeof(short), reader.GetFieldType(0));
    }

    [TestMethod]
    public void BigInt_PreservesType()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(cast(1 as bigint), cast(3 as bigint))").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(typeof(long), reader.GetFieldType(0));
    }

    [TestMethod]
    public void Decimal_PreservesType()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(cast(1.0 as decimal(10,1)), cast(2.0 as decimal(10,1)), cast(0.5 as decimal(10,1)))").ExecuteReader();
        var rows = new List<decimal>();
        while (reader.Read()) rows.Add(reader.GetDecimal(0));
        CollectionAssert.AreEqual(new[] { 1.0m, 1.5m, 2.0m }, rows);
    }

    /// <summary>
    /// A negative decimal step walks down until the value passes the stop —
    /// the mirror of the ascending loop, and the only shape that reaches the
    /// descending bound test. Values probed against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void Decimal_NegativeStep_Descends()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand(
            "select value from GENERATE_SERIES(cast(5.0 as decimal(3,1)), cast(1.0 as decimal(3,1)), cast(-2.0 as decimal(3,1)))").ExecuteReader();
        var rows = new List<decimal>();
        while (reader.Read()) rows.Add(reader.GetDecimal(0));
        CollectionAssert.AreEqual(new[] { 5.0m, 3.0m, 1.0m }, rows);
    }

    /// <summary>
    /// The descending walk stops before overshooting when the step doesn't
    /// divide the span, and an ascending stop below the start yields nothing.
    /// </summary>
    [TestMethod]
    public void Decimal_NegativeStep_StopsBeforeOvershootAndEmptyWhenWrongWay()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand(
            "select value from GENERATE_SERIES(cast(5.00 as decimal(5,2)), cast(1.00 as decimal(5,2)), cast(-1.50 as decimal(5,2)))").ExecuteReader();
        var rows = new List<decimal>();
        while (reader.Read()) rows.Add(reader.GetDecimal(0));
        CollectionAssert.AreEqual(new[] { 5.00m, 3.50m, 2.00m }, rows);

        AreEqual(
            0,
            conn.CreateCommand(
                "select count(*) from GENERATE_SERIES(cast(1.0 as decimal(3,1)), cast(5.0 as decimal(3,1)), cast(-1.0 as decimal(3,1)))")
                .ExecuteScalar());
    }

    /// <summary>
    /// With no step written and a start above the stop, the implied step is
    /// −1 and the series descends.
    /// </summary>
    [TestMethod]
    public void Decimal_DefaultStep_DescendsWhenStartAboveStop()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand(
            "select value from GENERATE_SERIES(cast(3.0 as decimal(3,1)), cast(1.0 as decimal(3,1)))").ExecuteReader();
        var rows = new List<decimal>();
        while (reader.Read()) rows.Add(reader.GetDecimal(0));
        CollectionAssert.AreEqual(new[] { 3.0m, 2.0m, 1.0m }, rows);
    }

    [TestMethod]
    public void Decimal_MixedPrecisionAndScale_Promotes()
    {
        // Probe: DECIMAL(10,1) + DECIMAL(10,2) is accepted; the projected
        // scale unifies to the wider one.
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(cast(1.0 as decimal(10,1)), cast(3.00 as decimal(10,2)))").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(typeof(decimal), reader.GetFieldType(0));
    }

    // === NULL handling ===

    [TestMethod]
    public void NullStart_Empty()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(cast(NULL as int), 5)").ExecuteReader();
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void NullStop_Empty()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(1, cast(NULL as int))").ExecuteReader();
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void NullStep_Empty()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(1, 5, cast(NULL as int))").ExecuteReader();
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void UntypedNullStart_Empty()
    {
        // Probe: bare NULL is accepted and produces an empty rowset; SQL
        // Server infers the column type from the non-NULL arg.
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand("select value from GENERATE_SERIES(NULL, 5)").ExecuteReader();
        IsFalse(reader.Read());
    }

    // === Errors ===

    [TestMethod]
    public void StepZero_Msg4199()
    {
        var ex = new Simulation().AssertSqlError("select value from GENERATE_SERIES(1, 5, 0)", 4199);
        Assert.Contains("Argument value 0 is invalid for argument 3 of generate_series function", ex.Message);
    }

    [TestMethod]
    public void MismatchedIntegerSubtypes_Msg5373()
    {
        var ex = new Simulation().AssertSqlError("select value from GENERATE_SERIES(1, cast(5 as bigint))", 5373);
        Assert.Contains("same type", ex.Message);
    }

    [TestMethod]
    [DataRow("1, cast(5 as bigint)", 1, "int|bigint")]
    [DataRow("1, 5, cast(1 as smallint)", 2, "int|int|smallint")]
    [DataRow("1, 5.5, 1", 1, "int|numeric|int")]
    public void AMismatch_ClashesEachArgumentWithVoid(string arguments, int state, string types)
    {
        var ex = new Simulation().AssertSqlError($"select value from generate_series({arguments})", 5373);
        AreEqual((byte)state, ex.State);
        AreEqual(types, string.Join('|', ex.Errors.Cast<SimulatedError>().Skip(1).Select(static error =>
            error.Message["Operand type clash: ".Length..error.Message.IndexOf(" is incompatible", StringComparison.Ordinal)])));
    }

    [TestMethod]
    [DataRow("1.5, 3.0, 0.5", "numeric")]
    [DataRow("cast(1 as numeric(5, 1)), cast(3 as numeric(5, 1))", "numeric")]
    [DataRow("cast(1 as decimal(5, 1)), cast(3 as decimal(5, 1))", "decimal")]
    public void ANumericArgument_NamesTheSeriesNumeric(string arguments, string baseType)
        => AreEqual(baseType, new Simulation().ExecuteScalar($"select top (1) sql_variant_property(value, 'BaseType') from generate_series({arguments})"));

    [TestMethod]
    public void IntAndDecimalMismatch_Msg5373()
    {
        _ = new Simulation().AssertSqlError("select value from GENERATE_SERIES(cast(1.5 as decimal(10,1)), 5)", 5373);
    }

    [TestMethod]
    public void StepTypeMismatch_Msg5373()
    {
        _ = new Simulation().AssertSqlError("select value from GENERATE_SERIES(1, 5, cast(1 as bigint))", 5373);
    }

    [TestMethod]
    public void FloatArg_Msg8116()
    {
        var ex = new Simulation().AssertSqlError("select value from GENERATE_SERIES(1.0e0, 5.0e0)", 8116);
        Assert.Contains("Argument data type float is invalid for argument 1 of generate_series function", ex.Message);
    }

    [TestMethod]
    public void MoneyArg_Msg8116()
    {
        _ = new Simulation().AssertSqlError("select value from GENERATE_SERIES(cast(1 as money), cast(5 as money))", 8116);
    }

    [TestMethod]
    public void VarcharArg_Msg8116()
    {
        _ = new Simulation().AssertSqlError("select value from GENERATE_SERIES('1', '5')", 8116);
    }

    [TestMethod]
    public void DateArg_Msg8116()
    {
        _ = new Simulation().AssertSqlError("select value from GENERATE_SERIES(cast('2025-01-01' as date), cast('2025-01-10' as date))", 8116);
    }

    [TestMethod]
    public void ZeroArgs_Msg313()
    {
        var ex = new Simulation().AssertSqlError("select value from GENERATE_SERIES()", 313);
        Assert.Contains("insufficient number of arguments", ex.Message);
        Assert.Contains("GENERATE_SERIES", ex.Message);
    }

    [TestMethod]
    public void OneArg_Msg313()
    {
        _ = new Simulation().AssertSqlError("select value from GENERATE_SERIES(5)", 313);
    }

    [TestMethod]
    public void FourArgs_Msg8144()
    {
        var ex = new Simulation().AssertSqlError("select value from GENERATE_SERIES(1, 5, 1, 1)", 8144);
        Assert.Contains("too many arguments", ex.Message);
    }

    // === Composition ===

    [TestMethod]
    public void CrossJoin_SelfMultiplies()
    {
        using var conn = new Simulation().CreateOpenConnection();
        AreEqual(6, conn.CreateCommand("select count(*) from GENERATE_SERIES(1,3) a cross join GENERATE_SERIES(1,2) b").ExecuteScalar());
    }

    [TestMethod]
    public void CrossApply_LateralPerOuterRow()
    {
        // Per outer row, GENERATE_SERIES(1, outer.n) yields outer.n rows.
        // For n IN {3, 5}: 3 + 5 = 8 rows total.
        using var conn = new Simulation().CreateOpenConnection();
        _ = conn.CreateCommand("""
            create table src (n int);
            insert src values (3), (5)
            """).ExecuteNonQuery();
        AreEqual(8, conn.CreateCommand("""
            select count(*)
            from src s
            cross apply GENERATE_SERIES(1, s.n) as v
            """).ExecuteScalar());
    }

    [TestMethod]
    public void AliasedColumn_QualifiedAccess()
    {
        using var conn = new Simulation().CreateOpenConnection();
        AreEqual(6, conn.CreateCommand("select sum(v.value) from GENERATE_SERIES(1,3) v").ExecuteScalar());
    }

    [TestMethod]
    public void Variable_StartAndStop()
    {
        AreEqual(10, new Simulation().ExecuteScalar("declare @s int = 1, @e int = 4; select sum(value) from GENERATE_SERIES(@s, @e)"));
    }

    [TestMethod]
    public void Expression_StartAndStop()
    {
        AreEqual(21, new Simulation().ExecuteScalar("select sum(value) from GENERATE_SERIES(1+0, 2*3)"));
    }

    [TestMethod]
    public void BigIntNearMax_NoOverflow()
    {
        // Probe: start near MAX_BIGINT, stop = MAX_BIGINT, step = 3 yields
        // three rows (the last is 9223372036854775806; the next iteration's
        // overflow is the termination signal, not an exception).
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand(
            "select value from GENERATE_SERIES(cast(9223372036854775800 as bigint), cast(9223372036854775807 as bigint), cast(3 as bigint))").ExecuteReader();
        var rows = ReadAllLong(reader);
        CollectionAssert.AreEqual(new[] { 9223372036854775800L, 9223372036854775803L, 9223372036854775806L }, rows);
    }

    [TestMethod]
    public void DecimalStep_FractionalIncrements()
    {
        using var conn = new Simulation().CreateOpenConnection();
        using var reader = conn.CreateCommand(
            "select value from GENERATE_SERIES(cast(0 as decimal(5,1)), cast(1 as decimal(5,1)), cast(0.3 as decimal(5,1)))").ExecuteReader();
        var rows = new List<decimal>();
        while (reader.Read()) rows.Add(reader.GetDecimal(0));
        CollectionAssert.AreEqual(new[] { 0.0m, 0.3m, 0.6m, 0.9m }, rows);
    }

    /// <summary>
    /// A rowset function's value column is as nullable as the arguments that
    /// decide it — a series' stop and step, a split string (probed 2026-12-28
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select value from generate_series(1, 3)", false)]
    [DataRow("select value from generate_series(@v, 3)", false)]
    [DataRow("select value from generate_series(1, @v)", true)]
    [DataRow("select value from generate_series(1, 3, @v)", true)]
    [DataRow("select value from generate_series(1, 3, null)", false)]
    [DataRow("select value from generate_series(1, cast(3 as int))", true)]
    [DataRow("select s.value from t cross apply generate_series(1, t.m) s", false)]
    [DataRow("select s.value from t cross apply generate_series(1, t.n) s", true)]
    [DataRow("select s.value from t outer apply generate_series(1, t.m) s", true)]
    [DataRow("select s.value from t cross apply (select value from generate_series(1, t.m)) s", false)]
    [DataRow("select s.value from t a left join t b on a.n = b.n cross apply generate_series(1, b.m) s", true)]
    [DataRow("select s.value from t a left join t b on a.n = b.n cross apply generate_series(1, a.m) s", false)]
    [DataRow("select s.value from t a cross join (t b left join t c on b.n = c.n cross apply generate_series(1, c.m) s)", true)]
    [DataRow("select value from generate_series(1, null)", false)]
    [DataRow("select s.value from t cross apply (select t.m k) a cross apply generate_series(1, a.k) s", false)]
    [DataRow("select a.k from t cross apply (values (t.m), (1)) a(k)", false)]
    [DataRow("select a.k from t cross apply (values (t.n), (1)) a(k)", true)]
    [DataRow("select a.k from t x left join t y on x.n = y.n cross apply (select y.m k) a", true)]
    [DataRow("select value from string_split('a,b', ',')", false)]
    [DataRow("select value from string_split(@s, ',')", true)]
    [DataRow("select value from string_split('a', @s)", false)]
    [DataRow("select s.value from t cross apply string_split(t.sn, ',') s", true)]
    [DataRow("select s.value from t cross apply string_split(t.sm, ',') s", false)]
    [DataRow("select value from regexp_split_to_table('a', 'b')", false)]
    [DataRow("select s.value from t cross apply regexp_split_to_table(t.sn, 'b') s", true)]
    [DataRow("select s.match_value from t cross apply regexp_matches(t.sn, 'b') s", true)]
    [DataRow("select s.match_value from t cross apply regexp_matches(t.sm, 'b') s", false)]
    public void ValueColumnNullability(string sql, bool nullable)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (n int null, m int not null, sn varchar(9) null, sm varchar(9) not null)");
        AreEqual(nullable, simulation.ExecuteScalar($"""
            select is_nullable from sys.dm_exec_describe_first_result_set(N'{sql.Replace("'", "''", StringComparison.Ordinal)}', N'@v int, @s varchar(9)', 0)
            """));
    }

    /// <summary>A constant step of zero is refused as its batch compiles, one a variable holds as the statement runs (probed 2026-12-31 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("generate_series(1, 5, 0)")]
    [DataRow("generate_series(1, 5, 1 - 1)")]
    [DataRow("generate_series(1.0, 5.0, 0.0)")]
    [DataRow("generate_series(null, 5, 0)")]
    public void AConstantZeroStep_IsRefusedCompiling(string series)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        _ = sim.AssertSqlError($"insert t values (1); if 1 = 0 select * from {series}", 4199);
        AreEqual(0, sim.ExecuteScalar("select count(*) from t"));
        _ = sim.AssertSqlError("insert t values (1); declare @s int = 0; select * from generate_series(1, 5, @s)", 4199);
        AreEqual(1, sim.ExecuteScalar("select count(*) from t"));
    }
}
