using System.Data.Common;
using System.Globalization;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A comparison reads a column in the type it and the value promote to, so two
/// bounds, or two values of a list, may each read it in another, and a seek has
/// one type for all of them: whatever they are, a seek finds the rows a scan of
/// a heap does. A failure names its seed; <c>SEEK_RUNS=20000</c> looks further
/// than a run of the suite does, and <c>SEEK_FROM</c> says from which seed.
/// </summary>
[TestClass]
public sealed class MixedTypeSeekTests
{
    private static int Setting(string name, int otherwise) => int.TryParse(Environment.GetEnvironmentVariable(name), CultureInfo.InvariantCulture, out var value) ? value : otherwise;

    // Values every column is compared with, beside its own.
    private static readonly string[] Common =
    [
        "cast(1 as int)", "cast(1.5 as float)", "cast(1 as bigint)", "cast(9007199254740992 as decimal(38, 0))", "cast(1e30 as float)", "'1'", "N'a'",
        "cast('2020-01-01' as datetime2)", "cast('2020-01-01T00:00:00.003' as datetime)", "cast(1 as money)", "cast(1 as real)", "0x01",
    ];

    [TestMethod]
    [DataRow("int", "-2147483648; -1; 0; 1; 2; 16777217; 2147483647", "2.5; '2'; cast(16777216 as real); cast(9999999999 as bigint); cast(1.0000001 as real)")]
    [DataRow("bigint", "-9223372036854775808; -1; 0; 1; 9007199254740993; 9007199254740992; 9223372036854775807", "cast(9007199254740993 as float); 1.00004; cast(9223372036854775807 as decimal(38, 0))")]
    [DataRow("decimal(10, 2)", "-99999999.99; -1.50; 0; 0.01; 1.00; 1.50; 99999999.99", "1.4999; cast(0.005 as decimal(10, 3))")]
    [DataRow("decimal(38, 10)", "-1; 0; 1.5; 922337203.6854775807; 922337203.6854775808; 9999999999999999999999999999.9999999999", "922337203.68547758")]
    [DataRow("money", "-922337203685477.5808; -1; 0; 0.0001; 1; 922337203685477.5807", "0.00005")]
    [DataRow("float", "-1.7976931348623157E+308; -1E0; -4.9E-324; 0E0; -0E0; 4.9E-324; 1E0; 1.0000000000000002E0", "0; cast(-1 as decimal(10, 2))")]
    [DataRow("real", "-3.4E38; -1; -1.4E-45; 0; 1.4E-45; 0.1; 1; 3.4E38", "cast(0.1 as float)")]
    [DataRow("bit", "0; 1", "2")]
    [DataRow("date", "'0001-01-01'; '1753-01-01'; '2020-01-01'; '2020-01-02'; '9999-12-31'", "'2020-01-01 12:00'; cast('2020-01-01T00:00:00.001' as datetime); cast('2020-01-02' as datetime2)")]
    [DataRow("time(7)", "'00:00:00'; '00:00:00.0000001'; '12:00'; '23:59:59.9999999'", "cast('12:00' as time(0))")]
    [DataRow("datetime", "'1753-01-01'; '1899-12-31T23:59:59.997'; '2020-01-01T00:00:00.003'; '2020-01-01T00:00:00.007'", "cast('2020-01-01T00:00:00.0033333' as datetime2(7)); cast('2020-01-01' as date); cast('0001-01-01' as date)")]
    [DataRow("smalldatetime", "'1900-01-01'; '2020-01-01T00:01:00'; '2020-01-02'; '2079-06-06'", "cast('2020-01-01T00:00:30' as datetime); cast('2020-01-01' as date)")]
    [DataRow("datetime2(7)", "'0001-01-01'; '1753-01-01'; '2020-01-01T00:00:00.0000001'; '2020-01-01'; '9999-12-31T23:59:59.9999999'", "cast('2020-01-01' as datetime); cast('2020-01-01' as datetime2(0))")]
    [DataRow("datetimeoffset", "'2020-01-01 12:00 +00:00'; '2020-01-01 14:00 +02:00'; '2020-01-01 10:00 -02:00'; '2020-01-01 12:00 -14:00'", "cast('2020-01-01 13:00 +01:00' as datetimeoffset(0))")]
    [DataRow("uniqueidentifier", "'00000000-0000-0000-0000-000000000001'; '00000000-0000-0000-0000-800000000000'; '00000000-0000-0000-7fff-000000000000'; 'ffffffff-0000-0000-0000-000000000000'", "'00000000-0000-0000-0000-7f0000000000'")]
    [DataRow("binary(4)", "0x; 0x01; 0x0100; 0xFF; 0xFFFFFFFF; 0x80000000", "0x0100000000; '1'")]
    [DataRow("varbinary(20)", "0x; 0x00; 0x01; 0x0100; 0x010001; 0xFFFFFFFFFFFFFFFFFF", "0x0000")]
    [DataRow("char(4)", "''; 'a'; 'A'; 'b'; 'ab'; 'a-b'; ' a'; '10'; '2'", "N'A  '; 'a-'")]
    [DataRow("varchar(20)", "''; 'a'; 'A'; 'aa'; 'a-b'; 'ab-'; 'co-op'; 'coop'; 'é'; 'ß'; 'ss'; 'æ'; 'ae'; '1'; '10'; '2'; '_'", "N'ab'; N'ss'; N'co-op'")]
    [DataRow("nvarchar(20)", "N''; N'a'; N'A'; N'a\u00A0'; N'a-b'; N'coop'; N'co-op'; N'é'; N'e\u0301'; N'ß'; N'ss'; N'æ'; N'中'; N'ａ'; N'1'; N'10'; N'2'", "'ab'; 'ss'")]
    [DataRow("varchar(20) collate Latin1_General_BIN2", "''; 'a'; 'A'; 'b'; 'ab'; 'é'; 'z'", "N'A'")]
    [DataRow("sql_variant", "1; cast(1 as bigint); 1.00; cast(1 as float); '1'; N'a'; 'A'; cast('2020-01-01' as date); 0x01", "cast(1 as decimal(10, 5))")]
    public void ASeekFindsWhatAScanDoes(string type, string held, string others)
    {
        var values = held.Split("; ");
        string[] probes = [.. values, .. others.Split("; "), .. Common];
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand($"""
            create table prefixed (id int not null, a int not null, k {type} null, index i (a, k));
            create table led (id int not null, a int not null, k {type} null, index i (k));
            create table heap (id int not null, a int not null, k {type} null)
            """).ExecuteNonQuery();
        for (var id = 0; id <= values.Length; id++)
        {
            foreach (var table in new[] { "prefixed", "led", "heap" })
                _ = connection.CreateCommand($"insert {table} values ({id}, 1, {(id < values.Length ? values[id] : "null")})").ExecuteNonQuery();
        }

        var from = Setting("SEEK_FROM", 0);
        for (var seed = from; seed < from + Setting("SEEK_RUNS", 250); seed++)
        {
            var random = new Random(seed);
            string One() => probes[random.Next(probes.Length)];
            var where = random.Next(9) switch
            {
                0 => $"k > {One()} and k < {One()}",
                1 => $"k >= {One()} and k <= {One()}",
                2 => $"k between {One()} and {One()}",
                3 => $"k in ({One()}, {One()})",
                4 => $"(k = {One()} or k = {One()})",
                5 => $"k = {One()}",
                6 => $"(k = {One()} or k > {One()})",
                7 => $"k in ({One()}, {One()}, {One()}) and k > {One()}",
                _ => $"k <= {One()}",
            };
            if (Rows(connection, $"select id from heap where a = 1 and {where}") is not { } scanned)
                continue;
            foreach (var read in new[] { $"select id from prefixed where a = 1 and {where}", $"select id from led where {where}", $"select id from led where {where} order by k" })
            {
                // A value that doesn't convert raises an error where it is met,
                // which a seek and a scan needn't both do.
                if (Rows(connection, read) is { } sought)
                    AreEqual(scanned, sought, $"seed {seed}, {type}: {where}");
            }
        }
    }

