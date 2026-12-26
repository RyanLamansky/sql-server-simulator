using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a comparison of two types reads its operands in, where that isn't the
/// type the two unify to (probed 2026-12-26 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class MixedTypeComparisonTests
{
    private static object? Scalar(string sql) => new Simulation().ExecuteScalar(sql);

    private const string Numbers = """
        create table n (id int not null primary key, b bigint not null, m money not null, s smallmoney not null, d decimal(38, 20) not null, w decimal(38, 0) not null, index ib (b), index im (m), index id (d), index iw (w));
        insert n values (1, -9223372036854775808, 1.5, 1.5, 0.1, 99999999999999999999999999999999999999), (2, 1, 1, 1, 1, 1);

        """;

    /// <summary>Exact numbers compare by value, however many digits that takes, where unifying them overflows.</summary>
    [TestMethod]
    [DataRow("n where b < m", "1")]
    [DataRow("n where b = m", "2")]
    [DataRow("n where b < cast(1.5 as money)", "1, 2")]
    [DataRow("n where m > cast(9007199254740993 as bigint)", "")]
    [DataRow("n where b < s", "1")]
    [DataRow("n where s < 2147483647", "1, 2")]
    [DataRow("n where b in (cast(1 as money), cast(0.1 as decimal(38, 20)))", "2")]
    [DataRow("n where b < d", "1")]
    [DataRow("n where b = d", "2")]
    [DataRow("n where b = cast(1 as decimal(38, 20))", "2")]
    [DataRow("n where b >= cast(0.1 as decimal(38, 20))", "2")]
    [DataRow("n where d < cast(9223372036854775807 as bigint)", "1, 2")]
    [DataRow("n where w > d", "1")]
    [DataRow("n where w = cast(1 as decimal(38, 20))", "2")]
    [DataRow("n where w between 0 and d", "2")]
    [DataRow("(select a.id from n a join n z on a.w = z.d) x", "2")]
    [DataRow("(select a.id from n a inner hash join n z on a.b = z.d) x", "2")]
    [DataRow("n where b in (select d from n)", "2")]
    [DataRow("n where w not in (select d from n)", "1")]
    [DataRow("n where exists (select 1 from n z where z.d = n.w)", "2")]
    [DataRow("n where b < all (select d from n)", "1")]
    [DataRow("n where case w when d then 1 else 0 end = 1", "2")]
    public void ExactNumbers_CompareByValue(string from, string ids) =>
        AreEqual(ids, Scalar($"{Numbers}select isnull(string_agg(cast(id as varchar(5)), ', ') within group (order by id), '') from {from}"));

    [TestMethod]
    public void UnifyingThem_Overflows() => _ = new Simulation().AssertSqlError($"{Numbers}select coalesce(b, m) from n where id = 1", 8115);

    /// <summary>A string is read to the 100 nanoseconds beside a time of any precision, which its conversion rounds it to.</summary>
    [TestMethod]
    [DataRow("datetime2(0)", "2020-01-01", "2020-01-01T00:00:00.4")]
    [DataRow("datetime2(3)", "2020-01-01T00:00:00.123", "2020-01-01T00:00:00.1234567")]
    [DataRow("datetimeoffset(0)", "2020-01-01T00:00:00+00:00", "2020-01-01T00:00:00.4+00:00")]
    [DataRow("time(0)", "12:00", "12:00:00.4")]
    public void AString_IsReadAtFullPrecision(string type, string held, string text)
    {
        foreach (var key in new[] { "", " primary key" })
        {
            foreach (var value in new[] { $"'{text}'", "@text", "(select @text)" })
            {
                AreEqual("0 1 0", Scalar($"""
                    declare @text varchar(40) = '{text}';
                    create table t (d {type} not null{key});
                    insert t values ('{held}');
                    select concat((select count(*) from t where d = {value}), ' ', (select count(*) from t where d < {value}), ' ', (select count(*) from t where d >= {value}))
                    """), $"{value}{key}");
            }
        }
        AreEqual(1, Scalar($"select case when coalesce(cast(null as {type}), '{text}') = cast('{held}' as {type}) then 1 else 0 end"));
    }

    /// <summary>
    /// A varchar beside an nvarchar compares by the collation's Unicode rules,
    /// under which a ligature equals its letters, on either side; its own rules
    /// tell them apart.
    /// </summary>
    [TestMethod]
    [DataRow("v = n", 1)]
    [DataRow("n = v", 1)]
    [DataRow("v = N'ae'", 1)]
    [DataRow("N'ae' = v", 1)]
    [DataRow("v in (N'x', N'ae')", 1)]
    [DataRow("v + N'' = N'ae'", 1)]
    [DataRow("coalesce(v, n) = N'ae'", 1)]
    [DataRow("case v when n then 1 end = 1", 1)]
    [DataRow("v = c", 0)]
    [DataRow("v = 'ae'", 0)]
    [DataRow("h < N'coop'", 0)]
    [DataRow("h > N'coop'", 1)]
    [DataRow("h < 'coop'", 1)]
    public void VarcharBesideNvarchar_ComparesAsUnicode(string where, int rows)
    {
        foreach (var indexes in new[] { "", ", index iv (v), index ih (h)" })
        {
            AreEqual(rows, Scalar($"""
                create table t (v varchar(10) not null, n nvarchar(10) not null, c varchar(10) not null, h varchar(10) not null{indexes});
                insert t values ('æ', N'ae', 'ae', 'co-op');
                select count(*) from t where {where}
                """), indexes);
        }
    }

    [TestMethod]
    public void VarcharJoinedToNvarchar_MatchesAsUnicode()
    {
        foreach (var hint in new[] { "loop", "hash", "merge" })
            AreEqual(2, Scalar($"create table a (v varchar(10) not null, index i (v)); create table b (n nvarchar(10) not null, index i (n)); insert a values ('æ'), ('ß'); insert b values (N'ae'), (N'ss'); select count(*) from a inner {hint} join b on a.v = b.n"), hint);
    }

    /// <summary>The list's last element is compared first, which shows where another wouldn't convert.</summary>
    [TestMethod]
    public void AnInList_IsReadFromItsEnd()
    {
        AreEqual(1, Scalar("create table t (v varchar(10)); insert t values ('1.5'); select count(*) from t where v in (1, 1.5)"));
        _ = new Simulation().AssertSqlError("create table t (v varchar(10)); insert t values ('1.5'); select count(*) from t where v in (1.5, 1)", 245);
        AreEqual(2, Scalar("create table t (x int); insert t values (1), (2); select count(*) from t where x in (x / 0, x)"));
        _ = new Simulation().AssertSqlError("create table t (x int); insert t values (1), (2); select count(*) from t where x in (x, x / 0)", 8134);
    }

    /// <summary>A string or binary column is read as an int beside a constant tinyint, by a seek as by a scan.</summary>
    [TestMethod]
    [DataRow("varchar(10)", "'300'")]
    [DataRow("binary(2)", "0x3100")]
    public void ASmallConstant_IsReadAsAnInt(string type, string value)
    {
        foreach (var key in new[] { "", " primary key" })
            AreEqual("1 0", Scalar($"declare @one tinyint = 1; create table t (b {type} not null{key}); insert t values ({value}); select concat((select count(*) from t where b >= @one), ' ', (select count(*) from t where b = @one))"), key);
    }
}
