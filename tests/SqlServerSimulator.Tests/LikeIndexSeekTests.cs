using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A <c>LIKE</c> over an indexed column seeks the range its literal prefix
/// confines its matches to, as real's plan seeks one; whichever access path
/// the read takes, it answers exactly as the scan of an unindexed copy of the
/// table does — the strings here are the ones whose place in a collation's
/// order sits furthest from where their first characters put them.
/// </summary>
[TestClass]
public sealed class LikeIndexSeekTests
{
    private static readonly string[] Values =
    [
        "", " ", "S", "s", "Sm", "SM", "sm", "Smith", "smith", "SMITH", "Sm ith", "S m", "S-mith", "Sm-ith", "Sm'ith",
        "Sm\0x", "S\0mith", "Sm\u0001", "Sm\u001Fz", "Sm\u001F", "Sm\t", "Sm   ", "Sl", "Slz", "Sn", "Snow", "Śmith", "Smíth",
        "Sœ", "Sæ", "Smæ", "Sß", "Smß", "ss", "ß", "Sz", "Szz", "T", "Ta", "Z", "z", "zz", "Zz", "9", "99", "a9", "b", "A",
        "@", "`", "[", "Sm%x", "Sm_x", "Sm[x", "Sm\\x", "S\u0301m", "Sm\u0301", "Ｓｍ", "S\u200Bm", "Sm\u00ADx", "中文", "Sm中",
        "Az", "B", "Ba", "a", "Aa",
        "Sm\u2010ith", "Sm\uFF0Dith", "Sm\u00A0ith", "Sm\u3000ith", "Sm\u2019ith", "Sm\uFF07ith", "Sm-i", "Sm--ith", "Sm-",
        "Sm, J", "Sm, j", "Sm,J", "Sm J", "Sm,  J", "Sm\uFF0C J", "Sm-1", "Sm-10", "Sm1", "Sm 1", "Sm-\uFF11", "Sm-\u00B9", "Sm-\u00AD1",
        "O'Brien", "O\u2019Brien", "OBrien", "O-Brien", "O'B", "-m", "-M", "m",
        "yz", "Ya", "ja", "iz", "vz", "va", "w", "wa", "xa", "xz", "qa", "qz", "ha", "kz", "uz", "ı", "Iz", "ib",
    ];

    private static readonly (string Pattern, string? Escape)[] Patterns =
    [
        ("Sm%", null), ("sm%", null), ("SM%", null), ("S%", null), ("s%", null), ("Sm", null), ("Smith", null), ("Sm_%", null),
        ("Sm[a-z]%", null), ("Sz%", null), ("Z%", null), ("z%", null), ("zz%", null), ("9%", null), ("a9%", null),
        ("Sm\\%%", "\\"), ("Sm!_x", "!"), ("S%m", null), ("%m%", null), ("", null), ("%", null), ("_m%", null),
        ("Ś%", null), ("Sl%", null), ("Smi%", null), ("ß%", null), ("ss%", null), ("Sæ%", null), ("Az%", null),
        ("A%", null), ("Sm!", "!"), ("xS%", "x"), ("Sm[", null), ("S\u0301%", null),
        ("Sm i%", null), ("Sm-i%", null), ("Sm'i%", null), ("Sm-%", null), ("Sm, J%", null), ("Sm,%", null), ("Sm-1%", null),
        ("y%", null), ("v%", null), ("w%", null), ("x%", null), ("q%", null), ("I%", null), ("i%", null), ("j%", null), ("k%", null), ("h%", null), ("u%", null),
        ("Sm 1%", null), ("S m%", null), ("S-m%", null), ("-m%", null), ("O'B%", null), ("O'Brien", null), ("Sm-!%%", "!"),
    ];