    /// <summary>Lists whose values each compare with the column in a type of their own, in either order.</summary>
    [TestMethod]
    [DataRow("real", "0.1", "k in (1.4E-45, 0.1)")]
    [DataRow("real", "0.1", "k in (0.1, 1.4E-45)")]
    [DataRow("int", "16777217", "(k = cast(16777216 as real) or k = cast(1e30 as float))")]
    [DataRow("int", "16777217", "(k = cast(1e30 as float) or k = cast(16777216 as real))")]
    [DataRow("date", "'2020-01-01'", "k in ('2020-01-01 12:00', cast('2020-01-02' as datetime2))")]
    [DataRow("datetime", "'1899-12-31T23:59:59.997'", "(k = cast('2020-01-01T00:00:00.0033333' as datetime2(7)) or k = '1899-12-31T23:59:59.997')")]
    [DataRow("binary(4)", "cast(1 as int)", "k in (cast(1 as money), cast(1 as int))")]
    public void AListOfMixedTypes_FindsTheRow(string type, string held, string where) =>
        AreEqual(1, new Simulation().ExecuteScalar<int>($"create table t (k {type} not null, index i (k)); insert t values ({held}); select count(*) from t where {where}"));

    // The ids read, sorted, or null where the read raised an error.
    private static string? Rows(DbConnection connection, string sql)
    {
        try
        {
            using var reader = connection.CreateCommand(sql).ExecuteReader();
            var ids = new List<int>();
            while (reader.Read())
                ids.Add(reader.GetInt32(0));
            ids.Sort();
            return string.Join(", ", ids);
        }
        catch (SimulatedSqlException)
        {
            return null;
        }
    }

    /// <summary>What a seek leaves out a write doesn't write, and says nothing of it.</summary>
    [TestMethod]
    [DataRow("k > 9007199254740992 and k < cast(1e30 as float)")]
    [DataRow("k between 9007199254740992 and cast(1e30 as float) and k <> 9007199254740992")]
    [DataRow("k in (9007199254740993, cast(1e30 as float))")]
    public void AWriteByMixedTypes_WritesTheRow(string where)
    {
        foreach (var write in new[] { "update t set v = 1", "delete t" })
        {
            AreEqual(1, new Simulation().ExecuteScalar<int>($"""
                create table t (a int not null, k bigint not null, v int not null default 0, primary key (a, k));
                insert t (a, k) values (1, 9007199254740992), (1, 9007199254740993), (2, 9007199254740993);
                {write} where a = 1 and {where};
                select @@rowcount
                """), write);
        }
    }

    [TestMethod]
    [DataRow("datetime", "cast(1e30 as float)")]
    [DataRow("datetime", "cast(-1e30 as real)")]
    [DataRow("smalldatetime", "cast(1e30 as float)")]
    public void ADateComparedWithAFloatPastEveryDate_Overflows(string type, string value) =>
        _ = new Simulation().AssertSqlError($"create table t (d {type} not null); insert t values ('2020-01-01'); select d from t where d < {value}", 8115);
}
