using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A <c>date</c> is compared with a <c>datetime</c> or <c>smalldatetime</c>
/// whatever either holds, though a <c>date</c> before 1753, or 1900, converts
/// to neither (probed 2026-12-26 against SQL Server 2025, each over a heap and
/// through an index).
/// </summary>
[TestClass]
public sealed class DateComparisonTests
{
    private const string Tables = """
        create table d (id int not null primary key, d date not null, index ix (d));
        insert d values (1, '0001-01-01'), (2, '2020-01-01'), (3, '9999-12-31'), (4, '1899-12-31');
        create table h (id int not null, d date not null);
        insert h select id, d from d;
        create table t (id int not null primary key, t datetime not null, s smalldatetime not null, index it (t), index si (s));
        insert t values (1, '1753-01-01', '1900-01-01'), (2, '2020-01-01', '2020-01-01'), (3, '2020-01-01T00:00:00.003', '2020-01-01T00:01:00'), (4, '9999-12-31', '2079-06-06');
        declare @at datetime = '2020-01-01', @small smalldatetime = '2020-01-01', @first date = '0001-01-01', @day date = '2020-01-01';

        """;

    [TestMethod]
    [DataRow("d where d = @at", "2")]
    [DataRow("d where d > @at", "3")]
    [DataRow("d where d < @at", "1, 4")]
    [DataRow("h where d < @at", "1, 4")]
    [DataRow("h where d <> @at", "1, 3, 4")]
    [DataRow("d where d < cast('1753-01-01' as datetime)", "1")]
    [DataRow("d where d < cast('2020-01-01T00:00:00.003' as datetime)", "1, 2, 4")]
    [DataRow("d where d = @small", "2")]
    [DataRow("d where d < @small", "1, 4")]
    [DataRow("d where d between cast('1900-01-01' as datetime) and @at", "2")]
    [DataRow("d where d in (@at, cast('9999-12-31' as datetime))", "2, 3")]
    [DataRow("t where t > @first", "1, 2, 3, 4")]
    [DataRow("t where t = @day", "2")]
    [DataRow("t where t >= @day", "2, 3, 4")]
    [DataRow("t where s > @first", "1, 2, 3, 4")]
    [DataRow("t where s < cast('9999-12-31' as date)", "1, 2, 3, 4")]
    [DataRow("d where d in (select t from t)", "2, 3")]
    [DataRow("d where d not in (select t from t)", "1, 4")]
    [DataRow("d where exists (select 1 from t where t.t = d.d)", "2, 3")]
    [DataRow("d where d >= all (select t from t where id < 3)", "2, 3")]
    [DataRow("d where case d when @at then 1 else 0 end = 1", "2")]
    [DataRow("d where nullif(d, @at) is null", "2")]
    [DataRow("(select d.id from d join t on d.d = t.t) x", "2, 3")]
    [DataRow("(select d.id from d inner hash join t on d.d = t.t) x", "2, 3")]
    [DataRow("(select d.id from d inner merge join t on d.d = t.t) x", "2, 3")]
    [DataRow("(select d.id from d inner loop join t on d.d = t.s) x", "2")]
    public void Compares(string from, string ids) =>
        AreEqual(ids, new Simulation().ExecuteScalar($"{Tables}select string_agg(cast(id as varchar(5)), ', ') within group (order by id) from {from}"));

    [TestMethod]
    [DataRow("select coalesce(@first, @at)")]
    [DataRow("select count(*) from (select d from d union select t from t) x")]
    [DataRow("select count(*) from (select d from d intersect select t from t) x")]
    [DataRow("select cast(d as datetime) from d where id = 1")]
    [DataRow("select cast(d as smalldatetime) from d where id = 4")]
    public void ConvertsOnlyWhatFits(string query) => _ = new Simulation().AssertSqlError(Tables + query, 242);

    [TestMethod]
    public void AWriteFindsItsRowByAnother() =>
        AreEqual(1, new Simulation().ExecuteScalar<int>($"{Tables}merge d using t on d.d = t.t and t.id = 2 when matched then delete; select @@rowcount"));
}