    [TestMethod]
    [DataRow("nvarchar(30)", "SQL_Latin1_General_CP1_CI_AS")]
    [DataRow("varchar(30)", "SQL_Latin1_General_CP1_CI_AS")]
    [DataRow("varchar(30)", "SQL_Latin1_General_CP1_CS_AS")]
    [DataRow("nvarchar(30)", "Latin1_General_100_CS_AS")]
    [DataRow("nvarchar(30)", "Latin1_General_CI_AI")]
    [DataRow("nchar(30)", "Latin1_General_CI_AS")]
    [DataRow("nvarchar(30)", "Latin1_General_BIN2")]
    [DataRow("varchar(30)", "Latin1_General_BIN2")]
    [DataRow("nvarchar(30)", "Latin1_General_BIN")]
    [DataRow("varchar(30)", "Latin1_General_100_CI_AS_SC_UTF8")]
    [DataRow("nvarchar(30)", "Danish_Norwegian_CI_AS")]
    [DataRow("nvarchar(30)", "Finnish_Swedish_CI_AS")]
    [DataRow("nvarchar(30)", "Lithuanian_CI_AS")]
    [DataRow("nvarchar(30)", "Estonian_CI_AS")]
    [DataRow("nvarchar(30)", "Azeri_Latin_100_CI_AS")]
    [DataRow("nvarchar(30)", "French_CI_AS")]
    [DataRow("nvarchar(30)", "Modern_Spanish_100_CI_AS")]
    [DataRow("nvarchar(30)", "Latvian_100_CI_AI")]
    [DataRow("nvarchar(30)", "Turkish_CI_AS")]
    [DataRow("nvarchar(30)", "Japanese_CI_AS_KS_WS")]
    [DataRow("varchar(30)", "SQL_Latin1_General_CP1250_CI_AS")]
    [DataRow("nvarchar(30)", "Traditional_Spanish_CI_AS")]
    public void ASeekedLike_AnswersAsTheScanDoes(string type, string collation)
    {
        var sim = new Simulation();
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand($"""
            create table seeked (id int primary key, name {type} collate {collation} not null);
            create index ix on seeked (name);
            create table scanned (id int primary key, name {type} collate {collation} not null);
            """).ExecuteNonQuery();
        for (var i = 0; i < Values.Length; i++)
        {
            _ = connection.CreateCommand("insert seeked values (@id, @name); insert scanned values (@id, @name);", ("@id", i), ("@name", Values[i])).ExecuteNonQuery();
        }

        foreach (var (pattern, escape) in Patterns)
        {
            var escapeClause = escape is null ? "" : " escape @escape";
            (string, object)[] parameters = escape is null ? [("@p", pattern)] : [("@p", pattern), ("@escape", escape)];
            var expected = Ids(connection, $"select id from scanned where name like @p{escapeClause} order by id", parameters);
            CollectionAssert.AreEqual(expected, Ids(connection, $"select id from seeked where name like @p{escapeClause} order by id", parameters), $"{pattern} under {collation}");
            // An ordered read walks the index between the same bounds, in the
            // order the scan's sort puts its rows in.
            CollectionAssert.AreEqual(
                Ids(connection, $"select id from scanned where name like @p{escapeClause} order by name, id", parameters),
                Ids(connection, $"select id from seeked where name like @p{escapeClause} order by name, id", parameters),
                $"{pattern} ordered under {collation}");
        }
    }

    [TestMethod]
    public void ANullPattern_MatchesNothing_AndAnEscapeOfTwoCharactersIsRefused()
    {
        var sim = new Simulation();
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand("create table t (id int primary key, name nvarchar(20) not null); create index ix on t (name); insert t values (1, N'Smith')").ExecuteNonQuery();
        IsEmpty(Ids(connection, "select id from t where name like cast(null as nvarchar(10))", []));
        var refused = ThrowsExactly<SimulatedSqlException>(() => Ids(connection, "select id from t where name like N'Sm%' escape @e", [("@e", "ab")]));
        AreEqual(506, refused.Number);
    }

    /// <summary>
    /// An empty escape is Msg 506 over a seekable LIKE too, on its own or on a
    /// joined source's (probed 2026-10-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select count(*) from t where s like 'a%' escape ''")]
    [DataRow("select count(*) from t a join t b on a.id = b.id where a.s like 'a%' escape ''")]
    [DataRow("declare @e varchar(1) = ''; select count(*) from t a join t b on a.id = b.id where a.s like 'a%' escape @e")]
    public void AnEmptyEscape_IsRefused(string query)
        => new Simulation().AssertSqlError(
            $"create table t (id int primary key, s varchar(20)); create index ix on t (s); insert t values (1, 'ab'), (2, 'ac'); {query}",
            506,
            "The invalid escape character \"\" was specified in a LIKE predicate.");

    private static List<int> Ids(DbConnection connection, string sql, (string Name, object Value)[] parameters)
    {
        using var command = connection.CreateCommand(sql, parameters);
        using var reader = command.ExecuteReader();
        var ids = new List<int>();
        while (reader.Read())
            ids.Add(reader.GetInt32(0));
        return ids;
    }
}
