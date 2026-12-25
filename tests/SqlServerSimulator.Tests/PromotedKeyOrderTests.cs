using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A comparison can read a key column in a type that makes one value of
/// several: <c>int</c> as <c>real</c>, <c>decimal</c> as <c>float</c>,
/// <c>varchar</c> under a <c>SQL_</c> collation as <c>nvarchar</c>. An index
/// ordered by such values would lose or misplace rows, so each read answers as
/// the same rows without an index do.
/// </summary>
[TestClass]
public sealed class PromotedKeyOrderTests
{
    [TestMethod]
    [DataRow("int", "16777200 + value", "real", "16777200", "k >= @b", "k")]
    [DataRow("int", "16777200 + value", "real", "16777300", "k <= @b", "k desc")]
    [DataRow("int", "16777200 + value", "real", "16777250", "k <> 0 and k > @b", "k")]
    [DataRow("bigint", "9007199254740990 + value", "float", "9007199254740992", "k >= @b", "k")]
    [DataRow("decimal(19, 4)", "100000000000000 + value * 0.0001", "float", "100000000000000", "k >= @b", "k desc")]
    [DataRow("money", "900000000000000 + value * 0.0001", "float", "900000000000000", "k >= @b", "k")]
    [DataRow("int", "value", "float", "20", "k >= @b", "k")]
    [DataRow("int", "value", "decimal(9, 2)", "20.5", "k >= @b", "k desc")]
    [DataRow("varchar(10)", "concat('k', value)", "nvarchar(10)", "'k3'", "k >= @b", "k")]
    public void OrderedRead_BoundedInAnotherType_ReturnsEveryRowInOrder(string column, string value, string bound, string at, string where, string order)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"""
            create table keyed (k {column} not null primary key, n int not null);
            create table plain (k {column} not null, n int not null);
            insert keyed select {value}, value from generate_series(1, 100);
            insert plain select k, n from keyed
            """);
        string Read(string table) => (string)sim.ExecuteScalar($"declare @b {bound} = {at}; select string_agg(cast(n as varchar(max)), ',') from (select top 1000 n from {table} where {where} order by {order}) x")!;
        var expected = Read("plain");
        AreEqual(expected, Read("keyed"));
        IsGreaterThan(20, expected.Split(',').Length);
    }

    [TestMethod]
    public void PinnedInALossyType_TheOrderKeepsTheColumnItself()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (a bigint not null, b int not null, primary key (a, b));
            insert t select 9007199254740992 + value % 2, value from generate_series(1, 60)
            """);
        AreEqual(1, sim.ExecuteScalar("""
            declare @a float = 9007199254740992;
            select count(distinct a) from (select top 30 a from t where a = @a order by a, b) x
            """));
        AreEqual(60, sim.ExecuteScalar("declare @a float = 9007199254740992; select count(*) from (select top 1000 b from t where a = @a order by b) x"));
    }

    /// <summary>
    /// A <c>sql_variant</c> compares strings under its own value's collation,
    /// which needn't sort them as the column's index does, so it places no seek.
    /// </summary>
    [TestMethod]
    [DataRow("k >= @p")]
    [DataRow("k <= @p")]
    [DataRow("k < @p")]
    [DataRow("k = @p")]
    [DataRow("k between @p and 'b'")]
    [DataRow("k in (@p, 'b')")]
    public void ComparedWithAVariant_ReturnsWhatAScanDoes(string where)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table keyed (k varchar(10) collate Latin1_General_CS_AS not null primary key);
            create table plain (k varchar(10) collate Latin1_General_CS_AS not null);
            insert keyed values ('a'), ('A'), ('ab'), ('AB'), ('a-c'), ('ac'), ('b'), ('B'), ('ba');
            insert plain select k from keyed
            """);
        string Read(string table) => sim.ExecuteScalar($"declare @p sql_variant = 'ab'; select string_agg(k, ',') within group (order by k) from {table} where {where}") as string ?? "";
        AreEqual(Read("plain"), Read("keyed"));
    }
}
